// #356: Game Atlas metadata service. The app asks this service, never IGDB: the Twitch client secret lives only in
// this Worker's secrets, answers are cached in KV for about 30 days, and calls to IGDB stay under its limits.
//
// GET  /v1/game?igdbId=… | ?steamAppId=… | ?name=…&platform=pc   → one game, or 404 { error: "not found" }
// POST /v1/games  { "games": [ { "steamAppId": "620" }, { "name": "Hades" }, … ] } (up to 20) → { "games": [ … | null ] }
// GET  /health                                                    → { ok: true }
//
// Bindings: GAMES (KV namespace); secrets IGDB_CLIENT_ID and IGDB_CLIENT_SECRET.

import { byIdQuery, byNameQuery, bySteamQuery, cacheKey, compact, parseKey, pickByName } from './igdb.js';
import { Limiter } from './limiter.js';

export const FRESH_MS = 30 * 24 * 3600 * 1000; // a found game is fresh for 30 days
export const NOT_FOUND_MS = 24 * 3600 * 1000; // "not found" is asked again after a day
const KEEP_SECONDS = 90 * 24 * 3600; // kept in KV 90 days, so a stale copy can answer while IGDB is down
export const MAX_BATCH = 20;

const limiter = new Limiter();
let memoryToken = null;

class IgdbError extends Error {}

/** Exposed for the tests: one Worker instance's state starts clean. */
export function reset() {
  memoryToken = null;
}

function json(body, status = 200, extra = {}) {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'content-type': 'application/json; charset=utf-8', 'cache-control': 'public, max-age=3600', ...extra },
  });
}

/** A Twitch app access token, from memory, then KV, then Twitch; renewed 5 minutes before it runs out. */
async function token(env, deps, force = false) {
  const now = deps.now();
  if (!force && memoryToken && memoryToken.expiresAt - 300_000 > now) return memoryToken.value;
  if (!force) {
    const kept = await env.GAMES.get('token:twitch', 'json');
    if (kept && kept.expiresAt - 300_000 > now) {
      memoryToken = kept;
      return kept.value;
    }
  }
  if (!env.IGDB_CLIENT_ID || !env.IGDB_CLIENT_SECRET) throw new IgdbError('IGDB credentials are not set');
  const url = 'https://id.twitch.tv/oauth2/token?grant_type=client_credentials'
    + `&client_id=${encodeURIComponent(env.IGDB_CLIENT_ID)}&client_secret=${encodeURIComponent(env.IGDB_CLIENT_SECRET)}`;
  const response = await deps.fetch(url, { method: 'POST' });
  if (!response.ok) throw new IgdbError(`token request failed (${response.status})`);
  const body = await response.json();
  if (!body?.access_token) throw new IgdbError('token response had no access_token');
  memoryToken = { value: body.access_token, expiresAt: now + (Number(body.expires_in) || 3600) * 1000 };
  await env.GAMES.put('token:twitch', JSON.stringify(memoryToken), { expirationTtl: Math.max(60, Number(body.expires_in) || 3600) });
  return memoryToken.value;
}

/** One IGDB call, through the limiter; a rejected token is renewed once. */
async function igdb(env, deps, endpoint, body) {
  for (let attempt = 0; attempt < 2; attempt++) {
    const bearer = await token(env, deps, attempt > 0);
    const response = await limiter.run(() => deps.fetch(`https://api.igdb.com/v4/${endpoint}`, {
      method: 'POST',
      headers: { 'Client-ID': env.IGDB_CLIENT_ID, Authorization: `Bearer ${bearer}`, Accept: 'application/json' },
      body,
    }));
    if (response.status === 401 && attempt === 0) continue;
    if (!response.ok) throw new IgdbError(`IGDB ${endpoint} answered ${response.status}`);
    return response.json();
  }
  throw new IgdbError('IGDB rejected a fresh token');
}

/** Asks IGDB for the game; null when IGDB has no such game. Throws when IGDB can't be asked. */
async function lookup(env, deps, key) {
  if (key.kind === 'igdb') return compact((await igdb(env, deps, 'games', byIdQuery(key.value)))[0]);
  if (key.kind === 'steam') {
    const link = (await igdb(env, deps, 'external_games', bySteamQuery(key.value)))[0];
    const id = typeof link?.game === 'object' ? link.game?.id : link?.game;
    if (!id) return null;
    return compact((await igdb(env, deps, 'games', byIdQuery(id)))[0]);
  }
  return compact(pickByName(await igdb(env, deps, 'games', byNameQuery(key.name)), key.name));
}

/** The answer for one key: fresh from KV, else from IGDB, else (IGDB down) the stale copy. { game, cache }. */
export async function resolve(env, deps, key) {
  const k = cacheKey(key);
  const kept = await env.GAMES.get(k, 'json');
  const now = deps.now();
  if (kept) {
    const age = now - kept.at;
    if ((kept.game && age < FRESH_MS) || (!kept.game && age < NOT_FOUND_MS)) return { game: kept.game, cache: 'hit' };
  }
  try {
    const game = await lookup(env, deps, key);
    await env.GAMES.put(k, JSON.stringify({ at: now, game }), { expirationTtl: game ? KEEP_SECONDS : NOT_FOUND_MS / 1000 });
    return { game, cache: 'miss' };
  } catch (error) {
    if (kept) return { game: kept.game, cache: 'stale' };
    throw error;
  }
}

export async function handle(request, env, deps = { fetch: (...a) => fetch(...a), now: () => Date.now() }) {
  const url = new URL(request.url);
  try {
    if (request.method === 'GET' && url.pathname === '/health') return json({ ok: true });
    if (request.method === 'GET' && url.pathname === '/v1/game') {
      const platform = url.searchParams.get('platform');
      if (platform && platform !== 'pc') return json({ error: 'only platform=pc is supported' }, 400);
      const key = parseKey(url.searchParams);
      if (!key) return json({ error: 'give igdbId, steamAppId or name' }, 400);
      const { game, cache } = await resolve(env, deps, key);
      console.log(`cache ${cache} ${key.kind}`);
      return game ? json(game, 200, { 'x-cache': cache }) : json({ error: 'not found' }, 404, { 'x-cache': cache });
    }
    if (request.method === 'POST' && url.pathname === '/v1/games') {
      let body;
      try { body = await request.json(); } catch { return json({ error: 'body must be JSON' }, 400); }
      const items = Array.isArray(body?.games) ? body.games : null;
      if (!items || items.length === 0) return json({ error: 'give games: [ … ]' }, 400);
      if (items.length > MAX_BATCH) return json({ error: `at most ${MAX_BATCH} games per call` }, 400);
      const games = await Promise.all(items.map(async item => {
        const key = item && typeof item === 'object' ? parseKey(item) : null;
        if (!key) return null;
        try {
          const { game, cache } = await resolve(env, deps, key);
          console.log(`cache ${cache} ${key.kind}`);
          return game;
        } catch {
          return null;
        }
      }));
      return json({ games });
    }
    return json({ error: 'not found' }, 404);
  } catch (error) {
    // Never echo upstream details or anything that could carry a credential.
    console.log(`error ${error instanceof IgdbError ? error.message : 'unexpected'}`);
    return json({ error: 'metadata unavailable, try again later' }, 502, { 'cache-control': 'no-store' });
  }
}

export default {
  fetch: (request, env) => handle(request, env),
};
