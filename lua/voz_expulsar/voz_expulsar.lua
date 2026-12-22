--[[

voz_expulsar: ponte entre o programa de voz (AMS2VozExpulsar) e o servidor.

O servidor so libera io.open dentro da pasta de saida (lua_output) e nao tem
os.remove / os.rename. Por isso:
  - os arquivos sao gravados direto, com uma linha final "#fim" que o programa
    usa para saber que a gravacao terminou;
  - o addon nunca apaga o pedido: guarda o id do ultimo pedido atendido e o
    programa de voz apaga o pedido quando recebe a resposta.

Arquivos (pasta lua_output/voz_expulsar):
  membros.txt  (escrito aqui)  refid<TAB>nome<TAB>host(0/1) ... e "#fim"
  pedido.txt   (lido aqui)     id<TAB>refid<TAB>nome
  resposta.txt (escrito aqui)  id<TAB>status<TAB>nome e "#fim"
                               status: ok | nao_encontrado | protegido | invalido

O pedido so e atendido se o refid existir E o nome bater com o do pedido.

--]]

local addon_storage = ...
local config = addon_storage.config or {}

local mensagem = tostring( config.mensagem or "[Direcao de prova] {nome} foi expulso do servidor." )
local atraso_ms = tonumber( config.atraso_ms ) or 1500

