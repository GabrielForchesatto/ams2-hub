# AMS2 Hub

[English](README.md) · Parte de [Ideias de AMS2 para a Reiza](https://github.com/GabrielForchesatto/ams2-ideas-for-reiza/blob/main/README.pt-BR.md)

Um programa de Windows para quem hospeda um **servidor dedicado** de Automobilista 2: ligar e desligar, acompanhar o campeonato, expulsar por voz, contar incidentes e monitorar o servidor e a rede.

> **É só para o servidor dedicado** (*Automobilista 2 - Dedicated Server*, na Steam), rodando no mesmo PC. Ele não tem nada para lobbies criados pelo menu do jogo e não inclui mods de carros.

![Tela do servidor](docs/img/servidor.png)

*Todas as imagens usam os dados de [`exemplo`](exemplo), com pilotos inventados.*

## O que fiz e por quê

| O quê | Por quê |
|---|---|
| **Ligar e desligar o servidor dedicado** com um botão, com a senha de entrada na mesma tela | Hospedar exigia editar o `server.cfg` na mão e deixar uma janela de console aberta |
| **Resultados**: classificação, corridas, pilotos e recordes por pista, preenchidos pelo próprio servidor | O servidor grava toda corrida num arquivo feito para máquinas. Eu queria um campeonato sem planilha |
| **Expulsar por voz**: diga a frase, que você pode trocar, e o nome do piloto. [Alguns nicks precisam de treino](https://github.com/GabrielForchesatto/ams2-voice-kick/blob/main/README.pt-BR.md#nem-todo-nick-funciona-de-cara) | Quem organiza também está correndo e não pode largar o volante para abrir o menu do lobby |
| **Pontos de incidente** cobrados só de quem causou a batida | O servidor avisa o contato, mas não diz quem causou. A minha primeira versão cobrava dos dois |
| **Monitor do servidor**: processador, memória, envio de internet e ping dos pilotos, segundo a segundo, comparados com outra corrida | Quando a corrida trava, mostra se o problema é o servidor, o PC ou a internet |
| **Monitor de rede**: quedas do Steam e do Discord, e onde a conexão falhou | Os lobbies caíam e eu precisava saber se era o jogo, o modem ou o provedor |
| **Cada tela é um programa separado** | Atualizar ou fechar um deles não mexe na corrida em andamento |

![Tela de resultados](docs/img/resultados.png)

![Tela de incidentes](docs/img/incidentes.png)

![Monitor do servidor](docs/img/monitor.png)

![Monitor de rede](docs/img/rede.png)

## O que a Reiza poderia levar para o jogo base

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

![Ajustes dos resultados](docs/img/resultados-ajustes.png)

- **Só neste PC**: é o padrão.
- **Aparelhos da minha rede**: celulares e TVs abrem uma página no navegador. Ela só mostra os resultados e não tem acesso ao servidor nem ao Hub.
- **Site na internet**: depois de cada corrida, o Hub grava uma pasta com `index.html` e `dados.js`, sem SteamID. Envie essa pasta para qualquer hospedagem de site estático (GitHub Pages, Cloudflare Pages, Netlify, um servidor seu). Ninguém precisa expor o PC do servidor.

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
- A tela de resultados foi comparada com a versão anterior do painel em 451 corridas do meu servidor: os mesmos pontos, menos onde um piloto caiu e voltou, que o antigo contava duas vezes.
- Carros e pistas que entraram no jogo depois da minha lista aparecem pelo número. Um `carros.json` ou `pistas.json` mais novo em `dados\resultados` completa os nomes.
- O monitor de rede faz ping no modem, no provedor, na Cloudflare e no Google. Nada mais sai do PC.
- Os programas também existem separados: [expulsar por voz](https://github.com/GabrielForchesatto/ams2-voice-kick), [incidentes](https://github.com/GabrielForchesatto/ams2-incidents-addon), [monitor do servidor](https://github.com/GabrielForchesatto/ams2-server-monitor) e [monitor de rede](https://github.com/GabrielForchesatto/ams2-network-monitor).

## Licença

[MIT](LICENSE). Projeto da comunidade, sem ligação com a Reiza Studios. Automobilista 2 e as suas marcas pertencem aos seus donos.
