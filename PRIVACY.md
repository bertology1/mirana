# Game Atlas privacy policy

*Last updated: 5 December 2026*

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

Your game list, the time you last played each game, your settings, downloaded artwork, cached game details and a
copy of your chosen profile picture are saved in Game Atlas's own app data folder on your device. Uninstalling
Game Atlas removes them. If you enter your own SteamGridDB or RAWG API key, it is stored encrypted in Windows'
Credential Locker for your user account.

For your profile picture and play time, Game Atlas reads your Windows account picture, and Steam's files on your PC
(`config\loginusers.vdf` for the signed-in Steam account, its saved avatar, and your per-game play time from
`userdata\<id>\config\localconfig.vdf`). These stay on your PC.

## What Game Atlas sends

Nothing about you. Game Atlas has no account, no analytics, no ads and no tracking, and it does not send your
library or any personal information anywhere.

The only network requests it makes are:

- **Artwork:** for Steam games without local artwork, it downloads the game's public artwork from Steam's image
  servers (`shared.steamstatic.com`), using the game's public Steam app ID.
- **SteamGridDB artwork:** to fill in missing artwork, and when you browse artwork for a game, Game Atlas asks
  SteamGridDB (`steamgriddb.com`) for images. These requests contain only the game's title or its public Steam
  app ID, plus Game Atlas's API key, and it downloads the chosen images from SteamGridDB's image servers. You can
  turn automatic fill-in off in *Settings › Artwork*.
- **Game details:** Game Atlas asks RAWG (`api.rawg.io`) for a game's description, genres, release date and
  Metacritic score. These requests contain only the game's title or RAWG's id for it, plus Game Atlas's API key.
- **Steam profile picture:** only if you choose Steam as your profile picture and Steam hasn't saved your avatar on
  this PC, Game Atlas downloads your public Steam profile (`steamcommunity.com/profiles/<your Steam ID>?xml=1`) to
  get the picture's address, then the picture itself.
- **Updates:** when updates are checked (by you, or at most once a day while Game Atlas is open), Windows asks the
  Microsoft Store and Windows Update whether new versions exist. Game Atlas reads which graphics card and device
  model you have from Windows to suggest the right driver tools; this isn't sent anywhere.

These services have their own privacy policies (Valve, SteamGridDB, RAWG and Microsoft).

## Children

Game Atlas collects no personal information from anyone, including children.

## Changes and contact

Changes to this policy will be published on this page. Questions: open an issue at
https://github.com/bertology1/mirana/issues.
