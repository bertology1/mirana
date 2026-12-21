# Game Atlas metadata service (#356)

A small Cloudflare Worker between the app and [IGDB](https://api-docs.igdb.com/). The app asks this service for a
game's synopsis and basic facts; the service asks IGDB, caches the answer in KV for about 30 days and stays under
IGDB's limits (about 4 requests a second, at most 8 open). **The app never talks to IGDB or Twitch and never holds
the IGDB credentials.**

## API

| Call | Answer |
|---|---|
| `GET /v1/game?steamAppId=620` | one game (below), or `404 {"error":"not found"}` |
| `GET /v1/game?igdbId=113112` | the same, by IGDB id |
| `GET /v1/game?name=Hades&platform=pc` | the same, by exact name (PC only) |
| `POST /v1/games` with `{"games":[{"steamAppId":"620"},{"name":"Hades"}]}` | `{"games":[game or null, …]}`, up to 20 |
| `GET /health` | `{"ok":true}` |

A game: `{ igdbId, title, synopsis, genres[], released ("2020-09-17"), developer, rating (0–100), cover, screenshots[], source: "IGDB" }`.
`cover` and `screenshots` are IGDB image ids (`https://images.igdb.com/igdb/image/upload/t_cover_big/<id>.jpg`).
The `x-cache` header says `hit`, `miss` or `stale` (IGDB unreachable, the kept copy answered); the Worker logs one
`cache …` line per game, so the hit rate shows in the Cloudflare logs. Unknown games are remembered for a day.

## Setting it up (project owner)

1. Create a Twitch developer application (https://dev.twitch.tv/console) for IGDB: you get a Client ID and a Client Secret.
2. In Cloudflare: create an API token that can edit Workers and KV, note the account id, and create a KV namespace:
   `npx wrangler kv namespace create GAMES`.
3. In the GitHub repository settings:
   - Secrets: `CLOUDFLARE_API_TOKEN`, `CLOUDFLARE_ACCOUNT_ID`, `IGDB_CLIENT_ID`, `IGDB_CLIENT_SECRET`.
   - Variables: `METADATA_KV_ID` (the namespace id), and once deployed `METADATA_SERVICE_URL`
     (for example `https://game-atlas-metadata.<subdomain>.workers.dev`) for the app's build.
4. Actions › Metadata service › Run workflow. It runs the tests, deploys, and copies the IGDB credentials into the
   Worker's own secrets.

The IGDB secrets are used **only** by `.github/workflows/metadata-service.yml`. The app's build (`ci.yml`) gets only
the public service URL. If the secret is ever exposed, regenerate it in the Twitch console, update the GitHub secret
and run the workflow again.

## Before a public release

- Confirm IGDB's terms cover a public Microsoft Store app; the app shows "Data from IGDB" under IGDB text and in About.
- The Steam link uses IGDB's `external_games` with `external_game_source = 1` (Steam). If IGDB changes that field,
  Steam lookups return "not found" and the app falls back to the name.

## Tests

`npm test` (Node 22, no packages to install).
