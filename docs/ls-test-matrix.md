# Lossless Scaling device test matrix (#130)

**Status: not run yet.** These answers can only come from a real handheld with Lossless Scaling installed, so this
file is a form to fill in on the device. Until it is filled in, Game Atlas assumes the safe answer to each question
(shown under *Assumed now*).

Since this form was written, the broker and the Game Bar widget took the place of the planned helper (#131) and quick
menu card (#133): the broker writes LS's profile and restarts LS (debounced, 700 ms), presses LS's own Scale hotkey
only when the game is in front and LS isn't already scaling, and never for an anti-cheat game (#132). The answers
here still matter for questions 3, 5, 7 and 8: they say whether those paths work on the device and how long the gaps are.

| | |
|---|---|
| Device | |
| Windows build | |
| Lossless Scaling FileVersion | (Settings › Frame Generation shows it; crash.txt logs it at start) |
| Steam build id of LS | (crash.txt: `build …`) |
| Game Atlas version | |
| Tested by / date | |

## Questions

Record each as **Yes / No** plus notes.

| # | Question | How to test | Answer | Notes | Assumed now |
|---|---|---|---|---|---|
| 1 | Does LS reload Settings.xml while running, or only at start? | With LS open, change a `GameAtlas · <Game>` profile in Game Atlas (it stops LS for the write, so instead edit Settings.xml by hand with LS running), then check LS's own profile list. | | | Only at start: the writer stops LS, writes, and starts it again (#125). |
| 2 | Unit of `AutoScaleDelay`: seconds or milliseconds? | Set *Start delay* to 10 and time how long after the game is in front scaling starts. | | | Seconds (the panel says "5 seconds"). |
| 3 | After LS restarts while the game is in front, does Auto Scale re-engage by itself? How long is the gap? | With a game scaling, change frame generation from Game options (the write restarts LS) and time the gap. | | | Unknown; writes never happen while a game is running. |
| 4 | Does LS keep an unknown attribute (`ga:id`) on a profile after LS saves the file? | Turn frame generation on for a game, open LS, change any LS setting so it saves, then look for `ga:id` on the profile in Settings.xml. | | | Not relied on: profiles are also found by their title and Game Atlas's id → title map (#126). |
| 5 | Hotkey delivery: does a `SendInput` chord reach LS in each combination of the matrix below? | Send Ctrl+Alt+Shift+F10 from each sender. | | | Not used yet (#132). |
| 6 | Does Auto Scale engage in one anti-cheat game (e.g. Easy Anti-Cheat) and one without? | Turn frame generation on for both (hold A on the anti-cheat one). | | | Anti-cheat games start as *Not recommended* (#135). |
| 7 | After suspend/resume with a game running, is scaling still active? Does LS need a restart? | Sleep the handheld mid-game, wake it, check the LS fps counter. | | | Unknown. |
| 8 | Does a topmost `WS_EX_NOACTIVATE` window over the game stop scaling? Does a normal (activating) window? | Trigger the borderless hint toast (non-activating) over a scaling game; then open Game Atlas over it. | | | The QAM card (#133) waits on this. |
| 9 | Can LS's overlay or state be seen from outside (window class, title or visible child window while scaling)? | Spy++ with scaling on and off; list what it shows. | | | Not used. |
| 10 | Does launching `LosslessScaling.exe -StartMinimized` directly need the Steam client running? | Exit Steam, then start the `\GameAtlas\LosslessScaling` task (`schtasks /Run /TN "\GameAtlas\LosslessScaling"`). | | | Not required. |

## #251: how soon scaling starts

Game Atlas 0.17 sets LS's *Start delay* to **1 s** in its profiles (it was 5 s) and presses LS's Scale hotkey only if
LS isn't scaling 1 s after that (3 s after LS restarted). Try *Start delay* 0, 1 and 2 (Game options › Frame
generation › Start delay) across the #127 test games, and keep the lowest with no failed or wrong-window
scaling. Time from the game being in front until LS's button reads **Unscale** (target: about 2 s).

| Game | Start delay | Launch → Unscale | Close Game Bar → scaling back | Close Quick Access → scaling back | Hotkey pressed? (crash.txt "Hotkey: …") | Scaling ever turned off by a late press? |
|---|---|---|---|---|---|---|
| | 0 s | | | | | |
| | 1 s | | | | | |
| | 2 s | | | | | |

## Elevation matrix for question 5

| Sender | LS | Game | Expected (to confirm) | Result |
|---|---|---|---|---|
| Non-elevated | Non-elevated | Non-elevated | Works | |
| Non-elevated | Elevated | Non-elevated | LS doesn't get it (UIPI, no error) | |
| Elevated helper | Elevated | Non-elevated | Works | |
| Elevated helper | Elevated | Elevated | Works | |
| Non-elevated | Elevated | Elevated | Doesn't get it | |

## Also check while testing

- After setup, launching a game with frame generation on shows no LS window, no permission prompt and no focus change.
- `crash.txt` lines starting `Lossless Scaling`, `LS settings` and `Game exe` say what happened at each step.
- `%LOCALAPPDATA%\Packages\mshroom.GameAtlas_…\LocalState\ls-backups` holds at most 10 `Settings-yyyyMMdd-HHmmss.xml` copies.

After filling this in, update #125, #126, #131, #132 and #133 with any change the answers force.
