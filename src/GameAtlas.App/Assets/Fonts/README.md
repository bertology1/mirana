# Fonts

All SIL Open Font License 1.1; each ships with its licence file, and Settings › About › Licences lists them (#221).

| File | Font | Used for | Source | Licence |
|---|---|---|---|---|
| `Outfit.ttf` | Outfit (variable, wght 100–900) | Atlas titles | npm `@fontsource-variable/outfit` 5.3.0, `outfit-latin-wght-normal.woff2` | `Outfit-OFL.txt` |
| `Inter.ttf` | Inter (variable, wght 100–900) | Atlas text | npm `@fontsource-variable/inter` 5.3.0, `inter-latin-wght-normal.woff2` | `Inter-OFL.txt` |
| `DotGothic16.ttf` | DotGothic16 Regular | Famicom style | github.com/google/fonts `ofl/dotgothic16/DotGothic16-Regular.ttf` | `DotGothic16-OFL.txt` |
| `BitcountPropSingle.ttf` | Bitcount Prop Single, weight 500 | Bitcount style | github.com/google/fonts `ofl/bitcountpropsingle` (variable font) | `BitcountPropSingle-OFL.txt` |
| `AtkinsonHyperlegibleNext.ttf` | Atkinson Hyperlegible Next (variable) | Accessibility › Easy-read text | github.com/google/fonts `ofl/atkinsonhyperlegiblenext` | `AtkinsonHyperlegibleNext-OFL.txt` |

Pixel grids, measured from the outlines (font pixels per em): DotGothic16 16 (62.5 of 1000 units), Bitcount 20 (dots
50 units apart). They're only drawn at sizes where that grid lands on whole screen pixels (`FontStyles.SnapSize`).

Bitcount Prop Single is the Google Fonts variable font fixed with fontTools' instancer at wght 500 (CRSV 0.5, ELSH 0,
ELXP 0, slnt 0, the defaults) and named plain "Bitcount Prop Single" Regular, so it reads well at arm's length and
XAML can reference `ms-appx:///Assets/Fonts/BitcountPropSingle.ttf#Bitcount Prop Single`.

Outfit and Inter were converted from WOFF2 to TrueType with fontTools (lossless), with the family name set to plain
"Outfit" / "Inter". Latin subset; other scripts fall back to Segoe UI Variable. Bundled in the package, so they work
offline.

#221 removed Pixel Modern (Pixelify Sans + Rubik), Arcade (Press Start 2P) and CRT Terminal (VT323 + Chakra Petch)
and their files. No fan recreations of any game company's fonts are shipped.
