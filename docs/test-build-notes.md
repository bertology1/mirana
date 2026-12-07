# What's in this build

**First check:** press **View** to open the Device drawer. The version shown there must match this build's version
(it is in the installer's last lines: "Installed GameAtlas 0.4.x.0"). If it is older, the install didn't take: run
`Install-GameAtlas.ps1` again from this folder and read its last lines.

## Library (#63, #61)
- Open **Library** (RB). Tiles are tall 2:3 store posters, 7 per row, with 32 px gaps.
- A game with no poster shows a coloured poster with its title in the bottom-left corner.
- The focused tile grows a little and gets a white ring plus a glow in the art's colour. The ring is never cut
  off, even on the edge tiles.
- Press **Up** from the top row. The filter pills (All, Installed, store logos) get focus. Use **Left/Right** to
  change the filter, and **Down** or **B** to go back to the games.
- **Y** changes the sort (top right). **X** opens Game options.

## Game options drawer (#62)
- In the Library or on Home, focus a game and press **X**. A drawer slides in from the right, showing the game's
  header art on top.
- The rows: Play, Change artwork, Reset artwork, Favourite ‹Off/On›, Lossless Scaling (only if it is installed),
  Wrong game?, About this game, and Hide from Home.
- Set **Favourite** to On with **Left/Right**. The game moves to the start of Home.
- **Hide from Home** takes the game off the Home row; it stays in the Library.
- **About this game** opens a page with store, play time, genres, release, developer, publisher, scores and the
  description.
- **B** always closes the drawer.

## Change artwork (#56, #65)
- Game options › **Change artwork**. The tabs along the top are labelled (Cover, Poster, Background, Logo, Icon);
  switch them with LB/RB.
- Covers, posters and icons sit one per column, 224 px wide. Backgrounds and logos are twice as wide, two per row.
- The focus ring is not clipped at the edges. At 1280×800 all the button hints fit at the bottom.

## Library sync (#64)
- On first start after installing, the bottom-left of the hint bar shows "Syncing library · artwork for
  <game>", a count ("3 of 10") and a progress bar.
- Art is fetched for installed games only, one per second. The sync pauses while Game Atlas is in the background.
- When it finishes, a toast says "Library synced · N games, M new artworks".
- **Settings › Library › Clear saved artwork** fetches the art again; art you picked yourself is kept.

## Settings (#57)
- Open **Settings**. Categories are in a rail on the left, and store accounts are shown as cards with store logos.

## SteamGridDB (#46) (not visible)
- A game with no SteamGridDB art is remembered and not looked up again for 14 days, so syncs get faster.

## Installing (versioning)
- This build installs over your previous test build as an update, keeping your settings and artwork. You no longer
  need to uninstall first.
