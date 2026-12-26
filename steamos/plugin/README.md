# Game Atlas for SteamOS

A [Decky Loader](https://github.com/SteamDeckHomebrew/decky-loader) plugin that puts Game Atlas's Home and Library in place of
Steam's, for Steam games. It adds a For You page, and settings in its Quick Access panel.

- `src/index.tsx` replaces the `/library/home` and `/library` pages with one screen, `src/Atlas.tsx` (#431): the sidebar, status and backdrop
  stay, and the view changes inside it without leaving Steam's page. The views are `src/Home.tsx` (four layouts, #397), `src/Library.tsx`
  and `src/ForYou.tsx`. They're built from `src/Rail.tsx` (the sidebar, #396),
  `src/Grid.tsx`, `src/parts.tsx` and `src/style.ts`; `src/Panel.tsx` is the Quick Access panel.
- `src/details.ts` keeps the installed games' descriptions (localStorage) and logos (Cache API).
- For You has three tabs on L2/R2 (#436): Deals in `src/ForYou.tsx`, Buzz in `src/Buzz.tsx` (#434), You in `src/You.tsx` (#438). `src/spots.ts` remembers what was selected
  in each. `src/shop.ts` asks Steam's store (#433, #434), `src/StoreRows.tsx` draws the rows, `src/genres.tsx` the genre icons. `src/kept.ts` and `src/art.ts` keep it all on the device (#432):
  prices and charts for 6 hours, the popular games "You might like" picks from for a week (their prices for 6 hours too), pictures up to about 100 MB; what's kept shows first.
- Buzz's charts (#441) are Steam's own, asked for directly: it gives them without a key, so no service of ours is in between. Most played and Top sellers come with their
  places of a week ago. Steam has no list of what's rising: Trending is what climbed most since then among the 100 played most.
- You's "Owned, not played yet" (#438) lists the player's own games without any time played, installed or not, by Steam's `rt_purchased_time`, the last one first.
- `src/SaleBanner.tsx` and `src/sales.ts` show Steam's big sales (#437) and what's coming up (#439). Their dates are in `../sales.json`: built in, and asked once a day from the
  `steamos-beta` release. To add one, edit that file on the working branch; the workflow puts it there. Big sales go in `sales`, with `look`
  winter, spring, summer or autumn; themed fests in `fests`, with violet, amber, teal or rose. The dates come from Steamworks'
  [upcoming events](https://partner.steamgames.com/doc/marketing/upcoming_events). While something's on, its art comes from Steam's announcement of it, through the store's
  events feed. That isn't documented; when it changes, our own drawings stay.
- `src/Backdrop.tsx` and `src/duotone.ts` are the Windows app's backdrop. `src/shapes.ts` follows square artwork. `src/standIn.tsx` keeps
  other plugins from changing our screens; when one tries, `src/index.tsx` moves our patch behind it.
- `src/Status.tsx` shows network, battery and time (#399). `src/swipe.ts` moves from one view to the next (#400).
- `WHATS-NEW.md` has the release notes (#443). `src/Notes.tsx` shows them in the panel (#442), and the release pages have them above `ABOUT.md`; `notes.mjs` reads the file for both.
  Add a line under `## Next` with every change: `- New:`, `- Better:` or `- Fixed:`, in words for players, or `- Inside:` for what nobody can see, which isn't shown. The build puts
  its version and date in place of `Next`. Once a build is out, name those lines after it before adding the next ones: `node notes.mjs next 1.0.41`. The build fails without a new line.
- The Privacy row (#445, `src/Notes.tsx`) and the SteamOS part of `PRIVACY.md` (#446) say what's kept and who is contacted. `test/notes.test.mjs` lists those places
  and fails when the code has another: then both texts change in the same build.
- `src/health.ts` decides when to stand aside for Steam's own screen (#386). `src/steam.ts` is the only file that reads Steam.
- `src/gameMenu.tsx` opens Steam's own game menu on ☰, found by what its code looks like; without it, a short one of ours.
- `src/games.ts` holds the rules: order, categories, what counts as beaten. `src/recommend.ts` holds
  For You's (#390); nothing about play leaves the device. `src/fonts.ts` is generated: Latin subsets of the
  Windows app's Bitcount and Inter files, as base64, regular weight only (#440).
- `main.py` is the Python part, for what only the system can tell (#425, #426): the battery's readings and health, and free space. It reads
  `/sys/class/power_supply`, on battery and while a game runs only, every 30 seconds, and keeps 30 days in Decky's settings folder for this
  plugin (`power.json`). `src/device.ts` talks to it, `src/YourDevice.tsx` shows it. `src/sessions.ts` keeps the play time by day (#423).
- No root. It contacts GitHub, to look for a newer version (`src/updates.ts`): at most once a day by itself, never while a game runs; Decky
  does the installing, after asking. And Steam's public news (`src/news.ts`), with a game's number only.
  And Steam's open web API (`src/shop.ts`), without a key: the account's number for its public wishlist, and the country for prices,
  never what the player likes. The store's
  pictures come from Steam's picture servers.

```bash
npm ci
npm run check
npm run build
npm test
```

`npm test` needs Python 3 too, for `main.py`. It runs the built plugin in a small stand-in for Steam (`test/steam.mjs`). It can't show how Steam's own controller
focus behaves, or sleep and wake: only a device can.

The "SteamOS plugin" workflow sets the version (`<major>.<minor>` from `package.json`, then the run number) and puts the
newest beta ZIP at one fixed link, in the `steamos-beta` pre-release. How to install: `ABOUT.md`.

## A stable release

Run the "SteamOS plugin" workflow by hand with **stable** ticked. It builds the chosen branch as a finished version and publishes
it as `steamos-v<version>`. (GitHub offers this only once the workflow file is on the default branch.)
