// #432, #433, #434, #436, #437: what For You shows of Steam's store, and how it's kept.
import assert from 'node:assert/strict';
import { afterEach, beforeEach, test } from 'node:test';
import { $, act, app, calls, openForYou, openHome, tab, resetSteam, say, start, steam, stop, wait, diagnostics } from './steam.mjs';

const RPG = 122, PUZZLE = 1664;
const ID = '76561197960287930';
const realNow = Date.now;
const onError = console.error;
let plugin = null;
let feed, asked, wishes, store, most, soon, popular, calendar, broken;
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
const apps = () => [1, 2, 3].map((i) => app(i, i, { store_tag: [RPG, 21, 9], minutes_playtime_forever: 600 }));

beforeEach(() => {
  localStorage.clear(); cache.clear(); asked = []; broken = false;
  localStorage.setItem('game-atlas.update-check', String(Date.now()));
  Object.assign(steam, { folders: [], earned: {}, country: 'PH' });
  wishes = [{ appid: 50, priority: 2 }, { appid: 51, priority: 1 }, { appid: 52, priority: 0 }];
  store = { 50: sale(50, 80), 51: sale(51, 25), 52: { ...sale(52, 0), best_purchase_option: { discount_pct: 0, formatted_final_price: '₱9' } } };
  most = [game(1, [RPG]), game(70, [RPG]), game(71, [PUZZLE]), game(72, [RPG], { type: 6 }), game(73, [RPG], { content_descriptorids: [3] })];
  soon = [game(80, [RPG], { release: { coming_soon_display: 'text_tba' } })];
  popular = [game(1, [RPG, 21, 9]), game(90, [RPG, 21, 9]), game(91, [RPG, 21]), game(92, [PUZZLE, 21, 9])].map((g) => ({ ...g, reviews: { summary_filtered: { review_count: 900, percent_positive: 90 } } }));
  calendar = null; feed = null;
  steam.deckyFetch = async (url) => {
    const u = new URL(url);
    if (u.pathname.endsWith('/sales.json')) { asked.push(['calendar']); return calendar && !broken ? new Response(JSON.stringify(calendar)) : new Response('', { status: 404 }); }
    if (u.pathname.startsWith('/events/')) { asked.push(['feed']); return feed && !broken ? new Response(JSON.stringify(feed)) : new Response('', { status: 500 }); }
    if (!u.pathname.includes('Service')) return u.host.includes('steamstatic') && !broken ? new Response(new Blob(['x'.repeat(50)], { type: 'image/jpeg' })) : new Response('', { status: 404 });
    const input = JSON.parse(u.searchParams.get('input_json'));
    const name = u.pathname.split('/')[2];
    asked.push([name, input]);
    if (broken) throw new Error('offline');
    const response = { GetWishlist: () => (wishes ? { items: wishes } : {}), GetItems: () => ({ store_items: input.ids.map(({ appid }) => { const { assets: a, ...s } = store[appid]; return input.data_request.include_assets ? { ...s, assets: a } : s; }) }),
      GetMostPlayedGames: () => ({ ranks: most.map((item, i) => ({ rank: i + 1, peak_in_game: 123456, item })) }), Query: () => ({ store_items: input.query.sort === 11 ? (input.query.start ? [] : popular) : soon }) }[name]();
    return new Response(JSON.stringify({ response }));
  };
  console.error = () => {};
});
afterEach(async () => { if (plugin) await stop(plugin); plugin = null; Date.now = realNow; steam.deckyFetch = undefined; delete window.App; console.error = onError; });
const begin = async (list = apps()) => { resetSteam(list); window.App = { m_CurrentUser: { strSteamID: ID } }; plugin = await start(); };
const settle = async () => { for (let i = 0; i < 6; i++) await wait(10); };
const from = (row) => [...document.querySelectorAll(`.ga-${row} .ga-offer`)].map((e) => e.getAttribute('aria-label'));
const offers = () => [...document.querySelectorAll('.ga-offer')].map((e) => e.getAttribute('aria-label'));
const later = (ms) => { Date.now = () => realNow() + ms; };
const restart = async () => { await stop(plugin); await begin(); await settle(); };
const HOUR = 3_600_000;

