# GameAtlas

*All your games, at last.*

A native, controller-first game launcher for Windows handhelds (ROG Ally, Legion Go, MSI Claw, …),
in the spirit of Steam Big Picture and Winhanced. Built with C#, .NET 10 and WinUI 3, and packaged as MSIX.

> **A hobby project, built with AI.** GameAtlas is something I made in my spare time to learn the latest AI
> coding tools. Nearly all of its code and docs were written by [Claude Code](https://claude.com/claude-code),
> Anthropic's coding agent, with me directing and reviewing the work. The app itself uses no AI. See
> [How GameAtlas was made](docs/how-it-was-made.md) for the details and the other tools involved.

## Features

- **One library from every store.** GameAtlas finds installed games from Steam, Xbox / PC Game Pass, Epic Games
  and GOG, and launches each one through its own launcher.
- **Centred home screen.** The game you've selected always sits in the middle. Your 12 most recent games are
  on the carousel, followed by an *All Games* tile, with a system dock underneath.
- **All Games grid.** Use LB/RB to filter by store and X to sort by last played or by title.
- **Full-screen backdrop.** The highlighted game's artwork fills the screen behind the carousel, with its logo
  top left. *Settings › Home screen › Backdrop*: On, Dimmed or Off.
- **Launch splash.** Launching shows the game's artwork and which launcher is starting it, until the game takes
  focus. B returns to GameAtlas without stopping the game.
- **Navigation sounds.** Short, original UI sounds (CC0, see `src/GameAtlas.App/Assets/Sounds/LICENSE.md`), with
  an on/off switch and volume in *Settings › Sounds*.
- **Game options (Y).** Change a game's cover, background, logo or icon from [SteamGridDB](https://www.steamgriddb.com/),
  reset it to the store's artwork, or set up Lossless Scaling for it.
- **SteamGridDB artwork.** Epic and GOG games (and anything else without art) get covers, backgrounds and logos
  filled in automatically during sync. Your own choices survive re-syncs.
- **Lossless Scaling.** If [Lossless Scaling](https://store.steampowered.com/app/993090/Lossless_Scaling/) is
  installed, turn it on per game and pick its scaling and frame generation options from the controller. GameAtlas
  writes a `GameAtlas: <title>` profile into LS's `Settings.xml` (backing up the original once, and never touching
  profiles it didn't create), then starts LS minimised and lets it scale the game automatically.
- **Xbox full screen experience home app.** The package declares the `windows.gamingApp` extension,
  so on Windows 11 24H2+ GameAtlas shows up under *Settings › Gaming › Full screen experience › Home app*
  as soon as it's installed. No script and no Developer Mode needed.
- **Start with Windows**, using a standard package startup task.
- Works fully with a gamepad (Windows.Gaming.Input; D-pad or left stick with key repeat) or with the keyboard.

## Power use

GameAtlas is built to cost nothing while you're playing:

- Native WinUI 3 rendering. No browser engine and no Chromium processes.
- Controller polling only runs while GameAtlas is the foreground window and a controller is connected, at 40 Hz.
  It stops completely when a game takes focus.
- The clock ticks once a minute, only while GameAtlas is visible.
- Nothing animates while idle. There's no looping selection pulse and no live blur. Carousel slides and
  tile scaling run as compositor transitions, off the UI thread.
- Artwork is decoded at display size and cached. The All Games grid is virtualized (`ItemsRepeater`).
- Release builds are ReadyToRun-compiled, so they start with less JIT work. JSON uses source generators, with no reflection at startup.

## How each store is synced

| Store | Where games come from | How they launch |
| --- | --- | --- |
| Steam | `HKCU\Software\Valve\Steam` → `steamapps\libraryfolders.vdf` → `appmanifest_*.acf` in every library | `steam://rungameid/<appid>` |
| Epic | `%ProgramData%\Epic\EpicGamesLauncher\Data\Manifests\*.item` (skips DLC and non-games) | `com.epicgames.launcher://apps/<ns>:<item>:<app>?action=launch&silent=true` |
| GOG | `HKLM\SOFTWARE\WOW6432Node\GOG.com\Games\*` | GOG Galaxy `/command=runGame` if Galaxy is installed, otherwise the game's exe |
| Xbox | The Xbox app's gaming folders (from each drive's `.GamingRoot`, default `XboxGames`): `Content\appxmanifest.xml` + `MicrosoftGame.config` | `shell:AppsFolder\<PackageFamilyName>!<AppId>` |

Artwork comes from Steam's local `librarycache`, with the Steam CDN as a fallback, and from the Xbox games' own
logos. Anything still missing (most Epic and GOG games) is filled in from SteamGridDB, and you can pick your own
per game. Downloaded artwork is cached in GameAtlas's data folder and decoded at display size like the rest.

### SteamGridDB API key

The key is never committed. CI builds it in from the `STEAMGRIDDB_API_KEY` repository secret
(*Settings › Secrets and variables › Actions*); the build writes it to a generated `BuildSecrets.g.cs` under `obj/`.
For local builds, set the `STEAMGRIDDB_API_KEY` environment variable. Builds without a key still work: artwork
features stay off until the user adds their own key in *Settings › Artwork*, which is stored in the Windows
Credential Locker.

A key shipped inside an app can be extracted by a determined user. To keep it private, run a small proxy that
adds the key and forwards `/api/v2/...` requests (for example a Cloudflare Worker), and set its URL as the
`STEAMGRIDDB_PROXY_URL` Actions variable: the app then calls the proxy and needs no key of its own.

## Distribution, signing and updates

Any app downloaded from the internet needs to be signed, or SmartScreen and Windows' package installer will
warn about it or refuse it. That's true whatever language the app is written in. GameAtlas avoids buying a
certificate by shipping through the **Microsoft Store**:

- The Store signs the package. No certificate to buy or manage.
- The Store installs updates automatically. *Settings › About › Check for updates* also asks the Store directly.

`Package.appxmanifest` already carries the Partner Center identity (`mshroom.GameAtlas`). Every push also builds
the Store upload package: download the **GameAtlas-store-upload** artifact from the CI run and upload the
`.msixupload` inside it to a submission in Partner Center (*Packages*). Bump `Version` in the manifest for each
new submission.

> **Open question for Store submission:** GameAtlas declares the custom capability
> `Microsoft.appCategory.gamingHome_8wekyb3d8bbwe`, which is what makes the Full screen experience list it. The
> included `CustomCapability.SCCD` only authorizes it on Developer Mode / sideloaded installs. Whether
> the Store accepts it (or Microsoft has to approve it) needs checking during certification.

### Test builds (sideloading)

Every push builds a test package in GitHub Actions. On the run's page, download the **GameAtlas-test-x64** artifact,
extract it, then right-click `Install-GameAtlas.ps1` › *Run with PowerShell*. It trusts the build's
throwaway test certificate, then installs the `.msix`. It asks for admin rights once.

## Development

Requires Windows with Visual Studio 2022 or newer. Install the *WinUI application development*
workload (or *.NET desktop development* plus the Windows App SDK), and the .NET 10 SDK.

1. Turn on Developer Mode (*Settings › System › For developers*).
2. Open `GameAtlas.sln`, set **GameAtlas.App** as the startup project with platform **x64**, and press F5.
   Visual Studio signs with a development certificate and deploys the package.

The store scanners live in `GameAtlas.Core`, a plain .NET library that builds and tests on any OS:

```bash
dotnet test --project tests/GameAtlas.Core.Tests
```

Layout:

```
src/GameAtlas.Core/        .NET 10 library: models, store scanners, library sync + cache, launching
  Stores/               SteamScanner, EpicScanner, GogScanner, XboxScanner
  Art/                  SteamGridDB client, artwork cache, overrides and automatic fill-in
  LosslessScaling/      LS detection, Settings.xml profiles, per-game options and their form
  Parsing/              Valve VDF parser, MSIX package family name calculation
  Services/             LibraryService, SettingsStore, GameLauncher
src/GameAtlas.App/         WinUI 3 app (MSIX)
  Views/                HomeView (carousel), LibraryView (grid), SettingsView, GameOptionsView,
                        ArtPickerView (SteamGridDB), LosslessView
  Controls/             GameTile, HintsBar, Backdrop, OptionsList
  Services/             InputRouter (gamepad + keyboard), ImageLoader, SoundService, ApiKeyVault,
                        DisplayInfo, SystemIntegration
  Package.appxmanifest  identity, gamingApp extension, startup task, capabilities
tests/GameAtlas.Core.Tests xUnit tests (temp folders shaped like real store installs)
scripts/                Install-GameAtlas.ps1 for CI test builds, generate-sounds.py
```

Keyboard: arrows/WASD to move, Enter = A, Esc = B, X/Y, Q/E = LB/RB, Tab = Menu.

UI sounds are generated by `scripts/generate-sounds.py` (standard library only); run it again after changing them.

## Roadmap ideas

- Owned-but-not-installed games through store accounts (Steam Web API, Epic/GOG sign-in).
- A quick-access overlay (TDP, brightness, volume).
