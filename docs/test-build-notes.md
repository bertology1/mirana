# What's in this build

**First check:** on Home, press **View** to open the Device drawer. The version at the bottom must be **0.8.x.0**,
the same as the installer's last lines ("Installed GameAtlas 0.8.x.0"). If it still says 0.7, the install didn't
take: run `Install-GameAtlas.ps1` again from this folder and read its last lines. This build installs over the last
one and keeps your settings.

## New in 0.8

### Duotone backdrop (#121)
- **Home:** the art behind your games is now in **two colours taken from the game itself**: its shadows in a very
  dark shade, its highlights in its most vivid colour (e.g. a red game goes deep maroon to orange). Move along the
  row: each game has its own pair and the change **cross-fades** (about a third of a second). The pan and the dark
  fade behind the text are unchanged; the logo and text stay easy to read.
- A mostly black-and-white game's art shows in **ink and teal** (the Atlas pair) instead.
- **Settings › Appearance › Backdrop style** (RB to Appearance, the second row): left/right picks **Game duotone**
  (default), **Atlas duotone** (every game ink → teal), **Duotone + grain** (a still, fine film grain; it doesn't
  move with the art) or **Original art** (full colour, as before). Press **B** twice to see it on Home.
- **Not visible:** each game's duotone is made once and kept, so coming back to a game shows it at once.

### Game options drawer shows the game's art (#118)
- On Home or in the Library, press **Menu** (☰) on a game: the drawer on the right is wider and opens with the
  game's **artwork** across the top (280 px), the **logo** (or the title in big capitals), **GAME OPTIONS** in the
  top left, and the store logo with **hours played** at the bottom. The art fades into the drawer, no hard edge.
  The hints at the bottom are **A Select** and **B Back**.
- Press **X** on a game (Launch options), and come back mid-game (Now playing): the same art header.
- In Launch options choose **Lossless Scaling**: the page is the same drawer with the same art and a **back arrow**
  beside "LOSSLESS SCALING". It doesn't flash or reload.
- The **Use Lossless Scaling with this game** row now reads "Matches dota2.exe · runs in the background and scales the
  game automatically" (your game's program name).
- The **Device** drawer (View) and Lossless Scaling's **Defaults for new games** have no art, as before.

### Scroll edges fade the posters themselves (#117)
- **Library** (RB), scroll down a row: the posters **fade out** as they go under the filter chips; you see the
  background through the fade. There's **no lighter band and no line** under the chips any more. The first row sits
  a little below the chips. At the very top there's no fade.
- At the bottom, the posters fade out over the last bit above the hints while there are more rows below.
- **Home:** move right along the row: the tiles fade out at the **right edge** while there are more games, and at the
  **left edge** once the row has scrolled.
- The same soft edges everywhere lists scroll (Settings, drawers, Apps, Search, Change artwork).

### Game options always open for the focused game (#119)
- **Library:** focus **Final Fantasy III** (or any game), change the filter with **Up** then left/right, then sort with
  **Y**; press **Menu**: the drawer is for the game you had focused, never a different one.
- After playing a game and coming back, **Menu** and **X** open options for the focused tile.
- **Not visible:** the highlight now follows the game by name when a list is filtered, sorted or refreshed.

### ROG Xbox Ally: Armoury Crate and Library buttons (#120)
- **Settings › Controller** (a new category, before Lossless Scaling) › **Handheld buttons**. On an ROG Xbox Ally
  you see two steps:
  1. Armoury Crate SE › Settings › Shortcuts & Key Binding › Button Actions.
  2. Armoury Crate button single press: **Ctrl+Alt+F13**; Library button single press: **Ctrl+Alt+F14**. Leave the
     long presses as they are.
- Back in Game Atlas, press the **Armoury Crate** button on that page: the last row says **Armoury Crate button works**.
- On Home or in the Library: **Armoury Crate** opens/closes the Device drawer, **Library** opens/closes the game
  drawer for the focused game. The hints then show the Armoury Crate and Library buttons instead of View and Menu.