const sold = () => from('sales');
const askedFor = () => asked.map(([n]) => n).filter((n) => n !== 'calendar' && n !== 'feed');
const focused = () => document.activeElement.getAttribute('aria-label') ?? document.activeElement.className;
const redraw = () => act(() => [...document.querySelectorAll('#panel button')].find((b) => /Bitcount|Inter/.test(b.textContent)).click());
const L2 = 7, R2 = 8;
const press = (button) => act(() => $('.ga-foryou').press({ detail: { button }, stopPropagation() {} }));

test("wishlist sales in the player's currency, the largest first; A opens the store page", async () => {
  await begin();
  await openForYou();
  await settle();
  assert.deepEqual(sold(), ['Wish 50, 80% off, ₱65.80', 'Wish 51, 25% off, ₱65.80']);
  assert.equal($('.ga-sales .ga-tag').textContent, '-80%');
  assert.equal($('.ga-said').textContent, '₱65.80₱329');
  assert.match($('.ga-sale').textContent, /2 wishlist games on sale/);
  assert.ok(asked.filter(([n]) => n === 'GetItems').every(([, i]) => i.context.country_code === 'PH'));
  assert.deepEqual(asked.filter(([n]) => n === 'GetItems').map(([, i]) => [i.ids.map((x) => x.appid), !!i.data_request.include_assets]), [[[51, 50, 52], false], [[50, 51], true]]); // pictures for discounted ones only
  await act(() => $('.ga-offer').click());
  assert.deepEqual(calls, [['web', 'https://store.steampowered.com/app/50']]);
});

test('L2 and R2 step through the tabs, L1 and R1 through the pages; each tab keeps its place, B goes Home', async () => {
  await begin();
  await openForYou();
  await settle();
  await tab('Deals');
  assert.match(focused(), /ga-sale/); // the banner first
  await act(() => document.querySelectorAll('.ga-offer')[1].focus());
  await press(R2);
  assert.equal(focused(), 'Hit 70, #2 · tag122');
  await act(() => $('.ga-likes .ga-offer').focus());
  await press(R2);
  assert.equal($('.ga-tab.ga-picked').textContent, 'You');
  await press(L2);
  assert.match(focused(), /Hit 9/);
  await press(L2);
  assert.match(focused(), /Wish 51/);
  await press(L2); await press(R2); // round the end and back
  assert.match(focused(), /Wish 51/);
  await act(() => $('.ga-foryou').back());
  assert.ok($('.ga-home'));
});

test("Discover: popular games like those played, by Steam's rank, and others like two that are named; owned ones never", async () => {
  await begin();
  await openForYou();
  await settle();
  await tab('Discover');
  assert.deepEqual(from('trends'), ['Hit 70, #2 · tag122', 'Hit 80, Coming soon · tag122']);
  assert.deepEqual(from('likes'), ['Hit 90, tag122']); // 91 and 92 share too little
  assert.match($('.ga-likes .ga-heading').textContent, /Because you play Game 1 and Game 2/);
  assert.ok(asked.filter(([n]) => n === 'Query').every(([, i]) => !JSON.stringify(i).includes('tagids'))); // Steam isn't told what we look for
});

