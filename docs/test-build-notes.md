# What's in this build

**First check:** on Home, press **View** to open the Device drawer. The version at the bottom must be **0.16.x.0** (the number in the message with the test link),
the same as the installer's last lines ("Installed GameAtlas 0.16.x.0"). If it still says 0.15, the install didn't
take: run `Install-GameAtlas.ps1` again from this folder and read its last lines. This build installs over the last
one and keeps your settings.

## New in 0.16: Ultraviolet accent, Bitcount by default, a widget you can drive with the controller, store activity and Uninstall

**Restart the device after installing** (Game Bar keeps the old widget size until it restarts). **One permission
prompt:** Lossless Scaling's setup runs again once (Settings › Frame Generation, or the first time it's needed), for
item 9. Don't uninstall Game Atlas: that deletes its settings and library.

### 1. The font style stays after a restart (#235, fix)
- **Before (0.15):** Bitcount went back to the normal font after the device restarted.
- **Check:** Settings (cog) › Appearance › **Font style** › **Famicom**, **A**. Restart the device (not just Game
  Atlas) and open Game Atlas: Home, the tiles, Library and Settings are all in the Famicom pixel font straight away,
  and Settings › Font style shows Famicom. Do the same with Easy-read text on: still on after the restart.
- **Not visible:** settings are written to disk before they replace the old file, so a restart soon after a change
  can't lose them; log.txt notes "Loaded: font style …" at every start; CI now also checks a saved style is drawn at
  start, before any change (#227's check).

### 2. Bitcount is the default font, soft focus is on by default (#233, #234)
- **Check (your device):** nothing changes for you: a style or soft focus setting you already have is kept.
- **Check the list:** Settings › Appearance › **Font style**: Bitcount is first and says "Bitcount (default)"; the
  Font style row in Settings shows "Bitcount (default)" when it's chosen. The **Soft focus** row shows "On (default)"
  when on.
- **Fresh install only** (not needed on your device): a new install starts on Bitcount, with the Home backdrop
  softly blurred.
- **Note:** because 0.15 saved soft focus as Off, a device updated from 0.15 keeps it off until you turn it on.

### 3. Settings categories scroll (#236, fix)
- **Before:** at the bottom of the category list, the last categories went off screen.
- **Check:** Settings › Appearance › Accessibility › **Text size** › 150 %. Back in the category list on the left,
  press **Down** to the last category: the list scrolls so the chosen one is always on screen, and **Up** brings the
  first ones back. Same at 100 %.

### 4. Ultraviolet accent (#232)
- **Check:** everything that was teal is purple now. Settings: the chosen category's icon and the big icon next to
  the page title; switches when on, sliders and the chosen choice (white text on purple). Home or Library: the
  underline under the section tabs, and a tile's download bar. Settings › Accounts: "Connected". Press **X** on a
  game: rows you changed show a purple dot and "Modified". In the Game Bar widget, the game's status is light purple.
- **Not changed:** the white focus ring, green/amber/red status colours, and the "Atlas duotone" backdrop style
  (still teal; tell us if it should be purple too).

### 5. Game Bar widget: as wide as Microsoft's widgets (#239)
- **Check:** start a game, press the Xbox button, LB/RB to Game Atlas, then to Microsoft's Home or Performance
  widget and back: in compact mode they're the same width and their edges line up. **Win + G** (the full overlay):
  the widget opens 400 px wide and you can drag its side to resize it. Long game titles end with "…".

### 6. Game Bar widget: the controller moves row by row and changes values (#240)
- **Before:** Up always jumped to Game Bar's header, and Left/Right or A often did nothing.
- **Check:** open the widget over a game. Focus starts on **Frame generation** (white outline). **Down** moves one
  row at a time to Mode, Multiplier, Target fps… and stops at the last row; **Up** moves back one row at a time and
  only leaves the widget from the top row. On **Mode**, **Right** switches Fixed → Adaptive; on **Multiplier**,
  **Right** twice goes 2x → 3x → 4x. Left/Right never move the outline sideways. **A** on Frame generation turns it
  on or off. **X** saves, **Y** undoes. Each press acts once. Touch still works.
- In a game with anti-cheat, **hold A** on Frame generation for 1 second: the ring fills, then it turns on.
- **Not visible:** widget.log still lists every key ("Key … on …").

### 7. Bottom bar: what the stores are doing (#237)
- **Check:** in Steam, start installing a small game, then come back to Game Atlas. Within 2 seconds the bottom left
  shows "Installing <game>", "42% · 1.2 of 3 GB · 4 min left" and a thin purple bar; the game appears on Home and in
  Library marked as installing, with a bar and % on its tile. Start a second download: "+1" appears. Pause one in
  Steam: it shows first, with an amber "!", "Download paused". When it finishes, the left side empties and the tile
  becomes a normal installed tile.
- The library sync Game Atlas runs at every start shows here too ("Syncing library…").
- **Not visible:** nothing is read while nothing is running or while a game is in front; the screen reader announces
  an activity when it starts and ends.

### 8. Uninstall from Game options (#238)
- **Check:** press **X** on an installed Steam game you don't mind removing. At the bottom: **Manage** with "Check
  for updates" and "Uninstall" (Steam's logo, "Frees 12.3 GB · handled by Steam"; the size appears after a moment).
  Choose **Uninstall**: the dialog "Uninstall <game>?" opens with **Cancel** focused, so **A** straight away does
  nothing; **B** cancels. Choose **Uninstall**: Steam asks to confirm ("Finish in Steam" toast); confirm there. Back
  in Game Atlas the bottom bar shows "Uninstalling <game>"; when Steam is done, the tile shows "Not installed" and
  the game leaves Home. Its artwork and play time stay.
- Xbox games open Windows' settings page for the game (choose Uninstall there); Epic and GOG open their launcher.
- **Check for updates** opens Steam's downloads (or the store's updates page).

### 9. No Lossless Scaling window over the game (#241)
- **Before:** the first time frame gen was turned on from the widget, a small Lossless Scaling window stayed over the
  game until you used the task switcher.
- **Check:** close Lossless Scaling from the tray. Start a game whose frame gen is off from Game Atlas (in-game
  controls on). Xbox button › Game Atlas widget › **A** on Frame generation › close Game Bar. The game is in front
  with frame gen on; nothing covers it. Repeat after restarting the device.
- **Not visible:** Lossless Scaling now starts hidden when a game launches from Game Atlas (with in-game controls
  on), or when the widget opens; the elevated task (setup 4) gives the game the front after Game Bar closes.

## Earlier in 0.15: font styles that reach every screen, a focus band on Home and soft focus

No permission prompt. Don't uninstall: that deletes Game Atlas's settings and library.

#### 1. Font style changes every screen (#226)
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

#### 2. Focus band behind the tiles and details (#224)
- **Check:** on Home, move to a game with bright art. The top of the screen, behind the tile row and the game's
  name, chips and description, is darker, fading out about halfway down; the lower right of the art stays bright
  and colourful. Move along the row: there's no visible edge to the dark part, and it doesn't move with the art's
  slow pan. Open Library or Settings: the band isn't there (those pages dim the art their own way).

#### 3. Soft focus (#225)
- **Check:** Settings › Appearance › **Soft focus** › On (it's off at first). Back on Home, the art is slightly
  blurred, like a camera focused on the tiles, and the dark band at the top is a little lighter. Move along the row:
  switching games fades between pictures as smoothly as before, with no stutter. It needs a duotone backdrop style
  (with "Original art" the row is greyed out).
