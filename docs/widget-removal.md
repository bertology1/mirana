# Removing the Game Bar widget (#378)

The widget goes once the pause screen (#379) has passed its device test (#380). Until then it stays in the package, so
nothing is lost if the answer is no. This is the "before removing" list: what only the widget does, and a proposal for each.

| What only the widget does | Proposal | Why |
|---|---|---|
| **Image tab** (#305, #312): Brightness, Contrast, Gamma, Saturation and Radeon Image Sharpening on AMD handhelds | Drop | It changes the driver for every game and the desktop, not one game. AMD Software and the handheld's own app have the same controls. It could come back on the pause screen, but the picture can't be judged while the game is minimised. |
| **AMDNR tab** (#340): experimental, third-party | Drop | It presses keys into the game and is a ban risk with anti-cheat. |
| **Games not started from Game Atlas** | Drop | The pause screen opens only over games it started. Game options still changes a game's settings before Play. |
| **Notice after Game Bar closes** (#196) that frame generation is about to start | Drop | It exists because of Game Bar. The same notice after Play, Resume and the shortcut comes from Game Atlas and stays. |
| **Jump back in** (#220): recent games when none is running | Drop | Home has them. |
| **Trying values without saving them** (Save profile, Undo) | Drop | On the pause screen each change is the game's setting at once. |
| **In-game controls setting**: starts Lossless Scaling hidden at Play for every game (#241) | Decide with the removal | Without it, turning frame generation on in a game that started with it off waits for Lossless Scaling to start. |

Shared with the pause screen, so it stays: `WidgetModel`, `WidgetRow`, `WidgetStates` and `DrawerImprovements` in
`GameAtlas.Core` (renamed away from "Widget" with the removal). The branch `remove-game-bar-widget` can't be merged as it
is: it deletes these.
