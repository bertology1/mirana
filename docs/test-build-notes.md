# What's in this build

**First check:** press **View** to open the Device drawer. The version shown there must be **0.7.x.0**, the same as
the installer's last lines ("Installed GameAtlas 0.7.x.0"). If it still says 0.6, the install didn't take: run
`Install-GameAtlas.ps1` again from this folder and read its last lines. This build installs over the last one and
keeps your settings.

## New in 0.7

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
- **Not done yet:** the Home row and the filter chip rows (they aren't scrolling lists).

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

## Still in this build (0.6)

## Library posters (#92)
- Press **RB** for the Library. Installed games show their store poster, not a tile with the title written on it.
  Only games with no poster anywhere fall back to the title.

### Room around the focused tile (#93, #94)
- **Library:** posters are 224 px wide with 40 px between columns and 48 px between rows. The focused poster grows a
  little (1.04×), gets a 3 px white ring and a soft glow; nothing next to it is covered and the glow isn't cut off.
- **Change artwork** (X › Change artwork) uses the same spacing and focus.
- **Home:** the row has 32 px gaps. The focused tile grows a little and the tiles either side move 16 px out of the
  way, smoothly. The glow is never cut off at the top or bottom.

### Home details (#95)
- Under the row: logo (or the title in large type), one line of facts, tags, and up to 4 lines of description.
  There are **no** Play / Game options / Change artwork buttons any more: **A** plays, **X** opens Game options.
- For a game that isn't installed, the hint bar says **A Install**.

### Apps tiles (#96)
- Press **RB** twice. Each app is a 224 px tile with the app's own icon on a round-cornered plate in the middle, and
  its name underneath (bold and brighter when focused; long names end in "…").
- Store apps show the store's logo before the name. There are no text tags.
- The last tile is **Add app**, the same size, with "Add app" under it.

### For You (#76–#82)
Press **RB** three times. The tab is now called **For You**. **LT/RT** switch between **Highlights**, **Your games**,
**Your handheld** and **Expedition**.
- **Highlights › You might like:** real portrait posters (from SteamGridDB, the same source as Library art; fixed:
  they were cropped landscape screenshots that didn't fill their space). The white focus ring hugs the poster.
  Coming soon uses the same posters. They load the first time you open For You, then come from the cache. Posters with a one-line reason each ("Because you played …"). **X** = Not for
  me (it disappears and similar games are less likely), **Y** = Why this? (what it was matched on), **A** opens the
  game's store page in the browser. It needs at least 3 games with some play time; with fewer it asks you to play or
  favourite a few first.
- **Coming soon for you:** upcoming games from series and studios you play, with a date or a season. **X** sets or
  clears a release-day reminder; on the day, Game Atlas tells you when you open it.
- The cards below use "you" sentences (e.g. "Your go-to game").
- **Your handheld:** the drain table shows the profile you played with (e.g. "18 W · FSR on") once you've saved a
  Tuning profile; until then it shows Windows' power mode.
- **Settings › For You:** content-rating limit for suggestions, forget Not for me, clear reminders, the frame-rate
  logging switch, and where each number comes from (Data sources).
- Suggestions need game details from RAWG.io; without a RAWG key in this build or in Settings it says so.

### Font style (#82)
- **Settings › Appearance › Font style** (it moved from Home screen). With **Arcade** or **CRT Terminal**, titles are
  in capitals. Set it back to **Atlas** when you're done.

### Game Tuning (#97, #98)
- In the Library, press **X** on a game, then **Tuning** (below About this game). The screen is "Find the sweet spot":
  frame rate by power limit (bar = average fps, dark line = 1% low), the recommended limit, average · 1% low, the
  battery estimate, and how it compares with the profile you use now.
- **LB/RB** change the goal: Longest battery, Balanced, Best performance. The recommendation and the setup change.
- **A** (Apply) saves the profile for this game (on battery and plugged in are kept apart), sets Windows' power mode
  to match, and shows where to set the power limit and frame cap in your handheld's app (Armoury Crate SE, Legion
  Space or MSI Center M). **A** there opens that app; **B** closes it.
- **Y** shows the same guide at any time. **X** starts the game for a 10-minute auto-test.
- **It starts empty.** Frame rates are logged while a game you started from Game Atlas is in front. Windows only
  allows this for administrators and members of the **Performance Log Users** group; Settings › For You › Frame-rate
  logging says whether you can. Game Atlas does not change this for you.
- **Not visible:** the logging itself (once a second, only while the game is in front). To check it doesn't cost
  battery: play the same game for 20 minutes with Frame-rate logging on and 20 with it off, and compare the drain in
  For You › Your handheld.

### Motion (#99–#101)
- Each screen eases in **once per session**: Home tiles slide in, the details rise; Library posters rise row by row;
  Apps plates settle; For You numbers count up and bars grow. The whole entrance is under 0.6 s.
- Press any button during it: it jumps to the end and the press still works.
- Turn on **Settings › Accessibility › Reduce motion** (or battery saver): screens just fade in quickly.
- Changing the Library filter crossfades; posters fade in as they load.

## Known limits
- Fit badges and community results (other players' tuning) need an online service that doesn't exist yet.
- Game Atlas can't set the power limit or frame cap itself: Windows has no way to do it without a driver. It sets
  Windows' power mode and tells you where to set the rest.
- No per-game in-game settings guides yet ("No settings guide for this game yet").
- Endings and chapters still need the curated game list, which ships empty.
- Home row and filter chips don't fade at their edges yet (#108).
- The in-game toggle needs a borderless or windowed game; it can't work with exclusive fullscreen or a game running as
  administrator (Windows doesn't let one app press keys for another one running as administrator).
