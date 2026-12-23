# AMS2 Hub

[Português](README.pt-BR.md) · Part of [AMS2 ideas for Reiza](https://github.com/GabrielForchesatto/ams2-ideas-for-reiza)

One Windows program for whoever hosts an Automobilista 2 **dedicated server**: start and stop it, configure it, follow the championship, kick by voice, count incidents, and monitor the server and the network.

> **It is only for the dedicated server** (*Automobilista 2 - Dedicated Server*, on Steam), running on the same PC. It has nothing for lobbies created from the game's menu, and it does not include car mods.

## What it solves

The dedicated server is run through a text file and a console. The Hub brings that into one window, with every option in tabs, together with results, voice kick, incidents and monitors.

## Features

| Feature | Description |
|---|---|
| **Server** | Starts, stops and sets the join password. Voice kick and the monitors can start with it |
| **Configuration** | Every `server.cfg` field in tabs, with a plain name, search, value checks and a copy before each change |
| **Results** | Standings, races, drivers and track records, filled in by the server |
| **Voice kick** | Configurable phrase followed by the driver's name. [Some nicknames need training](https://github.com/GabrielForchesatto/ams2-voice-kick#not-every-nickname-works-right-away) |
| **Incidents** | Points charged only to whoever caused the crash |
| **Server monitor** | CPU, memory, upload and driver pings, second by second, compared with another race |
| **Network monitor** | Steam and Discord drops, with the part of the connection that failed |
| **Separate programs** | Each screen is its own program, and can be updated or closed without affecting the race in progress |

## Screens

The interface is in Brazilian Portuguese. All screens use the example data in [`exemplo`](exemplo), with invented drivers.

### Server (Servidor)

One button starts or stops the server. Below it, the password to join, and the switches for what should start together with the server. Here it is on, with 9 of 24 drivers.

![Server on, password and what starts with it](docs/img/servidor.png)

### Server configuration (Configuração do servidor)

The tabs next to Ligar change `server.cfg` without opening the file: room, track and cars, sessions, rules, ballast, network, HTTP API and addons. Tracks, classes and cars are picked by name, and the `Flags` number becomes separate options. Only the changed value is replaced in the file; comments, order and options the Hub does not know stay as they were. Below, the Sessões (sessions) tab with practice, qualifying and race side by side, and two changes not saved yet, listed in the bar.

![Sessions tab, with practice, qualifying and race side by side](docs/img/configuracao.png)

### Results (Resultados)

The championship, filled in by the races on the server. From left to right: points, races, wins, podiums, poles and average finish. The tabs open each race, each driver and each track.

![Championship standings](docs/img/resultados.png)

### Voice kick (Expulsar por voz)

The drivers in the lobby and, next to each one, what to say to kick them. Whoever is on the protected list cannot be kicked. The button on the right records your voice for difficult names.

![Drivers in the lobby and how to say each name](docs/img/voz.png)

### Incidents (Incidentes)

Contacts caused (Causou) and received (Foi atingido) by each driver. In the example, Trovão 77 caused seven and has 17 points; drivers who were only hit have zero. In the "Só anotar" mode, the server records and punishes nobody.

![Incident points by driver](docs/img/incidentes.png)

### Server monitor (Monitor do servidor)

The graphs show the server's CPU and upload during the race, and the table compares it with another race. In the example, the server used 11.6% of one processor core.

![Processor and upload during a race, compared with another one](docs/img/monitor.png)

### Network monitor (Monitor de rede)

List of drops, with what was still answering and the likely point of failure. The example has three: connections cut by the modem or the provider, the provider's network further on, and the link between the provider and the modem.

![Three connection drops, each with its suspect](docs/img/rede.png)

## Suggestions for the base game

1. A small window for the dedicated server: start, stop, password, session, drivers and log, with no text file to edit.
2. Turning Lua addons on and off from that window, with a settings screen for each addon.
3. A warning when `server.cfg` has an option that will be ignored. Today it is ignored in silence.
4. Server health (CPU, upload, ping per driver) visible to the organiser.
5. A results page for each server, in the game or on the web: history, driver profile and records per track and class.

## Before you start: the dedicated server

The dedicated server is a separate application from the game. With only Automobilista 2 installed, the folders used here do not exist.

1. In Steam, open the **Library**, switch **Games** to **Tools** in the list filter, search for **Automobilista 2 - Dedicated Server** and install it. It takes about 16 MB.
2. To open its folder, right-click the name and choose **Manage › Browse local files**. The default is `C:\Program Files (x86)\Steam\steamapps\common\Automobilista 2 - Dedicated Server`.
3. It comes without a configuration file. Copy `config_sample\server_game_controlled.cfg` to the main folder and rename it to `server.cfg`. In that sample the track is chosen in the lobby; in `server_rotate_events.cfg`, the server chooses it.

## Download

In [Releases](https://github.com/GabrielForchesatto/ams2-hub/releases/latest):

- `AMS2Hub-1.2.1.zip`: ready to use, with the speech model. Recommended.
- `AMS2Hub-1.2.1-exe.zip`: only the programs, their screens and the addons, without the speech model. Everything works except voice kick.
- `Source code (zip)`: the whole project.

Windows 10 or 11. The programs are not signed, so SmartScreen may warn on first run: **More info › Run anyway**.

## Try it with the example data

It uses a fake server and does not touch the real one, Steam or your files. In PowerShell, inside the extracted folder:

```powershell
.\exemplo\experimentar.ps1
```

If Windows blocks the script: `powershell -ExecutionPolicy Bypass -File .\exemplo\experimentar.ps1`.

## Use it with your server

1. Have the server installed, with a `server.cfg`, as in [Before you start](#before-you-start-the-dedicated-server).
2. Open `AMS2Hub.exe`. It looks for the server in the default Steam folder; for another folder, start it with `--servidor "<folder>"`.
3. For voice kick and incidents, copy the two folders in `lua` to the server's `lua` folder. The Hub creates their output folders when it starts the server. Then, in **Servidor › Addons**, turn on the ones you will use (`sms_stats`, for results, already comes with the server). The voice phrase is in `voz\config.ini`, in `ativacao` and `verbos`; add your own name to `protegidos`, in the same file, so that you are not kicked by mistake.

## Configuration: saving and going back

- The server only reads the configuration when it starts. If it is running, the screen says it still has to be stopped and started.
- Before each change, the Hub keeps a copy in `dados\configuracao`. To go back, use **Desfazer** (undo) right after saving or, in the Ligar tab, **Cópias da configuração** (configuration copies). The join password does not go back with it.
- **The copies contain the server's passwords. Do not send that folder to anyone.**
- Tracks, classes and cars come from the server of 2026-12-19. To update them, follow the top of [`src/hub/listas.js`](src/hub/listas.js).

## Results: on your PC, on your network or on a website

They come only for you, inside the Hub. In **Resultados › Ajustes** you choose who can see them:

- **Só neste PC** (only this PC): the default.
- **Aparelhos da minha rede** (devices on my network): phones and TVs open a page in the browser. It only shows results and has no access to the server or to the Hub.
- **Site na internet** (website): after each race the Hub writes a folder with `index.html` and `dados.js`, without SteamIDs. Send that folder to any static hosting (GitHub Pages, Cloudflare Pages, Netlify, your own server). Nobody has to expose the server's PC.

Below, the third option is chosen: the Hub asks for the folder and the page title. Further down are the points for each position, pole and fastest lap.

![Settings with the website option chosen](docs/img/resultados-ajustes.png)

Everything is in `resultados.json`, next to the program. The Hub creates it when you save the settings; if you edit it by hand, do it with the Hub closed.

| Setting | Default | What it does |
|---|---|---|
| `ver` | `"pc"` | Who can see: `pc`, `rede` (network) or `site` (website) |
| `titulo` | `"Campeonato AMS2"` | Page title |
| `pontos` | `[25, 18, 15, 12, 10, 8, 6, 4, 2, 1]` | Points by finishing position. The list can be longer |
| `pole`, `volta` | `1`, `1` | Extra points for pole and fastest lap |
| `endereco`, `porta` | `"0.0.0.0"`, `8800` | Address and port of the network page. Use `127.0.0.1` behind a reverse proxy or tunnel |
| `pasta_site` | `""` | Folder of the website |
| `arquivo` | `""` | Results file, if it is not in the server's `lua_config` folder |

The Hub keeps every race in `dados\resultados`. When you turn the addon on, it lowers the server's own history to 20 sessions, because `sms_stats` rewrites its whole file every two minutes of racing and the server waits. The original files are copied first.

## Build

Uses the C# compiler that comes with Windows (.NET Framework 4).

```powershell
.\compilar.ps1
```

For voice kick, copy the `voz` folder from the Release zip, or get the [Vosk library](https://github.com/alphacep/vosk-api/releases/tag/v0.3.45) and the [Portuguese model](https://alphacephei.com/vosk/models).

## Good to know

- Starting and stopping the real dedicated server worked in a short test. A full race night with the hub is still pending; the separate voice and monitor programs have already been used in races.
- Reading and writing the configuration passes 194 tests with invented files (`src\hub\teste\rodar.ps1`), and the dedicated server read a file saved by the Hub without errors. The effect of each option inside the game was not tested; where the server does not explain an option, the screen says so.
- The hub answers only on this PC (`localhost`), and the results page only leaves it if you choose so. Speech recognition runs offline.
- The results screen was checked with 451 races of a real server, against the previous version of the dashboard. Almost all differences in points were drivers who had dropped and come back, whom the previous version counted twice.
- Cars and tracks that are not in the included list appear by number. A newer `carros.json` or `pistas.json` in `dados\resultados` completes the names.
- The network monitor pings the modem, the provider, Cloudflare and Google. Nothing else goes out.
- The programs are also available separately: [voice kick](https://github.com/GabrielForchesatto/ams2-voice-kick), [incidents](https://github.com/GabrielForchesatto/ams2-incidents-addon), [server monitor](https://github.com/GabrielForchesatto/ams2-server-monitor) and [network monitor](https://github.com/GabrielForchesatto/ams2-network-monitor).

## Licence

[MIT](LICENSE). Community project, not affiliated with Reiza Studios. Automobilista 2 and its trademarks belong to their owners.
