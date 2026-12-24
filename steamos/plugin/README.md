# Game Atlas for SteamOS

A [Decky Loader](https://github.com/SteamDeckHomebrew/decky-loader) plugin that puts Game Atlas's Home and Library in place of
Steam's, for Steam games. It adds a For You page, and settings in its Quick Access panel.

- `src/index.tsx` replaces the `/library/home` and `/library` pages; `src/Home.tsx` (four layouts, #397) and
  `src/Library.tsx` are ours, and `src/ForYou.tsx` is a page of its own. They're built from `src/Rail.tsx` (the sidebar, #396),
  `src/Grid.tsx`, `src/parts.tsx` and `src/style.ts`; `src/Panel.tsx` is the Quick Access panel.
- `src/details.ts` keeps the installed games' descriptions (localStorage) and logos (Cache API).
- `src/Backdrop.tsx` and `src/duotone.ts` are the Windows app's backdrop. `src/shapes.ts` follows square artwork. `src/standIn.tsx` keeps
  other plugins from changing our screens; when one tries, `src/index.tsx` moves our patch behind it.
- `src/Status.tsx` shows network, battery and time (#399). `src/swipe.ts` moves from one of our pages to the next (#400).
- `src/Splash.tsx` is a test (#408), off by default and only in betas: a splash while a game starts, gone at the first sign of a prompt.
- `src/health.ts` decides when to stand aside for Steam's own screen (#386). `src/steam.ts` is the only file that reads Steam.
- `src/gameMenu.tsx` opens Steam's own game menu on ☰, found by what its code looks like; without it, a short one of ours.
- `src/games.ts` holds the rules: order, categories, what counts as beaten. `src/recommend.ts` holds
  For You's (#390); nothing about play leaves the device. `src/fonts.ts` is generated: Latin subsets of the
  Windows app's Bitcount and Inter files, as base64.
- No Python part and no root. The only site it contacts is GitHub, to look for a newer version (`src/updates.ts`): at most
  once a day by itself, never while a game runs. Decky does the installing, after asking.

```bash
npm ci
npm run check
npm run build
npm test
```

`npm test` runs the built plugin in a small stand-in for Steam (`test/steam.mjs`). It can't show how Steam's own controller
focus behaves, or sleep and wake: only a device can.

The "SteamOS plugin" workflow sets the version (`<major>.<minor>` from `package.json`, then the run number) and puts the
newest beta ZIP at one fixed link, in the `steamos-beta` pre-release. How to install and what to test: `WHATS-NEW.md`.

## A stable release

Run the "SteamOS plugin" workflow by hand with **stable** ticked. It builds the chosen branch as a finished version and publishes
it as `steamos-v<version>`. (GitHub offers this only once the workflow file is on the default branch.)
