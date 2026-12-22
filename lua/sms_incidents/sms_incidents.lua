--[[

sms_incidents 2.2: conta incidentes e cobra so de quem causou.

O que mudou da 1.0 e por que:
  - Culpa: o servidor avisa a batida, mas a documentacao dele diz que quem avisa NAO e
    necessariamente quem causou, e a forca vem parecida nos dois lados. A 1.0 usava a
    forca e quase sempre cobrava dos dois. A 2.0 guarda onde cada carro estava nos
    ultimos segundos e decide pela trajetoria. Na duvida, ninguem paga.
  - Peso: a 1.0 regravava o historico inteiro (4,8 MB) a cada incidente e parava o
    servidor ~230 ms. A 2.0 so acrescenta uma linha no arquivo da sessao.
  - Chat: usa SendChatToAll (uma chamada) e uma fila, no lugar de uma mensagem por
    piloto para cada piloto.

Arquivos (pasta lua_output/sms_incidents, a unica onde o servidor deixa gravar):
  ajustes.txt     (lido aqui, escrito pelo hub)  chave=valor ... "#fim"; relido a cada 3 s
  carregado.txt   (escrito aqui)  versao, hora e ajustes em uso
  <data>_<fase>.jsonl  (escrito aqui)  uma sessao, salva sempre, com ou sem incidente e em
                  qualquer modo. Cada linha e um JSON: a primeira e "sessao", a ultima "fim"
                  (falta se o servidor for fechado no meio), e entre elas os acontecimentos.
                  So se acrescenta linha no fim: nada e relido nem regravado.
  pista_<id>.txt  (escrito aqui no fim de cada sessao)  onde cada modelo de carro costuma frear
                  nesta pista. Aprendido em treino, classificacao e corrida; pode ser apagado.

--]]

local addon_storage = ...
local VERSAO = "2.2"

-- O historico da 1.0 fica no arquivo dele; aqui so ocuparia memoria. Nada e regravado.
if addon_storage and type( addon_storage.data ) == "table" then
    for k in pairs( addon_storage.data ) do addon_storage.data[ k ] = nil end
end

---------------------------------------------------------------------------------------------
-- Ajustes
---------------------------------------------------------------------------------------------

local aj = {
    modo = "registrar",          -- registrar (so anota) | avisar (chat) | punir (chat e expulsao)
    conta_treino = 0, conta_classificacao = 1, conta_corrida = 1, zera_por_sessao = 1,

    forca_toque = 100,           -- abaixo disso nem olha
    forca_contato = 300, forca_forte = 800, forca_muro = 550,

    pontos_contato = 2, pontos_forte = 4, pontos_muro = 3, pontos_saida = 1,
    pontos_disputa = 0,          -- cobrado dos dois quando nao da para apontar um culpado
    saida_so_com_vantagem = 0,   -- 1 = so conta saida em que o jogo viu vantagem

    chegando = 3,                -- km/h que ele vinha mais rapido para ser "bateu atras"
    mergulho_distancia = 8.0,    -- metros que ele estava atras ~1,5 s antes
    mergulho_velocidade = 20,    -- km/h que ele vinha mais rapido
    mergulho_so_prejuizo = 1,    -- 1 = mergulho com toque medio so conta se o outro sair, bater ou rodar
    freada_forte = 22,           -- km/h perdidos por segundo para ser uma freada forte
    freada_antes = 80,           -- metros antes do ponto normal para a freada ser "sem motivo"
    lateral = 1.6,               -- metros de lado para ser batida de lado
    mudanca_linha = 5,           -- km/h para o lado, na direcao do outro carro
    velocidade_parado = 30,      -- km/h: abaixo disso o carro esta "parado na pista"
    volta_pista_s = 3.0,         -- segundos depois de voltar para a pista
    consequencia_s = 4.0,        -- segundos em que a vitima nao paga muro nem saida
    empurrado_s = 2.5,           -- segundos em que quem foi batido nao vira culpado
    intervalo_s = 4.0,           -- no mesmo lance, vale so o incidente mais caro

    texto_incidente = "+{pontos} {motivo} | total {total}/{limite}",
    texto_resumo = "Incidentes {sessao}: {lista}",
}
local textos = { modo = true, texto_incidente = true, texto_resumo = true }

local degraus = {
    { em = 7,  tipo = "aviso",    texto = "AVISO {piloto}: {total}/{limite} pontos de incidente" },
    { em = 13, tipo = "aviso",    texto = "ULTIMO AVISO {piloto}: {total}/{limite} pontos de incidente" },
    { em = 19, tipo = "expulsar", texto = "{piloto} chegou a {total} pontos de incidente e sera expulso" },
}
local limite = 19
local ESPERA_EXPULSAO = 5000

local motivos = {
    atras        = "bateu atras de {outro}",
    mergulho     = "mergulhou em {outro}",
    fechou       = "fechou {outro}",
    volta        = "voltou para a pista em cima de {outro}",
    tirou        = "tirou {outro} da pista",
    rodou        = "fez {outro} rodar",
    freou        = "freou sem motivo na frente de {outro}",
    disputa      = "toque de disputa com {outro}",
    muro         = "batida no muro",
    saida        = "saida de pista",
}

---------------------------------------------------------------------------------------------
-- Arquivos
---------------------------------------------------------------------------------------------

local PASTA = "lua_output/sms_incidents/"

local function le_tudo( nome )
    local f = io.open( PASTA .. nome, "r" )
    if not f then return nil end
    local t = f:read( "*a" )
    f:close()
    return t
end

local ajustes_lidos = nil

