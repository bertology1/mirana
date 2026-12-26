# Game Atlas privacy policy

*Last updated: 26 December 2026*

Game Atlas is a game launcher that runs entirely on your device. There are two versions: the app for Windows, which the
next three sections are about, and the plugin for SteamOS, which has [a section of its own](#game-atlas-for-steamos).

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

## Game Atlas for SteamOS

The SteamOS version is a plugin for Decky Loader that runs inside Steam. It has no account, no analytics, no ads, no
tracking and no crash reporting. It never asks for a password, and doesn't use your Steam sign-in for its own requests.

### What it reads and keeps on your device

- **From Steam on your device:** your game library, with play times, achievements, artwork, collections and what is
  downloading; your profile picture; your Steam account number; and the country Steam has for your connection, for prices.
- **Play sessions:** when you played which game on this device and for how long, for the last 60 days.
- **Power and battery:** while a game runs on battery, how much power the whole device draws, every 30 seconds. Totals per
  game and day are kept for 30 days. It also reads the battery's health and charge cycles, and the free space on the
  internal storage and SD card.
- **Your choices:** the settings, and the games you marked "Not for me".
- **Copies, so pages show at once and offline:** game descriptions, logos and store artwork (at most about 100 MB), game
  updates, prices, charts, the sale dates, and what on your wishlist is on sale.

All of it stays on this device, in Steam's own storage and in Decky's settings folder. Suggestions are worked out on the
device; your play times and what you like aren't sent anywhere. If you remove the plugin, it stops reading and
connecting. What it kept may stay behind in those two places on your device.

### What it connects to

Like every internet connection, these show your IP address to the service that answers. The plugin makes them itself, but
not while a game runs, unless you check for updates yourself:

- **Steam's public web API** (`api.steampowered.com`), without a key or your sign-in:
  - your public wishlist, asked by your Steam account number, and then the prices of the games on it, by their app IDs;
  - Steam's charts and popular games, which are the same for everyone. These and the prices are asked for your country;
  - the latest update of a game you select on Home in the Stage Left layout, by its app ID.
- **Steam's store** (`store.steampowered.com`): the public announcement of a sale that is on, for its picture.
- **Steam's image servers** (`shared.akamai.steamstatic.com`, `clan.akamai.steamstatic.com` and the same on
  `fastly.steamstatic.com`): the pictures of games and sales. Steam itself may also load artwork, or your profile picture,
  that Game Atlas shows.
- **GitHub** (`github.com`, and `api.github.com` if that doesn't answer): the list of Game Atlas builds, at most once a day by itself or when
  you check for updates, and a public list of Steam's sale dates. Nothing about you or your games is in these requests.
  When you choose to update, Decky Loader downloads the new version from GitHub.

Links you open, such as a store page, your Steam profile or this policy, open in Steam's own browser, and those sites'
own policies apply. So do Decky Loader's and Steam's for what they do themselves.

## Children

Game Atlas collects no personal information from anyone, including children.

## Changes and contact

Changes to this policy will be published on this page. Questions: open an issue at
https://github.com/bertology1/mirana/issues.
