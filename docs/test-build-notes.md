# What's in this build

**First check:** on Home, press **View** to open the Device drawer. The version at the bottom must be **0.21.x.0** (the number in the message with the test link),
the same as the installer's last lines ("Installed Game Atlas 0.21.x.0"). If it still says 0.20, the install didn't
take: run `Install-GameAtlas.ps1` again from this folder and read its last lines. This build installs over the last
one and keeps your settings.

**Windows asks for a new permission** while installing or on first start: Game Atlas can now find and remove
Microsoft Store / Game Pass games (#264). Nothing is removed unless you hold A on Uninstall.

## New in 0.21: Home's bottom edge, the activity picture, and a regrouped Game options

### G. Game options: Play first, sections, and icons over the art (#279)
- **Check:** on Home press **X** on an installed game. The first row is a purple **Play** button, slightly larger,
  with "Last played …" (or "Not played yet") under it. Below it, under headings: **Game improvements** (Frame
  generation, Tuning), **Library** (Hide from Home with On/Off, Move to Apps, Wrong game?) and **Manage** (Check for
  updates, Uninstall). There is no "About this game", "Change artwork", "Reset artwork" or "Favourite" row any more.
- **Check the icons:** top right, over the art, are a **heart** (Favourite) and a **pencil** (Change artwork), plus
  a **reset** icon if you changed this game's art before. From Play press **Up**: the white ring moves to the heart and
  its name shows under the icons. **Left/Right** move between them, **A** uses one, **Down** goes back to Play. The
  list has no ring while you are on the icons.
- **Check Y:** **Y** anywhere on the main page favourites or un-favourites the game: a toast says so and the heart
  fills (purple) or empties. The bottom bar shows **▲ Art & favourite · Y Favourite · B Close · A Select**.
- **Check the other states:** a game that isn't installed shows **Install** as the purple button, then Wrong game?
  and Move to Apps. While a game is running, its Game options show **Resume** (purple), Close game, then the
  improvements, and no icons.
- **Check B:** B on the icons or on the list closes Game options, as before.

### H. The bottom bar shows the game's own picture for downloads and installs (#276)
- **Check:** start an install or update (Steam is easiest). The bottom bar shows the **game's icon** (or a crop of its
  art) where the plain icon was, with a small round **badge** at its corner showing what's happening (download,
  install, update) and a soft shadow. A game with no art shows its store's logo on a dark tile. With two
  things going on at once, a second, faded picture peeks out behind the first.
- **Check a problem:** if a download stops with an error, the badge turns **amber** with a warning sign and the title
  is amber.
- A game Game Atlas doesn't know (not in the library), and library syncs, keep the plain icon, as before.

### I. Home's bottom edge: one soft fade, and drifting smoke (#277, #278)
- **Check:** on Home, look at the bottom of the screen behind the button hints. The art darkens smoothly into the
  bottom bar, with no visible band or second darker strip where the bar starts. The hints stay easy to read on
  bright art too.
- **Check the smoke:** with the device **plugged in**, watch the bottom of Home for half a minute: a faint smoke
  slowly drifts sideways over the fade. It's subtle on purpose.
- **Check it stops:** unplug the device (or turn on Energy saver, or Settings › Accessibility › Reduce motion): the
  smoke stays but no longer moves. It also stops on other pages, while a game is running and when Home is idle.
- **Check the setting:** Settings › Appearance › **Bottom shadow**: **Smoke** (default) or **Smooth** (the fade
  without smoke). With Backdrop Off there is no fade or smoke.
- **Not visible:** the fade is now drawn into the art itself under its film grain, so it matches the grain; when the
  art can't reach the bottom edge (some very wide art), a plain fade is drawn instead.

## Fixes in this build (the bugs reported on 0.20)

### A. No Menu on Home, Library or Apps (#270)
- **Check:** on Home the bottom bar shows **Y Search · X Game options · A Play**, with no Menu. Same in the Library
  (no Menu) and on the Apps tab.
- **Check:** press **Menu** on Home and in the Library: nothing opens. **X** opens Game options, which has everything the
  old drawer had (Play, Wrong game?, and the art and favourite icons over the art, see G).
