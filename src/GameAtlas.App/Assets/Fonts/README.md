# Fonts

| File | Font | Source | Licence |
|---|---|---|---|
| `Outfit.ttf` | Outfit (variable, wght 100–900) | npm `@fontsource-variable/outfit` 5.3.0, `outfit-latin-wght-normal.woff2` | SIL OFL 1.1 (`Outfit-OFL.txt`) |
| `Inter.ttf` | Inter (variable, wght 100–900) | npm `@fontsource-variable/inter` 5.3.0, `inter-latin-wght-normal.woff2` | SIL OFL 1.1 (`Inter-OFL.txt`) |
| `PixelifySans.ttf` | Pixelify Sans (variable) | github.com/google/fonts `ofl/pixelifysans` | SIL OFL 1.1 (`PixelifySans-OFL.txt`) |
| `Rubik.ttf` | Rubik (variable) | github.com/google/fonts `ofl/rubik` | SIL OFL 1.1 (`Rubik-OFL.txt`) |
| `PressStart2P.ttf` | Press Start 2P | github.com/google/fonts `ofl/pressstart2p` | SIL OFL 1.1 (`PressStart2P-OFL.txt`) |
| `AtkinsonHyperlegibleNext.ttf` | Atkinson Hyperlegible Next (variable) | github.com/google/fonts `ofl/atkinsonhyperlegiblenext` | SIL OFL 1.1 (`AtkinsonHyperlegibleNext-OFL.txt`) |
| `VT323.ttf` | VT323 | github.com/google/fonts `ofl/vt323` | SIL OFL 1.1 (`VT323-OFL.txt`) |
| `ChakraPetch-Regular.ttf`, `ChakraPetch-SemiBold.ttf` | Chakra Petch | github.com/google/fonts `ofl/chakrapetch` | SIL OFL 1.1 (`ChakraPetch-OFL.txt`) |

The second group is for Settings › Home screen › Font style (#82), used unchanged. Pixel grids, measured from the
outlines (font pixels per em): Press Start 2P 8, VT323 12.5, Pixelify Sans about 11. They're only drawn at sizes where
that grid lands on whole screen pixels (`FontStyles.SnapSize`).

Outfit and Inter were converted from WOFF2 to TrueType with fontTools (lossless), with the family name set to plain "Outfit" / "Inter" so
XAML can reference `ms-appx:///Assets/Fonts/Outfit.ttf#Outfit`. Latin subset; other scripts fall back to Segoe UI
Variable. Bundled in the package, so they work offline.
