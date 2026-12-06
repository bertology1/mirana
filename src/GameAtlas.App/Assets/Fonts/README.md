# Fonts

| File | Font | Source | Licence |
|---|---|---|---|
| `Outfit.ttf` | Outfit (variable, wght 100–900) | npm `@fontsource-variable/outfit` 5.3.0, `outfit-latin-wght-normal.woff2` | SIL OFL 1.1 (`Outfit-OFL.txt`) |
| `Inter.ttf` | Inter (variable, wght 100–900) | npm `@fontsource-variable/inter` 5.3.0, `inter-latin-wght-normal.woff2` | SIL OFL 1.1 (`Inter-OFL.txt`) |

Converted from WOFF2 to TrueType with fontTools (lossless), with the family name set to plain "Outfit" / "Inter" so
XAML can reference `ms-appx:///Assets/Fonts/Outfit.ttf#Outfit`. Latin subset; other scripts fall back to Segoe UI
Variable. Bundled in the package, so they work offline.
