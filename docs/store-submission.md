# Store submission kit

Copy-paste text for Partner Center.

## Properties

The package display name is **GameAtlas**, matching the reserved product name used on the listing.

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

## What's new in this version (0.6.0)

Paste into the submission's *What's new in this version* field:

• For You: games you might like, each with a one-line reason, worked out on your handheld. Not for me and Why this? on every suggestion.
• Coming soon for you: upcoming games from series and studios you play, with release-day reminders.
• Game Tuning: frame rate by power limit for each game, the sweet spot for battery, balance or performance, and where to set it.
• Installed games show their store poster in the Library; focused tiles have more room and a soft glow.
• Apps show their own icons on larger tiles, with the name underneath.
• Screens ease in once when you open them (turned off by Reduce motion and battery saver).
• Font style moved to Settings › Appearance; Arcade and CRT titles are in capitals.

## Restricted capabilities: text for Submission options

Partner Center truncates long justifications, so paste this short version (about 480 characters) into the box:

```
runFullTrust: Game Atlas is a WinUI 3 desktop game launcher. It needs full trust to read the install records of Steam, Epic, GOG and the Xbox app, and to launch games through those stores. It collects no personal data.

unvirtualizedResources: Game Atlas can set up Lossless Scaling per game. That app keeps its profiles in %LocalAppData%\Lossless Scaling\Settings.xml, so Game Atlas must edit that one file in place. Only that folder is unvirtualized; the file is backed up first.
```

Longer explanations, for certification questions:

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