- In a game, both buttons do what they normally do (Game Atlas only listens while it's in front).
- **View** and **Menu** keep opening the drawers on every device. On other handhelds the page just says so.
- **Please check:** whether Armoury Crate SE's Button Actions lets you pick a keyboard shortcut. If it doesn't, tell
  me; the fallback is reading the buttons directly, which can clash with Armoury Crate SE.

## Still in this build (0.7)

### Notifications (#110)
- Open **Settings** (View › All device settings › Game Atlas Settings), press **RB** until **Notifications**, go to
  **Show test notifications** and press **A**. Four notifications play **one after another**, about 5 s apart:
  1. **Library synced** with the Steam logo in the circle.
  2. **Turn on Lossless Scaling's frame generation…** on an **amber** circle.
  3. **Couldn't reach SteamGridDB…** on a **red** circle (long text ends in "…").
  4. A **gold** star with a ring that pulses once, a short chime, and a second line "For You · Hold View to open".
- Each one: a round icon **pops** in, **stretches** into a pill, the text slides in; then the text fades, it
  **folds back** into the circle and shrinks away. It never takes focus: keep moving with the D-pad while it shows.
- While no. 4 is on screen, **hold View** (about half a second): For You opens. A quick press of View still opens the
  Device drawer.
- After it has gone, press **B** twice to go back to Home and press **View**: the top row of the Device drawer is that notification ("Latest notification",
  **Open**). **A** opens For You.
- **Position:** left/right changes it (bottom centre by default; bottom left/right, top left/centre/right). Run the
  test again: the toasts show there, always above the button hints.
- **Chime for big moments** off: no sound with no. 4.
- **Reduce motion** on (Settings › Appearance): toasts only fade in and out.
- **Not visible here:** while a game is in front, notifications wait and play when you come back (except the Lossless
  Scaling one, below). The same toasts replace every old one, e.g. after a library sync.

### Soft edges on scrolling lists (#108)
- **Library** (RB): scroll down a few rows. The posters fade out under the filter chips instead of being cut by a
  hard line, and fade out above the button hints while there are more rows below. At the very top there's no top
  fade; at the very bottom no bottom fade. The fades come and go smoothly.
- The focused poster is never under a fade.
- The same in **Apps**, **Change artwork**, **Settings** (right pane and Accounts), every **drawer** and **Game
  options** (when the list is longer than the screen), **Search**, **About this game** and **For You › Your games**.

### No more blank tiles (#109)
- **RB** for the Library, filter **GOG**: **Broken Poster Test** (a demo game whose poster doesn't exist) shows its
  title on a colour tile, never an empty one. On your own library: any game whose art fails to load shows its title;
  there's no flash of a broken image.

### Lossless Scaling stays out of sight (#111)
You need Lossless Scaling installed and turned on for at least one game (X › Lossless Scaling).
- Start Game Atlas: **you don't see Lossless Scaling's window**. It's in the tray (the ^ by the clock).
- Press **Play** on a game that uses it: LS isn't closed and restarted any more, its window doesn't pop up, and the
  game scales on its own after the Scaling delay.
- If LS's window ever appears, Game Atlas hides it within a second and puts the game back in front.
- Change a game's Lossless Scaling settings while **no game** is running: they're saved to LS straight away. While a
  game is running: "Lossless Scaling changes apply the next time you play".
- **Not visible:** LS's MinimizeToTray/CloseToTray are switched on in its settings (only while LS is closed; a backup
  of your Settings.xml is kept as `Settings.xml.gameatlas-backup`).

### Turn Lossless Scaling on or off while playing (#112)
- In a game (borderless or windowed), **hold View and press RB**. The game stays in front; a toast at the bottom of the
  screen says **Lossless Scaling on** (or **off**). Do it again to switch back.
- **Settings › Lossless Scaling › Turn on or off while playing:** left/right changes the buttons (View + RB, View + LB,
  View + Y, LB + RB + Y, or Off). The line under it shows LS's own shortcut (Ctrl+Alt+S unless you changed it in LS).
- Press the Home/vendor button to come back while the game runs: **Game options opens on Now playing**: Resume game,
  Lossless Scaling (On/Off, **A** switches it and takes you back to the game), Lossless Scaling settings ("Changes
  apply the next time you play") and Close game.
- If it can't: exclusive fullscreen → "Set the game to borderless or windowed"; a game running as administrator, or
  no game window in front, each say so.
- **Screenshots only (demo):** Settings › Lossless Scaling has two demo-only rows, *Preview: back in the middle of a
  game* and *Preview: the in-game toast*. You won't see them on your handheld.

## Known limits
- Fit badges and community results (other players' tuning) need an online service that doesn't exist yet.
- Game Atlas can't set the power limit or frame cap itself: Windows has no way to do it without a driver. It sets
  Windows' power mode and tells you where to set the rest.
- No per-game in-game settings guides yet ("No settings guide for this game yet").
- Endings and chapters still need the curated game list, which ships empty.
- Home row and filter chips don't fade at their edges yet (#108).
- The in-game toggle needs a borderless or windowed game; it can't work with exclusive fullscreen or a game running as
  administrator (Windows doesn't let one app press keys for another one running as administrator).
