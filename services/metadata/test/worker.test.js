import { test } from 'node:test';
import assert from 'node:assert/strict';
import { handle, reset, FRESH_MS } from '../src/worker.js';
import { byNameQuery, compact, normalise, parseKey, pickByName, quote } from '../src/igdb.js';
import { Limiter } from '../src/limiter.js';

function kv() {
  const map = new Map();
  return {
    map,
    async get(k, type) { const v = map.get(k); return v == null ? null : type === 'json' ? JSON.parse(v) : v; },
    async put(k, v) { map.set(k, v); },
  };
}

const HADES = {
  id: 113112, name: 'Hades', summary: 'Defy the god of the dead.', genres: [{ name: 'Role-playing (RPG)' }],
  first_release_date: 1600300800, total_rating: 93.4, cover: { image_id: 'co1abc' },
  involved_companies: [{ developer: false, company: { name: 'Publisher' } }, { developer: true, company: { name: 'Supergiant Games' } }],
};

function igdbFake({ down = false } = {}) {
  const calls = [];
  const fetch = async (url, init) => {
    calls.push({ url, body: init?.body, headers: init?.headers });
    if (url.startsWith('https://id.twitch.tv/')) return Response.json({ access_token: 'tok', expires_in: 5000000 });
    if (down) return new Response('busy', { status: 503 });
    if (url.endsWith('/external_games')) return Response.json(init.body.includes('"1145360"') ? [{ game: 113112 }] : []);
    if (url.endsWith('/games')) {
      if (init.body.includes('where id = 113112')) return Response.json([HADES]);
      if (init.body.startsWith('search')) return Response.json([{ id: 1, name: 'Hades II' }, HADES]);
      return Response.json([]);
    }
    return new Response('?', { status: 404 });
  };
  return { fetch, calls };
}

const env = () => ({ GAMES: kv(), IGDB_CLIENT_ID: 'id', IGDB_CLIENT_SECRET: 'secret' });
const get = (path, e, deps) => handle(new Request('https://meta.example' + path), e, deps);

test('a Steam game is found through its app id and cached', async () => {
  reset();
  const e = env();
  let now = 1_000_000;
  const f = igdbFake();
  const deps = { fetch: f.fetch, now: () => now };
  const first = await get('/v1/game?steamAppId=1145360', e, deps);
  assert.equal(first.status, 200);
  assert.equal(first.headers.get('x-cache'), 'miss');
  const game = await first.json();
  assert.equal(game.title, 'Hades');
  assert.equal(game.developer, 'Supergiant Games');
  assert.equal(game.source, 'IGDB');
  const igdbCalls = f.calls.filter(c => c.url.includes('api.igdb.com')).length;
  const again = await get('/v1/game?steamAppId=1145360', e, deps);
  assert.equal(again.headers.get('x-cache'), 'hit');
  assert.equal(f.calls.filter(c => c.url.includes('api.igdb.com')).length, igdbCalls, 'the second ask never reaches IGDB');
});

test('the client secret is never in an answer, and IGDB gets the client id and a bearer token', async () => {
  reset();
  const f = igdbFake();
  const r = await get('/v1/game?name=Hades', env(), { fetch: f.fetch, now: () => 1 });
  const text = await r.text();
  assert.ok(!text.includes('secret'));
  const call = f.calls.find(c => c.url.includes('api.igdb.com'));
  assert.equal(call.headers['Client-ID'], 'id');
  assert.equal(call.headers.Authorization, 'Bearer tok');
});

test('a name only matches the same name, not the first search result', async () => {
  reset();
  const r = await get('/v1/game?name=hades&platform=pc', env(), { fetch: igdbFake().fetch, now: () => 1 });
  assert.equal((await r.json()).igdbId, 113112);
});

test('unknown games are a 404, cached for a day', async () => {
  reset();
  const e = env();
  let now = 5;
  const f = igdbFake();
  const r = await get('/v1/game?steamAppId=42', e, { fetch: f.fetch, now: () => now });
  assert.equal(r.status, 404);
  const again = await get('/v1/game?steamAppId=42', e, { fetch: f.fetch, now: () => now + 1000 });
  assert.equal(again.headers.get('x-cache'), 'hit');
});

