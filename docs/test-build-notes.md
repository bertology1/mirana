# What's in this build

**First check:** on Home, press **View** to open the Device drawer. The version at the bottom must be **0.18.x.0** (the number in the message with the test link),
the same as the installer's last lines ("Installed GameAtlas 0.18.x.0"). If it still says 0.17, the install didn't
take: run `Install-GameAtlas.ps1` again from this folder and read its last lines. This build installs over the last
one and keeps your settings.


## New in 0.18: the widget as wide as Game Bar's own, and Lossless Scaling's upscaling in the widget and Game options

No permission prompt. Don't uninstall Game Atlas: that deletes its settings and library.

### 1. The Game Bar widget is as wide as Home (#257, fix)
- **Before (0.17):** Game Atlas's widget was narrower than Game Bar's Home and Performance widgets, even after #239.
  Game Bar keeps the size a widget had when it was first added, so the new width never reached it.
- **Check:** start a game, press the **Xbox button**. Game Atlas's widget opens next to **Home**: the same width,
  with its right edge lined up with the widgets beside it. Close Game Bar and open it again: still the same width.
  Do the same with compact mode on and off (Game Bar › Settings › compact mode, if your device has it).
- **If it is still narrower:** restart the device once and check again. If it stays narrow, send
  `%LOCALAPPDATA%\Packages\mshroom.GameAtlas_*\LocalState\widget.log`: the "Width:" lines say what Game Bar gave and
  whether it allowed the resize.
- **Not visible:** the widget writes its size to widget.log each time it opens or is resized.

### 2. Upscaling fields in the Game Bar widget (#258)
- **Check:** turn frame generation **On** for a game and start it. Xbox button › Game Atlas widget. Below
  **Performance mode**, new rows: **Scaling type** (Off, LS1, FSR). Move to it with **Down**, change it with
  **Left/Right** or **A**.
  - **LS1:** rows **Sharpness** (1–10) and **Scaling performance** (On/Off) appear.
  - **FSR:** **Sharpness** appears, no Scaling performance.
  - **Off:** only Scaling type shows.
  - With LS1 or FSR, **Scaling mode** (Auto) and **Aspect ratio** also show. They are shown but not changeable
    (no ◀ ▶) unless Lossless Scaling already has another value for them in one of your profiles.
- **Check it's used:** pick LS1, Sharpness 7, **X** (Save profile), close Game Bar. The game is upscaled by LS1.
  Open Lossless Scaling: the "GameAtlas · <game>" profile shows Scaling type LS1, Sharpness 7.
- **Check:** with frame generation Off, the scaling rows are dimmed (upscaling runs with frame generation).
- **Read-only:** on a Lossless Scaling version Game Atlas hasn't tested, the rows show but can't be changed.
- **B** closes as before; **Down** past the last scaling row reaches Save profile.

### 3. The same fields in Game options (#258)
- **Check:** on a game press **X** › Frame generation section › below Start delay, **Scaling**: Scaling type,
  Sharpness, Scaling performance, Scaling mode, Aspect ratio (as in the widget, by type). Change Sharpness with
  **Left/Right**: the row shows "Modified" and the widget shows the same value next time.
- **Not visible:** a value Lossless Scaling hasn't written before is never written, so it can't reset LS's settings.

## Earlier in 0.17: frame generation starts sooner, own profiles for games with generic exe names, a guide for untested LS versions

No permission prompt. Don't uninstall Game Atlas: that deletes its settings and library.

#### 1. Frame generation starts about a second after the game is in front (#251)
- **Before (0.16):** scaling started about 5–7 s after the game came to the front.
- **Check:** start a game with frame generation on. Count from when the game shows: Lossless Scaling's frame counter
  (or its button, which reads **Unscale**) comes on within about **2 s**. Press the Xbox button, close Game Bar:
  scaling is back within 1–2 s. Same after the Quick Access menu.
- **Check the setting:** X on the game › Frame generation › **Start delay** shows "1 second" for games you
  hadn't changed (it showed 5). A game you set to something else keeps it.
- **If Lossless Scaling doesn't start by itself,** Game Atlas presses its Scale hotkey: the note over the game now
  says "Frame generation starts in 2 seconds" (it said 5), and scaling starts when it says.
- **Watch for:** scaling turning on and then straight off again. If it happens, note the game and send log.txt
  ("Hotkey: …" lines). Fill in the timing table in docs/ls-test-matrix.md if you can.
- **Not visible:** the Atlas profiles in Lossless Scaling are rewritten once with the new delay, the next time
  Game Atlas starts.

#### 2. Games with the same exe name each get their own profile (#252)
- **Not visible on most devices:** only matters for games whose exe is called something like game.exe, launcher.exe
  or …-Win64-Shipping.exe, or two games whose exe has the same name.
- **Check (if you have such a game):** turn frame generation on for it and start it once. Open Lossless Scaling:
  the "GameAtlas · <game>" profile's application filter is the exe's **full path** (D:\…\game.exe), not just the
  name. A game with a unique exe (for example dota2.exe) still has just the name.
- **Check (two such games):** frame generation 2x on one and 3x on the other: each plays with its own value.

#### 3. A guide when Lossless Scaling is a version Game Atlas hasn't tested (#253)
- **Only shows on an untested Lossless Scaling version** (Settings › Frame Generation says "Untested version"). With
  the tested 3.2.2.0 you won't see it; check it if Lossless Scaling updates before Game Atlas does.
- **Check:** X on a game › under Frame generation (read-only), a new row **"Set up auto scale in Lossless
  Scaling"**, "Not set up yet". **A** opens the steps, with the exact name or path to type in the application
  filter. **A** on "Open Lossless Scaling" opens it. Make the profile there, turn on Auto scale, close it and come
  back: the row shows **"Auto ✓"** and "Lossless Scaling: Auto ✓ (profile '…')" without restarting Game Atlas.
  **B** goes back.
- **In Game Bar:** the widget's card says "Set up auto scale in Lossless Scaling" with the filter, or "Lossless
  Scaling: Auto ✓" once your profile is there.
- **Not visible:** Game Atlas never changes Lossless Scaling's settings on an untested version, including here.
