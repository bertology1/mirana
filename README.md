# Game Atlas

*All your games, at last.*

A native, controller-first game launcher for Windows handhelds (ROG Ally, Legion Go, MSI Claw, …),
in the spirit of Steam Big Picture and Winhanced. Built with C#, .NET 10 and WinUI 3, and packaged as MSIX.

## Features

- **One library from every store.** Game Atlas finds installed games from Steam, Xbox / PC Game Pass, Epic Games
  and GOG, and launches each one through its own launcher.
- **Console-style home screen.** Your 16 most recent games run along the top as 2:3 posters (the
  same store art as the Library; about 216 × 324 px at 1080p); the row stops when the last tile reaches the right edge. Below it: the game's logo (or its title), a line
  of play facts (play time, last played, store, critic score), genre and year, a three-line description, and **Play**
  and **Game options**. Everything is sized from the window, so it reads the same on a 7" handheld and a TV.
- **A sidebar on every page.** Home, Library, Apps, For You, Settings and your profile picture. LB / RB change page from
  anywhere; Left from the first column opens it with names. At the top right: Wi-Fi, battery (amber at 20 % or less) and the clock. The
  version is in Settings › System › About Game Atlas.
- **One focus at a time.** The focused tile grows slightly and gets a white ring, a dark halo and a glow in the
  art's own colour, so it shows on any artwork; buttons and rows get the same ring. While a drawer is open, only the
  drawer shows focus and the remembered tile keeps a faint outline.
- **Button hints that match your controller.** A solid bar at the bottom shows what each button does, with Xbox
  letters in their colours, or PlayStation shapes when a DualShock / DualSense is connected. An open drawer replaces
  the whole bar with its own hints.