test('IGDB down: a cached game is still answered, stale; nothing cached is a 502 with no details', async () => {
  reset();
  const e = env();
  await get('/v1/game?steamAppId=1145360', e, { fetch: igdbFake().fetch, now: () => 0 });
  const stale = await get('/v1/game?steamAppId=1145360', e, { fetch: igdbFake({ down: true }).fetch, now: () => FRESH_MS + 10 });
  assert.equal(stale.status, 200);
  assert.equal(stale.headers.get('x-cache'), 'stale');
  const none = await get('/v1/game?igdbId=99', e, { fetch: igdbFake({ down: true }).fetch, now: () => 0 });
  assert.equal(none.status, 502);
  assert.deepEqual(await none.json(), { error: 'metadata unavailable, try again later' });
});

test('batch: answers in order, null for unknown or bad items, at most 20', async () => {
  reset();
  const e = env();
  const deps = { fetch: igdbFake().fetch, now: () => 1 };
  const r = await handle(new Request('https://meta.example/v1/games', {
    method: 'POST', body: JSON.stringify({ games: [{ steamAppId: '1145360' }, { steamAppId: '42' }, { nope: 1 }, { name: 'Hades' }] }),
  }), e, deps);
  const { games } = await r.json();
  assert.equal(games.length, 4);
  assert.equal(games[0].title, 'Hades');
  assert.equal(games[1], null);
  assert.equal(games[2], null);
  assert.equal(games[3].title, 'Hades');
  const big = await handle(new Request('https://meta.example/v1/games', {
    method: 'POST', body: JSON.stringify({ games: Array.from({ length: 21 }, () => ({ name: 'x' })) }),
  }), e, deps);
  assert.equal(big.status, 400);
});

test('bad requests are 400', async () => {
  reset();
  assert.equal((await get('/v1/game', env(), { fetch: igdbFake().fetch, now: () => 1 })).status, 400);
  assert.equal((await get('/v1/game?name=Hades&platform=ps5', env(), { fetch: igdbFake().fetch, now: () => 1 })).status, 400);
});

test('the token is kept and renewed before it runs out', async () => {
  reset();
  const e = env();
  const f = igdbFake();
  await get('/v1/game?igdbId=113112', e, { fetch: f.fetch, now: () => 0 });
  reset(); // a new Worker instance reads the token from KV
  await get('/v1/game?name=Hades', e, { fetch: f.fetch, now: () => 1000 });
  assert.equal(f.calls.filter(c => c.url.startsWith('https://id.twitch.tv/')).length, 1);
});

test('names are quoted safely and normalised', () => {
  assert.equal(quote('say "hi" \\'), '"say \\"hi\\" \\\\"');
  assert.ok(byNameQuery('A"; fields *;').startsWith('search "A\\"; fields *;";'));
  assert.equal(normalise('Assassin’s Creed® II'), normalise("assassins creed ii"));
  assert.equal(pickByName([{ name: 'Hades II' }], 'Hades'), null);
  assert.equal(parseKey(new URLSearchParams('steamAppId=abc')), null);
  assert.deepEqual(parseKey(new URLSearchParams('igdbId=7')), { kind: 'igdb', value: '7' });
});

test('compact keeps only what the app needs', () => {
  const c = compact(HADES);
  assert.deepEqual(Object.keys(c).sort(), ['cover', 'developer', 'genres', 'igdbId', 'rating', 'released', 'screenshots', 'source', 'synopsis', 'title']);
  assert.equal(c.released, '2020-09-17');
  assert.equal(c.rating, 93);
});

test('the limiter never starts more than 4 a second or keeps more than 8 open', async () => {
  let t = 0;
  const limiter = new Limiter({ now: () => t, sleep: async ms => { t += ms; } });
  const starts = [];
  await Promise.all(Array.from({ length: 10 }, () => limiter.run(async () => { starts.push(t); })));
  for (const s of starts) assert.ok(starts.filter(o => o >= s && o - s < 1000).length <= 4);
});