test('Not for me takes a game from Discover for good and focuses its neighbour', async () => {
  most.push(game(74, [RPG]));
  await begin();
  await openForYou();
  await settle();
  await tab('Discover');
  assert.equal(from('trends').length, 3);
  await act(() => $('.ga-trends .ga-offer').focus());
  await act(() => $('.ga-trends .ga-offer').y({ currentTarget: null }));
  assert.deepEqual(steam.menu.map((m) => m.name), ['Not for me']);
  await act(() => steam.menu[0].pick());
  assert.ok(!from('trends').some((o) => /Hit 70/.test(o)));
  assert.match(focused(), /Hit 74/);
  await act(() => $('.ga-trends .ga-offer').menu({ currentTarget: null }));
  assert.deepEqual(steam.menu.map((m) => m.name), ['Store page', 'Not for me']);
  await restart(); await openForYou(); await tab('Discover');
  assert.ok(!from('trends').some((o) => /Hit 70/.test(o)));
});

test('the banner: the sale that is on, the next one, or none; dates come from the file without a new version', async () => {
  calendar = { sales: [{ name: 'Test Sale', look: 'autumn', starts: new Date(realNow() - 5 * 24 * HOUR).toISOString(), ends: new Date(realNow() + 3 * 24 * HOUR).toISOString() },
    { name: 'Later Sale', look: 'spring', starts: new Date(realNow() + 30 * 24 * HOUR).toISOString(), ends: new Date(realNow() + 40 * 24 * HOUR).toISOString() }] };
  const banner = async () => { await openHome(); await openForYou(); await tab('Deals'); return $('.ga-sale').textContent; };
  await begin();
  await openForYou();
  await settle();
  assert.match(await banner(), /Test SaleUntil .* · 3 days left2 wishlist games on sale.*Browse the sale/);
  await act(() => $('.ga-sale').click());
  assert.deepEqual(calls, [['web', 'https://store.steampowered.com/']]);
  asked = []; broken = true;
  await restart();
  assert.match(await banner(), /Test Sale/); // kept
  assert.ok(!asked.some(([n]) => n === 'calendar'));
  later(4 * 24 * HOUR);
  assert.match(await banner(), /Later SaleNext sale in 26 days · .*–.*Browse today/);
  later(50 * 24 * HOUR);
  assert.match(await banner(), /No big sale announced yet/);
});

const days = (n) => new Date(realNow() + n * 24 * HOUR).toISOString();
const deals = async () => { await openHome(); await openForYou(); await tab('Deals'); };
const cards = () => [...document.querySelectorAll('.ga-event')].map((e) => [e.querySelector('h2').textContent, e.querySelector('p span').textContent, e.classList.contains('ga-first')]);

test('Coming up: the next big sale large, the nearest fests, the big sale after; what is over is gone, and nothing takes the focus (#439)', async () => {
  const event = (name, look, a, b) => ({ name, look, starts: days(a), ends: days(b) });
  calendar = { sales: [event('Sale A', 'winter', -5, 3), event('Sale B', 'spring', 80, 87), event('Sale C', 'summer', 180, 194)],
    fests: [event('Fest 4', 'teal', 60, 64), event('Fest 0', 'rose', -9, -2), event('Fest 1', 'violet', -1, 4), event('Fest 2', 'amber', 1, 8), event('Fest 3', 'teal', 30, 34)] };
  await begin();
  await openForYou();
  await settle();
  await deals();
  assert.deepEqual(cards(), [['Sale B', 'In 80 days', true], ['Fest 1', 'On now', false], ['Fest 2', 'Tomorrow', false], ['Sale C', 'In 180 days', false]]);
  assert.equal(document.querySelectorAll('.ga-coming [tabindex], .ga-coming button').length, 0);
  later(5 * 24 * HOUR);
  await deals();
  assert.match($('.ga-sale').textContent, /Sale BNext sale in 75 days/);
  assert.deepEqual(cards().map(([n]) => n), ['Sale C', 'Fest 2', 'Fest 3', 'Fest 4']); // no sale after it: one more fest
});

