# AMS2 Hub

[English](README.md) · Parte de [Ideias de AMS2 para a Reiza](https://github.com/GabrielForchesatto/ams2-ideas-for-reiza/blob/main/README.pt-BR.md)

Um programa de Windows para quem hospeda um **servidor dedicado** de Automobilista 2: ligar e desligar, acompanhar o campeonato, expulsar por voz, contar incidentes e monitorar o servidor e a rede.

> **É só para o servidor dedicado** (*Automobilista 2 - Dedicated Server*, na Steam), rodando no mesmo PC. Ele não tem nada para lobbies criados pelo menu do jogo e não inclui mods de carros.

## O que resolve

O servidor dedicado é operado por um arquivo de texto e um console. O Hub reúne essa operação em uma janela, junto com resultados, expulsão por voz, incidentes e monitores.

## Recursos

| Recurso | Descrição |
|---|---|
| **Servidor** | Liga, desliga e define a senha de entrada. Expulsar por voz e os monitores podem ligar junto |
| **Resultados** | Classificação, corridas, pilotos e recordes por pista, preenchidos pelo servidor |
| **Expulsar por voz** | Frase configurável seguida do nome do piloto. [Alguns nicks precisam de treino](https://github.com/GabrielForchesatto/ams2-voice-kick/blob/main/README.pt-BR.md#nem-todo-nick-funciona-de-cara) |
| **Incidentes** | Pontos cobrados só de quem causou a batida |
| **Monitor do servidor** | Processador, memória, envio de internet e ping dos pilotos, segundo a segundo, comparados com outra corrida |
| **Monitor de rede** | Quedas da Steam e do Discord, com o trecho da conexão que falhou |
| **Programas separados** | Cada tela é um programa próprio, que pode ser atualizado ou fechado sem afetar a corrida em andamento |

## Telas

Todas usam os dados de [`exemplo`](exemplo), com pilotos inventados.

### Servidor

Um botão liga ou desliga o servidor. Abaixo dele ficam a senha para entrar e as chaves do que deve ligar junto. Aqui ele está ligado, com 9 de 24 pilotos.

![Servidor ligado, senha e o que liga junto](docs/img/servidor.png)

### Resultados

O campeonato, preenchido pelas corridas do servidor: pontos, corridas, vitórias, pódios, poles e chegada média. As abas abrem cada corrida, cada piloto e cada pista.

![Classificação do campeonato](docs/img/resultados.png)

### Expulsar por voz

Os pilotos do lobby e, ao lado de cada um, o que dizer para expulsar. O organizador fica protegido. O botão da direita grava a sua voz para os nomes difíceis.

![Pilotos no lobby e como falar cada nome](docs/img/voz.png)

### Incidentes

Contatos causados e recebidos por piloto. No exemplo, Trovão 77 causou sete e tem 17 pontos; quem só foi atingido tem zero. No modo "Só anotar", o servidor registra e não pune ninguém.

![Pontos de incidente por piloto](docs/img/incidentes.png)

### Monitor do servidor

Os gráficos mostram o processador e o envio de internet do servidor durante a corrida, e a tabela compara com outra corrida. No exemplo, o servidor usou 11,6% de um núcleo do processador.

![Processador e envio durante uma corrida, comparados com outra](docs/img/monitor.png)

### Monitor de rede

Lista das quedas, com o que ainda respondia e o trecho provável da falha. No exemplo são três: conexões cortadas pelo modem ou pelo provedor, rede do provedor mais adiante, e ligação entre o provedor e o modem.

![Três quedas de conexão, cada uma com o seu suspeito](docs/img/rede.png)

## Sugestões para o jogo base

1. Uma janela simples para o servidor dedicado: ligar, desligar, senha, sessão, pilotos e registro, sem arquivo de texto para editar.
2. Ligar e desligar addons Lua por essa janela, com uma tela de ajustes para cada um.
3. Um aviso quando o `server.cfg` tem uma opção que vai ser ignorada. Hoje ela é ignorada em silêncio.
4. A saúde do servidor (processador, envio, ping por piloto) visível para quem organiza.
5. Uma página de resultados para cada servidor, no jogo ou na web: histórico, perfil do piloto e recordes por pista e categoria.

## Download

Em [Releases](https://github.com/GabrielForchesatto/ams2-hub/releases/latest):

- `AMS2Hub-1.1.zip`: pronto para usar, com o modelo de voz. É o recomendado.
- `AMS2Hub-1.1-exe.zip`: só os programas, as telas deles e os addons, sem o modelo de voz. Funciona tudo, menos expulsar por voz.
- `Source code (zip)`: o projeto inteiro.

Windows 10 ou 11. Os programas não têm assinatura digital, então o SmartScreen pode avisar na primeira vez: **Mais informações › Executar assim mesmo**.

## Experimente com os dados de exemplo

Usa um servidor de mentira e não mexe no servidor de verdade, na Steam nem nos seus arquivos. No PowerShell, dentro da pasta extraída:

```powershell
.\exemplo\experimentar.ps1
```

Se o Windows bloquear o script: `powershell -ExecutionPolicy Bypass -File .\exemplo\experimentar.ps1`.

## Use com o seu servidor

1. Instale o **Automobilista 2 - Dedicated Server** pela Steam (Biblioteca › Ferramentas) e crie o seu `server.cfg`.
2. Abra o `AMS2Hub.exe`. Ele procura o servidor na pasta padrão da Steam; para outra pasta, abra com `--servidor "<pasta>"`.
3. Para a voz e os incidentes, copie as duas pastas de `lua` para a pasta `lua` do servidor. As telas de resultados e de incidentes têm um botão para ativar o addon delas (o `sms_stats`, dos resultados, já vem com o servidor); para a voz, inclua `"voz_expulsar"` em `luaApiAddons`, no `server.cfg`, com `enableLuaApi : true`. A frase da voz fica no `voz\config.ini`, em `ativacao` e `verbos`.

## Resultados: no seu PC, na sua rede ou num site

Eles vêm só para você, dentro do Hub. Em **Resultados › Ajustes** você escolhe quem pode ver:

- **Só neste PC**: é o padrão.
- **Aparelhos da minha rede**: celulares e TVs abrem uma página no navegador. Ela só mostra os resultados e não tem acesso ao servidor nem ao Hub.
- **Site na internet**: depois de cada corrida, o Hub grava uma pasta com `index.html` e `dados.js`, sem SteamID. Envie essa pasta para qualquer hospedagem de site estático (GitHub Pages, Cloudflare Pages, Netlify, um servidor seu). Ninguém precisa expor o PC do servidor.

Abaixo, a terceira opção está escolhida: o Hub pede a pasta e o título da página. Mais embaixo ficam os pontos de cada posição, da pole e da volta mais rápida.

![Ajustes com a opção de site escolhida](docs/img/resultados-ajustes.png)

Tudo fica no `resultados.json`, ao lado do programa. O Hub cria o arquivo quando você salva os ajustes; para editar à mão, faça com o Hub fechado.

| Ajuste | Padrão | O que faz |
|---|---|---|
| `ver` | `"pc"` | Quem pode ver: `pc`, `rede` ou `site` |
| `titulo` | `"Campeonato AMS2"` | Título da página |
| `pontos` | `[25, 18, 15, 12, 10, 8, 6, 4, 2, 1]` | Pontos por posição de chegada. A lista pode ser maior |
| `pole`, `volta` | `1`, `1` | Pontos extras pela pole e pela volta mais rápida |
| `endereco`, `porta` | `"0.0.0.0"`, `8800` | Endereço e porta da página da rede. Use `127.0.0.1` atrás de um proxy reverso ou túnel |
| `pasta_site` | `""` | Pasta do site |
| `arquivo` | `""` | Arquivo de resultados, se não estiver na pasta `lua_config` do servidor |

O Hub guarda todas as corridas em `dados\resultados`. Ao ativar o addon, ele baixa o histórico do próprio servidor para 20 sessões, porque o `sms_stats` regrava o arquivo inteiro a cada dois minutos de corrida e o servidor espera. Os arquivos originais são copiados antes.

## Compilar

Usa o compilador de C# que já vem no Windows (.NET Framework 4).

```powershell
.\compilar.ps1
```

Para a voz, copie a pasta `voz` do zip da Release, ou baixe a [biblioteca Vosk](https://github.com/alphacep/vosk-api/releases/tag/v0.3.45) e o [modelo em português](https://alphacephei.com/vosk/models).

## Bom saber

- Ligar e desligar o servidor dedicado de verdade funcionou num teste curto. Falta uma noite de corrida inteira com o hub; os programas avulsos de voz e de monitoramento já foram usados em corridas.
- O hub responde só neste PC (`localhost`), e a página de resultados só sai dele se você escolher. O reconhecimento de voz funciona sem internet.
- A tela de resultados foi conferida com 451 corridas de um servidor real, contra a versão anterior do painel. As diferenças de pontos ficaram quase todas em pilotos que caíram e voltaram, contados duas vezes na versão anterior.
- Carros e pistas que não estão na lista incluída aparecem pelo número. Um `carros.json` ou `pistas.json` mais novo em `dados\resultados` completa os nomes.
- O monitor de rede faz ping no modem, no provedor, na Cloudflare e no Google. Nada mais sai do PC.
- Os programas também existem separados: [expulsar por voz](https://github.com/GabrielForchesatto/ams2-voice-kick), [incidentes](https://github.com/GabrielForchesatto/ams2-incidents-addon), [monitor do servidor](https://github.com/GabrielForchesatto/ams2-server-monitor) e [monitor de rede](https://github.com/GabrielForchesatto/ams2-network-monitor).

## Licença

[MIT](LICENSE). Projeto da comunidade, sem ligação com a Reiza Studios. Automobilista 2 e as suas marcas pertencem aos seus donos.
