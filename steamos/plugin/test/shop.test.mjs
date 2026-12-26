// #432, #433, #434: what For You shows of Steam's store, and how it's kept.
import assert from 'node:assert/strict';
import { afterEach, beforeEach, test } from 'node:test';
import { $, act, app, calls, openForYou, openHome, resetSteam, say, start, steam, stop, wait } from './steam.mjs';

const RPG = 122, PUZZLE = 1664;
const ID = '76561197960287930';
const realNow = Date.now;
const onError = console.error;
let plugin = null;
let asked, wishes, store, most, soon, broken;
const cache = new Map();
globalThis.caches = window.caches = { open: async (name) => ({
  put: async (k, r) => { cache.set(`${name} ${k.url ?? k}`, await r.blob()); }, delete: async (k) => cache.delete(`${name} ${k.url ?? k}`),
  keys: async () => [...cache.keys()].filter((k) => k.startsWith(`${name} `)).map((k) => ({ url: k.slice(name.length + 1) })),
  match: async (r) => { const b = cache.get(`${name} ${r.url ?? r}`); return b && new Response(b); },
}) };
globalThis.fetch = async () => new Response('', { status: 404 });

const now = () => Math.floor(Date.now() / 1000);
const assets = (id) => ({ asset_url_format: `steam/apps/${id}/\${FILENAME}?t=1`, library_capsule: 'p.jpg' });
const sale = (appid, off, more = {}) => ({ appid, name: `Wish ${appid}`, success: 1, visible: true, type: 0, assets: assets(appid),
  best_purchase_option: { discount_pct: off, formatted_final_price: '₱65.80', formatted_original_price: '₱329.00', active_discounts: [{ discount_end_date: now() + 7200 }], ...more } });
const game = (appid, tagids, more = {}) => ({ appid, name: `Hit ${appid}`, success: 1, visible: true, type: 0, tagids, assets: assets(appid), ...more });
const apps = () => [1, 2, 3].map((i) => app(i, i, { store_tag: [RPG], minutes_playtime_forever: 600 }));

beforeEach(() => {
  localStorage.clear(); cache.clear(); asked = []; broken = false;
  localStorage.setItem('game-atlas.update-check', String(Date.now()));
  Object.assign(steam, { folders: [], earned: {}, country: 'PH' });
  wishes = [{ appid: 50, priority: 2 }, { appid: 51, priority: 1 }, { appid: 52, priority: 0 }];
  store = { 50: sale(50, 80), 51: sale(51, 25), 52: { ...sale(52, 0), best_purchase_option: { discount_pct: 0, formatted_final_price: '₱9' } } };
  most = [game(1, [RPG]), game(70, [RPG]), game(71, [PUZZLE]), game(72, [RPG], { type: 6 }), game(73, [RPG], { content_descriptorids: [3] })];
  soon = [game(80, [RPG], { release: { coming_soon_display: 'text_tba' } })];
  steam.deckyFetch = async (url) => {
    const u = new URL(url);
    if (!u.pathname.includes('Service')) return u.host.includes('steamstatic') && !broken ? new Response(new Blob(['x'.repeat(50)], { type: 'image/jpeg' })) : new Response('', { status: 404 });
    const input = JSON.parse(u.searchParams.get('input_json'));
    const name = u.pathname.split('/')[2];
    asked.push([name, input]);
    if (broken) throw new Error('offline');
    const response = { GetWishlist: () => (wishes ? { items: wishes } : {}), GetItems: () => ({ store_items: input.ids.map(({ appid }) => { const { assets: a, ...s } = store[appid]; return input.data_request.include_assets ? { ...s, assets: a } : s; }) }),
      GetMostPlayedGames: () => ({ ranks: most.map((item, i) => ({ rank: i + 1, peak_in_game: 123456, item })) }), Query: () => ({ store_items: soon }) }[name]();
    return new Response(JSON.stringify({ response }));
  };
  console.error = () => {};
});
afterEach(async () => { if (plugin) await stop(plugin); plugin = null; Date.now = realNow; steam.deckyFetch = undefined; delete window.App; console.error = onError; });
const begin = async (list = apps()) => { resetSteam(list); window.App = { m_CurrentUser: { strSteamID: ID } }; plugin = await start(); };
const settle = async () => { for (let i = 0; i < 6; i++) await wait(10); };
const offers = () => [...document.querySelectorAll('.ga-offer')].map((e) => e.getAttribute('aria-label'));
const later = (ms) => { Date.now = () => realNow() + ms; };
const restart = async () => { await stop(plugin); await begin(); await settle(); };
const HOUR = 3_600_000;

