# Game Atlas logo: "X Marks the Game" (#39)

- `game-atlas-full.svg`: the master for 64 px and up (dotted route, small X, compass with needle).
- `game-atlas-small.svg`: 48 px and below (no route, one bold X, larger compass).
- `game-atlas-mono.svg`: one colour, white, for the lock screen badge.
- `game-atlas-gamebar.svg`: Game Bar widget icon, one colour, to match Game Bar's own icons (#177): a white symbol in the dark theme `#FFFFFF` (#220);
  `game-atlas-gamebar-light.svg` is the light theme `#3A3C40`. Rendered to `src/GameAtlas.App/Assets/Widget` (the widget's
  manifest icons; light-theme files are `altform-lightunplated`). No teal or Ultraviolet in Game Bar.
- `store-listing-*.png`, `social-1280x640.png`, `lockup-1200x400.png`: Microsoft Store listing and repo images.
- Partner Center › Store listing › Store logos: `store-box-art-2160.png` (1:1 box art, 2160×2160, transparent),
  `store-poster-1440x2160.png` (2:3 poster art, icon and "Game Atlas" in Bitcount on `#101218`), `store-listing-300.png` (1:1 app tile icon, 300×300).

Colours: body Ultraviolet `#7A5CFF` (#179; Atlas teal `#3DDBC4` until then), screen and controls `#0B0F14`, X `#F4F7FA`,
dotted route and compass needle Atlas teal `#3DDBC4`, splash background `#101218`. Teal stays the accent inside the app.
Wordmark: "Game Atlas" in Outfit 800, tight tracking.

The app's icons in `src/GameAtlas.App/Assets` are rendered from these files at every size the package and the
window use; `GameAtlas.ico` holds 16, 24, 32, 48 (small version), 64 and 256 (full version).
