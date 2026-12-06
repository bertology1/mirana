# Store logos

Wherever Game Atlas refers to a store (game tiles, the details line, Library filters, Settings, drawers, search,
toasts), it shows the store's logo and **no text**. The store's name stays the accessible name, so screen readers
announce it. Code: `StoreIcons.Mark()` / `StoreIcons.Logo()`. An `.svg` wins over a `.png` of the same name; with
neither, a monogram stands in.

| File | Store | Supplied | Notes |
|---|---|---|---|
| `steam.png` | Steam | Project owner, 2026-12-06 | Full-colour mark, trimmed to a square with transparent corners. |
| `epic.png` | Epic Games | Project owner, 2026-12-06 | Recoloured to **white** (supplied in black) so it shows on the dark UI. |
| `gog.png` | GOG | Project owner, 2026-12-06 | Full-colour mark; the white surround was made transparent. |
| `xbox.png` | Xbox | Project owner, 2026-12-06 | Full-colour mark, as supplied. |

All four are 256 × 256 PNGs, decoded at the size they're shown.

## Before a public release
- Confirm each file matches the store's **official** brand download and follow its guidelines:
  [Steamworks branding](https://partner.steamgames.com/doc/marketing/branding),
  [Microsoft trademark & brand guidelines](https://www.microsoft.com/en-us/legal/intellectualproperty/trademarks),
  Epic Games' and GOG's press/brand pages.
- **Xbox:** Microsoft's guidelines generally require permission for third-party use of the Xbox sphere. Ask first.
- **GOG:** no public guideline was found. Ask GOG.
- Keep the trademark notices in *Settings › About › Trademarks*.