test("wishlist sales in the player's currency, the largest first; A opens the store page", async () => {
  await begin();
  await openForYou();
  await settle();
  assert.deepEqual(offers(), ['Wish 50, 80% off, ₱65.80', 'Wish 51, 25% off, ₱65.80', 'Hit 70, Peak 123k', 'Hit 80, Coming soon']);
  assert.equal($('.ga-offers .ga-tag').textContent, '-80%');
  assert.ok(asked.filter(([n]) => n === 'GetItems').every(([, i]) => i.context.country_code === 'PH'));
  assert.deepEqual(asked.filter(([n]) => n === 'GetItems').map(([, i]) => [i.ids.map((x) => x.appid), !!i.data_request.include_assets]), [[[51, 50, 52], false], [[50, 51], true]]); // pictures for discounted ones only
  await act(() => $('.ga-offer').click());
  assert.deepEqual(calls, [['web', 'https://store.steampowered.com/app/50']]);
});

test('what is kept shows at once after a restart, offline too, with its picture; nothing is asked before it is old', async () => {
  await begin();
  await openForYou();
  await settle();
  asked = [];
  await restart();
  broken = true;
  await openForYou();
  assert.equal(offers().length, 4); // at once
  assert.match($('.ga-offer img').getAttribute('src'), /^blob:/);
  await settle();
  assert.deepEqual(asked, []);
  // After 7 hours prices are asked again, the charts aren't; a failure leaves what's kept.
  later(7 * HOUR);
  store[50].best_purchase_option.active_discounts[0].discount_end_date = 1;
  await restart();
  await openForYou();
  await settle();
  assert.deepEqual(asked.map(([n]) => n), ['GetWishlist']);
  assert.deepEqual(offers(), ['Hit 70, Peak 123k', 'Hit 80, Coming soon']); // both sales ended meanwhile
});

test('new prices wait for the next visit: nothing moves while For You is open', async () => {
  await begin();
  await openForYou();
  await settle();
  const ends = [{ discount_end_date: now() + 40 * 3600 }];
  await stop(plugin);
  const kept = JSON.parse(localStorage.getItem(`game-atlas.sales.${ID}`));
  kept.value.forEach((s) => { s.ends = ends[0].discount_end_date; });
  localStorage.setItem(`game-atlas.sales.${ID}`, JSON.stringify(kept));
  later(7 * HOUR);
  store = { 50: sale(50, 10, { active_discounts: ends }), 51: sale(51, 90, { active_discounts: ends }), 52: store[52] };
  await begin();
  await settle();
  await openForYou();
  await settle();
  assert.ok(asked.length > 4);
  assert.match(offers()[0], /Wish 50, 80%/);
  await openHome();
  await openForYou();
  assert.match(offers()[0], /Wish 51, 90%/);
});

test('a discount without a known end goes after a day; each account has its own', async () => {
  store[50] = sale(50, 80, { active_discounts: [] });
  store[51] = store[52];
  store[51] = { ...store[52], appid: 51 };
  await begin();
  await openForYou();
  await settle();
  assert.match(offers()[0], /Wish 50/);
  broken = true;
  later(23 * HOUR);
  await restart(); await openForYou();
  assert.match(offers()[0], /Wish 50/);
  later(25 * HOUR);
  await restart(); await openForYou();
  assert.ok(!offers().some((o) => /Wish/.test(o)));
  Date.now = realNow;
  await restart();
  window.App.m_CurrentUser.strSteamID = '76561197960287931';
  await openForYou();
  assert.ok(!offers().some((o) => /Wish/.test(o)));
});

test('a private wishlist: no row, and the panel says how to share it; no country, no prices', async () => {
  wishes = null;
  await begin();
  await openForYou();
  await settle();
  assert.ok(!offers().some((o) => /Wish/.test(o)));
  assert.match($('#panel').textContent, /Game details to Public/);
  steam.country = '';
  wishes = [{ appid: 50 }];
  localStorage.clear();
  await restart();
  await openForYou();
  await settle();
  assert.deepEqual(offers(), []);
  await act(() => [...document.querySelectorAll('#panel button')].find((b) => /Bitcount/.test(b.textContent)).click()); // draws the panel anew
  assert.match($('#panel').textContent, /no country/);
  assert.ok($('.ga-foryou .ga-button'));
});

test('nothing is asked while a game runs', async () => {
  await begin();
  await say('life', { unAppID: 1, bRunning: true });
  await openForYou();
  await settle();
  assert.deepEqual(asked, []);
  await say('life', { unAppID: 1, bRunning: false });
});

test('too little played to go by: no trending row, sales stay', async () => {
  await begin(apps().slice(0, 2));
  await openForYou();
  await settle();
  assert.equal(offers().length, 2);
});
