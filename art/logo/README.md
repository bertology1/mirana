# Game Atlas logo: "X Marks the Game" (#39)

- `game-atlas-full.svg`: the master for 64 px and up (dotted route, small X, compass with needle).
- `game-atlas-small.svg`: 48 px and below (no route, one bold X, larger compass).
- `game-atlas-mono.svg`: one colour, white, for the lock screen badge.
- `store-listing-*.png`, `social-1280x640.png`, `lockup-1200x400.png`: Microsoft Store listing and repo images.

Colours: body `#3DDBC4`, screen and controls `#0B0F14`, X `#F4F7FA`, splash background `#101218`.
Wordmark: "Game Atlas" in Outfit 800, tight tracking.

The app's icons in `src/GameAtlas.App/Assets` are rendered from these files at every size the package and the
window use; `GameAtlas.ico` holds 16, 24, 32, 48 (small version), 64 and 256 (full version).
