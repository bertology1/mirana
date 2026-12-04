# Mirana

A controller-first game launcher for Windows handhelds (ROG Ally, Legion Go, MSI Claw, …),
in the spirit of Steam Big Picture and Winhanced.

![Home](docs/screenshots/home.png)

## Features

- **One library from every store.** Mirana finds installed games from Steam, Xbox / PC Game Pass, Epic Games
  and GOG, and launches each one through its own launcher.
- **Centred home screen.** The game you've selected always sits in the middle. Your 12 most recent games are
  on the carousel, followed by an *All Games* tile, with a system dock underneath.
- **All Games grid.** Use LB/RB to filter by store and X to sort by last played or by title.
- **Xbox full screen experience home app.** Mirana can register itself so Windows 11 lists it under
  *Settings › Gaming › Full screen experience › Home app*.
- Works fully with a gamepad (XInput / standard mapping, D-pad or left stick with key repeat) or with the keyboard.

| Library | Settings |
| --- | --- |
| ![Library](docs/screenshots/library.png) | ![Settings](docs/screenshots/settings.png) |

## How each store is synced

| Store | Where games come from | How they launch |
| --- | --- | --- |
| Steam | `HKCU\Software\Valve\Steam` → `steamapps/libraryfolders.vdf` → `appmanifest_*.acf` in every library | `steam://rungameid/<appid>` |
| Epic | `%ProgramData%\Epic\EpicGamesLauncher\Data\Manifests\*.item` (skips DLC and non-games) | `com.epicgames.launcher://apps/<ns>:<item>:<app>?action=launch&silent=true` |
| GOG | `HKLM\SOFTWARE\WOW6432Node\GOG.com\Games\*` | GOG Galaxy `/command=runGame` if Galaxy is installed, otherwise the game's exe |
| Xbox | `Get-AppxPackage`, filtered to packages that contain `MicrosoftGame.config` (GDK games) | `shell:AppsFolder\<PackageFamilyName>!<AppId>` |

Artwork comes from Steam's local `librarycache`, with the Steam CDN as a fallback, and from the Xbox package
logos. Epic and GOG games get a generated title card for now. Steam's last-played time is used for ordering,
and Mirana records its own play history for the other stores.

The library is cached in `%APPDATA%\Mirana\library.json` and re-synced in the background every time Mirana starts.

## Setting Mirana as the Xbox home app

The Windows 11 (24H2+) full screen experience lists any app package that declares the `windows.gamingApp`
app extension and the `Microsoft.appCategory.gamingHome_8wekyb3d8bbwe` custom capability.
Mirana is a normal Win32/Electron app. [`scripts/register-fse-home.ps1`](scripts/register-fse-home.ps1) writes
[`AppxManifest.xml`](packaging/fse/AppxManifest.template.xml) into Mirana's install folder and registers that
folder as a loose package, so the same `Mirana.exe` runs either way.
File-system and registry write virtualization are turned off, so the packaged and normal launches share
the same settings and library cache.

1. Turn on **Developer Mode**: *Settings › System › For developers*. Windows requires it for loose package registration.
2. In Mirana, go to **Settings › Set as Xbox full screen home app**. You can also run the script yourself:
   `powershell -ExecutionPolicy Bypass -File "<install dir>\resources\fse\register-fse-home.ps1"`.
3. Open *Settings › Gaming › Full screen experience* and choose **Mirana** as the Home app.

Remove it with the same Settings row, or with `register-fse-home.ps1 -Unregister`.

## Development

```bash
npm install
npm run dev        # Vite + Electron with hot reload (Windows)
npm run dev:web    # UI only, in a browser, with a demo library
npm test           # store parser tests
npm run dist       # build release/win-unpacked + NSIS installer
```

Layout:

```
electron/            main process
  library/           store scanners (steam, epic, gog, xbox), VDF parser, sync + cache
  fse.ts             full screen experience home-app status / register / unregister
  images.ts          mirana-img:// protocol for local artwork (images only)
  launch.ts          URI / exe / AUMID launching
src/                 React renderer (Home carousel, All Games grid, Settings, input layer)
shared/types.ts      types shared by both sides
packaging/fse/       AppxManifest template, custom capability SCCD, logo assets
scripts/             register-fse-home.ps1
```

Keyboard: arrows/WASD to move, Enter = A, Esc = B, X/Y, Q/E = LB/RB, Tab = Menu.

## Roadmap ideas

- Owned-but-not-installed games through store accounts (Steam Web API, Epic/GOG sign-in).
- SteamGridDB artwork for Epic and GOG games.
- A quick-access overlay (TDP, brightness, volume) and suspend/resume handling.
