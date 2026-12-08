# Reported bugs

Bugs the user reported, waiting to be logged as issues. Newest first. When one is logged, move it to the issue and
remove it here.

| Date | Build | What was seen | Status |
|---|---|---|---|
| 2026-12-08 | 0.10.385.0 | In FINAL FANTASY VII with the widget showing, Lossless Scaling isn't generating frames: its button still says **Scale**, not **Unscale**. The overlay showed about 30 fps. LS 3.2.2 had the profile "GameAtlas · FINAL FANTASY VII" (LSFG 3.1, Fixed, 2×). The LS window was also open on top of the game instead of running hidden. | Noted |
| 2026-12-08 | 0.10.385.0 | Starting a game always opens the Game options drawer once the game has started, and the game doesn't get focus. | Noted |
| 2026-12-08 | 0.10.385.0 | Windows asks for admin permission (the Task Scheduler setup for Lossless Scaling) every time. It should ask once and never again. | Noted |
| 2026-12-08 | 0.10.385.0 | The "Turn on in-game controls?" (Game improvements) card shows every time. It should show once and never again. | Noted |
| 2026-12-08 | 0.10.358.0 | Game Atlas crashed, and the Game Bar widget showed "something's not playing nice". | Widget fixed in 0.10.385.0 (thread model, App.xaml). The app crash wasn't reproduced on the build server; needs the device's logs (`Collect-GameAtlasLogs.ps1`). |