- **Touch:** swiping in from the right edge on Home opens Game options for the highlighted game.

### B. Steam is left running after an uninstall (#271)
- **Check:** with Steam open, Uninstall a Steam game. The dialog's buttons are **Cancel**, **Uninstall** (hold A) and
  **Use the store's dialog**; the text says the store restarts and stays open. Hold A on Uninstall: the bottom bar says
  "Closing the store", the game is removed, then Steam starts again in the background (its tray icon comes back,
  no window over Game Atlas). Open Steam: the game shows as not installed.

### C. No thick shadow beside the right-most tile on Home (#272)
- **Check:** on Home, move through the row from the first game to the last. The tile at the right screen edge fades
  softly with a normal soft shadow, never a thick black band. Check at the start, the middle and the end of the row.

### D. The splash keeps the art's drop shadow (#273)
- **Check:** press **A** on a game on Home. The art flies to the splash card with a soft drop shadow under it, like on
  Home but bigger. Also from the Library.

### E. Install progress (#274)
- **Check:** start a Steam install from Game Atlas (or in Steam). The bottom bar says **"Installing <Game>"** with
  "Downloading" until Steam reports a count, then the percent and the bar grow. It should never sit at "0%" all along.
- **Not visible:** log.txt records Steam's own counts whenever they change ("Activity: Steam <id> Installing: …
  downloaded, … staged"). If the bar still doesn't move, please send log.txt: it shows which numbers Steam writes.

### F. The app is called "Game Atlas" everywhere in Windows
- **Check:** after installing, the installer's last line says "Installed Game Atlas …". Open Start: the app is listed as
  **Game Atlas** (with a space), not "GameAtlas". Same in Settings › Apps › Installed apps, in Settings › Apps ›
  Startup, and in Settings › Gaming › Full screen experience › Home app.
- **Not visible:** the package ID, the data folder and the process names stay "GameAtlas", so your settings, library
  and Lossless Scaling profiles carry over.

## New in 0.20: uninstall inside Game Atlas, with hold A to confirm, and a crash reports test

Don't uninstall Game Atlas itself: that deletes its settings and library. Use a small game you can download again
for the uninstall checks.

### 1. The uninstall dialog: hold A (#267)
- **Check:** on an installed game press **X** (Game options) › Manage › **Uninstall**. A dialog opens over the
  screen: the store's **logo** beside **"Uninstall <Game>?"** (no store name anywhere), **"Frees …"** with the size,
  and "Saves in the cloud stay. Saves stored only in the game's folder will be deleted."
- **Check focus:** the white ring starts on **Cancel**. **A** on Cancel closes it; **B** closes it from anywhere.
- **Check the hold:** **Right** to **Uninstall** (red). Press **A** once and let go: the button starts to fill and
  empties again; nothing happens. **Hold A** for about a second: the fill reaches the end and the uninstall starts.
  Moving **Left** while holding stops it.
- **Check after:** the bottom bar shows **"Uninstalling <Game>…"** with progress, then a toast with the store's logo
  says "<Game> was uninstalled". The tile becomes not installed and leaves Home's installed shelves; its artwork and
  play time stay in the Library.
- **Not visible:** log.txt lists what was removed ("Uninstall: <Game>: removed N files (… GB) …"). Game Atlas only
  deletes inside the store's own library folder; a folder outside it, a drive root, your user folder, Program Files,
  Windows or Game Atlas's own folders, or anything reached through a link, is refused and nothing is deleted.

### 2. Xbox / Game Pass games uninstall without Windows Settings (#264, fix #263)
- **Before (0.19):** Uninstall on an Xbox game opened Windows Settings on **Game Atlas's own page**, where Uninstall
  would have removed Game Atlas.
- **Check:** Uninstall on a Game Pass game, hold A. No Settings page and no store window open; the bottom bar shows
  the progress and the game is removed. Windows' Installed apps no longer lists it.
- **Check the safety:** if Game Atlas can't find the game's own package, it says "Couldn't find this game in Windows'
  apps" and opens nothing. It never opens Game Atlas's own page.
- **If Windows refuses** (the game is running, or a policy): the reason shows, then "Uninstall <Game> in the store?"
  › **Open the store** opens the game's own page in Windows Settings (never Game Atlas's).

