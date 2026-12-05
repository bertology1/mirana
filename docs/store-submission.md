# Store submission kit

Copy-paste text for Partner Center.

## Properties

- **Category:** Utilities & tools (subcategory: none). Games & entertainment is also accepted, but certification
  then tests it as a game.
- **Privacy policy URL:** https://github.com/bertology1/mirana/blob/claude/friendly-faraday-1f9y9d/PRIVACY.md
- **Support contact:** https://github.com/bertology1/mirana/issues
- **System requirements:** Gamepad (recommended), Keyboard.

## Store listing (English)

**Product name:** Game Atlas

**Short description:**
All your games, at last. A controller-first launcher for Windows handhelds.

**Description:**

Game Atlas brings every game on your PC into one clean, controller-first home screen, built for Windows
handhelds like the ROG Ally, Legion Go and MSI Claw.

• One library from Steam, Xbox / PC Game Pass, Epic Games and GOG, found automatically.
• A centred home screen: your recent games in a carousel, the selected one always in the middle.
• All Games grid with store filters and sorting.
• The selected game's artwork fills the screen, and a splash shows while a game starts.
• Missing covers filled in from SteamGridDB, or pick your own cover, background, logo and icon per game.
• Lossless Scaling set up per game from the controller, started automatically when you play.
• Subtle navigation sounds, with volume control.
• Set it as your Home app in the Xbox full screen experience on Windows 11.
• Fully navigable with a controller or keyboard.
• Native and lightweight. Game Atlas uses no CPU while you're playing.

Game Atlas launches games through their own store apps, so your saves, achievements and cloud sync keep working.
It has no account, no ads and no tracking.

**Features (one per line):**

Steam, Xbox, Epic Games and GOG games in one library
Controller-first, centred home screen
Full-screen game artwork and launch splash
Custom artwork from SteamGridDB
Per-game Lossless Scaling settings
Works as the Xbox full screen experience Home app
All Games grid with store filters
Near-zero power use while you play
No account, ads or tracking

**Search terms:** game launcher, handheld, ROG Ally, Legion Go, Steam Deck, Big Picture, Game Pass

## What's new in this version (0.3.0)

Paste into the submission's *What's new in this version* field:

• Your selected game's artwork now fills the home screen, with its logo.
• A launch screen shows the game's artwork while it starts. Press B to return to Game Atlas.
• Missing covers, backgrounds and logos are filled in from SteamGridDB. Press Y on a game to choose your own.
• Lossless Scaling support: press Y on a game to set its scaling and frame generation. Game Atlas starts Lossless
  Scaling for you when you play.
• New navigation sounds, with volume control in Settings.
• Clearer messages when a game can't start.

## Restricted capability justification (runFullTrust)

Game Atlas is a desktop game launcher built with WinUI 3 and the Windows App SDK. runFullTrust is required for
the packaged desktop (Win32) app model, and to read the install records that Steam, Epic Games, GOG and the
Xbox app keep in the registry and in their own data folders, then launch those games through their store
clients. Game Atlas reads only game install information, stores everything locally and collects no personal data.

## Restricted capability justification (unvirtualizedResources)

Game Atlas can set up Lossless Scaling (a separate app the user installs from Steam) for each game. Lossless
Scaling keeps its per-game profiles in %LocalAppData%\Lossless Scaling\Settings.xml, so Game Atlas must write that
file in place rather than to the package's virtualized copy of AppData. The manifest excludes only that one folder
from file system write virtualization. Game Atlas backs the file up before its first change and only edits profiles
it created. Nothing else is written outside the package's own data folder.

## Notes for certification

Game Atlas is a launcher for games the user already has installed. To see a populated library, install any free
game from Steam, Epic Games, GOG or the Xbox app before testing; with no stores installed the app shows an empty
library with a short explanation, which is expected.

Controls: D-pad / left stick or arrow keys to move, A / Enter to select, B / Escape to go back, Y for a game's
options, Menu / Tab for settings.

The package declares the custom capability Microsoft.appCategory.gamingHome_8wekyb3d8bbwe with the
windows.gamingApp app extension so that Windows 11 lists Game Atlas under Settings › Gaming › Full screen
experience › Home app, as handheld game launchers are expected to do. If this capability needs separate
approval for this publisher, please advise.
