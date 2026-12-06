# Grid and tiles (#61)

One grid for every artwork grid in the app: the Library, Change artwork and any future grid.

| | 1080p | Scales |
|---|---|---|
| Column | 224 px | with the screen |
| Gap (rows and columns) | 32 px | with the screen |
| Poster (2:3) | 224 × 336 | |
| Square (cover, icon) | 224 × 224 | |
| Wide art (background, logo) | 2 columns = 480 px wide | |

- **Focus:** 1.04× scale, a 3 px white ring on the card's edge and a 6 px glow outside it in the art's colour.
  Exactly one focused element; states such as "In use" are a badge, never a second frame.
- **No clipping:** every scrolling or clipping container that holds tiles keeps at least 16 px of room inside its
  edge (ring + glow + scale growth is about 14 px).

The numbers live in `src/GameAtlas.App/Controls/TileGrid.cs`; views use `TileGrid.Fit(width, columns)` to get the
column and gap that fill their width at the 224 : 32 ratio.

Home's row is separate: larger square tiles that grow 1.08× (#29).
