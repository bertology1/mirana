# What's in this build

**First check:** on Home, press **View** to open the Device drawer. The version at the bottom must be **0.15.x.0** (the number in the message with the test link),
the same as the installer's last lines ("Installed GameAtlas 0.15.x.0"). If it still says 0.14, the install didn't
take: run `Install-GameAtlas.ps1` again from this folder and read its last lines. This build installs over the last
one and keeps your settings.

## New in 0.15: font styles that reach every screen, a focus band on Home and soft focus

No permission prompt. Don't uninstall: that deletes Game Atlas's settings and library.

### 1. Font style changes every screen (#226)
- **Before (0.14):** choosing Famicom or Bitcount saved the setting but almost all text stayed in the normal font,
  even after a restart.
- **Check (the font check for every build that touches fonts, #227):** Settings (cog) › Appearance › **Font style** ›
  **Famicom**, **A**. Then press **B** and go through **Home**, **Library**, **Apps** and **For You** (LB/RB), open
  the **Device drawer** (View) and the **Game drawer** (Menu), press **X** on a game for **Game options**, and look
  at a toast (for example change any setting). All text should be the pixel font: titles, tile names, buttons,
  switches, drawer rows, the clock and the hint bar. Store logos and the small icons stay as they are.
- Do the same with **Bitcount**, then turn on Settings › Appearance › Accessibility › **Easy-read text**: all text
  changes to Atkinson Hyperlegible Next, whatever the style.
- Close Game Atlas and start it again: the style (or Easy-read text) is still on everywhere.
- Back on **Atlas**, bold titles are bold again.
- **Not visible:** CI now runs this check on every build and fails if any text is left in the wrong font (#227).

### 2. Focus band behind the tiles and details (#224)
- **Check:** on Home, move to a game with bright art. The top of the screen, behind the tile row and the game's
  name, chips and description, is darker, fading out about halfway down; the lower right of the art stays bright
  and colourful. Move along the row: there's no visible edge to the dark part, and it doesn't move with the art's
  slow pan. Open Library or Settings: the band isn't there (those pages dim the art their own way).

### 3. Soft focus (#225)
- **Check:** Settings › Appearance › **Soft focus** › On (it's off at first). Back on Home, the art is slightly
  blurred, like a camera focused on the tiles, and the dark band at the top is a little lighter. Move along the row:
  switching games fades between pictures as smoothly as before, with no stutter. It needs a duotone backdrop style
  (with "Original art" the row is greyed out).

## Earlier in 0.14

### 0.14: the Game Bar widget looks like Microsoft's own, "Jump back in", new font styles and Easy-read text

No permission prompt. **Restart the device after installing** (Game Bar keeps widget icons until it restarts).
Don't uninstall: that deletes Game Atlas's settings and library.

### 1. Game Bar widget matches Microsoft's built-in widgets (#220)
- **Before:** the widget painted its own near-black panel, the "Open Game Atlas" button ran past the right edge, and
  it had its own A/B hint bar.
- **Check the look:** with a game running, press the Xbox button and open Game Atlas's widget next to Microsoft's
  Home or Performance widget. The panel colour is Game Bar's own grey (no darker box inside it), there is 24 px of
  space on every side, no hint bar at the bottom, and buttons (Save) are grey with rounded corners. Move with the
  D-pad: the focused row has a plain white outline and doesn't grow or glow. Nothing is cut off at either edge.
- **Check the icon:** in Game Bar's widget menu and the top bar, Game Atlas's icon is white like the others.
- **Not changed:** the "Game Atlas" title strip at the top of the widget is drawn by Game Bar itself, so it stays.

### 2. "Jump back in" when no game is running (#220)
- **Check:** with no game running, press the Xbox button and open Game Atlas's widget. Under "No game running" and
  **Open Game Atlas ↗** you see **JUMP BACK IN** and your 3 most recently played installed games, each with its art,
  title and frame generation ("Frame gen on · 2×" in teal, "Frame gen off", "Your LS profile" or "Not set up").
- Press **Down** to move onto a game and **A**: Game Atlas comes forward and starts it (splash, then the game), the
  same as its Play button. **B** still closes the widget.
- **Not visible:** `widget.log` has "Play <game id>", `broker.log` "Widget: play <title>".

### 3. Font styles: Atlas, Famicom and Bitcount (#221)
- **Check:** Settings (cog) › Appearance › **Font style**. Three cards: **Atlas** (default), **Famicom** (Japanese
  16-bit RPG look, the title also shows ステージクリア) and **Bitcount** (dot-matrix). Left/Right, then **A** to apply:
  every screen changes at once (Home, Library, Apps, For You, drawers, Settings) with no restart.
- In Famicom and Bitcount all text is the pixel font and looks crisp, not blurry. Check Settings › Appearance ›
  Text size (under Accessibility) at 100 %, 125 % and 150 %: still crisp; long game titles end with "…" rather than running over.
- Pixel Modern, Arcade and CRT Terminal are gone. If you had one of them, you're on Atlas now.

### 4. Easy-read text (#221)
- **Check:** Settings › Appearance › Accessibility › **Easy-read text** › On. All text changes to Atkinson
  Hyperlegible Next, whichever font style is chosen (try it with Bitcount). Restart Game Atlas: it's still on.
- If you had the old "Clear" style, Easy-read text is already on.

### 5. Licences (#221)
- **Check:** Settings › About › **Licences** lists Outfit, Inter, DotGothic16, Bitcount Prop Single and Atkinson
  Hyperlegible Next under the SIL Open Font License 1.1. **A** opens the licence's website.
- **Not visible:** each font's licence file is installed beside it in the app's Assets\Fonts folder.

## Earlier in 0.13

### 0.13: frame generation On/Off with the Scale hotkey, widget controls, the widget icon, film grain, in-game controls that stay as set, controller input and smaller text in the widget

No permission prompt this time. **Restart the device after installing** (Game Bar keeps widget icons until it
restarts). Don't uninstall: that deletes Game Atlas's settings and library.

### 1. Frame generation On/Off works like Lossless Scaling's Scale hotkey (#202)
- **Before:** turning frame generation off in the widget rewrote Lossless Scaling's settings and restarted it, which
  could fail while it was scaling: frame generation stayed on.
- **Now:** On/Off is the Scale hotkey, a toggle. When Game Bar closes and the game is back in front, Game Atlas presses
  your current Scale hotkey if Lossless Scaling isn't already in the state you asked for; it never presses it
  otherwise. On/Off alone doesn't restart Lossless Scaling. Other changes (Multiplier, Mode…) still restart it as before.
- **Check Off:** in a game with frame generation running, press the Xbox button, open Game Atlas's widget, move to
  **Frame generation** and press **A** (or Left): **Off**. Close Game Bar. About 2 s later Lossless Scaling stops
  scaling (its tray window's button reads **Scale**).
- **Check On:** open the widget again, **Frame generation** › **On**, close Game Bar: the toast "Frame generation starts
  in 5 seconds", then it scales.
- **Check Game options:** come back to Game Atlas mid-game (Game options opens on Now playing), go to **Frame
  generation** and switch it **Off**, then **Resume**: it stops scaling about 2 s later. **On** the same way shows the
  toast, then it scales (if the game was started with frame generation off, Game Atlas says it turns on at the next start).
- **Not visible:** `broker.log` / `log.txt` have "Hotkey (off): Stopped" (or AlreadyOff, NotInFront…).

### 2. Widget controls respond again (#203)
- **Before (0.12):** nothing in the widget could be changed.
- **Now:** the extra key handling 0.12 added no longer swallows keys. Frame generation On/Off also works when Lossless
  Scaling is a version Game Atlas hasn't tested (then only On/Off can change; the other rows are greyed).
- **Check:** in the widget, Up/Down move, Left/Right change a value, **A** toggles, **X** saves, **Y** undoes.
- **If anything doesn't respond:** send `Collect-GameAtlasLogs.ps1`'s zip. `widget.log` has a line "Key … on …" for each
  press and `broker.log` "Widget: … changed / changed nothing (why)".

### 3. Grey widget icon (#204)
- **Check:** after installing, **restart the device**, then press the Xbox button: Game Atlas's icon in Game Bar's widget
  list is grey. If it's still coloured after a restart, say so: this build's CI log confirms the grey files are in the
  package and its resource index, so the next step is how Game Bar picks the icon.

### 4. Film grain that moves with the picture, about 4 % (#205, #210)
- **Before:** the grain was a separate layer fixed to the screen at about 8 %: the art panned under it, so it looked like
  a film stuck on the glass, and it was too strong at arm's length.
- **Now:** the grain is baked into each game's backdrop picture, at about 4 % with the same ~2 px specks. It pans and
  zooms with the art, never animates or changes, and never covers tiles, logos, text, the top bar or the hint bar. It
  also hides banding in the duotone gradients.
- **Check:** on Home, rest on a game and watch the backdrop pan for a few seconds: the grain drifts with the art, and
  nothing seems to sit on top of the picture. Up close the grain is visible; at arm's length it no longer stands out.
- **Turn it off:** **Settings › Appearance › Film grain** › **Off**: the backdrop is shown again without grain, and stays
  that way after a restart. It's greyed with **Backdrop style › Original art**. The old "Duotone + grain" style is now
  Game duotone with grain on.
- **Not visible:** no extra layer, so nothing more is drawn per frame than with grain off. A game with only a poster
  (shown blurred) has no grain.

### 5. "Turn on in-game controls?" shows once (#211)
- **Before (0.13.475):** the card came back at every restart, even after it had been answered.
- **Now:** once it has been shown and left (Turn on, Not now or **B**), or In-game controls was switched in Settings, it
  never shows again until Game Atlas is uninstalled and installed afresh. The answer is also kept in a small file of its
  own, so it holds even if the settings file loses it. The Lossless Scaling setup offer works the same way.
- **Check:** if the card shows after installing this build, answer it once (it may show this one time, because the
  last build lost the answer). Close Game Atlas from the Power menu, start it again, and restart the device: no card.
  Settings › Game improvements › In-game controls still shows your answer.
- **Not visible:** `log.txt` has "In-game controls · Card not shown: already answered on …" (or "Card shown: never
  shown on this install"). If the settings file ever couldn't be read or saved, `log.txt` says so under "Settings", and
  an unreadable file is kept as `settings.json.unreadable`: send `Collect-GameAtlasLogs.ps1`'s zip if the card returns.

### 6. In-game controls stays as you set it (#214)
- **Before (0.13.484):** In-game controls was Off again after restarting the device.
- **Now:** only Game Atlas changes it. The widget's helper saves only a game's profile and the tip, read fresh from the
  file, so it can't put an older value back. Your choice is also kept on its own and restored at start if the settings
  file loses it.
- **Check:** **Settings › Game improvements › In-game controls** › **On**. Play a game, open the widget, change a value
  and press **X** to save. Restart the device, open Game Atlas: still **On**. Set it **Off**, restart: still **Off**.
- **Not visible:** `log.txt` has "In-game controls · Loaded: On" at each start, and "On (from Settings)" when you change
  it. If you see "The settings file had lost the choice; back to On", send `Collect-GameAtlasLogs.ps1`'s zip.

### 7. The widget hears every controller press (#215)
- **Now:** while Game Bar is open with Game Atlas's widget in front, the widget reads the controller itself as well as the
  keys Game Bar passes on, and a press seen both ways counts once. The left stick works like the D-pad.
- **Check:** in a game, press the Xbox button and select Game Atlas's widget. Without touching the screen: Up/Down move
  between rows, Left/Right change **Multiplier** one step per press (press it 10 times: 10 steps, no misses, no double
  steps), **A** on **Frame generation** switches it, **X** saves, **Y** undoes. Touch still works.
- **If a press is still missed:** send the logs zip. `widget.log` has "Pad: reading the controller" when the widget comes
  forward, and "Pad Right on multiplier" (or "Key GamepadDPadRight…") for each press.

### 8. Smaller widget text, like Game Bar's own widgets (#216)
- **Now:** Windows' type ramp in Segoe UI: rows and values 14 px, labels, help and hints 12 px, the game's title 20 px;
  rows 40 px tall. The widget opens at 360 × 560 (Game Bar may keep the old size until you resize it or restart).
- **Check:** open the widget next to Game Bar's **Performance** widget: the text looks the same size, nothing is cut off,
  and every row fits without scrolling on the Ally X.

## Earlier: 0.12, a 5-second heads-up, A in the widget, no Game options at start, the grey widget icon

No permission prompt this time: the Lossless Scaling task didn't change.

### 1. "Frame generation starts in 5 seconds" (#196)
- **Now:** when frame generation is about to start, a toast over the game says **Frame generation starts in 5
  seconds**, and Lossless Scaling starts scaling about 5 s later. It never takes focus from the game. It only shows when
  frame generation will really start (the game is in front, Lossless Scaling is running and not scaling yet), and
  never for a game with anti-cheat. The time before scaling is the same as in 0.11 (about 7 s after the game comes in
  front); the toast comes 5 s before the press.
- **Check at launch:** frame generation **On** for a game; press **A** on it and leave the game in front. About 2 s
  later the toast appears (at your notification position, Settings › Notifications); about 5 s after that Lossless
  Scaling scales (its tray window's button reads **Unscale**).
- **Check after Game Bar:** in the game press the Xbox button, change **Multiplier** in Game Atlas's widget, press
  **X**, close Game Bar. The toast appears, then it scales again. Game Atlas must be running (it shows the toast for
  the widget's helper, which has no window).
- **If it doesn't show:** `log.txt` has "Frame generation · Over the game: …" when it was shown; `broker.log` has
  "Notice: frame generation in 5 s" for the Game Bar case.

### 2. Widget: A switches Frame generation on and off (#195)
- **Before:** only Left/Right changed the **Frame generation** row; A did nothing.
- **Check:** in a game press the Xbox button, open Game Atlas's widget, move to **Frame generation** and press **A**:
  it switches Off, press **A** again: On. Left/Right still work. On a game with anti-cheat, A still has to be held 1 s
  to turn it on. `widget.log` has a line "A (…) on framegen" for each press.

### 3. Starting a game: Game options stays shut (#194)
- **Before:** while a game started, Windows put Game Atlas back in front by itself for a moment (a launcher or splash
  window closing before the game's window appeared, or Lossless Scaling's window), and Game Atlas took that as you
  coming back: Game options opened on Now playing.
- **Now:** coming back only counts once the game has been in front for 5 s. Before that, Game Atlas leaves Game
  options shut and puts the game's window back in front as soon as it's there. If the game never comes in front, it
  goes back to normal 90 s after Play.
- **Check:** press **A** on a game (frame generation on or off). The game opens in front and **Game options doesn't
  open**. Play for a bit, then come back to Game Atlas (Alt+Tab or **Open Game Atlas** in the widget): Game options opens
  on Now playing, as before.
- **Not visible:** `log.txt` has "Now playing · Back in front … before … settled" each time Windows did this, and "Put
  the game back in front". Send it if Game options still opens.

### 4. Grey widget icon in Game Bar (#177)
- **Now:** Game Atlas's widget icon in Game Bar is a flat grey controller, like Game Bar's own icons (the Settings
  gear). No purple or teal in Game Bar. The app's own icon (taskbar, Start) stays purple.
- **Check:** press the Xbox button and look at Game Bar's widget list (and the compact-mode bar): the Game Atlas icon is
  grey. Windows can keep the old icon until Game Bar restarts: sign out and in, or restart.

### 5. Home: the tiles at the screen edges have a shadow (#178)
- **Before:** the last visible tile at the screen edge (and the first, once the row scrolled) had no shadow.
- **Check:** on Home, move to the last game in the row and back to the first. Every visible tile has the same soft
  shadow, the edge tiles too, and no hard black strip shows beside them.

## Earlier: 0.11, frame generation by hotkey, the game keeps focus, setup offered once, the purple icon

**Windows asks for permission once more after this update** (the Lossless Scaling task changed again, see 2). Game
Atlas offers it by itself this one time: accept it. After that it never offers it on its own again.

### 1. Frame generation starts with Lossless Scaling's own hotkey
- **Before:** Lossless Scaling's auto scale didn't start, so its button stayed on **Scale**.
- **Now:** once the game is in front and Lossless Scaling's auto-scale delay has passed (about 5 s, plus 2), Game Atlas
  presses Lossless Scaling's **Scale hotkey** if it isn't scaling yet. It reads the hotkey from Lossless Scaling's
  settings every time, so a hotkey you change in Lossless Scaling is used from the next press. It never presses it
  when scaling is already on (the hotkey would turn it off), and never for a game with anti-cheat.
- **Check at launch:** frame generation **On** for a game; press **A** on it. Leave the game in front. About 7 s later
  Lossless Scaling starts scaling: open it from the tray and the button reads **Unscale**.
- **Check after Game Bar:** in the game press the Xbox button, change **Multiplier** in Game Atlas's widget, press
  **X**, close Game Bar. A few seconds later Lossless Scaling scales again.
- **Check a changed hotkey:** in Lossless Scaling › Settings change **Scale hotkey** (for example to Ctrl + Alt + D),
  close the game and start it again from Game Atlas: it still starts scaling.
- **If it doesn't:** `log.txt` has a line "Lossless Scaling · Hotkey: …" saying what happened (Started, AlreadyScaling,
  NotInFront with the program that was in front, NotRunning, NoHotkey). Send `Collect-GameAtlasLogs.ps1`'s zip.

### 2. Starting a game: no Game options, the game keeps focus
- **Before:** Lossless Scaling is started at Play, while Game Atlas is still in front. The task remembered that window
  and, when Lossless Scaling's window appeared a few seconds later, gave the front back to it: Game Atlas came back
  over the game and opened Game options on Now playing.
- **Now:** the task gives the front back only if Lossless Scaling took it, and to the last window that had it (the game).
- **Check:** close Lossless Scaling if it's running. Press **A** on a game with frame generation on. The game opens and
  stays in front, the controller works in it, and **Game options doesn't open**. Come back with **Open Game Atlas** in the
  widget (or Alt+Tab): Game options opens on Now playing then, as it should.

### 3. Lossless Scaling setup: offered once, by itself
- If Lossless Scaling is installed but not set up, and Game Atlas has never offered the setup before, it offers it when
  Game Atlas starts (after the in-game controls question, if that shows). Windows asks for permission.
- After that, never again on its own, whether you accepted or not: set it up from **Settings › Frame Generation ›
  Set up**.
- **Check:** after installing this build, start Game Atlas: Windows' permission prompt appears once (accept it). Close
  and start Game Atlas again: no prompt.

### 4. The new icon: Ultraviolet (#179)
- The Game Atlas icon is purple now; the dotted route and compass needle inside it stay teal. Inside the app, teal
  stays the accent.
- **Check:** the taskbar, the Start menu, Settings › Apps and the start-up splash show the purple icon. Windows may
  show the old one until Explorer refreshes its icon cache (sign out and in, or restart).

## Earlier in this build: things that came back every time, frame generation in game, and Game Atlas closing

### 1. "Turn on in-game controls?" shows once
- **Before:** the card came back at every start. Game Atlas and the widget's background helper each kept their own
  copy of the settings, and the helper's saves (for example **Save profile** in the widget) put back an old copy in
  which you hadn't answered yet.
- **Check:** start Game Atlas. If the card shows, press **B** (Not now). Close Game Atlas (Alt+F4 on a keyboard, or end it
  in Task Manager) and start it again: no card. Open the widget in a game, press **X** to save a profile,
  close the game, restart Game Atlas: still no card. It now counts as asked as soon as it's shown.

### 2. Windows asks for permission once
- **Before:** the same old copy also forgot that Lossless Scaling was set up, so the permission prompt came back.
- **This update asks once more** (the start-up task changed, see 3). Go to **Settings › Frame Generation** and press
  **A** on **Set up** (the Lossless Scaling card): accept Windows' prompt. Then close and restart Game
  Atlas, and start a game with frame generation on again: **no prompt**. If the task is already there, Game Atlas no
  longer asks at all; it only records it.

### 3. Starting a game: the game stays in front, and Lossless Scaling scales it
- **Before:** Lossless Scaling runs as administrator, so Game Atlas couldn't hide its window; the window sat over the
  game, and a second later Game Atlas took the front back. The game lost focus, Game options (Now playing) opened over
  Game Atlas, and Lossless Scaling's auto scale, which only follows the window in front, never started.
- **Now:** the task (already administrator) starts Lossless Scaling, minimises it to the tray as soon as its window
  shows, and hands the front back to the game. Game Atlas never takes the front back.
- **Check:** with frame generation **On** for a game (Game options › Frame generation), close Lossless Scaling if it's
  running, then press **A** on the game. The game opens **in front, with focus** (the controller works in it); **no**
  Game options drawer; **no** Lossless Scaling window. Its tray icon is there. After the delay (about 5 s) Lossless
  Scaling starts scaling: open its window from the tray and the button reads **Unscale**.
- **Check in game with the widget:** press the Xbox button, change **Multiplier** in Game Atlas's widget, press **X**,
  close Game Bar. Lossless Scaling restarts with the new value: no window over the game, the game keeps focus, and it
  scales again after the delay.

### 4. Game Atlas no longer closes when saving a setting fails
- **Before:** when Windows refused a save of Game Atlas's settings (another program, such as the widget's helper or a
  virus scan, had the file open), Game Atlas closed on the spot, with no crash report. The build server reproduced it:
  Game Atlas closed a few seconds after it started.
- **Now:** a save waits for the file (up to about 2 s) and tries again; saves and reads take turns; and a save that
  still fails is written to crash.txt while Game Atlas keeps running. Not visible.
- **Check:** start Game Atlas a few times in a row, and change a setting (for example **Settings › Sounds**) each
  time: it stays open. Open the widget in a game, press **X** to save a profile, then pick **Open Game Atlas** in the widget:
  Game Atlas stays open.
- **New log for reports (not visible):** `exceptions.txt` names each error as it happens, even when Game Atlas closes
  before it can write a crash report. `Collect-GameAtlasLogs.ps1` includes it.

## Earlier fixes in this build: the app closing, and the widget's "something's not playing nice"

- **Game Atlas no longer reads the widget's saves before its own settings have loaded.** Before, on a PC with
  Lossless Scaling, it could do both at once at start. Start Game Atlas from the Start menu (not a game): it should stay
  open. If Lossless Scaling is installed, the "Turn on in-game controls?" card appears once over Home; press **B**: it
  closes and Game Atlas keeps running.
- **The widget starts.** It closed the moment Windows started it, so Game Bar showed "something's not playing nice".
  Two causes, both fixed: it began on the wrong kind of thread, and Windows loaded Game Atlas's own look for it, which
  it can't read. Game Atlas itself should look exactly as before (not visible). It also opens now even if it can't read Game Bar's start-up message. Press the **Xbox
  button**, pick **Game Atlas** in the widget list: you should see the widget's own screen ("Starting Game Atlas…",
  then your game or "No game running"), not Game Bar's "something's not playing nice". If you still see that message,
  see the next point.
- **Try again in the widget reconnects.** If the widget says "Game Atlas didn't start", press **A** (Try again): within
  a few seconds it should show your game, or "No game running" when you're not in one.
- **The widget now keeps a log** (not visible). If Game Atlas or the widget still fails, run
  `Collect-GameAtlasLogs.ps1` from this folder (right-click › Run with PowerShell). It saves **GameAtlas-logs.zip** on
  your Desktop: Game Atlas's crash.txt and log.txt, widget.log, broker.log and Windows' crash records for Game Atlas.
  No settings or account data. Send that zip with your report.

## New in this build: Game Atlas in Xbox Game Bar, and a settings cog (#163, #164, #168–#171)

Install with `Install-GameAtlas.ps1` as usual. It now also installs a small Microsoft C++ runtime (in this folder's
**Dependencies**) if the PC doesn't have it; the Game Bar widget needs it.

### A. A settings cog in the top bar; no more handheld-button bindings (#164)
- On **Home**, press **▲** from the games row: focus moves to the top bar and lands on a round **cog** left of your
  profile picture (white ring). The hints read **◀▶ Move · B Back · A Settings**.
- Press **A**: Settings opens. Press **B** to come back. Press **▲** again, then **▶**: the ring moves to your profile
  picture (hint **A Profile**); **A** opens Settings › Accounts & profile.
- **B** or **▼** leaves the top bar; you are back on the games where you were. **LB/RB** in the top bar leave it and
  switch sections as usual. The same works from the **Library** (▲ from the top row of posters), Apps and For You.
- Tapping the cog with a finger opens Settings too.
- **Settings › Controller** now just lists what the buttons do in Game Atlas, with **Settings: the cog in the top bar**
  and **Game options: X on a game**. The Armoury Crate / Library button set-up is gone, and those buttons do whatever
  your handheld's own app says (not visible unless you had set them up before).

### B. "Turn on in-game controls?" (#171)
- Shown **once**: on the first start with Lossless Scaling installed (or the first time Game Atlas finds it), over
  Home. Card: **GAME IMPROVEMENTS · Turn on in-game controls?**, three points (a profile for every game, made for the
  controller, more to come), a teal notice that Windows will ask permission once, **A Turn on** (focused) and
  **B Not now**, and a small picture of the widget on the right.
- **A Turn on**: if Lossless Scaling isn't set up yet, Windows asks for permission once. Then
  **✓ In-game controls are on** with three steps (start a game · press the Xbox button · pick Game Atlas). **A Got it**
  takes you back where you were.
- **B Not now**: the card closes and isn't shown again.
- Already answered on an earlier build? It won't show. Use **Settings › Game improvements** (C), or the demo previews
  there.

### C. Settings › Game improvements (#171)
- **Settings** (the cog) › **Game improvements** (new, above Frame Generation): **In-game controls On/Off**. **A**
  switches it. Turning it on runs the Lossless Scaling setup if it's needed (one Windows prompt), then a toast says
  where to find it. **Where to find it** explains how to get the widget back if you closed it in Game Bar.

### D. The Game Atlas widget in Game Bar (#163, #168, #169, #170)
The widget installs with Game Atlas (same package). It needs **Lossless Scaling** for its controls.
1. Start a game (windowed or borderless full screen), then press the **Xbox button** (or **Win+G**).
2. Game Atlas should be **near the top of Game Bar's widget list** and open once by itself after the first install.
   If it doesn't, open **Widget menu** and pick **Game Atlas**.
3. While it starts, it says **Starting Game Atlas…** for a moment (it starts a hidden helper, Atlas Broker).
4. With controls on, you see the **game's art, title, store logo**, a teal status (**On · 2x · paused while Game Bar
   is open**), and a chip: **Profile saved** (green), **Unsaved changes** (amber) or **No profile yet**.
5. **▲▼** move through **Frame generation · Mode · Multiplier (or Target fps) · Flow scale · Performance mode**, then
   **Save profile** and **Open full tuning in Game Atlas**. The focused row has a white ring, a slight zoom and its help
   text underneath.
6. **◀▶** change the focused value; **A** toggles On/Off. After a change the chip turns amber and **Save profile**
   turns white with an **X**. **X** saves it for this game (toast **Profile saved for …**), **Y** undoes back to the
   saved profile. Go back to the game: Lossless Scaling restarts with the new values (it takes a few seconds before it
   starts scaling again).
7. Close the game without saving: the next launch uses the saved profile again.
8. A game with anti-cheat: Frame generation says **Hold A**; a ring fills while you hold **A** for a second.
9. **B** closes Game Bar as usual; **LB/RB** do what Game Bar does.
10. Messages instead of controls: **In-game controls are off** (Settings › Game improvements off; **A Open Game
    Atlas**), **Get it on** + Steam logo (Lossless Scaling not installed), **Set up in Game Atlas** (setup not done),
    **No game running**, and on the first open a short tip with **A Got it**.
11. **Open full tuning in Game Atlas** (or **A** on a message's Open action) leaves the game and opens Game Atlas on
    the right page (the game's Tuning page, Settings › Frame Generation, or the game's frame generation panel).
- **Not visible:** the widget's saves are written to Game Atlas's settings by Atlas Broker; when you come back to
  Game Atlas it picks them up, so Game options shows the same values. The broker logs to **broker.log** in Game
  Atlas's data folder and closes 30 s after the widget does.
- **Not testable in the build's screenshots:** Game Bar can't run on the build server, so there are no pictures of the
  widget itself; please send a photo if something looks wrong.

## Also in 0.9: Tuning goal pills and flat game rows (follow-ups to #160 and #153)

### A. Tuning's goals use the same pills as the Library and For You
- Press **X** on a game › **Tuning**. The goal row reads **Goal**, then **LB**, **Longest battery · Balanced · Best
  performance**, then **RB**. The chosen goal is a white pill with dark text, the others dark grey (no lime pill).
  The "LB / RB change goal" text on the right is gone.
- Press **RB** / **LB**: the next / previous goal turns white and the chart and setup change. At either end you hear a
  bump; it doesn't wrap. Tapping a pill (or the LB / RB glyph) does the same.

### B. Your games rows are flat, like the cards
- **For You › RT › Your games**: each game row has the cards' dark fill, a faint edge and rounder corners.
- Move with **▲ ▼**: the focused row gets a white ring and a lighter fill, and **nothing inside it shifts** (before,
  the text moved a few pixels when the ring appeared).

## Also in 0.9: hours wording and Tuning cards (#158, #159, #160)

### A. Hours are written "8.7 h" everywhere in For You (#159)
- Open **For You › Highlights** and look at **Your go-to games**: the hours on the bars read **"21 h"** and **"9.9 h"**
  (with a space), and the sentence under them names the next game: **"Then ELDEN RING · 8.7 h"**.
- **RT** to **Your games**: rows and the details panel say "112 h played", "30 h played" (with a space).
- **RT** to **Your handheld**: This week shows "3 h played on battery" and "31 h plugged in at 100%".

### B. Tuning uses the same cards as For You (#160)
- Press **X** on a game › **Tuning** (Find the sweet spot). The two cards are flat and rounder (no hard shadow down
  and to the right), with the same dark fill and faint edge as For You's cards.
- The two cards are the **same width** (was 3 : 2), and the page's edges line up with the 64 px margins used on
  Home, Library, Apps and For You.
- Press **Y** (Show guide): the guide card has the same flat style.

### C. Not visible: the page positions are settled (#158)
- Tabs at 24 px, view pills at 96 px and content at 164 px (1080p) stay the standard; nothing moved in this build.
  The For You mockup board was updated to match.
- Also not visible: the build's own screenshot run now reaches About this game and Tuning again (it counted one
  row too few in Game options since the Frame generation row was added).

## Also in 0.9: one place for tabs and pills, For You on one grid, softer Home edges (#152, #153, #154)

### A. Tabs and view pills sit in the same place on every page (#152)
- Press **LB / RB** through Home, Library, Apps and For You. The section tabs (Home · Library · Apps · For You) stay
  **exactly still**: same spot top-left, the inactive ones a lighter grey, the active one white with the teal line.
- **Library:** the "All games · 126 games" title is gone. Under the tabs there is one row of pills: **LT**, then
  **All 126**, **Installed …**, one pill per store (its **logo**, never its name) with its count, then **RT**. The sort
  ("Recently played" and so on) now shows in the hint bar: **Y Sort: Recently played**; press **Y** to change it.
  - Press **RT** / **LT**: the next / previous pill turns white and the grid changes. At the first or last pill you hear a
    bump; it doesn't wrap.
  - Press **Up** from the top row of games: you hear a bump and focus stays on the games (the pills are never in the
    D-pad's way). **LT/RT no longer page** through the grid; use the D-pad.
- **For You:** the pills are now the same as the Library's: **LT** Highlights · Your games · Your handheld · Expedition
  **RT**, white for the selected one (no green pill), and the "LT / RT switch view" text on the right is gone.
- **Apps:** the "Apps" title and its subtitle are gone; there is no pill row.
- Compare the **first line of content** on each page (Home's tiles, the Library's posters, the Apps tiles, For You's
  cards): it starts at the same height on every page, under where the pills are.
- Settings, the Artwork picker and the drawers are unchanged.

### B. For You lines up on one 4-column grid (#153)
- Open **For You › Highlights**. The left edge of **You might like** lines up with **Your go-to games** below it, and
  the left edge of **Coming soon for you** lines up with **How your handheld is doing**. The outer edges line up with
  the tabs and the pills. Cards are a little rounder and flat (no hard shadow under them).
- **You might like:** five posters with equal gaps and **no title over the art** (a game without art still shows its
  title on a colour block). Under each poster is **one line** of reason, cut with "…" if long. Move with **◀ ▶**: the
  focused poster gets a white ring, grows a little, and its caption turns white.
- **Coming soon for you:** **three** games, each row the same height, every line single and cut with "…".
  "Ⓧ Remind me on release" is at the bottom-left of the card.
- **Bottom cards:** the four cards have the same layout: title, then the big number (or bars, or the unlock) at the
  same height in each, then one sentence at the same height. No empty band at the bottom of any card.
- **RT** to **Your games**: the list takes three columns and the game details the fourth, on the same edges.
  **RT** to **Your handheld**: Battery health takes one column, This week three, Drain by game the full width.
  **RT** to **Expedition**: the card is three columns wide.

### C. No black strip at the ends of the Home row (#154)
- On Home, press **◀ ▶** to move along the row until there are games past the right edge: the last visible tile
  fades out softly. There is **no hard black band** or cut-off shadow beside it.
- Go to the far right of the row, then back to the left: the same at the left edge. The tiles inside the fade lose
  their shadow (it fades out over a moment), and get it back when they leave the fade.
- The same soft edges in the Library and Apps when you scroll: no dark strip at the top or bottom edge.

## Also in 0.9: Home details and the hint bar (#148, #149)

### A. Home details sit right under the row, with one line of icon chips (#148)
- On Home, look under the tile row: the game's logo now starts about 40 px under the row (focus glow included), with
  **no empty band** between the tiles and the logo. The logo is centred in a slightly shorter area than before.
- Under the logo there is **one row of chips** instead of two text lines: clock **64 h** (time played), arrow **Today**
  (last played: Today / Yesterday / 3 days ago / Last week / Last month…), controller **Action** (main genre only),
  calendar **2021** (release year), a coloured **score** badge, then the store's **logo** (never its name).
- Press **◀ ▶** through a few games: a game you never played has no time or last-played chip, and a game without
  details from RAWG shows only the store logo. No "—" anywhere.
- The description is **up to 3 lines** (was 4), a little smaller and softer grey. A store tagline heading in front of it
  (e.g. "The Unknown Journey Continues…") is gone.
- Check at least one game with a long title and long description: nothing touches the hint bar (at least ~32 px left).
- Press **X** on a game › **About this game**: every genre is there, and a new **Tags** line lists the top tags.
- **Not visible:** with Narrator, each chip reads in full: "64 hours played", "Last played today", "Genre Action",
  "Released 2021", "Critic score 93", "Steam".

### B. The bottom bar has no box or line (#149)
- On every page (Home, Library, Apps, For You, Settings), look at the bottom: the button prompts float over the page
  with **no solid strip and no line** above them; the page just darkens softly towards the bottom.
- Pick a game with **bright art** on Home: the prompts stay easy to read.
- In the Library, scroll down: the posters fade out above the prompts instead of running under a strip.
- Open the **Device drawer (View)**, then close it; open **Game options (X)**, then close it with **B**: while a
  drawer is open you only see its own prompts (the page's prompts hide under it), and they come back when it closes.

## New in 0.9: frame generation with Lossless Scaling (#138)

Works with Lossless Scaling (sold separately). Game Atlas isn't affiliated with or endorsed by Lossless Scaling's
developer. The old Lossless Scaling pages are gone; this replaces them.

### 1. Settings › Frame Generation shows where Lossless Scaling stands (#122, #129, #136)
- Open Settings (View › Game Atlas Settings), go **down the rail to Frame Generation** (after Controller), press
  **Right**. You see one card, depending on your PC:
  - **Lossless Scaling not installed:** "Frame generation uses Lossless Scaling, sold separately on [Steam logo]". The
    store is shown by its **logo, never the word**. **A** opens its page in Steam (or the web page if Steam can't).
  - **Installed, not set up yet:** "Set up Lossless Scaling so it runs hidden in the background. Windows will ask for
    permission once." (see 2).
  - **Set up:** "Lossless Scaling 3.2.2.0 is ready".
  - **A Lossless Scaling version Game Atlas hasn't been tested with:** "…hasn't been tested with this Lossless
    Scaling version (x.y.z.w) yet. Your settings are shown read-only." **Y** (or A) opens Updates.
  - **A damaged settings file:** "Lossless Scaling's settings file is damaged. Restore the copy from <date>?"
- The last row says: "Works with Lossless Scaling (sold separately). Game Atlas isn't affiliated with or endorsed by
  Lossless Scaling's developer."
- Leaving and coming back to this page (or to Game Atlas) checks again: install LS, come back, and the card changes.
- **Not visible:** where LS was found, its version and Steam build are written to `crash.txt` (lines starting
  `Lossless Scaling`).

### 2. One-time setup, then LS runs hidden (#123)
- On the setup card press **A**. Windows asks for permission **once** (a UAC prompt). Say Yes: a toast says
  "Lossless Scaling is set up. It runs hidden in the background." The card changes to **ready**.
- Say No instead: "Setup needs Windows' permission. Try again when you're ready." Nothing changed.
- After setup, Lossless Scaling's own settings have **Minimise to tray** and **Close to tray** on and **Start with
  Windows** off.
- With frame generation on for a game (see 3), start it from Game Atlas: Lossless Scaling starts **in the tray**:
  **no LS window, no permission prompt, the game keeps focus**. If an LS window does flash up, it closes itself
  within about a second and the game gets focus back. Please tell me if you ever see it.
- **Settings › Frame Generation › Remove the Lossless Scaling setup** (shown once set up) deletes the hidden start task
  (Windows asks for permission). Do this before uninstalling Game Atlas, or run `Install-GameAtlas.ps1 -Uninstall`,
  which removes both.
- **Not visible:** the task is `\GameAtlas\LosslessScaling` in Task Scheduler. If LS moves to another Steam library,
  the card goes back to "Set up" so it can be fixed.

### 3. Frame generation per game, from Game options (#128, #126)
- On Home press **X** on a game: under **Play** there's a **Frame generation** row (once LS is set up), showing
  **Off**, **On · 2x**, **On · Adaptive 60**, **Your LS profile** or **Not recommended**.
- With that row focused, **X** turns it on or off at once (Off ↔ On · 2x).
- **A** opens the panel (the header says FRAME GENERATION with a back arrow). Rows:
  Frame generation (on/off) · Mode (**Fixed / Adaptive**) · **Multiplier** 2x/3x/4x (Fixed) or **Target fps**
  40/45/48/60/72/90/120 (Adaptive) · **Flow scale** 25–100 % in steps of 5 · **Performance mode** · **Start delay**
  0–15 seconds · **Game exe** · **This game uses anti-cheat** · **Reset to defaults**.
  The hints say **A Select · ◀▶ Change · Y Reset · B Back**. Values stop at the ends (no wrap-around).
  While it's off, the tuning rows are greyed with "Turn on frame generation first".
- **Y** resets to Fixed 2x, flow scale 100 %, Performance mode on, 5 second delay (On/Off stays).
- **B** goes back to Game options, focused on Frame generation; B again closes it. Nothing is ever stuck.
- Your change is kept at once. It's **written to Lossless Scaling when you leave the panel or close Game options**
  (a spinner shows on the row while writing), never while a game is running. If writing fails, the row says
  "Couldn't update Lossless Scaling. Your change is saved and will retry."
- If Game Atlas doesn't know the game's program yet, the row says **Applies from the next launch** (see 4).
- Then play the game: Lossless Scaling's frame counter should show the multiplier you picked. In Lossless Scaling's
  own window you'll see a profile **GameAtlas · <Game>** set to that game's exe; your own profiles are untouched.
- If you already had your own LS profile for that game's exe, Game Atlas uses it instead: the row says **Your LS
  profile** and the panel shows its values read-only ("Using your Lossless Scaling profile '<name>'").
- **Not visible:** before every change Game Atlas keeps a copy of LS's settings (the last 10) and checks the file
  after writing, restoring the copy if anything is off. Profiles named `GameAtlas: …` from the old integration are
  removed once. Games removed from your library lose their profile.

### 4. Game Atlas learns each game's program (#127)
- In the panel, **Game exe** shows e.g. "Game exe: dota2.exe" with "Seen at the last launch", "Guessed from the
  game's files", or "Worked out the next time you play".
- Start a game from Game Atlas and play for a few seconds; come back and open the panel: it now says **Seen at the
  last launch** with the right program (launchers, overlays and crash reporters are skipped).
- **A** on Game exe lists the programs in the game's folder; pick one ("Chosen by you", never replaced), or
  **Work it out at the next launch**. B goes back.
- **Fix:** coming back mid-game (Now playing) now finds the running game again, so **Resume game** and **Close game**
  work (they did nothing since the old integration was removed).

### 5. Anti-cheat games (#135)
- A game with anti-cheat in its folder (Easy Anti-Cheat, BattlEye, Vanguard, XIGNCODE3, nProtect, mhyprot) shows
  **Not recommended** with "Lossless Scaling may not work with this game's anti-cheat, and its safety can't be
  guaranteed. Hold A to turn it on anyway."
- **Hold A for 1 second**: a ring fills on the row; let go early and nothing changes. Once full, it turns on and the
  panel opens.
- In the panel, **This game uses anti-cheat: Auto / Yes / No** overrides the detection ("Auto: found BattlEye").
- If a game with frame generation on runs in **exclusive full screen**, a toast over the game says "Set the game to
  Borderless or Windowed for frame generation." for 4 seconds, without taking focus, at most once per session.

### Not in this build (waiting for tests on the device)
- Changing frame generation **mid-game** from a quick menu (#132, #133, #134), the elevated helper (#131) and the
  experimental direct backend (#137). `docs/ls-test-matrix.md` lists what to try on the handheld first.

## Still in from 0.8
- Duotone backdrops (Settings › Appearance › Backdrop style), Game options with the game's art, soft scroll edges,
  Game options always for the focused game, and the ROG Xbox Ally's Armoury Crate and Library buttons (Settings ›
  Controller).