test("the sale's art is Steam's own, kept on the device; without it, or when it doesn't load, there's ours with the name (#437)", async () => {
  const [wide, plain, old] = ['a', 'b', 'c'].map((c) => `${c.repeat(40)}.jpg`);
  const told = (event_name, day, w, p) => ({ event_name, clan_steamid: '103582791457287600', rtime32_start_time: (realNow() + day * 24 * HOUR) / 1000, jsondata: JSON.stringify({ localized_capsule_image: [w, null], localized_title_image: [p, null] }) });
  feed = { success: 1, events: [told('Something else', 0, old, old), told('The Steam Test Sale is here!', -5, wide, plain), told('Steam Test Sale', -365, old, old), told('Steam Bad Fest', -1, '../../evil.js', 5), { event_name: 'Bad Fest' }, null] };
  calendar = { sales: [{ name: 'Test Sale', look: 'winter', starts: days(-5), ends: days(3) }], fests: [{ name: 'Bad Fest', look: 'rose', starts: days(-1), ends: days(2) }] };
  await begin();
  await openForYou();
  await settle();
  await deals();
  assert.deepEqual(Object.values(JSON.parse(localStorage.getItem('game-atlas.sale-art')).value), [{ wide: `images/27766192/${wide}`, plain: `images/27766192/${plain}` }]);
  const img = () => $('.ga-sale img');
  assert.match(img().getAttribute('src'), /^blob:/);
  assert.equal(!!$('.ga-sale .ga-hidden'), false); // ours until it's there
  await act(() => img().dispatchEvent(new window.Event('load')));
  assert.equal($('.ga-hidden').textContent, 'Test Sale'); // the art has the name
  assert.equal(document.querySelectorAll('.ga-event img').length, 0);
  asked = []; broken = true;
  await restart();
  await deals();
  assert.match(img().getAttribute('src'), /^blob:/);
  assert.ok(!asked.some(([n]) => n === 'feed'));
  for (let i = 0; i < 4 && img(); i++) await act(() => img().dispatchEvent(new window.Event('error')));
  assert.equal(!!img() || !!$('.ga-sale .ga-hidden'), false);
  assert.match($('.ga-sale').textContent, /Test Sale/);
});

test('Discover: badges for the place, genre and discount; the selected game and its genre beside the title (#434)', async () => {
  popular[1] = { ...popular[1], ...sale(90, 40), tagids: [RPG, 21, 9], type: 0, name: 'Hit 90' };
  await begin();
  await openForYou();
  await settle();
  await tab('Discover');
  const badges = (row) => [...document.querySelectorAll(`.ga-${row} .ga-offer`)].map((e) => [...e.querySelectorAll('.ga-tag')].map((t) => t.textContent || !!t.querySelector('svg')));
  assert.deepEqual(badges('trends'), [['#2', true], ['Soon', true]]);
  assert.deepEqual(badges('likes'), [['-40%', true]]);
  assert.equal(!!$('.ga-trends .ga-said'), false);
  assert.equal($('.ga-likes .ga-said').textContent, '₱65.80₱329');
  assert.deepEqual(from('likes'), ['Hit 90, tag122, 40% off, ₱65.80']);
  const beside = (row) => $(`.ga-${row} .ga-heading span`)?.textContent;
  assert.equal(beside('trends'), 'Hit 70 · tag122');
  await act(() => $('.ga-likes .ga-offer').focus());
  assert.deepEqual([beside('trends'), beside('likes')], [undefined, 'Hit 90 · tag122']);
  later(3 * HOUR); // the discount ended
  await tab('Deals'); await tab('Discover');
  assert.deepEqual(badges('likes'), [[true]]);
});

