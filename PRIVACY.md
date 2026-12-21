# Game Atlas privacy policy

*Last updated: 9 December 2026*

Game Atlas is a game launcher that runs entirely on your device.

## What Game Atlas reads

To build your library, Game Atlas reads the install information that Steam, Epic Games, GOG and the Xbox app
already keep on your PC: their registry entries, library folders and install manifests. It reads only what is
needed to list your installed games, show their artwork and launch them.

**Games you own but haven't installed.** Unless you turn it off in *Settings › Accounts*, Game Atlas also lists
games you own in Steam and GOG. It reads them from those apps' own files on your PC, never from the internet:

- **Steam:** the account signed in to the Steam app (`config\loginusers.vdf`), the app IDs in Steam's library cache
  (`appcache\librarycache`) and your local config (`userdata\<id>\config\localconfig.vdf`), and those games'
  names from Steam's app cache (`appcache\appinfo.vdf`).
- **GOG:** GOG Galaxy's local library database (`%ProgramData%\GOG.com\Galaxy\storage\galaxy-2.0.db`), opened
  read-only.

Game Atlas never asks for a store password and doesn't sign in to any store; it has no store tokens to store.
Turning a store's owned games off removes them from the list at the next sync. Installing hands off to the store's
own app (`steam://install/<appid>`, or the game's page in GOG Galaxy).

If Lossless Scaling is installed and you turn it on for a game, Game Atlas reads and edits Lossless Scaling's
settings file (`%LocalAppData%\Lossless Scaling\Settings.xml`) on your PC to add that game's profile. It keeps a
backup of the original file next to it and only changes profiles it created.

## What Game Atlas stores

Your game list, the time you last played each game, your settings, downloaded artwork and a
copy of your chosen profile picture are saved in Game Atlas's own app data folder on your device. Uninstalling
Game Atlas removes them. If you enter your own SteamGridDB API key, it is stored encrypted in Windows'
Credential Locker for your user account.

When you agree to the [Beta Terms](BETA-TERMS.md) on first launch, Game Atlas saves which version you agreed to, when,
and the Game Atlas version, in its settings on your device, so it doesn't ask again. It isn't sent anywhere.

For your profile picture and play time, Game Atlas reads your Windows account picture, and Steam's files on your PC
(`config\loginusers.vdf` for the signed-in Steam account, its saved avatar, and your per-game play time from
`userdata\<id>\config\localconfig.vdf`). These stay on your PC.

## What Game Atlas sends

Nothing about you. Game Atlas has no account, no analytics, no ads and no tracking, and it does not send your
library or any personal information anywhere. The one thing it can send, only if you say yes, is a crash report
(below).

The only network requests it makes are:

- **Artwork:** for Steam games without local artwork, it downloads the game's public artwork from Steam's image
  servers (`shared.steamstatic.com`), using the game's public Steam app ID.
- **Wikipedia synopsis:** to show a short synopsis of a game's story on Home, Game Atlas asks Wikipedia
  (`en.wikipedia.org`) and Wikidata (`www.wikidata.org`) about the game, once per game. These requests contain only
  the game's title and Game Atlas's version and support address; the answer is kept on your handheld. A description
  you write yourself stays on your handheld.
- **Game descriptions from Steam and IGDB:** for a Steam game, Game Atlas first reads the short description on its
  public Steam store page (`store.steampowered.com`, with the game's public Steam app ID). It also asks the Game Atlas
  metadata service, a small service run for Game Atlas on Cloudflare Workers, for the game's description and genre from
  IGDB (`igdb.com`); that request contains only the game's public Steam app ID, or else its title, and Game Atlas's
  version and support address. The service keeps a shared copy of each game's public details so IGDB is asked less
  often; it keeps nothing about you. Game Atlas never contacts IGDB or Twitch itself. The answer is kept on your handheld.
- **SteamGridDB artwork:** to fill in missing artwork, and when you browse artwork for a game, Game Atlas asks
  SteamGridDB (`steamgriddb.com`) for images. These requests contain only the game's title or its public Steam
  app ID, plus Game Atlas's API key, and it downloads the chosen images from SteamGridDB's image servers. You can
  turn automatic fill-in off in *Settings › Artwork*.
- **Steam profile picture:** only if you choose Steam as your profile picture and Steam hasn't saved your avatar on
  this PC, Game Atlas downloads your public Steam profile (`steamcommunity.com/profiles/<your Steam ID>?xml=1`) to
  get the picture's address, then the picture itself.
- **Updates:** when updates are checked (by you, or at most once a day while Game Atlas is open), Windows asks the
  Microsoft Store and Windows Update whether new versions exist. Test builds (installed with Install-GameAtlas.ps1,
  not from the Store) also read the public list of test builds on GitHub (`api.github.com`) and download a newer one
  from GitHub when you choose Update; no account or token is used. Game Atlas reads which graphics card and device
  model you have from Windows to suggest the right driver tools; this isn't sent anywhere.

- **Crash reports (only with your consent):** the first time you open Game Atlas, it asks whether to send crash
  reports automatically; the box is unticked, and nothing is sent unless you tick it. You can change this at any time
  in *Settings › System › Crash reports* (*Ask*, *Always send* or *Never*). With *Ask*, after a crash Game Atlas asks
  the next time it starts, and Y on that prompt shows exactly what would be sent. A report contains the error and where in Game Atlas it happened, Windows' own record of the crash
  (error code and module), the last screens and buttons used (no titles or names), Game Atlas's version, the Windows
  build, the device model, the display scale, how many games you have and which stores are on. Before it is shown
  or sent, it is cleaned of your Windows user and PC name, store account and profile names, game titles, folder
  paths, e-mail addresses, Steam IDs and keys. Reports go to Sentry (`sentry.io`), which stores them for us so we can
  fix the crash. The details also stay in `crash.txt` in Game Atlas's app data folder on your PC. Windows itself may
  also share crash data with Microsoft (and through it with us, as Partner Center health reports) according to
  your Windows diagnostic data settings.

These services have their own privacy policies (Valve, SteamGridDB, the Wikimedia Foundation, IGDB and Twitch, Cloudflare, Sentry and Microsoft).

## Children

Game Atlas collects no personal information from anyone, including children.

## Changes and contact

Changes to this policy will be published on this page. Questions: open an issue at
https://github.com/bertology1/mirana/issues.
