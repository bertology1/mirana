# Game Atlas for SteamOS (test plugin)

A [Decky Loader](https://github.com/SteamDeckHomebrew/decky-loader) plugin that puts a row of your recently played Steam
games in place of Steam's Home. This is the feasibility test (#385): the rest of the SteamOS version waits for its result.

- `src/index.tsx` replaces the `/library/home` page; `src/Home.tsx` is our Home; `src/Panel.tsx` the Quick Access panel.
- `src/health.ts` decides when to stand aside for Steam's Home (#386). `src/steam.ts` is the only file that touches Steam.
- No Python part and no root. It makes no network requests of its own and saves one small setting.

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
