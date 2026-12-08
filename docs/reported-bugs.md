# Reported bugs

Bugs the user reported, waiting to be logged as issues. Newest first. When one is logged, move it to the issue and
remove it here.

| Date | Build | What was seen | Status |
|---|---|---|---|
| 2026-12-08 | 0.10.385.0 | In FINAL FANTASY VII with the widget showing, Lossless Scaling isn't generating frames: its button still says **Scale**, not **Unscale**. LS 3.2.2 had the profile "GameAtlas · FINAL FANTASY VII" (LSFG 3.1, Fixed, 2×). The LS window was also open on top of the game instead of running hidden. | Fixed in this batch (the task starts and hides LS elevated; Game Atlas no longer takes the front back). Not logged as an issue yet. |
| 2026-12-08 | 0.10.385.0 | Starting a game always opens the Game options drawer once the game has started, and the game doesn't get focus. | Fixed in this batch (same cause as the Lossless Scaling one). Not logged as an issue yet. |
| 2026-12-08 | 0.10.385.0 | Windows asks for admin permission (the Task Scheduler setup for Lossless Scaling) every time. It should ask once and never again. | Fixed in this batch (settings no longer overwritten by the widget's helper; no prompt when the task is already there). Asks once more after this update. Not logged as an issue yet. |
| 2026-12-08 | 0.10.385.0 | The "Turn on in-game controls?" (Game improvements) card shows every time. It should show once and never again. | Fixed in this batch (settings no longer overwritten; counts as asked once shown). Not logged as an issue yet. |
| 2026-12-08 | 0.10.358.0 | Game Atlas crashed, and the Game Bar widget showed "something's not playing nice". | Widget fixed in 0.10.385.0 (thread model, App.xaml). App crash: one cause found and fixed in this batch. A settings save refused by Windows ("Access to the path is denied" while another program had settings.json open) ended Game Atlas without a crash report; the build server reproduced it. If it still closes, the device's logs (`Collect-GameAtlasLogs.ps1`, now with exceptions.txt) will say why. Not logged as an issue yet. |
