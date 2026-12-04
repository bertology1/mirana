# GameAtlas privacy policy

*Last updated: 5 December 2026*

GameAtlas is a game launcher that runs entirely on your device.

## What GameAtlas reads

To build your library, GameAtlas reads the install information that Steam, Epic Games, GOG and the Xbox app
already keep on your PC: their registry entries, library folders and install manifests. It reads only what is
needed to list your installed games, show their artwork and launch them.

If Lossless Scaling is installed and you turn it on for a game, GameAtlas reads and edits Lossless Scaling's
settings file (`%LocalAppData%\Lossless Scaling\Settings.xml`) on your PC to add that game's profile. It keeps a
backup of the original file next to it and only changes profiles it created.

## What GameAtlas stores

Your game list, the time you last played each game, your settings and downloaded artwork are saved in
GameAtlas's own app data folder on your device. Uninstalling GameAtlas removes them. If you enter your own
SteamGridDB API key, it is stored encrypted in Windows' Credential Locker for your user account.

## What GameAtlas sends

Nothing about you. GameAtlas has no account, no analytics, no ads and no tracking, and it does not send your
library or any personal information anywhere.

The only network requests it makes are:

- **Artwork:** for Steam games without local artwork, it downloads the game's public artwork from Steam's image
  servers (`shared.steamstatic.com`), using the game's public Steam app ID.
- **SteamGridDB artwork:** to fill in missing artwork, and when you browse artwork for a game, GameAtlas asks
  SteamGridDB (`steamgriddb.com`) for images. These requests contain only the game's title or its public Steam
  app ID, plus GameAtlas's API key, and it downloads the chosen images from SteamGridDB's image servers. You can
  turn automatic fill-in off in *Settings › Artwork*.
- **Updates:** when you check for updates, Windows asks the Microsoft Store whether a new version exists.

These services have their own privacy policies (Valve, SteamGridDB and Microsoft).

## Children

GameAtlas collects no personal information from anyone, including children.

## Changes and contact

Changes to this policy will be published on this page. Questions: open an issue at
https://github.com/bertology1/mirana/issues.
