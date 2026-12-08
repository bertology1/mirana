# Reported bugs

Bugs the user reported, waiting to be logged as issues. Newest first. When one is logged, move it to the issue and
remove it here.

| Date | Build | What was seen | Status |
|---|---|---|---|
| 2026-12-08 | 0.10.413.0 | Frame generation still doesn't start. Idea from the user: read Lossless Scaling's scale hotkey (theirs is **Ctrl + Alt + S**, set in LS › Settings › Scale hotkey) and send it once Game Bar closes. LS's Settings.xml holds it (`Hotkey`, `HotkeyModifierKeys`), and Game Atlas already reads those fields. **The hotkey can be changed in LS at any time: read the current one from Settings.xml each time, right before sending it; never cache it.** | Fixed in this batch (0.11): pressed at launch and when Game Bar closes, read fresh each time, only when LS isn't scaling. Not logged as an issue yet. |
| 2026-12-08 | 0.10.413.0 | The Lossless Scaling setup window (permission prompt) didn't come up; they had to enable it from Settings. Wanted: show it only if LS isn't set up **and** Game Atlas has never shown it before; otherwise never. | Fixed in this batch (0.11): offered once on its own (LsSetupPromptShown). Not logged as an issue yet. |
| 2026-12-08 | 0.10.413.0 | The game still opens the Game options drawer when it starts (see #183). | Cause found and fixed in this batch (0.11): the task gave the front back to the window in front at Play (Game Atlas). Belongs to #183. |

Logged 2026-12-08: #180 (app closing), #181 (in-game controls card), #182 (admin prompt), #183 (game focus at launch), #184 (Lossless Scaling not scaling).
