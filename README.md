# AMS2 Hub

[Português](README.pt-BR.md) · Part of [AMS2 ideas for Reiza](https://github.com/GabrielForchesatto/ams2-ideas-for-reiza)

One Windows program for whoever hosts an Automobilista 2 **dedicated server**: start and stop it, follow the championship, kick by voice, count incidents, and monitor the server and the network.

> **It is only for the dedicated server** (*Automobilista 2 - Dedicated Server*, on Steam), running on the same PC. It has nothing for lobbies created from the game's menu, and it does not include car mods.

## How it started

Race night used to begin with me opening four programs: the server console, the voice kick, the server recorder and the network recorder. At one point the network one had been stopped for six days without my noticing. I made the Hub so that I only have to open one.

One button turns the server on, and whatever is ticked goes on with it. The password is on the same screen, because changing it used to mean opening `server.cfg` in a text editor.

Inside, each screen is a separate program. I can replace the results screen in the middle of a race and nobody is dropped. If the Hub itself closes, the server stays on, and the Hub finds it again when it reopens.

Results were the last to move in. They used to be a page of their own, but without the server there is nothing to show, so they belong here.

## What it does

| What | Why |
|---|---|
| **Start and stop the dedicated server** with one button, with the join password on the same screen | Hosting meant editing `server.cfg` by hand and keeping a console window open |
| **Results**: standings, races, drivers and track records, filled in by the server itself | The server records every race in a file made for machines. I wanted a championship without a spreadsheet |
| **Voice kick**: say the trigger phrase, which you can change, and the driver's name. [Some nicknames need training](https://github.com/GabrielForchesatto/ams2-voice-kick#not-every-nickname-works-right-away) | The organiser is also racing and cannot leave the wheel to open the lobby menu |
| **Incident points** charged only to whoever caused the crash | The server reports the contact, not who caused it. My first version charged both drivers |
| **Server monitor**: CPU, memory, upload and driver pings, second by second, compared with an earlier race | When a race stutters, it shows whether the server, the PC or the internet is to blame |
| **Network monitor**: Steam and Discord drops, and where the connection failed | I was being dropped from races and needed to know if it was the game, the modem or the provider |
| **Each screen is a separate program** | Updating or closing one of them never touches the race in progress |

## The screens, one by one

The interface is in Brazilian Portuguese. All screens use the example data in [`exemplo`](exemplo), with invented drivers.

### Server (Servidor)

One button starts or stops the server. Below it, the password to join, and the switches for what should start together with the server. Here it is on, with 9 of 24 drivers.

![Server on, password and what starts with it](docs/img/servidor.png)

### Results (Resultados)

The championship, filled in by the races on the server. From left to right: points, races, wins, podiums, poles and average finish. The tabs open each race, each driver and each track.

![Championship standings](docs/img/resultados.png)

### Voice kick (Expulsar por voz)

The drivers in the lobby and, next to each one, what to say to kick them. The organiser is protected. The button on the right records your voice for difficult names.

![Drivers in the lobby and how to say each name](docs/img/voz.png)

### Incidents (Incidentes)

Who caused contacts (Causou) and who was hit (Foi atingido). Trovão 77 caused seven and has 17 points; whoever was only hit has zero. In this mode, "Só anotar", the server only records and punishes nobody.

![Incident points by driver](docs/img/incidentes.png)

### Server monitor (Monitor do servidor)

Did the race stutter because of the server? The graphs show the processor and the upload during the race, and the table compares it with another one. Here the server used 11.6% of one core, so it was not the problem.

![Processor and upload during a race, compared with another one](docs/img/monitor.png)

### Network monitor (Monitor de rede)

Three drops in three hours, each with a different suspect: the modem or the provider cutting connections, the provider's network further on, and the link between the provider and the modem.

![Three connection drops, each with its suspect](docs/img/rede.png)

## What Reiza could bring to the base game

1. A small window for the dedicated server: start, stop, password, session, drivers and log, with no text file to edit.
2. Turning Lua addons on and off from that window, with a settings screen for each addon.
3. A warning when `server.cfg` has an option that will be ignored. Today it is ignored in silence.
4. Server health (CPU, upload, ping per driver) visible to the organiser.
5. A results page for each server, in the game or on the web: history, driver profile and records per track and class.

## Download

In [Releases](https://github.com/GabrielForchesatto/ams2-hub/releases/latest):

- `AMS2Hub-1.1.zip`: ready to use, with the speech model. Recommended.
- `AMS2Hub-1.1-exe.zip`: only the programs, their screens and the addons, without the speech model. Everything works except voice kick.
- `Source code (zip)`: the whole project.

Windows 10 or 11. The programs are not signed, so SmartScreen may warn on first run: **More info › Run anyway**.

## Try it with the example data

It uses a fake server and does not touch the real one, Steam or your files. In PowerShell, inside the extracted folder:

```powershell
.\exemplo\experimentar.ps1
```

If Windows blocks the script: `powershell -ExecutionPolicy Bypass -File .\exemplo\experimentar.ps1`.

## Use it with your server

1. Install **Automobilista 2 - Dedicated Server** from Steam (Library › Tools) and create your `server.cfg`.
2. Open `AMS2Hub.exe`. It looks for the server in the default Steam folder; for another folder, start it with `--servidor "<folder>"`.
3. For voice kick and incidents, copy the two folders in `lua` to the server's `lua` folder. The results and incident screens have a button to turn their addon on (`sms_stats`, for results, already comes with the server); for voice, add `"voz_expulsar"` to `luaApiAddons` in `server.cfg`, with `enableLuaApi : true`. The voice phrase is in `voz\config.ini`, in `ativacao` and `verbos`.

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
- The hub answers only on this PC (`localhost`), and the results page only leaves it if you choose so. Speech recognition runs offline.
- The results screen was compared with the previous version of the dashboard on 451 races of my own server: same points, except where a driver had dropped and come back, whom the old one counted twice.
- Cars and tracks added to the game after my list appear by number. A newer `carros.json` or `pistas.json` in `dados\resultados` completes them.
- The network monitor pings the modem, the provider, Cloudflare and Google. Nothing else goes out.
- The programs are also available separately: [voice kick](https://github.com/GabrielForchesatto/ams2-voice-kick), [incidents](https://github.com/GabrielForchesatto/ams2-incidents-addon), [server monitor](https://github.com/GabrielForchesatto/ams2-server-monitor) and [network monitor](https://github.com/GabrielForchesatto/ams2-network-monitor).

## Licence

[MIT](LICENSE). Community project, not affiliated with Reiza Studios. Automobilista 2 and its trademarks belong to their owners.