### 3. Steam games uninstall without Steam's touch-only dialog (#265)
- **Check with Steam closed:** fully exit Steam (tray icon › Exit). Uninstall a Steam game, hold A. The files go,
  the tile shows not installed. Open Steam: the game shows as **not installed**, with no "verify files" or repair
  prompt (please check this one in particular).
- **Check with Steam open:** see B above: **Uninstall** (hold A) closes Steam, removes the game and starts Steam again.
  Everything with the controller only.
- **Use the store's dialog:** **A** opens Steam's own uninstall dialog, as in 0.19.
- **Not visible:** the game's workshop content (steamapps\workshop\content\<id>) goes too.

### 4. GOG games uninstall with their own uninstaller (#266)
- **Check:** Uninstall a GOG game, hold A. No installer window shows (Windows may ask for permission if the game is
  in Program Files). The bottom bar says "The game's uninstaller is running"; when it's done the tile shows not
  installed and a toast says so.
- **Check the fallback:** a GOG game without an uninstaller in its folder opens GOG Galaxy's page for the game with a
  toast "This game has no uninstaller: finish in the store".

### 5. Crash reports are asked on the first-run screen
- **To see it:** the screen shows only before you've agreed to the Beta Terms. On a device that already agreed, it
  won't show again: uninstalling Game Atlas resets it but also deletes its settings and library, so only do that on
  a test device.
- **Check:** under **"I agree to the Beta Terms and Privacy Policy"** there is a second box, **"Send crash reports
  automatically"**, unticked, with "No names, accounts, game titles, folders or keys. You can change this in
  Settings."
- **Check the controller:** from "I agree", **Down** moves the white ring to the crash reports box and **Up** moves it
  back. **A** ticks or unticks it, and the ring stays there. **Right** goes to **Let's go** once "I agree" is ticked.
- **Check the answer is kept:** tick both boxes, **Let's go**, then Settings › System › **Crash reports** shows
  **Always send**. Leave the crash box unticked and it shows **Never**. You can still change it there.
- **Removed:** the Settings › System rows **Test crash reports** and **Close with a test crash** are gone (Sentry
  received the test reports, so they're no longer needed).
- **Not visible:** each CI build still sends one test event to Sentry and prints whether it was accepted.

## Earlier in 0.19: the Beta Terms, agreed once on first launch

No permission prompt. Don't uninstall Game Atlas: that deletes its settings and library.

#### 1. Welcome to the Game Atlas beta (#261)
- **Check:** open Game Atlas after installing. Before Home, a full screen says **"Welcome to the Game Atlas beta"**,
  with four cards (It's still in beta, Works with your other apps, Their rules still apply, You're in control of
  your data), each with a large faint icon in its corner. You see it once because you haven't agreed yet; a new
  install sees it the same way.
- **Check the box comes first:** the white ring is on **"I agree to the Beta Terms and Privacy Policy"**, unticked.
  **Let's go** is grey. **Right** doesn't reach it.
- **Check A:** **A** ticks the box (purple, ✓) and moves the ring to **Let's go**, now purple. **Left**, **A**
  unticks it and Let's go is grey again.
- **Check Y:** **Y** opens the full Beta Terms. **Down/Up** scroll, **LB/RB** a page at a time. A QR code on the right
  opens the terms on your phone (scan it with the camera). **B** comes back with the ring on the box.
- **Check B:** **B** on the screen closes Game Atlas without agreeing. Open it again: the screen is back.
- **Check Let's go:** tick the box, **A** on Let's go: Home opens. Nothing else (Game options, drawers, Settings)
  opens before that, and the in-game controls card or a crash report prompt only shows after it.
- **Check it stays agreed:** close and reopen Game Atlas, restart the device, sleep and wake it: the screen never
  shows again. It won't show after the next update either.
- **Touch:** tapping the box, Let's go, Y Read the terms and B Quit works; tapping **Beta Terms** or **Privacy
  Policy** opens them in the browser (without ticking the box).
- **Not visible:** settings.json now has TermsAcceptedVersion "beta-1.0", the time you agreed (UTC) and the Game
  Atlas version; log.txt notes "Terms: Agreed to beta-1.0".

