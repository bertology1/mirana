# What's in this build

**First check:** on Home, press **View** to open the Device drawer. The version at the bottom must be **0.9.x.0**,
the same as the installer's last lines ("Installed GameAtlas 0.9.x.0"). If it still says 0.8, the install didn't
take: run `Install-GameAtlas.ps1` again from this folder and read its last lines. This build installs over the last
one and keeps your settings.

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