-- Quem nunca pode ser expulso: parte do nome no jogo, sem diferenca de maiusculas.
-- O host da sessao pode ser expulso: ele muda de pessoa sozinho.
local protegidos = {}
for _, p in ipairs( type( config.protegidos ) == "table" and config.protegidos or {} ) do
    if tostring( p ) ~= "" then protegidos[ #protegidos + 1 ] = tostring( p ):lower() end
end

local function protegido( nome )
    local n = tostring( nome or "" ):lower()
    for _, p in ipairs( protegidos ) do
        if n:find( p, 1, true ) then return true end
    end
    return false
end

-- O caminho do io pode ser relativo a pasta do servidor ou a pasta de saida, conforme a versao.
-- Testa os dois e usa o primeiro em que a gravacao funciona.
local candidatas = { "lua_output/voz_expulsar/", "voz_expulsar/" }
local pasta = nil

local proxima_lista = 0
local proximo_pedido = 0
local ultima_lista = nil
local ultima_escrita = -100000
local ultimo_id = nil
local expulsoes = {}   -- refid -> { quando = ms, nome = string }

local function limpa( s )
    s = tostring( s or "" )
    s = s:gsub( "[\t\r\n]", " " )
    return s
end

local function grava( nome, conteudo )
    if not pasta then return false end
    local f = io.open( pasta .. nome, "w" )
    if not f then return false end
    f:write( conteudo )
    f:write( "#fim\n" )
    f:close()
    return true
end

local function escolhe_pasta()
    for _, p in ipairs( candidatas ) do
        local f = io.open( p .. "membros.txt", "w" )
        if f then
            f:write( "#fim\n" )
            f:close()
            pasta = p
            print( "voz_expulsar: usando a pasta " .. p )
            return
        end
    end
    print( "voz_expulsar: ERRO: nao consegui gravar em nenhuma pasta (" .. table.concat( candidatas, ", " ) .. ")" )
end

-- Lista propria, mantida pelos avisos de entrada/saida. O session.members pode vir
-- vazio para este addon enquanto ele so tinha o Tick ligado; os addons que leem membros
-- (sms_stats, test) ligam MemberJoined/MemberLeft.
local conhecidos = {}   -- refid -> nome

local function nome_de( refid )
    local m = ( session.members or {} )[ refid ]
    if m and m.name then return limpa( m.name ), ( m.host == true ) end
    if conhecidos[ refid ] then return conhecidos[ refid ], false end
    return nil, false
end

local function lembra( refid )
    local m = ( session.members or {} )[ refid ]
    if m and m.name then conhecidos[ refid ] = limpa( m.name ) end
end

local ultimo_total = -1

local function monta_lista()
    local vistos, linhas = {}, {}
    local function add( refid )
        if vistos[ refid ] then return end
        local nome, host = nome_de( refid )
        if not nome then return end
        vistos[ refid ] = true
        linhas[ #linhas + 1 ] = tostring( refid ) .. "\t" .. nome .. "\t" .. ( host and "1" or "0" )
    end
    local da_sessao = 0
    for refid, _ in pairs( session.members or {} ) do da_sessao = da_sessao + 1; add( refid ) end
    for refid, _ in pairs( conhecidos ) do add( refid ) end
    if #linhas ~= ultimo_total then
        ultimo_total = #linhas
        print( "voz_expulsar: lista com " .. #linhas .. " membro(s) (" .. da_sessao .. " vindos de session.members)" )
    end
    table.sort( linhas )
    if #linhas == 0 then return "" end
    return table.concat( linhas, "\n" ) .. "\n"
end

local function publica_lista( agora )
    local lista = monta_lista()
    -- Regrava quando muda e, mesmo sem mudanca, a cada 10 s (o programa usa a data do arquivo para saber que o addon esta vivo).
    if lista ~= ultima_lista or agora >= ultima_escrita + 10000 then
        if grava( "membros.txt", lista ) then
            ultima_lista = lista
            ultima_escrita = agora
        end
    end
end

local function responde( id, status, nome )
    grava( "resposta.txt", limpa( id ) .. "\t" .. status .. "\t" .. limpa( nome ) .. "\n" )
end

local function avisa_todos( texto )
    for refid, _ in pairs( session.members or {} ) do
        SendChatToMember( refid, texto )
    end
end

local function le_linha_pedido()
    if not pasta then return nil end
    local f = io.open( pasta .. "pedido.txt", "r" )
    if not f then return nil end
    local linha = f:read( "*l" )
    f:close()
    if not linha then return nil end
    return ( linha:gsub( "\r", "" ) )
end

local function le_pedido( agora )
    local linha = le_linha_pedido()
    if not linha or linha == "" then return end

    local id, refid_txt, nome = linha:match( "^([^\t]*)\t([^\t]*)\t(.*)$" )
    if not id then return end              -- arquivo ainda sendo gravado
    if id == ultimo_id then return end     -- ja atendido; o programa apaga o arquivo
    ultimo_id = id

    local refid = tonumber( refid_txt )
    if not refid then
        print( "voz_expulsar: pedido invalido: " .. linha )
        responde( id, "invalido", "" )
        return
    end

    local atual = nome_de( refid )
    if not atual or atual ~= nome then
        print( "voz_expulsar: membro nao encontrado: " .. tostring( refid ) .. " " .. nome )
        responde( id, "nao_encontrado", nome )
        return
    end
    if protegido( nome ) then
        print( "voz_expulsar: recusado, nome protegido: " .. nome )
        responde( id, "protegido", nome )
        return
    end

    print( "voz_expulsar: expulsando " .. nome .. " (" .. tostring( refid ) .. ")" )
    avisa_todos( ( mensagem:gsub( "{nome}", function() return nome end ) ) )
    expulsoes[ refid ] = { quando = agora + atraso_ms, nome = nome }
    responde( id, "ok", nome )
end

local function tick()
    local agora = GetServerUptimeMs()

    for refid, e in pairs( expulsoes ) do
        if agora >= e.quando then
            expulsoes[ refid ] = nil
            if nome_de( refid ) then
                KickMember( refid )
                print( "voz_expulsar: KickMember " .. e.nome )
            end
        end
    end

    if agora >= proximo_pedido then
        proximo_pedido = agora + 250
        le_pedido( agora )
    end

    if agora >= proxima_lista then
        proxima_lista = agora + 1000
        publica_lista( agora )
    end
end

local function addon_callback( callback, ... )
    if callback == Callback.Tick then
        tick()
    elseif callback == Callback.MemberJoined then
        local refid = ...
        lembra( refid )
    elseif callback == Callback.MemberStateChanged or callback == Callback.MemberAttributesChanged then
        local refid = ...
        lembra( refid )
    elseif callback == Callback.MemberLeft then
        local refid = ...
        conhecidos[ refid ] = nil
        expulsoes[ refid ] = nil
    end
end

escolhe_pasta()

-- Pedido que tenha sobrado de uma execucao anterior: marca como ja visto, sem expulsar ninguem.
local sobra = le_linha_pedido()
if sobra then
    local id = sobra:match( "^([^\t]*)\t" )
    if id then ultimo_id = id end
end

RegisterCallback( addon_callback )
EnableCallback( Callback.Tick )
EnableCallback( Callback.MemberJoined )
EnableCallback( Callback.MemberStateChanged )
EnableCallback( Callback.MemberAttributesChanged )
EnableCallback( Callback.MemberLeft )
print( "voz_expulsar: carregado" )