- **Type.** Outfit for titles and Inter for everything else, both bundled (SIL Open Font License, see
  `Assets/Fonts`), with tabular figures for the clock, battery and play time. *Settings › Accessibility*: Text size
  100 / 125 / 150 %, and Reduce motion (Windows' Animation effects setting also applies).
- **Drawers, SteamOS-style.** **View** (⧉) opens the *Device* drawer on the left: battery and time left, then
  brightness and volume sliders, power mode (Quiet / Balanced / Performance), Wi-Fi and Bluetooth (X opens their
  Windows page), and *All device settings* and *Power* (Restart, Sleep, Hibernate when available, Desktop Mode).
  **X** (or F, or right-click a game) opens the *Game options* drawer on the right: Launch options, Change artwork
  and Wrong game?. The Menu button (☰) does nothing.
  Options that can't be used say why;
  changed ones show a dot and Y resets them. B goes back a level and then closes; on touch, swipe in from an edge.
- **Games you own, not just installed ones.** The Library also lists Steam and GOG games you own but haven't
  installed, with a *Not installed* badge; A hands off to Steam or GOG Galaxy to install, and the tile updates when you
  come back. *Settings › Accounts* shows each store's account and game count: Steam follows the Steam app's
  sign-in and GOG reads GOG Galaxy's library, so there's nothing to sign in to in Game Atlas. Epic and Xbox owned
  games come later; their installed games already show. Home only shows installed games.
- **Search (Y on Home).** An on-screen keyboard and instant results that match titles, words and initials
  ("rdr" finds Red Dead Redemption). A plays the result; X opens its Game options. A keyboard works too.
- **Tiles with depth.** Every tile has a soft drop shadow, a faint top-lit edge, the store's logo in a dark badge
  top-right (the official mark once it's added to `Assets/Stores`, see the README there; a monogram until then) and,
  top-left, its status when it isn't simply ready: *Updating 62 %* with a progress bar along the bottom, *Update
  available* or *Not installed*. Steam games mid-update now stay in the library.
- **Readable on any art.** A soft dark area sits behind the game's details. Its strength follows how bright the art is
  behind them, measured once per image, and it stays on even with the vignette off.
- **Square artwork on Home (optional).** Settings › Appearance › Square artwork on Home fetches SteamGridDB's
  square art for every installed game first, and only then switches Home to square tiles, all at once. A game
  with no square art shows its poster cropped from the top. Library always keeps posters.
- **Your sessions.** Under each game on Home: your last session, total time, how long you usually play and a
  small chart of your last seven sessions, from Game Atlas's own session log on the device. No online service.
- **Library.** Every game in a grid, with the count and how many are installed. X cycles the filter (All,
  Installed, each store, with counts); Y sorts by last played, title or play time; LT / RT jump a page.
- **Full-screen backdrop with Ken Burns motion.** The highlighted game's artwork fills the screen and drifts
  slowly. A static vignette darkens the edges and the reading side so text stays legible. *Settings › Home screen*:
  Backdrop On, Dimmed or Off, Backdrop motion on/off, and Vignette Off, Subtle or Strong. Pages full of text
  (game options, the artwork picker) darken it for readability. The backdrop crossfades over 320 ms once the
  selection rests for 120 ms; buttons and tiles dip slightly when pressed.
- **Launch splash, like the Xbox app's.** The game's art fills the screen, clear and undimmed, with its logo and
  status at the bottom until the game takes focus. B returns to Game Atlas without stopping the game.
- **Profile picture.** From your Windows account, Steam (the avatar Steam saved on this PC), or a picture of your
  own; initials otherwise. *Settings › Profile*, or select the picture on the home screen.
- **Updates hub.** Game Atlas updates (Microsoft Store, with progress), Windows Update and driver updates in one
  place, plus shortcuts to AMD / Intel / NVIDIA driver apps and handheld tools (Armoury Crate SE, Legion Space,
  MSI Center M). See *Updates* below.
- **Navigation sounds.** Short, original UI sounds (CC0, see `src/GameAtlas.App/Assets/Sounds/LICENSE.md`), with
  an on/off switch and volume in *Settings › Sounds*.
- **Game options** (X, or the button on Home). Change a game's cover, background, logo or icon from [SteamGridDB](https://www.steamgriddb.com/),
  reset it to the store's artwork, or turn on frame generation for it.
- **SteamGridDB artwork.** Epic and GOG games (and anything else without art) get covers, backgrounds and logos
  filled in automatically during sync. Your own choices survive re-syncs.
- **Frame generation.** Works with Lossless Scaling (sold separately). Game Atlas isn't affiliated with or endorsed by
  Lossless Scaling's developer. If you own it on Steam, set it up once (Windows asks for permission once) and it runs
  hidden in the background: no window, no permission prompt and no focus change when a game starts. Then turn frame
  generation on per game in *Game options › Frame generation* (Fixed 2x/3x/4x or Adaptive to a target frame rate,
  flow scale, performance mode, start delay) with the controller. Game Atlas keeps one `GameAtlas · <Game>` profile
  per game in Lossless Scaling's settings, backs the file up before every change (the last 10 copies), never touches
  your own profiles, and only writes on Lossless Scaling versions it has been tested with; any other version is shown
  read-only. Games with anti-cheat start as *Not recommended*. Before uninstalling Game Atlas, use *Settings › Frame
  Generation › Remove the Lossless Scaling setup*.
- **Xbox full screen experience home app.** The package declares the `windows.gamingApp` extension,
  so on Windows 11 24H2+ Game Atlas shows up under *Settings › Gaming › Full screen experience › Home app*
  as soon as it's installed. No script and no Developer Mode needed.
- **Start with Windows**, using a standard package startup task.
- Works fully with a gamepad (Windows.Gaming.Input; D-pad or left stick with key repeat) or with the keyboard.

## Power use

Game Atlas is built to cost nothing while you're playing:

- Native WinUI 3 rendering. No browser engine and no Chromium processes.
- Controller polling only runs while Game Atlas is the foreground window and a controller is connected, at 40 Hz.
  It stops completely when a game takes focus.
- The clock ticks once a minute, only while Game Atlas is visible.
- Nothing loops. There's no selection pulse and no live blur. Row slides and tile scaling run as compositor
  transitions, off the UI thread.
- Ken Burns backdrop motion is one compositor pass per selection (22–29 s, scale 1.00 → 1.08 plus a small drift
  whose direction comes from the game id), after which the screen is static again. It pauses while Game Atlas is in
  the background or a game is starting or running, behind text-heavy pages, with battery saver on, and with
  *Windows Settings › Accessibility › Visual effects › Animation effects* off; *Backdrop motion* turns it off.
  **GPU cost:** while a pass runs the compositor redraws one full-screen image layer per frame (scale + offset of a
  single visual, no effects); it is not yet measured on hardware. To measure: Task Manager › Details › add the
  *GPU* column, idle on Home for 30 s with motion on and off, and compare `GameAtlas.exe` + `dwm.exe`. Please add the
  numbers here when you have them.
- The profile picture and update checks never run while you scroll: Your sessions animates only once the selection
  settles (120 ms), and update checks run at most once a day,
  only in the foreground, never on battery saver or during a game.
- Artwork is decoded at display size and cached. The All Games grid is virtualized (`ItemsRepeater`).
- Release builds are ReadyToRun-compiled, so they start with less JIT work. JSON uses source generators, with no reflection at startup.

## How each store is synced

| Store | Where games come from | How they launch |
| --- | --- | --- |
| Steam | `HKCU\Software\Valve\Steam` → `steamapps\libraryfolders.vdf` → `appmanifest_*.acf` in every library | `steam://rungameid/<appid>` |
| Epic | `%ProgramData%\Epic\EpicGamesLauncher\Data\Manifests\*.item` (skips DLC and non-games) | `com.epicgames.launcher://apps/<ns>:<item>:<app>?action=launch&silent=true` |
| GOG | `HKLM\SOFTWARE\WOW6432Node\GOG.com\Games\*` | GOG Galaxy `/command=runGame` if Galaxy is installed, otherwise the game's exe |
| Steam (owned, not installed) | The signed-in account (`config\loginusers.vdf`); app IDs from `appcache\librarycache` and `userdata\<id>\config\localconfig.vdf`; names and types from the binary `appcache\appinfo.vdf` (formats 27–29), games only | `steam://install/<appid>` |
| GOG (owned, not installed) | GOG Galaxy 2.0's `galaxy-2.0.db` (read-only): `LibraryReleases` `gog_*`, titles from `GamePieces`, without DLC or hidden releases | `goggalaxy://openGameView/<id>` |
| Xbox | The Xbox app's gaming folders (from each drive's `.GamingRoot`, default `XboxGames`): `Content\appxmanifest.xml` + `MicrosoftGame.config` | `shell:AppsFolder\<PackageFamilyName>!<AppId>` |

Artwork comes from Steam's local `librarycache`, with the Steam CDN as a fallback, and from the Xbox games' own
logos. Anything still missing (most Epic and GOG games) is filled in from SteamGridDB, and you can pick your own
per game. Downloaded artwork is cached in Game Atlas's data folder and decoded at display size like the rest.

### SteamGridDB API key

The key is injected at build time and never committed (see below); users can add their own key in
*Settings › Online services*. Game Atlas uses no game details database for now (#285).

Crash reports (#36) go to Sentry, only with the user's consent: CI builds the DSN in from the `SENTRY_DSN`
repository secret, the same way. Without it, no crash report is ever offered (and the setting shows "Not available").

The SteamGridDB key is never committed. CI builds it in from the `STEAMGRIDDB_API_KEY` repository secret
(*Settings › Secrets and variables › Actions*); the build writes it to a generated `BuildSecrets.g.cs` under `obj/`.
For local builds, set the `STEAMGRIDDB_API_KEY` environment variable. Builds without a key still work: artwork
features stay off until the user adds their own key in *Settings › Online services*, which is stored in the Windows
Credential Locker. If SteamGridDB rejects the key (HTTP 401), the picker and Settings say so instead of showing
"no images".

A key shipped inside an app can be extracted by a determined user. To keep it private, run a small proxy that
adds the key and forwards `/api/v2/...` requests (for example a Cloudflare Worker), and set its URL as the
`STEAMGRIDDB_PROXY_URL` Actions variable: the app then calls the proxy and needs no key of its own.

## Updates

*View › Device Settings › Updates* (or *Settings › About › Updates*) checks three things:

- **Game Atlas** through the Microsoft Store (`StoreContext`), with download progress. Sideloaded CI builds say
  "Test build: updates via CI artifact".
- **Windows Update** through the Windows Update Agent (`Microsoft.Update.Session`, search
  `IsInstalled=0 and Type='Software'`), listing each update's KB, size and whether it may need a restart, and a
  *Restart* button (with a warning) when a restart is pending.
- **Drivers**: Windows Update drivers (`Type='Driver'`), the installed GPU(s) with driver version from the display
  adapter class in the registry, and shortcuts to the vendor's driver app (AMD Software, Intel Graphics Software,
  NVIDIA App) and to handheld tools (Armoury Crate SE on ROG Ally, Legion Space on Legion Go, MSI Center M on Claw),
  or their download pages.

Checks run automatically at most once a day, only while Game Atlas is in the foreground, never on battery saver or
while a game runs. Nothing installs or restarts without the user choosing it; on battery, installs warn about large
downloads and are blocked below 30%.

**Open question (Store policy):** installing Windows updates needs admin rights. Game Atlas runs as a normal
full-trust packaged app, so for now it *searches* with the Windows Update Agent (no admin needed) and *hands
installs to Windows Settings* (`ms-settings:windowsupdate-action`, `…-optionalupdates` for drivers,
`ms-settings:windowsupdate` for feature updates). Installing in-app would need an elevated full-trust helper
(UAC prompt), which is allowed for full-trust Store apps but should be confirmed with Store certification before
it ships.

## Distribution, signing and updates

Any app downloaded from the internet needs to be signed, or SmartScreen and Windows' package installer will
warn about it or refuse it. That's true whatever language the app is written in. Game Atlas avoids buying a
certificate by shipping through the **Microsoft Store**:

- The Store signs the package. No certificate to buy or manage.
- The Store installs updates automatically. *Settings › About › Check for updates* also asks the Store directly.

`Package.appxmanifest` already carries the Partner Center identity (`mshroom.GameAtlas`). Every push also builds
the Store upload package: download the **GameAtlas-store-upload** artifact from the CI run and upload the
`.msixupload` inside it to a submission in Partner Center (*Packages*).

**Versions.** Every CI build is numbered `<major>.<minor>.<run number>.0`, so every build, even a one-line fix, is
newer than the one before it. That lets a test build install over the previous one as an update, and makes each
Store upload newer than the last. Major and minor come from `Version` in `Package.appxmanifest`: raise the minor
for a feature release.

> **Open question for Store submission:** Game Atlas declares the custom capability
> `Microsoft.appCategory.gamingHome_8wekyb3d8bbwe`, which is what makes the Full screen experience list it. The
> included `CustomCapability.SCCD` only authorizes it on Developer Mode / sideloaded installs. Whether
> the Store accepts it (or Microsoft has to approve it) needs checking during certification.

### Test builds (sideloading)

Every push builds a test package in GitHub Actions. On the run's page, download the **GameAtlas-test-x64** artifact,
extract it, then right-click `Install-GameAtlas.ps1` › *Run with PowerShell*. It trusts the build's
throwaway test certificate, then installs the `.msix`. It asks for admin rights once.

Installing a newer test build over an older one is an in-place update: settings, chosen artwork and the saved
library stay. If an older test build has the same version number, the script replaces it and copies its data over.

A test build can't be installed over the Microsoft Store version (they're signed differently; error `0x80073CFB`).
The script offers to remove the Store version first, which resets Game Atlas's settings on that PC. If the script
won't run at all, use *Settings › Privacy & security › For developers › PowerShell* to allow local scripts, or run
`powershell -ExecutionPolicy Bypass -File .\Install-GameAtlas.ps1` from the extracted folder.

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
  FrameGen/             Lossless Scaling: locating it, the Settings.xml reader, schema gate and transactional
                        writer, per-game profiles, the start task, game exe lookup, anti-cheat detection
  Parsing/              Valve VDF parser, MSIX package family name calculation
  Services/             LibraryService, SettingsStore, GameLauncher
src/GameAtlas.App/         WinUI 3 app (MSIX)
  Views/                HomeView (carousel), LibraryView (grid), SettingsView, GameOptionsView,
                        ArtPickerView (SteamGridDB)
  Controls/             GameTile, HintsBar, Backdrop, OptionsList, Drawer
  Services/             InputRouter (gamepad + keyboard), ImageLoader, SoundService, ApiKeyVault,
                        DisplayInfo, SystemIntegration, DeviceControls (volume, brightness, radios, power)
  Package.appxmanifest  identity, gamingApp extension, startup task, capabilities
tests/GameAtlas.Core.Tests xUnit tests (temp folders shaped like real store installs)
scripts/                Install-GameAtlas.ps1 for CI test builds, generate-sounds.py
```

Keyboard (#292): arrows/WASD to move, Enter or Space = A, Esc or Backspace = B, F = X (Game options), Ctrl+F or / =
Y (Search), Q/E = LB/RB, Z/C = LT/RT, `` ` `` = View (held: opens the notification on screen), Ctrl+, = Settings, Page Up/Down scroll. X, Y and
Tab do nothing. Esc closes an open drawer. Mouse: hovering moves the focus, left click = A, right-click a game = Game
options, the back button = B, the wheel scrolls. The hints show keycaps while the keyboard or mouse is in use and the
controller's buttons otherwise (#293).

UI sounds are generated by `scripts/generate-sounds.py` (standard library only); run it again after changing them.

## Roadmap ideas

- Owned-but-not-installed games through store accounts (Steam Web API, Epic/GOG sign-in).
- A quick-access overlay (TDP, brightness, volume).