test('what is kept shows at once after a restart, offline too, with its picture; nothing is asked before it is old', async () => {
  await begin();
  await openForYou();
  await settle();
  asked = [];
  await restart();
  broken = true;
  await openForYou(); await tab('Deals');
  assert.equal(sold().length, 2); // at once
  assert.match($('.ga-offer img').getAttribute('src'), /^blob:/);
  await tab('Discover');
  assert.equal(offers().length, 3);
  assert.match($('.ga-likes img').getAttribute('src'), /^blob:/);
  await settle();
  assert.deepEqual(askedFor(), []);
  // After 7 hours prices are asked again, the charts aren't; a failure leaves what's kept.
  later(7 * HOUR);
  await restart();
  await openForYou(); await tab('Deals');
  await settle();
  assert.deepEqual(askedFor(), ['GetWishlist', 'Query']); // the wishlist's, and those of the popular games
  assert.equal(sold().length, 0); // both sales ended meanwhile
  assert.match($('.ga-note').textContent, /Steam didn't answer/);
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
  asked = [];
  await openForYou(); await tab('Deals');
  await settle();
  assert.ok(askedFor().includes('GetItems'));
  assert.match(sold()[0], /Wish 50, 80%/);
  await openHome();
  await openForYou();
  assert.match(sold()[0], /Wish 51, 90%/);
});

test('a discount without a known end goes after a day; each account has its own', async () => {
  store[50] = sale(50, 80, { active_discounts: [] });
  store[51] = { ...store[52], appid: 51 };
  await begin();
  await openForYou(); await tab('Deals');
  await settle();
  assert.match(sold()[0], /Wish 50/);
  broken = true;
  later(23 * HOUR);
  await restart(); await openForYou();
  assert.match(sold()[0], /Wish 50/);
  later(25 * HOUR);
  await restart(); await openForYou();
  assert.equal(sold().length, 0);
  Date.now = realNow;
  await restart();
  window.App.m_CurrentUser.strSteamID = '76561197960287931';
  await openForYou();
  assert.equal(sold().length, 0);
});

test('a message in place of the wishlist: private, or nothing on sale; no country, no prices', async () => {
  wishes = null;
  await begin();
  await openForYou(); await tab('Deals');
  await settle();
  assert.match($('.ga-note').textContent, /shares no wishlist.*Game details to Public/);
  assert.match($('#panel').textContent, /Game details to Public/);
  wishes = [{ appid: 52 }];
  later(6 * 60_000); // looked at again soon: the player may have just changed it
  await openHome(); await openForYou();
  await settle();
  assert.match($('.ga-note').textContent, /Nothing on your wishlist is on sale/);
  steam.country = '';
  localStorage.clear();
  await restart();
  await openForYou(); await tab('Discover');
  await settle();
  assert.deepEqual(offers(), []);
  await redraw();
  assert.match(diagnostics(), /no country/);
  assert.equal(document.activeElement.textContent, 'Open Library'); // still something to focus
});

test("Discover's games arriving take the focus from its button, but not from the sidebar", async () => {
  let go;
  const answer = steam.deckyFetch;
  steam.deckyFetch = async (u) => { await new Promise((r) => { go = [...(go ?? []), r]; }); return answer(u); };
  const free = async () => { steam.deckyFetch = answer; go.forEach((f) => f()); await settle(); };
  await begin();
  await openForYou(); await tab('Discover');
  assert.equal(document.activeElement.textContent, 'Open Library');
  await wait(400); // sooner than this the sidebar takes it for a held Left and sends the focus back
  await act(() => $('.ga-item[aria-label="Store"]').focus());
  assert.equal(focused(), 'Store');
  await free();
  assert.ok(offers().length > 0);
  assert.equal(focused(), 'Store');
});

test('nothing is asked while a game runs', async () => {
  await begin();
  await say('life', { unAppID: 1, bRunning: true });
  await openForYou();
  await settle();
  assert.deepEqual(asked, []);
  await say('life', { unAppID: 1, bRunning: false });
});

test("too little played to go by: trending is simply what's popular, and the other row says why it's empty", async () => {
  await begin(apps().slice(0, 2));
  await openForYou(); await tab('Discover');
  await settle();
  assert.deepEqual(from('trends').map((o) => o.split(',')[0]), ['Hit 70', 'Hit 71', 'Hit 80']);
  assert.equal(from('likes').length, 0);
  assert.match($('.ga-likes .ga-note').textContent, /3 games for 2 hours/);
});
