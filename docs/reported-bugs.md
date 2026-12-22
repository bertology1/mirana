# Reported bugs

Bugs the user reported, waiting to be logged as issues. Newest first. When one is logged, move it to the issue and
remove it here.

| Date | Build | What was seen | Status |
|---|---|---|---|
| 2026-12-22 | 0.28.810.0 | The Device drawer (View) is still there; the user considers it discontinued and wants it gone. | removed in the next build (CU) |
| 2026-12-22 | 0.28.810.0 | The in-game drawer (#367) doesn't show up over Tales of Graces f (Steam), in borderless or in exclusive full screen. Held on the Ally X's built-in controls. The log shows it watching and never seeing the hold: Windows turns XInput off for a program that isn't in front. | fix in the next build (CW), to be confirmed on the device |
| 2026-12-21 | 0.27.800.0 | The DualSense controller doesn't work in the Xbox Game Bar (the Game Atlas widget). | #365 |
| 2026-12-21 | 0.27.777.0 | Huge Steam games do not install, or do not start to install, when Atlas tries to start the install. | fixed in 0.27.798.0 (#363): Game Atlas now waits up to 3 min for Steam to take a huge install (was 30 s, then it removed the manifest) |
| 2026-12-21 | 0.27.777.0 | Still a visible line just below the top bar (photo, Wall of Fame with square art). It looks like the top edge of the dark gradient over the Home page area. Wants a seamless blend between the top bar and the Home area. Same as #351. | #351 |
| 2026-12-20 | 0.27.777.0 | Seen again on the device (photo of Wall of Fame with square art): an awkward break between the top bar and the Home page area. Same as the top half of #351. | #351 |
| 2026-12-20 | 0.27.777.0 | Home: obvious lines along the top and bottom of the page area, where it meets the top bar and the bottom bar. They should go, so Home runs seamlessly into both bars. | #351 |
| 2026-12-20 | 0.27.777.0 | Wall of Fame with Square artwork on Home: the square tiles are small (same width as the posters, so shorter) and leave the screen under-used. The wall should always fill the whole screen and use the space available. | #347 |
| 2026-12-19 | 0.27.772.0 | Home doesn't show game descriptions from Wikipedia (#332). | #342 — fix in next build (BO) |
| 2026-12-19 | 0.27.768.0 | Wall of Fame (Home layout) doesn't show square artwork: its grid shows posters even with Square artwork on Home on. | Noted — fix in next build (BQ) |
| 2026-12-19 | 0.27.762.0 | Home layouts still don't appear after the #333 fix: picking Footlights or Wall of Fame in Settings › Appearance › Home layout leaves Home looking as before. | #338 — fix in next build (BK) |
| 2026-12-19 | 0.27.760.0 | Home layouts (#331): after switching to Footlights or Wall of Fame in Settings, Home shows no game tiles at all, only the focused game's logo, chips and Your sessions down in the bottom-left corner over the backdrop (photo: Tales of Graces f). Same result for both new layouts. | #333 |
| 2026-12-19 | 0.27 | Square artwork on Home still reverts to posters after a device restart (reported before as #302, which is closed). | #328 |
| 2026-12-19 | 0.27 | Xbox / Game Pass games disappear from Home even though they're still installed; they come back only after syncing the library again. | #329 |
| 2026-12-19 | 0.27 | Xbox games on Home show the game's cover art in the logo spot instead of the game's logo. | #330 |
| 2026-12-18 | 0.27.747.0 (updating to 0.27.751 from Settings › Updates) | Update fails: "Windows couldn't install it (0x80073CF0). Package could not be opened. error 0x800B0109: The root certificate of the signature in the app package or bundle must be trusted." (screenshot). The row shows the raw error, not the "signed differently, install once with Install-GameAtlas.ps1" message. | #326 |
| 2026-12-18 | 0.27.747 (build to confirm: .0 or the AOT trial .1) | Settings › Store accounts: the Steam card says "Couldn't read Steam's app cache" with Problem, and a Try again row (screenshot). | #321 |
| 2026-12-18 | 0.27.744 (build to confirm: .0 or the AOT trial .1) | Other platforms games still don't launch (as in #311). No other details yet. | #319 |
| 2026-12-18 | 0.27.741.1 (Native AOT trial, #316) | The Library is empty: the Library tab opens with its hints (X Game options, Y Sort: Recently played, B Home) over the backdrop, but no pills, no platform filter and no game tiles. (Photo of the device.) | #318 |
| 2026-12-17 | 0.27.738.1 (Native AOT trial, #316) | The app doesn't stay open: it closes straight after starting. crash.txt shows "UI · System.InvalidCastException: No such interface supported" twice (20:16:05Z and 20:16:44Z), and Windows logged an Application Error in Microsoft.UI.Xaml.dll (exception 0xc000027b, offset 0x3d1a49). The full AOT warnings log (aot-warnings.log) was attached. | #317 |
| 2026-12-16 | 0.27 | Apps added on the Apps tab are gone after a restart. | #313 |
| 2026-12-16 | 0.27 | An "unexpected error" message is shown every time the app starts after a restart. | #314 |
| 2026-12-15 | 0.27 | Other platforms › Add launcher › Test and add, with DuckStation as the program: the test launch reports "The program closed straight away · 'Xenogears' may not have opened. Check Launch options, then test again." The program didn't open the game. | #311 |
| 2026-12-12 | 0.25 | Square artwork on Home doesn't persist: after a restart, Home goes back to posters (#287). | #302 |
| 2026-12-12 | 0.25 | The drifting smoke at the bottom of Home doesn't move any more (#278). | #303 |
| 2026-12-11 | 0.25.700.0 or earlier | The Game Bar widget shows blank (nothing in it). | #301 |
| 2026-12-11 | 0.25.680 | Still shows the crash notice after the device restarts (#297 not fixed). Sentry MIRANA-8 (issue 7893209956): "System.UnauthorizedAccessException in Toast: Access is denied", 5 times; breadcrumbs view CrashReport › action A › view Home; tag closed_the_app: no; ROG Xbox Ally X, Windows 10.0.26300. | #300 |
| 2026-12-11 | 0.25.680.0 or later | Uninstalling a game: the dialog says it is closing the store. Why close the store to uninstall? | #298 |
| 2026-12-11 | 0.25.680.0 or later | Uninstalling a game with keyboard or mouse: the hold-to-confirm only fills halfway, so the game can't be deleted and the user is stuck in the dialog. | #299 |
| 2026-12-11 | 0.25.674.0 | After restarting the device, Game Atlas starts with "the app was closed unexpectedly" (the crash notice), even though it wasn't closed by the user. | #297 |
| 2026-12-11 | 0.25.674.0 | Installing a Steam game doesn't progress: the activity goes to "Preparing" and never moves beyond it. | #296 |
| 2026-12-11 | 0.24 | Installing a Steam game: after choosing the install location in Game Atlas's install dialog, Steam's own install window appeared a few seconds later and asked for the location again. Expected: Steam uses the drive chosen in Game Atlas and its window never appears (#281). | #291 |
| 2026-12-11 | 0.24 | The onboarding page shows again every time the device restarts. It should show only once, until the user agrees to the terms, and never again after that. | #289 |
| 2026-12-10 | 0.22 | RAWG game details are failing (no details from RAWG). | #285 (RAWG removed for now) |
| 2026-12-10 | 0.21 | Bottom-bar activity while installing Hades II: it shows the icon, "Installing Hades II" and "Downloading", but no percentage, sizes, time left or progress bar, so there's no sign of how far along it is. The "+1" chip sits far to the right, away from the text. (Probably the same cause as #274.) | #282 |

Logged 2026-12-12: #302 (square artwork resets after a restart), #303 (smoke doesn't drift); 2026-12-11: #301 (blank Game Bar widget), #300 (crash notice after a restart, MIRANA-8), #298 (uninstall closes the store), #299 (hold stops halfway with keyboard or mouse), #296 (install stuck on Preparing), #297 (crash notice after restart); 2026-12-10: #282 (install activity shows no progress), #270 (Menu hint and game drawer), #271 (Steam left closed after uninstall), #272 (right-most tile shadow), #273 (splash art shadow), #274 (install progress at 0%); 2026-12-09: #257 (widget still narrower than the others), #258 (widget upscaling fields); #235 (font style resets after restart), #236 (Settings categories don't scroll); #214 (in-game controls off after restart), #215 (widget controller input), #216 (widget text size); #211 (in-game controls card at every restart); 2026-12-08: #202 (On/Off with the Scale hotkey), #203 (widget controls), #204 (widget icon); #194 (Game options still at game start), #195 (widget A), #196 (5-second notice), widget icon → #177; earlier #188 (Game options at game start), #189 (setup offered once), #190 (hotkey start); earlier #180 (app closing), #181 (in-game controls card), #182 (admin prompt), #183 (game focus at launch), #184 (Lossless Scaling not scaling).
