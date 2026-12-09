# What's in this build

**First check:** on Home, press **View** to open the Device drawer. The version at the bottom must be **0.19.x.0** (the number in the message with the test link),
the same as the installer's last lines ("Installed GameAtlas 0.19.x.0"). If it still says 0.18, the install didn't
take: run `Install-GameAtlas.ps1` again from this folder and read its last lines. This build installs over the last
one and keeps your settings.


## New in 0.19: the Beta Terms, agreed once on first launch

No permission prompt. Don't uninstall Game Atlas: that deletes its settings and library.

### 1. Welcome to the Game Atlas beta (#261)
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

## Earlier in 0.18: the widget as wide as Game Bar's own, and Lossless Scaling's upscaling in the widget and Game options

No permission prompt. Don't uninstall Game Atlas: that deletes its settings and library.

#### 1. The Game Bar widget is as wide as Home (#257, fix)
- **Before (0.17):** Game Atlas's widget was narrower than Game Bar's Home and Performance widgets, even after #239.
  Game Bar keeps the size a widget had when it was first added, so the new width never reached it.
- **Check:** start a game, press the **Xbox button**. Game Atlas's widget opens next to **Home**: the same width,
  with its right edge lined up with the widgets beside it. Close Game Bar and open it again: still the same width.
  Do the same with compact mode on and off (Game Bar › Settings › compact mode, if your device has it).
- **If it is still narrower:** restart the device once and check again. If it stays narrow, send
  `%LOCALAPPDATA%\Packages\mshroom.GameAtlas_*\LocalState\widget.log`: the "Width:" lines say what Game Bar gave and
  whether it allowed the resize.
- **Not visible:** the widget writes its size to widget.log each time it opens or is resized.

#### 2. Upscaling fields in the Game Bar widget (#258)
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

#### 3. The same fields in Game options (#258)
- **Check:** on a game press **X** › Frame generation section › below Start delay, **Scaling**: Scaling type,
  Sharpness, Scaling performance, Scaling mode, Aspect ratio (as in the widget, by type). Change Sharpness with
  **Left/Right**: the row shows "Modified" and the widget shows the same value next time.
- **Not visible:** a value Lossless Scaling hasn't written before is never written, so it can't reset LS's settings.