local function aplica_ajustes( texto )
    if not texto or not texto:find( "#fim", 1, true ) then return false end
    local novos = {}
    for linha in texto:gmatch( "[^\r\n]+" ) do
        local k, v = linha:match( "^([%w_]+)=(.*)$" )
        if k == "degrau" then
            local em, tipo, msg = v:match( "^(%d+)|(%a+)|(.*)$" )
            if em then novos[ #novos + 1 ] = { em = tonumber( em ), tipo = tipo, texto = msg } end
        elseif k and aj[ k ] ~= nil then
            if textos[ k ] then aj[ k ] = v
            else aj[ k ] = tonumber( v ) or aj[ k ] end
        end
    end
    if texto:find( "degraus=", 1, true ) or #novos > 0 then degraus = novos end
    table.sort( degraus, function( a, b ) return a.em < b.em end )
    limite = #degraus > 0 and degraus[ #degraus ].em or 0
    return true
end

local function avisa_carregado()
    local f = io.open( PASTA .. "carregado.txt", "w" )
    if not f then return end
    f:write( "versao=" .. VERSAO .. "\nhora=" .. tostring( GetUtcUnixTime() ) .. "\nmodo=" .. aj.modo ..
        "\nlimite=" .. tostring( limite ) .. "\n#fim\n" )
    f:close()
end

---------------------------------------------------------------------------------------------
-- Estado
---------------------------------------------------------------------------------------------

local fase, contando = nil, false
local pilotos = {}        -- steamid (texto) -> dados do piloto; quem sai e volta continua com os pontos
local rastro = {}         -- id do carro -> ultimas posicoes
local episodios = {}      -- "a_b" -> batida em andamento entre dois carros
local pendentes = {}      -- muros e saidas esperando saber se foram consequencia
local fora, voltou = {}, {}   -- id do carro -> quando saiu / quando voltou
local vitima = {}         -- id do carro -> { t, culpado, cobrado }: foi batido sem culpa
local fila, fila_ini = {}, 1
local expulsoes = {}
local linhas, arquivo = {}, nil
local intervalo_soma, intervalo_n = 0, 0
local proxima_mensagem, proxima_gravacao, proxima_leitura = 0, 0, 0
local aprendendo = false  -- treino, classificacao e corrida ensinam onde se freia, mesmo sem contar pontos
local mapa                -- { pista, modelos = { [carro] = { passou, freou, dx, dz por quadrado } } }
local passagens, pas_ini, pas_fim = {}, 1, 0   -- passagens que ainda vao entrar no mapa
local susto = {}          -- id do carro -> ultima batida ou saida: essas passagens nao ensinam nada
local perigos = {}        -- acidentes recentes: { t, x, z, a, b, dura }
local conferir = {}       -- vitimas de toque para ver se rodaram

local function manda( refid, texto )
    if aj.modo == "registrar" then return end
    fila[ #fila + 1 ] = { refid, texto }
end

local function js( v )
    if type( v ) == "number" then return ( string.format( "%.1f", v ):gsub( "%.0$", "" ) ) end
    return '"' .. tostring( v ):gsub( '[\\"]', "\\%0" ):gsub( "%c", " " ) .. '"'
end

-- Uma linha de JSON com os campos na ordem dada; campo vazio nao vai.
local function linha( campos )
    local s = {}
    for i = 1, #campos, 2 do
        local v = campos[ i + 1 ]
        if v ~= "" then s[ #s + 1 ] = '"' .. campos[ i ] .. '":' .. ( type( v ) == "table" and v.json or js( v ) ) end
    end
    linhas[ #linhas + 1 ] = "{" .. table.concat( s, "," ) .. "}"
end

local function hora( formato ) return os.date( formato or "%Y-%m-%d %H:%M:%S", GetUtcUnixTime() ) end

-- Comeca o arquivo da sessao quando o primeiro piloto aparece na pista.
local function abre_arquivo()
    if arquivo then return end
    local pista = ""
    local id = session.attributes and session.attributes.TrackId
    if id and get_track_name_by_id then pista = get_track_name_by_id( id ) end
    arquivo = hora( "%Y-%m-%d_%H%M%S" ) .. "_" .. ( ( fase or "sessao" ):gsub( "[^%w]", "" ) ) .. ".jsonl"
    print( "sms_incidents: gravando em " .. PASTA .. arquivo )
    linha{ "tipo", "sessao", "hora", hora(), "fase", fase or "", "pista", pista, "modo", aj.modo, "limite", limite, "versao", VERSAO }
end

local nomes_tipo = { C = "contato", F = "batida_forte", T = "toque", M = "muro", P = "saida", A = "aviso", E = "expulsao" }

local function anota( tipo, a, b, forca, pontos, total, motivo, detalhe )
    abre_arquivo()
    linha{ "tipo", nomes_tipo[ tipo ], "hora", hora(),
        "piloto", a and a.nome or "", "steam", a and a.sid or "", "outro", b and b.nome or "", "steam_outro", b and b.sid or "",
        "forca", math.floor( forca or 0 ), "pontos", pontos or 0, "total", total or 0, "motivo", motivo or "", "detalhe", detalhe or "" }
end
local function grava()
    if #linhas == 0 or not arquivo then return end
    local f = io.open( PASTA .. arquivo, "a" )
    if f then
        f:write( table.concat( linhas, "\n" ), "\n" )
        f:close()
    else
        print( "sms_incidents: nao consegui gravar em " .. PASTA .. arquivo )
    end
    linhas = {}
end

---------------------------------------------------------------------------------------------
-- Pilotos e pontos
---------------------------------------------------------------------------------------------

local function inteiro( n )
    n = tonumber( n ) or 0
    return tostring( math.tointeger( n ) or n )
end

local function piloto_do_carro( pid )
    local p = session.participants and session.participants[ pid ]
    if not p or not p.attributes then return nil end
    local at = p.attributes
    if at.IsPlayer ~= 1 then
        return { sid = "", nome = tostring( at.Name or "IA" ), ia = true, total = 0 }
    end
    local m = session.members and session.members[ at.RefId ]
    local nome = ( m and m.name ) or at.Name or ( "Piloto " .. tostring( at.RefId ) )
    local sid = m and m.steamid and inteiro( m.steamid ) or "0"
    local chave = sid ~= "0" and sid or nome
    local d = pilotos[ chave ]
    if not d then
        d = { sid = sid, total = 0, avisados = {}, lance_t = -1000000, lance_p = 0 }
        pilotos[ chave ] = d
    end
    d.nome, d.refid = tostring( nome ), at.RefId
    return d
end

local function troca( modelo, v )
    return ( modelo:gsub( "{(%w+)}", function( k ) return v[ k ] ~= nil and tostring( v[ k ] ) or nil end ) )
end

local nomes_fase = { qualifying = "da classificacao", race = "da corrida", practice = "do treino" }
local function nome_fase()
    return nomes_fase[ ( fase or "" ):match( "^%a+" ) or "" ] or "da sessao"
end

-- Cobra pontos. No mesmo lance vale so o mais caro: bater e depois achar o muro nao soma.
local function cobra( d, outro, pontos, tipo, motivo, forca, detalhe, t )
    if not d or d.ia then return 0 end
    local devidos = pontos
    if t - d.lance_t < aj.intervalo_s * 1000 then
        devidos = math.max( 0, pontos - d.lance_p )
        d.lance_p = math.max( d.lance_p, pontos )
    else
        d.lance_p = pontos
    end
    d.lance_t = t
    if devidos == 0 then
        -- Raspar no muro gera dezenas de avisos iguais: so anota se houve outro carro.
        if outro then anota( tipo, d, outro, forca, 0, d.total, motivo, detalhe ) end
        return 0
    end
    d.total = d.total + devidos
    anota( tipo, d, outro, forca, devidos, d.total, motivo, detalhe )

    local v = { piloto = d.nome, pontos = devidos, total = d.total, limite = limite,
        faltam = math.max( 0, limite - d.total ), sessao = nome_fase() }
    v.motivo = troca( motivos[ motivo ] or motivo, { outro = outro and outro.nome or "outro carro" } )
    manda( d.refid, troca( aj.texto_incidente, v ) )

    for _, g in ipairs( degraus ) do
        if d.total >= g.em and ( g.tipo == "expulsar" or not d.avisados[ g.em ] ) then
            d.avisados[ g.em ] = true
            local texto = troca( g.texto, v )
            manda( g.tipo == "privado" and d.refid or 0, texto )
            if g.tipo == "expulsar" then
                if aj.modo == "punir" then
                    if not expulsoes[ d.refid ] then expulsoes[ d.refid ] = GetServerUptimeMs() + ESPERA_EXPULSAO end
                    anota( "E", d, nil, 0, 0, d.total, "expulso", "" )
                end
            else
                anota( "A", d, nil, 0, 0, d.total, "aviso", tostring( g.em ) )
            end
        end
    end
    return devidos
end

---------------------------------------------------------------------------------------------
-- Onde cada carro estava
---------------------------------------------------------------------------------------------

local GUARDA = 40            -- posicoes por carro
local PASSO = 80             -- ms entre posicoes guardadas
local BURACO = 2500          -- ms sem noticia: nao da para saber onde o carro estava

-- Tempo que uma noticia do piloto leva ate o servidor. Sem descontar isso, quem tem internet
-- pior aparece varios metros atras de onde estava.
local function atraso_de( refid )
    local m = session.members and session.members[ refid ]
    local p = m and m.attributes and tonumber( m.attributes.Ping ) or 0
    return math.min( 300, math.max( 0, p / 2 ) )
end

local function quando_foi( pid, agora )
    local p = session.participants and session.participants[ pid ]
    return p and p.attributes and agora - atraso_de( p.attributes.RefId ) or agora
end

---------------------------------------------------------------------------------------------
-- Onde se freia nesta pista
---------------------------------------------------------------------------------------------

local QUADRADO = 20          -- metros
local FREADA_COMUM = 15      -- km/h por segundo que ja contam como "freou aqui"
local MINIMO = 8             -- passagens para o quadrado ser conhecido

local function quadrado( x, z ) return ( math.floor( x / QUADRADO ) + 2000 ) * 4000 + math.floor( z / QUADRADO ) + 2000 end

local function modelo_de( pid )
    local p = session.participants and session.participants[ pid ]
    return p and p.attributes and inteiro( p.attributes.VehicleId ) or "0"
end

local function carrega_mapa()
    local id = inteiro( session.attributes and session.attributes.TrackId )
    if mapa and mapa.pista == id then return end
    mapa = { pista = id, modelos = {}, mudou = false }
    local texto = le_tudo( "pista_" .. id .. ".txt" )
    if not texto or not texto:find( "#fim", 1, true ) then return end
    local m
    for l in texto:gmatch( "[^\r\n]+" ) do
        local carro = l:match( "^carro=(%-?%d+)$" )
        if carro then
            m = { passou = {}, freou = {}, dx = {}, dz = {} }
            mapa.modelos[ carro ] = m
        elseif m then
            local q, p, f, dx, dz = l:match( "^(%d+) (%d+) (%d+) (%S+) (%S+)$" )
            q = tonumber( q )
            if q then m.passou[ q ], m.freou[ q ], m.dx[ q ], m.dz[ q ] = tonumber( p ), tonumber( f ), tonumber( dx ) or 0, tonumber( dz ) or 0 end
        end
    end
end

local function salva_mapa()
    if not mapa or not mapa.mudou then return end
    mapa.mudou = false
    local s = {}
    for carro, m in pairs( mapa.modelos ) do
        s[ #s + 1 ] = "carro=" .. carro
        for q, p in pairs( m.passou ) do s[ #s + 1 ] = string.format( "%d %d %d %.1f %.1f", q, p, m.freou[ q ], m.dx[ q ], m.dz[ q ] ) end
    end
    s[ #s + 1 ] = "#fim\n"
    local f = io.open( PASTA .. "pista_" .. mapa.pista .. ".txt", "w" )
    if f then f:write( table.concat( s, "\n" ) ); f:close() end
end

-- Quantos km/h por segundo o carro vinha perdendo na ultima posicao guardada.
local function perdendo( r )
    local u = ( r.n - 1 ) % GUARDA + 1
    for j = r.n - 2, math.max( 0, r.n - GUARDA ), -1 do
        local i = j % GUARDA + 1
        local dt = r.t[ u ] - r.t[ i ]
        if dt >= 250 then return dt <= 1500 and ( r.v[ i ] - r.v[ u ] ) / dt * 1000 or 0 end
    end
    return 0
end

-- Houve um acidente ha pouco, a frente de quem estava em x, z andando na direcao ux, uz?
local function perigo_a_frente( x, z, ux, uz, t, f, k )
    for _, p in ipairs( perigos ) do
        local dt = t - p.t
        if dt > -300 and dt < p.dura and not ( ( p.a == f or p.a == k ) and ( p.b == f or p.b == k or not p.b ) and f ) then
            local rx, rz = p.x - x, p.z - z
            local l = rx * ux + rz * uz
            if l > 0 and l < 300 and math.abs( rx * uz - rz * ux ) < 8 + 0.35 * l then return true end
        end
    end
    return false
end

-- Guarda por onde o carro passou e se vinha freando. So entra no mapa 6 s depois: se nesse
-- meio tempo ele bateu ou saiu, a passagem nao ensina onde se freia.
local function aprende( pid, r, at, agora )
    local b, a = ( r.n - 1 ) % GUARDA + 1, ( r.n - 2 ) % GUARDA + 1
    local dx, dz = r.x[ b ] - r.x[ a ], r.z[ b ] - r.z[ a ]
    local d = math.sqrt( dx * dx + dz * dz )
    if d < 0.5 or d > 150 or r.v[ b ] < 30 or at.State ~= "Racing" then r.passagem = nil; return end
    local freando = perdendo( r ) >= FREADA_COMUM
    local modelo = inteiro( at.VehicleId )
    local passos = math.ceil( d / 5 )         -- de 5 em 5 m, para nao pular a ponta de um quadrado
    for i = 1, passos do
        local x, z = r.x[ a ] + dx * i / passos, r.z[ a ] + dz * i / passos
        local q = quadrado( x, z )
        if not r.passagem or r.passagem.q ~= q then
            r.passagem = { quando = agora + 6000, t = r.t[ b ], pid = pid, modelo = modelo, q = q, x = x, z = z, ux = dx / d, uz = dz / d, freou = freando }
            pas_fim = pas_fim + 1
            passagens[ pas_fim ] = r.passagem
        elseif freando then r.passagem.freou = true end
    end
end

local function entra_no_mapa( agora )
    while pas_ini <= pas_fim and passagens[ pas_ini ].quando <= agora do
        local p = passagens[ pas_ini ]
        passagens[ pas_ini ] = nil
        pas_ini = pas_ini + 1
        local s = susto[ p.pid ]
        if not ( s and math.abs( s - p.t ) < 6000 ) and not ( p.freou and perigo_a_frente( p.x, p.z, p.ux, p.uz, p.t ) ) then
            if not mapa then carrega_mapa() end
            local m = mapa.modelos[ p.modelo ]
            if not m then m = { passou = {}, freou = {}, dx = {}, dz = {} }; mapa.modelos[ p.modelo ] = m end
            local q = p.q
            local n = m.passou[ q ] or 0
            if n >= 200 then
                -- As passagens mais novas valem mais: chuva, pneu ou carro ajustado mudam o ponto.
                n = 100
                m.freou[ q ], m.dx[ q ], m.dz[ q ] = m.freou[ q ] // 2, m.dx[ q ] / 2, m.dz[ q ] / 2
            end
            m.passou[ q ] = n + 1
            m.freou[ q ] = ( m.freou[ q ] or 0 ) + ( p.freou and 1 or 0 )
            m.dx[ q ], m.dz[ q ] = ( m.dx[ q ] or 0 ) + p.ux, ( m.dz[ q ] or 0 ) + p.uz
            mapa.mudou = true
        end
    end
end

local function guarda_posicao( pid, at, agora )
    local x, z = at.PositionX, at.PositionZ
    if not x or not z then return end
    local r = rastro[ pid ]
    if not r then
        r = { n = 0, atraso = atraso_de( at.RefId ), t = {}, x = {}, z = {}, v = {}, o = {} }
        for i = 1, GUARDA do r.t[ i ], r.x[ i ], r.z[ i ], r.v[ i ], r.o[ i ] = 0, 0, 0, 0, 0 end
        rastro[ pid ] = r
    end
    if contando and not r.visto then
        -- Entra na lista da sessao mesmo que nao tenha incidente nenhum.
        local m = session.members and session.members[ at.RefId ]
        if at.IsPlayer ~= 1 then r.visto = true
        elseif m and m.steamid and inteiro( m.steamid ) ~= "0" then r.visto = true; abre_arquivo(); piloto_do_carro( pid ) end
    end
    if r.n > 0 then
        local passou = agora - r.atraso - r.t[ ( r.n - 1 ) % GUARDA + 1 ]
        if passou < PASSO then return end
        if passou < 5000 then intervalo_soma = intervalo_soma + passou; intervalo_n = intervalo_n + 1 end
        r.atraso = r.atraso * 0.9 + atraso_de( at.RefId ) * 0.1
    end
    local i = r.n % GUARDA + 1
    r.t[ i ], r.x[ i ], r.z[ i ], r.v[ i ] = agora - r.atraso, x / 1000, z / 1000, tonumber( at.Speed ) or 0
    r.o[ i ] = tonumber( at.Orientation ) or 0
    r.n = r.n + 1
    if r.n > 1 then aprende( pid, r, at, agora ) end
end

-- Posicao, direcao do movimento (unitaria) e velocidade do carro no instante t.
local function onde( pid, t )
    local r = rastro[ pid ]
    if not r or r.n < 2 then return nil end
    local primeiro = math.max( 0, r.n - GUARDA )
    local k = r.n - 1
    while k > primeiro and r.t[ k % GUARDA + 1 ] > t do k = k - 1 end
    local a, b
    if k == r.n - 1 then a, b = k - 1, k else a, b = k, k + 1 end
    if a < primeiro then return nil end
    a, b = a % GUARDA + 1, b % GUARDA + 1
    local ta, tb = r.t[ a ], r.t[ b ]
    if t < ta or tb - ta > BURACO or t - tb > 600 then return nil end
    local q = ( t - ta ) / ( tb - ta )
    local dx, dz = r.x[ b ] - r.x[ a ], r.z[ b ] - r.z[ a ]
    local d = math.sqrt( dx * dx + dz * dz )
    local ux, uz = 0, 0
    if d > 0.3 then ux, uz = dx / d, dz / d end
    return r.x[ a ] + dx * q, r.z[ a ] + dz * q, ux, uz, r.v[ a ] + ( r.v[ b ] - r.v[ a ] ) * math.min( 1, q )
end

-- Quanto B esta a frente de A (metros, + = B na frente) e quanto esta de lado, no instante t.
local function compara( a, b, t )
    local ax, az, aux, auz, av = onde( a, t )
    local bx, bz, bux, buz, bv = onde( b, t )
    if not ax or not bx then return nil end
    local ux, uz = aux + bux, auz + buz
    local m = math.sqrt( ux * ux + uz * uz )
    if m < 0.5 then return nil end          -- parados ou em sentidos opostos
    ux, uz = ux / m, uz / m
    local rx, rz = bx - ax, bz - az
    return rx * ux + rz * uz, rx * uz - rz * ux, av, bv, aux, auz, bux, buz
end

-- Angulo (graus) de uma direcao para outra; o sinal segue o mesmo lado do "de lado" acima.
local function virou( x1, z1, x2, z2 )
    if ( x1 == 0 and z1 == 0 ) or ( x2 == 0 and z2 == 0 ) then return 0 end
    return math.deg( math.atan( x2 * z1 - z2 * x1, x1 * x2 + z1 * z2 ) )
end

---------------------------------------------------------------------------------------------
-- De quem foi a culpa
---------------------------------------------------------------------------------------------

-- O carro da frente (f) freou forte logo antes, onde ninguem costuma frear? Devolve nil quando
-- a freada foi normal ou nao da para saber, e ai vale a regra de quem bate atras. Senao:
-- "freou" (nada na frente dele), "acidente_frente" (tinha motivo) ou "perdeu" (rodou sozinho).
local function freada( f, k, t )
    local r, m = rastro[ f ], mapa and mapa.modelos[ modelo_de( f ) ]
    if not r or not m or r.n < 3 then return nil end
    local primeiro = math.max( 0, r.n - GUARDA )
    local function em( j ) return j % GUARDA + 1 end
    local fim = r.n - 1
    while fim > primeiro and r.t[ em( fim ) ] > t - 30 do fim = fim - 1 end
    -- Volta no tempo enquanto ele vinha perdendo velocidade: ali comecou a freada.
    local ini = fim
    while ini > primeiro do
        local i, ant = em( ini ), em( ini - 1 )
        if ( r.v[ ant ] - r.v[ i ] ) / math.max( 1, r.t[ i ] - r.t[ ant ] ) * 1000 < 12 then break end
        ini = ini - 1
    end
    if ini == fim then return nil end
    local i, u = em( ini ), em( fim )
    local perda, seg = r.v[ i ] - r.v[ u ], ( r.t[ u ] - r.t[ i ] ) / 1000
    if perda < 12 or perda / seg < aj.freada_forte then return nil end
    -- Freou ha mais tempo que isso: dava para quem vem atras reagir.
    if t - r.t[ i ] > 2500 then return nil end
    -- Quem vem atras ja chegava mais rapido do que a freada tirou: bateria de qualquer jeito.
    local _, _, _, _, vk = onde( k, r.t[ i ] )
    if not vk or vk - r.v[ i ] > perda then return nil end

    -- Daqui ate "freada_antes" metros a frente, seguindo a pista, alguem costuma frear?
    local seguinte = em( ini + 1 )
    local x, z = r.x[ i ], r.z[ i ]
    local ux, uz = r.x[ seguinte ] - x, r.z[ seguinte ] - z
    local d = math.sqrt( ux * ux + uz * uz )
    if d < 0.3 then return nil end
    ux, uz = ux / d, uz / d
    local fx, fz = ux, uz
    local passaram, frearam = 0, 0
    local pontos, conhecidos = 0, 0
    for metro = 0, d + aj.freada_antes, 10 do
        local vistos, soma = {}, 0
        for lado = -10, 10, 5 do
            local q = quadrado( x + uz * lado, z - ux * lado )
            local p = m.passou[ q ]
            if p and not vistos[ q ] and m.dx[ q ] * ux + m.dz[ q ] * uz > 0 then
                vistos[ q ] = true
                soma = soma + p
                if m.freou[ q ] >= 2 and m.freou[ q ] >= 0.15 * p then return nil end
                if metro == 0 then passaram, frearam = passaram + p, frearam + m.freou[ q ] end
            end
        end
        pontos = pontos + 1
        if soma >= MINIMO then conhecidos = conhecidos + 1 end
        local q = quadrado( x, z )
        local mx, mz = m.dx[ q ] or 0, m.dz[ q ] or 0
        local n = math.sqrt( mx * mx + mz * mz )
        if n > 1 and mx * ux + mz * uz > 0 then ux, uz = mx / n, mz / n end
        x, z = x + ux * 10, z + uz * 10
    end

    -- Trecho pouco conhecido: nao da para dizer que ali ninguem freia.
    if passaram < MINIMO or conhecidos < 0.8 * pontos then return nil end

    local texto = string.format( "; o da frente freou de %.0f para %.0f km/h em %.1f s onde %d de %d passagens tiveram freada", r.v[ i ], r.v[ u ], seg, frearam, passaram )
    -- Rodou sozinho: o carro girou enquanto perdia velocidade.
    if math.abs( ( r.o[ u ] - r.o[ i ] + 180 ) % 360 - 180 ) > 30 then return "perdeu", texto end
    -- Tinha motivo: acidente ha pouco ou carro bem mais lento logo a frente.
    if perigo_a_frente( r.x[ i ], r.z[ i ], fx, fz, r.t[ i ], f, k ) then return "acidente_frente", texto end
    for outro in pairs( rastro ) do
        if outro ~= f and outro ~= k then
            local ox, oz, _, _, ov = onde( outro, r.t[ i ] + 200 )
            if ox then
                local rx, rz = ox - r.x[ i ], oz - r.z[ i ]
                local l = rx * fx + rz * fz
                local chega = ( r.v[ i ] - ov ) / 3.6
                if l > 0 and l < 250 and math.abs( rx * fz - rz * fx ) < 6 + 0.25 * l and chega > 1 and ( l - 5 ) / chega < 4.5 then
                    return "acidente_frente", texto
                end
            end
        end
    end
    return "freou", texto
end

-- Devolve: carro culpado (ou nil), motivo, detalhe para o registro.
local function julga( a, b, t )
    local perto_l, perto_d, perto_va, perto_vb, n = 0, 0, 0, 0, 0
    local pa, pb                             -- direcoes logo antes da batida
    for _, antes in ipairs( { 300, 450, 600 } ) do
        local l, d, va, vb, aux, auz, bux, buz = compara( a, b, t - antes )
        if l then
            perto_l, perto_d, perto_va, perto_vb, n = perto_l + l, perto_d + d, perto_va + va, perto_vb + vb, n + 1
            if not pa then pa, pb = { aux, auz }, { bux, buz } end
        end
    end
    if n == 0 then
        local _, _, _, _, va = onde( a, t - 300 )
        local _, _, _, _, vb = onde( b, t - 300 )
        if va and vb and math.min( va, vb ) < aj.velocidade_parado then return nil, "parado", string.format( "%.0f e %.0f km/h", va, vb ) end
        if va and vb then return nil, "sentidos", "carros em sentidos diferentes" end
        return nil, "sem_dados", ""
    end
    local l, d, va, vb = perto_l / n, perto_d / n, perto_va / n, perto_vb / n

    local longe_l, m = 0, 0
    local la, lb
    for _, antes in ipairs( { 1300, 1500, 1700 } ) do
        local ll, _, _, _, aux, auz, bux, buz = compara( a, b, t - antes )
        if ll then
            longe_l, m = longe_l + ll, m + 1
            la, lb = { aux, auz }, { bux, buz }
        end
    end

    -- Quanto A vinha ganhando de B, em km/h. A distancia entre eles pode estar errada em alguns
    -- metros (atraso da internet), mas o quanto ela diminuiu nao muda com isso.
    local ganho = va - vb
    if m > 0 then longe_l = longe_l / m; ganho = ( longe_l - l ) / 1.05 * 3.6 end

    -- "k" e o carro que chegou no outro, "f" e o da frente. Eles se tocaram, entao quem vinha
    -- ganhando estava atras; so quando andavam quase juntos vale a posicao.
    local a_atras = l > 0
    if math.abs( ganho ) >= 8 then a_atras = ganho > 0 end
    local f, k, vf, vk, dist, dist_longe = b, a, vb, va, l, longe_l
    if not a_atras then f, k, vf, vk, dist, dist_longe, ganho = a, b, va, vb, -l, -longe_l, -ganho end
    local detalhe = string.format( "%.1f m atras, %.1f m de lado, %+.0f km/h", math.max( 0, dist ), math.abs( d ), vk - vf )
    if m > 0 then detalhe = detalhe .. string.format( "; 1,5 s antes %.1f m atras", math.max( 0, dist_longe ) ) end
    local function voltando( c )
        return fora[ c ] ~= nil or ( voltou[ c ] ~= nil and t - voltou[ c ] < aj.volta_pista_s * 1000 )
    end
    local function foi_batido( c, seg )
        local x = vitima[ c ]
        return x ~= nil and t - x.t >= 0 and t - x.t < seg * 1000
    end

    -- 1. Voltou devagar para a pista na frente de quem vinha.
    if voltando( f ) and not voltando( k ) and vf < 0.7 * vk and not foi_batido( f, aj.consequencia_s + aj.volta_pista_s ) then
        return f, "volta", detalhe
    end
    -- 2. Carro parado na pista: quem vem atras nao tem o que fazer.
    if vf < aj.velocidade_parado and vk > vf + 20 then return nil, "parado", detalhe end

    local culpado, motivo
    local de_lado = math.abs( d ) >= aj.lateral
    if de_lado and m > 0 and dist_longe >= aj.mergulho_distancia and ganho >= aj.mergulho_velocidade then
        -- 3. Veio de longe, bem mais rapido, e bateu de lado.
        culpado, motivo = k, "mergulho"
    elseif de_lado then
        -- 4. Lado a lado: so tem culpado se um virou para cima e o outro seguiu reto.
        if la and pa then
            local para_b = d > 0 and 1 or -1       -- lado em que B esta, visto de A
            local ga = va * math.sin( math.rad( virou( la[ 1 ], la[ 2 ], pa[ 1 ], pa[ 2 ] ) ) ) * para_b
            local gb = vb * math.sin( math.rad( virou( lb[ 1 ], lb[ 2 ], pb[ 1 ], pb[ 2 ] ) ) ) * -para_b
            detalhe = detalhe .. string.format( "; foi para o lado a %.0f e %.0f km/h", ga, gb )
            -- Numa curva os dois viram; por isso o outro precisa ter seguido reto.
            local reto = aj.mudanca_linha * 0.4
            if ga >= aj.mudanca_linha and math.abs( gb ) <= reto then culpado, motivo = a, "fechou"
            elseif gb >= aj.mudanca_linha and math.abs( ga ) <= reto then culpado, motivo = b, "fechou" end
        end
    elseif math.max( ganho, vk - vf ) >= aj.chegando and ( ganho >= 8 or dist >= 2.5 ) then
        -- 5. Na mesma linha, atras e chegando.
        culpado, motivo = k, "atras"
    end

    if culpado == k and motivo ~= "fechou" then
        -- 6. Quem bate atras paga, a nao ser que o da frente tenha freado sem motivo.
        local qual, texto = freada( f, k, t )
        if qual then detalhe = detalhe .. texto end
        if qual == "freou" then culpado, motivo = f, "freou"
        elseif qual then return nil, qual, detalhe end
    end

    if not culpado then return nil, "disputa", detalhe end
    -- 7. Quem acabou de levar uma batida nao vira culpado da seguinte (engavetamento).
    if foi_batido( culpado, aj.empurrado_s ) then return nil, "empurrado", detalhe end
    return culpado, motivo, detalhe
end

local function fecha_batida( ep )
    local a, b, t = ep.a, ep.b, ep.t
    ep.julgada = true
    local da, db = piloto_do_carro( a ), piloto_do_carro( b )
    if not da or not db then return end
    local culpado, motivo, detalhe = julga( a, b, t )

    local tipo, pontos = "T", 0              -- toque leve: so anota
    if ep.forca >= aj.forca_forte then tipo, pontos = "F", aj.pontos_forte
    elseif ep.forca >= aj.forca_contato then tipo, pontos = "C", aj.pontos_contato end
    ep.tipo = tipo

    if culpado then
        local dc, dv, v = da, db, b
        if culpado == b then dc, dv, v = db, da, a end
        -- Mergulho com toque medio: passar limpo nao custa nada. Se o outro sair, bater ou rodar, cobra.
        if motivo == "mergulho" and tipo == "C" and aj.mergulho_so_prejuizo == 1 then pontos, motivo = 0, "mergulho_limpo" end
        if pontos > 0 then cobra( dc, dv, pontos, tipo, motivo, ep.forca, detalhe, t )
        else anota( tipo, dc, dv, ep.forca, 0, dc.total, motivo, detalhe ) end
        vitima[ v ] = { t = t, culpado = culpado, cobrado = pontos > 0 }
        if pontos == 0 then
            local _, _, _, _, vv = onde( v, t )
            if vv and vv > 60 then conferir[ #conferir + 1 ] = { v = v, k = culpado, x = vitima[ v ], t = t, vel = vv, forca = ep.forca, quando = GetServerUptimeMs() + 3000 } end
        end
    else
        if pontos > 0 and aj.pontos_disputa > 0 and motivo == "disputa" then
            cobra( da, db, aj.pontos_disputa, tipo, "disputa", ep.forca, detalhe, t )
            cobra( db, da, aj.pontos_disputa, tipo, "disputa", ep.forca, detalhe, t )
        else
            anota( tipo, da, db, ep.forca, 0, 0, motivo, detalhe )
        end
        vitima[ a ] = { t = t, cobrado = true }
        vitima[ b ] = { t = t, cobrado = true }
    end
end

-- O toque nao valeu ponto, mas o outro quase parou logo depois e quem tocou seguiu: ele rodou.
local function fecha_conferir( c )
    if c.x.cobrado then return end
    for depois = 1000, 3000, 500 do
        local _, _, _, _, vv = onde( c.v, c.t + depois )
        local _, _, _, _, vk = onde( c.k, c.t + depois )
        if vv and vk and vv < 0.4 * c.vel and vv < 0.5 * vk then
            c.x.cobrado = true
            cobra( piloto_do_carro( c.k ), piloto_do_carro( c.v ), aj.pontos_contato, "C", "rodou", c.forca, string.format( "caiu de %.0f para %.0f km/h", c.vel, vv ), c.t )
            return
        end
    end
end

-- Muro ou saida de pista: se o piloto tinha acabado de ser batido, a conta nao e dele.
local function fecha_pendente( p )
    local d = piloto_do_carro( p.pid )
    if not d then return end
    local x = vitima[ p.pid ]
    if x and p.t - x.t < aj.consequencia_s * 1000 and x.t <= p.t + 600 then
        if x.culpado and not x.cobrado then
            -- Foi so um toque leve, mas tirou o outro da pista.
            x.cobrado = true
            cobra( piloto_do_carro( x.culpado ), d, aj.pontos_contato, "C", "tirou", p.forca, "", p.t )
        end
        if not x.anotado then
            x.anotado = true
            anota( p.tipo, d, nil, p.forca, 0, d.total, "consequencia", "" )
        end
        return
    end
    if p.tipo == "M" then cobra( d, nil, aj.pontos_muro, "M", "muro", p.forca, "", p.t )
    else cobra( d, nil, aj.pontos_saida, "P", "saida", p.forca, p.detalhe, p.t ) end
end

---------------------------------------------------------------------------------------------
-- Avisos do servidor
---------------------------------------------------------------------------------------------

local fora_de_corrida = { Finished = true, DNF = true, Disqualified = true, Retired = true, InGarage = true,
    EnteringPits = true, InPits = true, ExitingPits = true }

local function correndo( pid )
    local p = session.participants and session.participants[ pid ]
    return p ~= nil and p.attributes ~= nil and not fora_de_corrida[ p.attributes.State or "" ]
end

-- Marca o lugar do acidente: quem freia por causa dele tem motivo.
local function marca_perigo( ev, agora )
    local pid, at = ev.participantid, ev.attributes
    local outro, dura
    if ev.name == "Impact" then
        outro = at.OtherParticipantId
        if outro and outro < 0 then outro = nil end
        local forca = at.CollisionMagnitude or 0
        if forca < aj.forca_toque then return end
        if forca >= ( outro and aj.forca_contato or aj.forca_muro ) then dura = 8000 end
    elseif ev.name == "CutTrackStart" then dura = 4000
    elseif ev.name ~= "CutTrackEnd" then return end
    local t = quando_foi( pid, agora )
    susto[ pid ] = t
    if outro then susto[ outro ] = t end
    if not dura then return end
    while perigos[ 1 ] and agora - perigos[ 1 ].t > 15000 do table.remove( perigos, 1 ) end
    local ultimo = perigos[ #perigos ]
    if ultimo and ultimo.a == pid and ultimo.b == outro and t - ultimo.t < 300 then return end
    local x, z = onde( pid, t )
    if x then perigos[ #perigos + 1 ] = { t = t, x = x, z = z, a = pid, b = outro, dura = dura } end
end

local function batida( pid, at, agora )
    local forca, outro = at.CollisionMagnitude, at.OtherParticipantId
    if not forca or not correndo( pid ) then return end
    if not outro or outro < 0 then
        if forca >= aj.forca_muro then
            pendentes[ #pendentes + 1 ] = { tipo = "M", pid = pid, t = quando_foi( pid, agora ), forca = forca, quando = agora + 900 }
        end
        return
    end
    if forca < aj.forca_toque or not correndo( outro ) then return end
    local a, b = math.min( pid, outro ), math.max( pid, outro )
    local chave = a * 100000 + b
    local ep = episodios[ chave ]
    if ep then
        if not ep.julgada then
            if forca > ep.forca then ep.forca = forca end
            ep.ultimo = agora
            return
        end
        -- Carros ainda enroscados: e a mesma batida, a nao ser que o toque leve tenha virado pancada.
        if agora - ep.ultimo < 3000 and not ( ep.tipo == "T" and forca >= aj.forca_contato ) then
            ep.ultimo = agora
            return
        end
    end
    episodios[ chave ] = { a = a, b = b, t = quando_foi( pid, agora ), ultimo = agora, forca = forca, julgar = agora + 500 }
end

local function saida( pid, at, agora )
    local fim = quando_foi( pid, agora )
    local inicio = fora[ pid ] or ( fim - ( tonumber( at.ElapsedTime ) or 0 ) )
    fora[ pid ], voltou[ pid ] = nil, fim
    if not correndo( pid ) then return end
    local valor, minimo = tonumber( at.PenaltyValue ), tonumber( at.PenaltyThreshold )
    if valor and minimo and valor < minimo then return end
    if aj.saida_so_com_vantagem == 1 and ( valor or 0 ) <= 0 then return end
    pendentes[ #pendentes + 1 ] = { tipo = "P", pid = pid, t = inicio, forca = valor or 0, quando = agora + 900,
        detalhe = string.format( "%.1f s fora", ( tonumber( at.ElapsedTime ) or 0 ) / 1000 ) }
end

---------------------------------------------------------------------------------------------
-- Sessoes
---------------------------------------------------------------------------------------------

local function conta_fase( f )
    if not f then return false end
    if f:find( "^qualifying" ) then return aj.conta_classificacao == 1 end
    if f:find( "^race" ) then return aj.conta_corrida == 1 end
    if f:find( "^practice" ) then return aj.conta_treino == 1 end
    return false
end

local function encerra_fase()
    if pas_ini <= pas_fim then entra_no_mapa( math.huge ) end
    salva_mapa()
    if arquivo then
        local lista = {}
        for _, d in pairs( pilotos ) do if d.total > 0 then lista[ #lista + 1 ] = d end end
        table.sort( lista, function( x, y ) return x.total > y.total end )
        local nomes = {}
        for i = 1, math.min( 5, #lista ) do nomes[ i ] = lista[ i ].nome .. " " .. lista[ i ].total end
        if #lista > 5 then nomes[ #nomes + 1 ] = "e mais " .. ( #lista - 5 ) end
        if #nomes > 0 then manda( 0, troca( aj.texto_resumo, { sessao = nome_fase(), lista = table.concat( nomes, ", " ) } ) ) end
        local todos = {}
        for _, d in pairs( pilotos ) do
            todos[ #todos + 1 ] = '{"piloto":' .. js( d.nome ) .. ',"steam":' .. js( d.sid ) .. ',"pontos":' .. js( d.total ) .. "}"
        end
        linha{ "tipo", "fim", "hora", hora(), "ms_entre_posicoes", intervalo_n > 0 and math.floor( intervalo_soma / intervalo_n ) or "",
            "pilotos", { json = "[" .. table.concat( todos, "," ) .. "]" } }
        grava()
    end
    arquivo, linhas = nil, {}
    intervalo_soma, intervalo_n = 0, 0
    rastro, episodios, pendentes, fora, voltou, vitima = {}, {}, {}, {}, {}, {}
    passagens, pas_ini, pas_fim, susto, perigos, conferir = {}, 1, 0, {}, {}, {}
    if aj.zera_por_sessao == 1 then pilotos = {} end
end

local function muda_fase( nova )
    nova = nova and tostring( nova ):lower() or nil
    if session.attributes.SessionState == "Lobby" then
        -- Acabou a corrida: a proxima comeca do zero, mesmo que seja a mesma fase.
        encerra_fase()
        pilotos, fase, contando, aprendendo = {}, nil, false, false
        return
    end
    if nova ~= fase then
        encerra_fase()
        fase = nova
    end
    contando = conta_fase( fase ) and session.attributes.SessionState ~= "PostRace"
    aprendendo = fase ~= nil and session.attributes.SessionState ~= "PostRace"
        and ( fase:find( "^practice" ) or fase:find( "^qualifying" ) or fase:find( "^race" ) ) ~= nil
    if aprendendo then carrega_mapa() end
end

---------------------------------------------------------------------------------------------
-- Ligacao com o servidor
---------------------------------------------------------------------------------------------

local function tick()
    local agora = GetServerUptimeMs()

    if next( expulsoes ) then
        for refid, quando in pairs( expulsoes ) do
            if agora >= quando then
                expulsoes[ refid ] = nil
                if session.members and session.members[ refid ] then KickMember( refid ) end
            end
        end
    end

    if next( episodios ) then
        local prontas
        for chave, ep in pairs( episodios ) do
            if not ep.julgada then
                if agora >= ep.julgar then prontas = prontas or {}; prontas[ #prontas + 1 ] = ep end
            elseif agora - ep.ultimo > 5000 then
                episodios[ chave ] = nil
            end
        end
        if prontas then
            -- Na ordem em que aconteceram: a primeira batida pode explicar a segunda.
            if #prontas > 1 then table.sort( prontas, function( x, y ) return x.t < y.t end ) end
            for _, ep in ipairs( prontas ) do fecha_batida( ep ) end
        end
    end

    if pas_ini <= pas_fim then entra_no_mapa( agora ) end
    if #conferir > 0 and agora >= conferir[ 1 ].quando then fecha_conferir( table.remove( conferir, 1 ) ) end

    if #pendentes > 0 and agora >= pendentes[ 1 ].quando then
        fecha_pendente( table.remove( pendentes, 1 ) )
    end

    -- Uma mensagem de cada vez, para o chat nunca virar uma rajada na rede.
    if fila_ini <= #fila and agora >= proxima_mensagem then
        proxima_mensagem = agora + 200
        local m = fila[ fila_ini ]
        fila[ fila_ini ] = false
        fila_ini = fila_ini + 1
        if fila_ini > #fila then fila, fila_ini = {}, 1 end
        if m[ 1 ] == 0 then SendChatToAll( m[ 2 ] )
        elseif session.members and session.members[ m[ 1 ] ] then SendChatToMember( m[ 1 ], m[ 2 ] ) end
    end

    if #linhas > 0 and agora >= proxima_gravacao then
        proxima_gravacao = agora + 2000
        grava()
    end

    if agora >= proxima_leitura then
        proxima_leitura = agora + 3000
        local texto = le_tudo( "ajustes.txt" )
        if texto and texto ~= ajustes_lidos and aplica_ajustes( texto ) then
            ajustes_lidos = texto
            if fase then contando = conta_fase( fase ) and session.attributes.SessionState ~= "PostRace" end
            avisa_carregado()
            if arquivo then linha{ "tipo", "ajuste", "hora", hora(), "modo", aj.modo, "limite", limite } end
            print( "sms_incidents: ajustes novos em uso (modo " .. aj.modo .. ")" )
        end
    end
end

local function trata( callback, ... )
    if callback == Callback.ParticipantAttributesChanged then
        if not aprendendo and not contando then return end
        local pid = ...
        local p = session.participants[ pid ]
        if p and p.attributes then guarda_posicao( pid, p.attributes, GetServerUptimeMs() ) end
    elseif callback == Callback.Tick then
        tick()
    elseif callback == Callback.EventLogged then
        local ev = ...
        if ev.type == "Session" and ev.name == "SessionDestroyed" then
            encerra_fase()
            pilotos, fase, contando, aprendendo = {}, nil, false, false
            return
        end
        if ( contando or aprendendo ) and ev.type == "Participant" and ev.attributes then
            local agora = GetServerUptimeMs()
            marca_perigo( ev, agora )
            if not contando then return end
            if ev.name == "Impact" then batida( ev.participantid, ev.attributes, agora )
            elseif ev.name == "CutTrackStart" then fora[ ev.participantid ] = quando_foi( ev.participantid, agora )
            elseif ev.name == "CutTrackEnd" then saida( ev.participantid, ev.attributes, agora ) end
        end
    elseif callback == Callback.SessionAttributesChanged then
        for _, nome in ipairs( ( ... ) ) do
            if nome == "TrackId" and mapa then
                entra_no_mapa( math.huge ); salva_mapa()
                if aprendendo then carrega_mapa() end
            end
            if nome == "SessionStage" or nome == "SessionState" then
                muda_fase( session.attributes.SessionStage )
                break
            end
        end
    elseif callback == Callback.ParticipantRemoved then
        local pid = ...
        rastro[ pid ], fora[ pid ], voltou[ pid ], vitima[ pid ], susto[ pid ] = nil, nil, nil, nil, nil
    elseif callback == Callback.MemberLeft then
        local refid = ...
        expulsoes[ refid ] = nil
    end
end

local erros = 0
local function addon_callback( callback, ... )
    local ok, erro = pcall( trata, callback, ... )
    if not ok then
        erros = erros + 1
        if erros <= 20 then print( "sms_incidents: ERRO " .. tostring( erro ) ) end
    end
end

ajustes_lidos = le_tudo( "ajustes.txt" )
if not aplica_ajustes( ajustes_lidos ) then ajustes_lidos = nil end
avisa_carregado()

RegisterCallback( addon_callback )
EnableCallback( Callback.Tick )
EnableCallback( Callback.SessionAttributesChanged )
EnableCallback( Callback.EventLogged )
EnableCallback( Callback.ParticipantAttributesChanged )
EnableCallback( Callback.ParticipantRemoved )
EnableCallback( Callback.MemberJoined )
EnableCallback( Callback.MemberAttributesChanged )   -- mantem o ping dos pilotos em dia
EnableCallback( Callback.MemberLeft )

if session and session.attributes and session.attributes.SessionStage then muda_fase( session.attributes.SessionStage ) end
print( "sms_incidents " .. VERSAO .. ": carregado, modo " .. aj.modo .. ", limite " .. limite .. " pontos" )
