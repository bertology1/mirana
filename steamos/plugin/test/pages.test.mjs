// The sidebar, Home's layouts and For You of the built plugin, in a stand-in for Steam.
import assert from 'node:assert/strict';
import { afterEach, beforeEach, test } from 'node:test';
import { $, act, app, calls, leaveHome, openForYou, openHome, openLibrary, openYou, otherPlugin, resetSteam, say, show, start, steam, stop, tiles, wait } from './steam.mjs';

let plugin = null;
const onError = console.error;
beforeEach(() => {
  localStorage.clear();
  localStorage.setItem('game-atlas.update-check', String(Date.now()));
  Object.assign(steam, { folders: [], cpu: 'AMD Custom APU 0405', earned: {}, menu: null });
  console.error = () => {};
});
afterEach(async () => { if (plugin) await stop(plugin); plugin = null; console.error = onError; });
const names = () => tiles().map((t) => t.getAttribute('aria-label'));
const items = () => [...document.querySelectorAll('.ga-item')];
const item = (name) => items().find((i) => i.getAttribute('aria-label') === name);
const button = (text) => [...document.querySelectorAll('#panel button')].find((b) => b.textContent.includes(text));
const toggle = (name) => act(() => $(`#panel input[aria-label="${name}"]`).click());
const L1 = 5, R1 = 6;
const press = (b, more = {}) => act(() => $('.ga-frame').press({ detail: { button: b, ...more }, stopPropagation() {} }));
const focused = () => document.activeElement.getAttribute('aria-label') ?? document.activeElement.textContent;
const many = (n) => Array.from({ length: n }, (_, i) => app(i + 1, i + 1));

// ---- Sidebar (#396)
test('the sidebar marks the page and stays icons only; B goes back to the same game', async () => {
  resetSteam(many(5));
  plugin = await start();
  await openHome();
  assert.deepEqual(items().map((i) => i.getAttribute('aria-label')), ['Home', 'Library', 'For You', 'Store', 'Downloads', 'Settings', 'Profile']);
  assert.ok(item('Home').classList.contains('ga-now'));
  await act(() => tiles()[3].focus());
  assert.ok(tiles()[3].classList.contains('ga-on'));
  await wait(260);
  await act(() => item('Home').focus());
  assert.equal($('.ga-rail').textContent, ''); // icons only, no L1 and R1 (#403), also with the focus in it
  assert.equal($('.ga-tile.ga-on'), null);
  assert.equal(item('Library').dataset.a, 'Open Library');
  await act(() => $('.ga-rail').back());
  assert.equal(focused(), 'Game 4');
  assert.ok(tiles()[3].classList.contains('ga-on'));
});

test("Home has no Play and Game page buttons: that's A and X on the game", async () => {
  resetSteam(many(3));
  plugin = await start();
  await openHome();
  for (let i = 0; i < 4; i++) {
    assert.equal($('.ga-button'), null);
    assert.equal(tiles()[0].dataset.a, 'Play');
    await act(() => [...document.querySelectorAll('#panel button')].find((b) => /Top Shelf|Footlights|Wall of|Stage/.test(b.textContent)).click());
  }
});

test('sidebar items open their pages', async () => {
  resetSteam(many(3));
  plugin = await start();
  await openHome();
  for (const n of ['Store', 'Downloads', 'Settings', 'Profile']) await act(() => item(n).click());
  window.SteamUIStore = { GetFocusedWindowInstance: () => ({ Navigator: { Settings: () => calls.push(['settings']), Downloads: () => calls.push(['downloads']) } }) };
  for (const n of ['Downloads', 'Settings']) await act(() => item(n).click()); // Steam's own way there, where it has one
  delete window.SteamUIStore;
  assert.deepEqual(calls, [['web', 'https://store.steampowered.com/'], ['page', '/downloads'], ['page', '/settings'],
    ['web', 'https://steamcommunity.com/my/profile'], ['downloads'], ['settings']]);
  assert.deepEqual(['Store', 'Settings'].map((n) => item(n).dataset.a), ['Open Store', 'Open Settings']);
});

test('the Downloads badge counts what is downloading or queued, and is gone at zero (#412)', async () => {
  resetSteam(many(3));
  plugin = await start();
  await openHome();
  const badge = () => $('.ga-count')?.textContent ?? null;
  assert.equal(badge(), null);
  const at = (queue_index, more = {}) => ({ appid: 1, queue_index, active: false, completed: false, ...more });
  await say('downloads', true, [at(0, { active: true }), at(1, { appid: 2 }), at(-1, { appid: 3 }), at(-1, { appid: 4, completed: true })]);
  assert.equal(badge(), '2');
  assert.equal($('.ga-item[aria-label="Downloads, 2"]').dataset.a, 'Open Downloads');
  // The one downloading shows its own icon; the sign is back when its picture fails, it's paused, or nothing is left.
  const picture = () => $('.ga-item[aria-label^="Downloads"] img')?.getAttribute('src') ?? null;
  Object.assign(window.appStore, { GetAppOverviewByAppID: (id) => ({ appid: id }), GetIconURLForApp: (g) => `/assets/${g.appid}/icon.jpg` });
  await say('downloads', true, [at(1), at(0, { appid: 2, active: true })]);
  assert.equal(picture(), 'https://steamloopback.host/assets/2/icon.jpg');
  assert.equal(badge(), '2');
  for (let i = 0; i < 5 && picture(); i++) await act(() => $('.ga-item[aria-label^="Downloads"] img').dispatchEvent(new window.Event('error')));
  assert.equal(picture(), null);
  assert.ok($('.ga-item[aria-label^="Downloads"] svg'));
  await say('downloads', true, [at(0, { appid: 3, active: true })]);
  assert.match(picture(), /\/3\/icon/);
  await say('downloads', false, [at(0, { appid: 3, active: true, paused: true })]);
  assert.deepEqual([picture(), badge()], [null, '1']);
  await say('downloads', false, [at(-1, { completed: true })]);
  assert.equal(badge(), null);
  await say('downloads', false, undefined);
  assert.equal(badge(), null);
});

test("without a list Steam's own statuses give the number and the icon", async () => {
  const at = (appid, display_status) => app(appid, appid, { local_per_client_data: { installed: false, display_status } });
  resetSteam([app(1, 1), at(2, 23), at(3, 7), at(4, 20)]); // queued, downloading, an update that isn't planned
  Object.assign(window.appStore, { GetAppOverviewByAppID: (id) => ({ appid: id }), GetIconURLForApp: (g) => `/assets/${g.appid}/icon.jpg` });
  plugin = await start();
  await openHome();
  const seen = () => [$('.ga-count')?.textContent ?? null, $('.ga-item[aria-label^="Downloads"] img')?.getAttribute('src').match(/\d+(?=\/icon)/)[0] ?? null];
  assert.deepEqual(seen(), ['2', '3']);
  await say('downloads', new Uint8Array(4)); // packed: nothing we can read
  assert.deepEqual(seen(), ['2', '3']);
  await say('loading', { update_appid: 2, update_state: 'Updating', paused: false });
  assert.deepEqual(seen(), ['2', '2']);
  // Proton isn't one of the games, but counts beside them (#412).
  await say('loading', { update_appid: 1493710, update_state: 'Updating', paused: false });
  assert.deepEqual(seen(), ['3', '1493710']);
  await say('loading', { update_appid: 1493710, update_state: 'Updating', paused: true });
  assert.deepEqual(seen(), ['3', null]);
  await say('downloads', true, [{ appid: 1493710, queue_index: 0, active: true }, { appid: 2, queue_index: 1 }, { appid: 228980, queue_index: 2 }]);
  assert.equal(seen()[0], '4'); // each once, whoever tells of it
  await say('downloads', true, []);
  await say('loading', { update_appid: 0, update_state: 'None', paused: false });
  for (const g of window.appStore.allApps) g.local_per_client_data.display_status = 11;
  await wait(2100);
  assert.deepEqual(seen(), [null, null]);
});

test("our time and battery go while Steam's own header lies over them, whenever it comes (#416)", async () => {
  resetSteam(many(3));
  plugin = await start();
  await openHome();
  const root = $('.ga-root');
  const header = document.createElement('div');
  header.innerHTML = '<span><b>8</b>:40 PM</span>';
  const clock = header.firstChild;
  clock.style.pointerEvents = 'none';
  clock.getBoundingClientRect = () => ({ left: 900, right: 1000, top: 10, bottom: 40, width: 100, height: 30 });
  document.elementsFromPoint = () => [...(clock.style.pointerEvents === 'none' ? [] : [clock]), root]; // as a browser does
  try {
    assert.equal(!!$('.ga-status'), true);
    await wait(260);
    await act(async () => { document.body.append(header); });
    await wait(150);
    assert.equal(!!$('.ga-status'), false);
    assert.equal(clock.style.pointerEvents, 'none');
    document.elementsFromPoint = () => [root, clock]; // under ours it's no trouble
    await wait(450);
    assert.equal(!!$('.ga-status'), true);
  } finally { header.remove(); delete document.elementsFromPoint; }
});

test('L1 and R1 switch between our pages only, and once per press', async () => {
  resetSteam(many(3));
  plugin = await start();
  await openHome();
  await press(L1); await press(R1); await press(R1, { is_repeat: true });
  assert.ok($('.ga-lib'));
  await press(L1);
  await toggle('Game Atlas Library');
  await press(R1);
  assert.ok($('.ga-foryou'));
  await press(L1);
  assert.ok($('.ga-home'));
  assert.deepEqual(calls, []);
});

test('a row fades out before the sidebar, up to the selected game and no further', async () => {
  resetSteam(many(5));
  plugin = await start();
  await openHome();
  const veil = () => parseFloat($('.ga-veil').style.getPropertyValue('--veil'));
  const u = Math.min(window.innerWidth / 1920, window.innerHeight / 1200);
  for (const [left, end] of [[235, 228], [300, 288], [1500, 400], [-100, 228]]) {
    tiles()[2].getBoundingClientRect = () => ({ left: left * u, right: left * u + 100, width: 100, height: 150 });
    await act(() => tiles()[2].focus());
    await act(() => $('.ga-row').dispatchEvent(new window.Event('scroll')));
    assert.ok(Math.abs(veil() - end * u) <= 1, `${left}: ${veil()} for ${end * u}`);
  }
});

test('a row fades out at the right edge while there is more to come (#429)', async () => {
  resetSteam(many(12));
  plugin = await start();
  await openHome();
  const row = $('.ga-row');
  const u = Math.min(window.innerWidth / 1920, window.innerHeight / 1200);
  Object.defineProperties(row, { scrollWidth: { value: 3000 }, clientWidth: { value: 1000 } });
  for (const [left, fade] of [[0, 160 * u], [1950, 50], [2000, 0]]) {
    row.scrollLeft = left;
    await act(() => row.dispatchEvent(new window.Event('scroll')));
    assert.ok(Math.abs(parseFloat($('.ga-veil').style.getPropertyValue('--cut')) - fade) <= 1, `${left}`);
  }
});

// ---- Status (#399)
const net = () => $('.ga-status svg').getAttribute('aria-label');
const power = () => $('.ga-battery')?.getAttribute('aria-label') ?? null;
test('network, battery and time show on all three pages and never take the focus', async () => {
  resetSteam(many(3));
  plugin = await start();
  await say('power', { bHasBattery: true, eACState: 1, flLevel: 0.824 });
  for (const open of [openHome, openLibrary, openForYou]) {
    await open();
    assert.match($('.ga-status').textContent, /^82%\d{1,2}:\d\d/);
    assert.equal($('.ga-status [tabindex]'), null);
    assert.deepEqual([net(), power()], ['Wi-Fi', 'Battery']);
    if (open !== openForYou) await leaveHome();
  }
  await say('power', { bHasBattery: true, eACState: 1, flLevel: 0.15 });
  assert.equal(power(), 'Battery low');
  await say('power', { bHasBattery: true, eACState: 2, flLevel: 0.15 });
  assert.equal(power(), 'Charging');
  await say('power', { bHasBattery: false });
  assert.equal(power(), null);
});

test('the status follows the internet, the cable and the 24-hour clock', async () => {
  resetSteam(many(3));
  class Devices { getClassName() { return 'CMsgNetworkDevicesData'; } static deserializeBinary(d) { return { toObject: () => ({ devices: d }) }; } }
  steam.modules = [{ Devices }];
  plugin = await start();
  await openHome();
  await say('devices', [{ estate: 5, etype: 2, wireless: { aps: [{ is_active: false, estrength: 4 }, { is_active: true, estrength: 1 }] } }]);
  assert.equal(document.querySelectorAll('.ga-status path[opacity="1"]').length, 1);
  await say('devices', [{ estate: 5, etype: 1 }]);
  assert.equal(net(), 'Wired network');
  await say('internet', { eConnectivityTestResult: 4, bChecking: false });
  assert.equal(net(), 'Offline');
  await say('internet', { eConnectivityTestResult: 1, bChecking: false });
  assert.equal(net(), 'Wired network');
  await say('devices', [{ estate: 2, etype: 2 }]);
  assert.equal(net(), 'Offline');
  await say('friends', JSON.stringify({ b24HourClock: 1 }));
  assert.match($('.ga-status').textContent, /\d\d:\d\d$/);
  await say('friends', JSON.stringify({ b24HourClock: 0 }));
  assert.match($('.ga-status').textContent, /[AP]M$/);
  steam.modules = null;
});

test('every button in the panel has its name above it, with every row showing (#406)', async () => {
  resetSteam(many(3));
  localStorage.setItem('game-atlas.settings', JSON.stringify({ layout: 'stage', hidden: [{ appid: 1, tags: [] }] }));
  plugin = await start();
  const rows = [...document.querySelectorAll('#panel [data-layout]')];
  assert.ok(['Home layout', 'Hidden suggestions', 'Text font', 'Text size', 'Check for updates'].every((n) => rows.some((r) => r.textContent.includes(n))));
  assert.deepEqual([...new Set(rows.map((r) => r.dataset.layout))], ['below']);
});

// ---- One swipe between pages (#400, #407)
/** The browser's animations, as far as the swipe uses them. */
function animations() {
  const seen = [];
  window.requestAnimationFrame = (f) => setTimeout(f, 10);
  window.cancelAnimationFrame = clearTimeout;
  window.HTMLElement.prototype.animate = function (frames, how) {
    const a = { el: this, frames, how, state: 'running', pause() { a.state = 'paused'; }, cancel() { a.state = 'gone'; },
      play() { a.state = 'running'; setTimeout(() => { if (a.state === 'running') a.onfinish?.(); }, how.duration); } };
    seen.push(a);
    return a;
  };
  return { seen, running: () => seen.filter((a) => a.state !== 'gone'), stop() { delete window.HTMLElement.prototype.animate; delete window.requestAnimationFrame; delete window.cancelAnimationFrame; } };
}
const travel = (a) => a.frames.map((f) => Math.sign(parseFloat(f.transform.slice(11)) || 0));

test('a page of ours leaves and the next arrives in the direction of the sidebar, then nothing is left over', async () => {
  resetSteam(many(3));
  const moves = animations();
  try {
    plugin = await start();
    await openHome();
    assert.equal(moves.seen.length, 0); // the first page just shows
    await press(R1);
    await leaveHome();
    await openLibrary();
    // Steam writes the class names of its focusable elements anew when the focus moves in: the swipe can't hang on those.
    $('.ga-content').className = 'ga-content Panel Focusable gpfocuswithin';
    const [page, old] = moves.running();
    assert.ok(page.el.contains($('.ga-lib')) && !page.el.matches('.ga-content'));
    assert.equal(old.el.querySelector('.ga-home .ga-tile').getAttribute('aria-label'), 'Game 1');
    assert.deepEqual([travel(page), travel(old)], [[1, 0], [0, -1]]); // up from below
    assert.ok(page.el.contains(document.activeElement), 'the focus is on the new page at once');
    await wait(400);
    assert.equal(moves.running().length, 0);
    assert.equal($('.ga-leaving').childElementCount, 0);
    await act(() => $('.ga-lib').back());
    await leaveHome();
    await openHome();
    assert.deepEqual(travel(moves.running()[0]), [-1, 0]);
    await wait(400);
    await leaveHome();
    await openLibrary(); // not from one of our pages: no swipe
    assert.equal(moves.running().length, 0);
  } finally { await leaveHome(); moves.stop(); }
});

test('a page that Steam builds twice in a row still swipes, with the old page', async () => {
  resetSteam(many(3));
  const moves = animations();
  try {
    plugin = await start();
    await openHome();
    await act(() => item('Library').click()); // from the sidebar this time
    await leaveHome();
    await openLibrary();
    await leaveHome();
    await openLibrary();
    assert.equal(moves.running().length, 4);
    assert.ok($('.ga-leaving .ga-home'));
    await wait(400);
    assert.equal($('.ga-leaving').childElementCount, 0);
  } finally { await leaveHome(); moves.stop(); }
});

test('with reduced motion pages fade shortly, without moving', async () => {
  resetSteam(many(3));
  const moves = animations();
  window.matchMedia = () => ({ matches: true });
  try {
    plugin = await start();
    await openHome();
    await press(R1);
    await leaveHome();
    await openLibrary();
    assert.deepEqual(moves.running().map((a) => [a.how.duration, travel(a)]), [[120, [0, 0]], [120, [0, 0]]]);
  } finally { await leaveHome(); moves.stop(); delete window.matchMedia; }
});

// ---- The Library's backdrop (#401)
test("the last game's backdrop stays behind the Library while moving through it", async () => {
  resetSteam(many(3));
  const Real = window.Image;
  window.Image = class { set src(u) { this.url = u; setTimeout(() => this.onload?.()); } get src() { return this.url; } };
  try {
    plugin = await start();
    await openHome();
    await act(() => tiles()[1].focus());
    const picture = () => $('.ga-picture:last-of-type img')?.getAttribute('src');
    // In short steps: what happens during a wait is only drawn at its end, and the picture starts loading after that.
    for (let i = 0; i < 100 && !/\/2\//.test(picture()); i++) await wait(20);
    const was = picture();
    assert.match(was, /\/2\//);
    await leaveHome();
    await openLibrary();
    assert.ok($('.ga-back').matches('.ga-still:not(.ga-moving)'));
    assert.equal(picture(), was);
    await act(() => tiles()[2].focus());
    await wait(600);
    assert.equal(picture(), was);
  } finally { window.Image = Real; }
});

test('A on Library while in the Library offers its categories', async () => {
  resetSteam(many(3));
  plugin = await start();
  await openLibrary();
  await act(() => item('Library').click());
  assert.deepEqual(steam.menu.map((m) => m.name), ['All games', 'Installed', 'Favourites']);
  await act(() => steam.menu[1].pick());
  assert.equal($('.ga-head h1').textContent, 'Installed');
  await act(() => steam.menu[0].pick());
});

test('holding Left stops at the first column; a new press goes to the sidebar', async () => {
  resetSteam(many(3));
  plugin = await start();
  await openHome();
  const left = (held) => act(async () => {
    $('.ga-frame').press({ detail: { button: 11, is_repeat: held } });
    item('Home').focus();
    await wait(10);
  });
  await act(() => tiles()[0].focus());
  await left(true);
  assert.equal(focused(), 'Game 1');
  await left(false);
  assert.equal(focused(), 'Home');
  // The same when Steam doesn't report the press: right after a move it's a held one.
  await act(() => $('.ga-rail').back());
  await wait(60);
  await act(async () => { item('Home').focus(); await wait(10); });
  assert.equal(focused(), 'Game 1');
  await wait(260);
  await act(async () => { item('Home').focus(); await wait(10); });
  assert.equal(focused(), 'Home');
});

test('no element takes the directions away from Steam (0.3.3: the D-pad was dead on them)', async () => {
  steam.deaf = false;
  resetSteam(library());
  plugin = await start();
  await openHome();
  for (let i = 0; i < 4; i++) await act(() => [...document.querySelectorAll('#panel button')].find((b) => /Top Shelf|Footlights|Wall of|Stage/.test(b.textContent)).click());
  await openLibrary();
  await openForYou();
  await wait(10);
  assert.equal(steam.deaf, false);
});

test('a screen that is off leaves no sidebar behind', async () => {
  resetSteam(many(3));
  plugin = await start();
  await openHome();
  await toggle('Game Atlas Home');
  assert.equal($('.ga-rail'), null);
  assert.ok($('#steam-screen'));
});

// ---- Layouts (#397)
test('the four layouts, in order, keep the focused game', async () => {
  resetSteam([...many(30), app(40, 0, { rt_last_time_played: 0, minutes_playtime_forever: 0, display_name: 'Abe' })]);
  plugin = await start();
  await openHome();
  await act(() => tiles()[2].focus());
  assert.ok($('.ga-shelf'));
  assert.equal(tiles().length, 20);
  for (const [name, css] of [['Footlights', 'footlights'], ['Wall of Fame', 'wall'], ['Stage Left', 'stage'], ['Top Shelf', 'shelf']]) {
    await act(() => button(button('Top Shelf') ? 'Top Shelf' : button('Footlights') ? 'Footlights' : button('Wall') ? 'Wall' : 'Stage').click());
    assert.ok(button(name), name);
    assert.ok($(`.ga-${css}`), css);
    assert.equal($('.ga-tile.ga-on').getAttribute('aria-label'), 'Game 3', css);
    assert.equal($('.ga-home h1 img').alt, 'Game 3');
  }
});

test('Wall of Fame: played games first by when, then A to Z, only near rows drawn', async () => {
  localStorage.setItem('game-atlas.settings', '{"layout":"wall"}');
  const never = { rt_last_time_played: 0, minutes_playtime_forever: 0 };
  resetSteam([app(1, 0, { ...never, display_name: 'Zed' }), app(2, 9), app(3, 0, { ...never, display_name: 'Abe' }), app(4, 1)]);
  plugin = await start();
  await openHome();
  assert.deepEqual(names(), ['Game 4', 'Game 2', 'Abe', 'Zed']);
  await stop(plugin);
  resetSteam(many(1500));
  plugin = await start();
  await openHome();
  assert.ok(tiles().length < 60, `${tiles().length}`);
});

test('a layout or font that is not known falls back; 0.2\'s Pixel font off becomes Inter', async () => {
  localStorage.setItem('game-atlas.settings', '{"layout":"moon","pixel":false,"hidden":"x"}');
  resetSteam(many(3));
  plugin = await start();
  await openHome();
  assert.ok($('.ga-shelf'));
  assert.equal($('.ga-root.ga-bitcount'), null);
});

// ---- For You (#390)
const RPG = 122, ACTION = 19, PUZZLE = 1664, SOLO = 4182;
const never = { rt_last_time_played: 0, minutes_playtime_forever: 0 };
const library = () => [
  app(1, 1, { store_tag: [SOLO, RPG, 21], minutes_playtime_forever: 2460, minutes_playtime_last_two_weeks: 660, display_name: 'Skyward' }),
  app(2, 3, { store_tag: [SOLO, RPG], minutes_playtime_forever: 200, minutes_playtime_last_two_weeks: 240 }),
  app(3, 60, { store_tag: [SOLO, ACTION], minutes_playtime_forever: 540, display_name: 'Tidal' }),
  app(10, 0, { ...never, store_tag: [SOLO, RPG, 21], display_name: 'Glass' }),
  app(11, 0, { ...never, store_tag: [SOLO, RPG], display_name: 'Cloud' }),
  app(12, 0, { ...never, store_tag: [SOLO, PUZZLE], display_name: 'Other' }),
  app(13, 0, { ...never, store_tag: [SOLO, RPG], local_per_client_data: { installed: false }, display_name: 'Not here' }),
];
const forYou = async (apps, change) => { resetSteam(apps); change?.(); plugin = await start(); await openYou(); await wait(10); };

test('Owned, not played yet: the one bought last first, installed or not, without any time played', async () => {
  const day = 86_400, at = Math.floor(Date.now() / 1000);
  const list = library();
  Object.assign(list[3], { rt_purchased_time: at - 40 * day });
  Object.assign(list[4], { rt_purchased_time: at - 3 * day });
  Object.assign(list[6], { rt_purchased_time: at - 9 * day });
  list.push(app(14, 0, { ...never, rt_purchased_time: at, display_name: 'Family', BIsBorrowed: () => true }), app(15, 0, { ...never, rt_purchased_time: at, minutes_playtime_forever: 1, display_name: 'Tried' }));
  await forYou(list);
  assert.deepEqual(names(), ['Cloud', 'Not here', 'Glass', 'Other']); // without a date it goes last
  assert.equal(focused(), 'Cloud');
  assert.equal($('.ga-heading').textContent, 'Owned, not played yetAdded 3 days ago');
  assert.deepEqual(tiles().map((t) => !!t.querySelector('.ga-tag')), [false, true, false, false]);
  await act(() => tiles()[0].click());
  assert.deepEqual(calls, [['run', '11', '', -1, 100]]);
});

test('A on an owned game that is not installed asks Steam to install it', async () => {
  await forYou(library().filter((g) => g.appid !== 10 && g.appid !== 11 && g.appid !== 12));
  assert.deepEqual(names(), ['Not here']);
  await act(() => tiles()[0].click());
  assert.deepEqual(calls, [['install', 13]]);
});

test('games on a removed SD card are left out; with none left it says so', async () => {
  steam.folders = [{ bIsMounted: false, vecApps: [{ nAppID: 10 }] }];
  await forYou(library().slice(0, 4));
  assert.deepEqual(names(), []);
  assert.match($('.ga-own .ga-note').textContent, /played every game/);
});

test('Not for me hides a game, focuses its neighbour, and Quick Access brings it back', async () => {
  await forYou(library());
  assert.equal(button('hidden'), undefined);
  await act(() => tiles()[0].y({ currentTarget: null }));
  assert.deepEqual(steam.menu.map((m) => m.name), ['Not for me']);
  await act(() => steam.menu[0].pick());
  assert.deepEqual(names(), ['Other', 'Cloud', 'Glass']);
  assert.equal(focused(), 'Other');
  await act(() => button('1 hidden').click());
  assert.deepEqual(names(), ['Not here', 'Other', 'Cloud', 'Glass']);
  assert.equal(button('hidden'), undefined);
});

test('fewer than 3 games to go by: what you own still shows, and You might like says what it needs', async () => {
  await forYou(library().filter((g) => g.appid !== 3));
  assert.ok(names().includes('Glass'));
  assert.match($('.ga-likes .ga-note').textContent, /played 3 for 2 hours/);
  assert.ok($('.ga-card'));
});

test('the cards: A plays Pick up again and opens the page on the other two', async () => {
  const at = Math.floor(Date.now() / 1000);
  steam.earned = { 1: [{ bAchieved: true, strName: 'Storm Reader', rtUnlocked: at - 86_400 }, { bAchieved: false, strName: 'No', rtUnlocked: 0 }], 2: [{ bAchieved: true, strName: 'Old', rtUnlocked: 5 }] };
  await forYou(library());
  const cards = [...document.querySelectorAll('.ga-card')];
  assert.match(cards[0].textContent, /Pick up againTidal9 h playedLast played in /);
  assert.match(cards[1].textContent, /Skyward11 hGame 24 h/);
  assert.match(cards[2].textContent, /Storm ReaderSkyward, yesterday/);
  await act(() => cards[1].click());
  await act(() => cards[2].click());
  await act(() => cards[0].click());
  assert.deepEqual(calls, [['page', '/library/app/1'], ['page', '/library/app/1'], ['run', '3', '', -1, 100]]);
});

test('an error in For You goes Home, removes it from the sidebar and says why; Home stays ours', async () => {
  localStorage.setItem('game-atlas.fail.For You', '1');
  await forYou(library());
  assert.deepEqual(calls, []);
  assert.ok($('.ga-shelf'));
  assert.equal(item('For You'), undefined);
  assert.match($('#panel').textContent, /For You is off until Steam restarts/);
});

test('with both screens off, For You leaves too', async () => {
  await forYou(library());
  await toggle('Game Atlas Home');
  assert.ok($('#steam-screen')); // the page is Steam's Home, and that's what the switch is about
  await openLibrary();
  await show('For You');
  assert.ok($('.ga-foryou'));
  await toggle('Game Atlas Library');
  assert.equal($('.ga-foryou'), null);
  assert.ok($('#steam-screen'));
  assert.deepEqual(calls, []);
});

test('with nothing to show at all there is still something to focus', async () => {
  await forYou([app(1, 1)]);
  assert.equal(document.querySelectorAll('.ga-you .ga-note').length, 2);
  assert.equal(document.activeElement.textContent, 'Open Library');
});

test('the game name is its logo, and text when no logo loads', async () => {
  resetSteam(many(3));
  window.appStore.GetCustomLogoImageURLs = (g) => [`/custom/${g.appid}.png`];
  plugin = await start();
  await openHome();
  const logo = () => $('.ga-home h1 img');
  assert.match(logo().src, /custom\/1\.png$/);
  await act(() => logo().dispatchEvent(new window.Event('error')));
  assert.match(logo().src, /assets\/1\/logo\.png$/);
  await act(() => logo().dispatchEvent(new window.Event('error')));
  assert.equal(logo(), null);
  assert.equal($('.ga-home h1').textContent, 'Game 1');
  await act(() => tiles()[1].focus());
  assert.match(logo().src, /custom\/2\.png$/);
});

// ---- Other plugins and square artwork
/** What Decky's afterPatch does to a page: call it, then let the plugin look in what it drew. */
const wrapping = (look) => (route) => {
  const { type } = route.children;
  return { ...route, children: { ...route.children, type: (...args) => look(type(...args)) } };
};
test('another plugin that wraps our Home and finds nothing it knows: ours comes back', async () => {
  resetSteam(many(3));
  plugin = await start();
  await openHome();
  let last = null;
  await otherPlugin('/library/home', wrapping((ret) => { last = ret; return ret.props?.watch ? null : ret; }));
  assert.equal($('.ga-home'), null); // what a tester would see for a moment
  await wait(1700);
  assert.ok($('.ga-shelf'));
  assert.equal(tiles().length, 3);
  assert.ok(last);
});

test('another plugin that wraps our Home and lets it through is also moved behind ours', async () => {
  resetSteam(many(3));
  plugin = await start();
  await openHome();
  let calls = 0;
  await otherPlugin('/library/home', wrapping((ret) => { calls++; return ret; }));
  await wait(50);
  const then = calls;
  await toggle('Game Atlas Library'); // draws nothing on Home again
  await act(() => tiles()[1].focus());
  assert.equal(calls, then);
  assert.ok($('.ga-shelf'));
});

const artwork = (img, width, height) => act(() => {
  Object.defineProperties(img, { naturalWidth: { value: width, configurable: true }, naturalHeight: { value: height, configurable: true } });
  img.dispatchEvent(new window.Event('load'));
});
const all = async (w, h) => { for (const img of document.querySelectorAll('.ga-tile img')) await artwork(img, w, h); };

test('square artwork: a tile in the row takes its picture\'s shape', async () => {
  resetSteam(many(3));
  plugin = await start();
  await openHome();
  await artwork(document.querySelectorAll('.ga-tile img')[1], 512, 512);
  assert.deepEqual(tiles().map((t) => t.classList.contains('ga-square')), [false, true, false]);
});

test('square artwork: a grid turns square when most pictures are, whole pictures only, and remembers it', async () => {
  localStorage.setItem('game-atlas.settings', '{"layout":"wall"}');
  resetSteam(many(12));
  plugin = await start();
  await openHome();
  const shape = () => { const s = tiles()[0].style; return Math.round((parseFloat(s.height) / parseFloat(s.width)) * 10) / 10; };
  await all(600, 900);
  assert.equal(shape(), 1.5);
  assert.equal($('.ga-odd'), null);
  await artwork(document.querySelector('.ga-tile img'), 512, 512);
  assert.equal(shape(), 1.5);
  assert.ok(tiles()[0].classList.contains('ga-odd'));
  await all(512, 512);
  assert.equal(shape(), 1);
  assert.equal($('.ga-odd'), null);
  assert.equal(localStorage.getItem('game-atlas.square'), 'true');
});

test('Stage Left: Square artwork in the panel makes every tile square, whatever the picture; other layouts have no such row', async () => {
  localStorage.setItem('game-atlas.settings', '{"layout":"stage"}');
  resetSteam(many(12));
  plugin = await start();
  await openHome();
  await all(600, 900);
  const shape = () => { const s = tiles()[0].style; return Math.round((parseFloat(s.height) / parseFloat(s.width)) * 10) / 10; };
  assert.equal(shape(), 1.5);
  await toggle('Square artwork');
  assert.equal(shape(), 1);
  assert.equal($('.ga-odd'), null);
  assert.equal(JSON.parse(localStorage.getItem('game-atlas.settings')).square, true);
  await act(() => button('Stage Left').click());
  assert.equal($('#panel input[aria-label="Square artwork"]'), null);
});

test('large numbers are short: hours and the number of games', async () => {
  const time = (minutes) => app(1, 1, { minutes_playtime_forever: minutes });
  for (const [minutes, text] of [[45, '45 min'], [570, '9.5 h'], [59_940, '999 h'], [60_000, '1k h'], [74_999, '1.2k h'], [60 * 123_456, '123k h'], [60 * 1_560_000, '1.5m h']]) {
    resetSteam([time(minutes)]);
    plugin = await start();
    await openHome();
    assert.equal($('.ga-facts').textContent, text);
    await stop(plugin);
  }
  resetSteam(many(1234));
  plugin = await start();
  await openLibrary();
  assert.match($('.ga-head').textContent, /1\.2k games/);
});

test("Steam's bottom bar is see-through while our page is up, and Steam's own again after", async () => {
  Object.assign(window, { innerWidth: 1280, innerHeight: 800 });
  const footer = document.body.appendChild(document.createElement('footer'));
  footer.style.backgroundColor = 'rgb(0, 0, 0)';
  const row = document.createElement('div');
  row.style.backgroundColor = 'rgb(30, 30, 30)';
  const real = window.Element.prototype.getBoundingClientRect;
  let ours = 800; // where our page ends
  let off = 0; // how far the bar is from its place
  window.Element.prototype.getBoundingClientRect = function () {
    if (this === row) return { top: 730, bottom: 860, height: 130, width: 1280, left: 0, right: 1280 };
    if (this === footer) return { top: 760 + off, bottom: 800 + off, height: 40, width: 1280, left: 0, right: 1280 };
    if (this.classList?.contains('ga-root')) return { top: 0, bottom: ours, height: ours, width: 1280, left: 0, right: 1280 };
    return real.call(this);
  };
  try {
    resetSteam(many(3));
    plugin = await start();
    await openHome();
    assert.ok(footer.hasAttribute('data-ga-clear'));
    // Waking the device: the bar is gone a while, comes back anew and slides into place. It's see-through again after.
    footer.remove();
    footer.removeAttribute('data-ga-clear');
    await wait(700);
    off = 40;
    document.body.append(footer);
    await wait(700);
    assert.ok(!footer.hasAttribute('data-ga-clear'));
    off = 0;
    await wait(2300);
    assert.ok(footer.hasAttribute('data-ga-clear'));
    await leaveHome();
    assert.ok(!footer.hasAttribute('data-ga-clear'));
    // Back from Steam's Settings: a row of its list still reaches below the window.
    document.body.append(row);
    await openHome();
    assert.ok(footer.hasAttribute('data-ga-clear'));
    assert.ok(!row.hasAttribute('data-ga-clear'));
    await leaveHome();
    ours = 760; // nothing of ours under it: left alone
    await openHome();
    assert.ok(!footer.hasAttribute('data-ga-clear'));
    // The fog is gone for good, whatever Steam's bar looks like.
    assert.ok(!$('.ga-smoke, .ga-fade, .ga-foot'));
  } finally { window.Element.prototype.getBoundingClientRect = real; footer.remove(); row.remove(); }
});

// ---- ☰ on a game ----
const showMenu = async () => { // what Steam does with it
  const { createRoot } = await import('react-dom/client');
  const root = createRoot(document.body.appendChild(document.createElement('div')), { onCaughtError() {} });
  await act(async () => root.render(steam.shown));
  return () => act(async () => root.unmount());
};
const steamsMenu = (draw) => {
  class Inside { render() { return 'e().LibraryContextMenu'; } }
  const jsx = globalThis.SP_REACT.createElement;
  return [{ a: () => 'unrelated' }, { x: Inside, y: () => 'other', z: (e) => jsx(draw, { ...e, navigator: 'nav' }), w: 5 }];
};

test("☰ opens Steam's own menu for the game in focus", async () => {
  const seen = [];
  steam.modules = steamsMenu((p) => { seen.push(p); return globalThis.SP_REACT.createElement('i', { id: 'theirs' }); });
  resetSteam(many(3));
  const whole = { appid: 2, whole: true };
  window.appStore.GetAppOverviewByAppID = (id) => (id === 2 ? whole : undefined);
  plugin = await start();
  await openHome();
  await act(() => tiles()[1].menu({ currentTarget: null }));
  const close = await showMenu();
  assert.ok($('#theirs'));
  assert.equal(seen.at(-1).overview, whole);
  await close();
  delete steam.modules;
});

test('☰ when Steam\'s menu breaks or is gone: a short one of ours', async () => {
  const ours = ['Play', 'Game page', 'Add to favourites', 'Properties', 'Uninstall'];
  steam.modules = steamsMenu(() => { throw new Error('changed'); });
  resetSteam(many(3));
  const asked = [];
  window.collectionStore.SetAppsAsFavorite = (...a) => asked.push(['favourite', ...a]);
  window.SteamClient.Installs = { OpenUninstallWizard: (...a) => asked.push(['uninstall', ...a]) };
  window.SteamClient.Apps.OpenAppSettingsDialog = (...a) => asked.push(['properties', ...a]);
  plugin = await start();
  await openHome();
  await act(() => tiles()[0].menu({ currentTarget: null }));
  const close = await showMenu();
  assert.deepEqual([...document.querySelectorAll('menu button')].map((b) => b.textContent), ours);
  await close();
  await act(() => tiles()[0].menu({ currentTarget: null })); // from now on ours at once
  assert.deepEqual(steam.menu.map((m) => m.name), ours);
  steam.menu.slice(2).forEach((m) => m.pick());
  assert.deepEqual(asked, [['favourite', [1], true], ['properties', 1, 'general'], ['uninstall', [1], false]]);
  await stop(plugin);
  steam.modules = undefined; // nothing like it in this Steam
  plugin = await start();
  await openHome();
  await act(() => tiles()[0].menu({ currentTarget: null }));
  assert.deepEqual(steam.menu.map((m) => m.name), ours);
  delete steam.modules;
});

test("SteamGridDB's change artwork: the menu that plugin changed is used, wherever it is among ones alike; else ours has it", async () => {
  const { createElement } = globalThis.SP_REACT;
  const make = (id) => class extends globalThis.SP_REACT.Component { render() { return createElement('i', { id, 'data-of': this.props.overview?.appid }); } };
  const [Collection, Game] = [make('collection'), make('game')];
  const wrap = (Inner) => (e) => createElement(Inner, { ...e, navigator: 'nav' });
  const css = () => 'e().LibraryContextMenu';
  const change = (C) => { C.prototype.render.__deckyPatch = {}; };
  resetSteam(many(3));
  window.DeckyPluginLoader = { routerHook: { routerState: { _routes: new Map([['/steamgriddb/:appid/:assetType?', {}]]) } }, plugins: [{ name: 'SteamGridDB' }] };
  try {
    const needsMore = (e) => createElement(Collection, { navigator: e.overview.nothing.here });
    steam.modules = [{ css, needsMore, a: wrap(Collection) }, { b: wrap(Game) }];
    plugin = await start();
    await openHome();
    await act(() => tiles()[1].menu({ currentTarget: null })); // it changed neither: ours, with the choice
    assert.equal(steam.hooksGone, false);
    assert.ok(steam.menu.some((m) => m.name === 'Change artwork'));
    await act(() => steam.menu.find((m) => m.name === 'Change artwork').pick());
    assert.deepEqual(calls.at(-1), ['page', '/steamgriddb/2']);
    change(Game); // the plugin came up later than we did
    await act(() => tiles()[1].menu({ currentTarget: null }));
    const close = await showMenu();
    assert.equal($('#game')?.dataset.of, '2');
    assert.equal($('#collection'), null);
    await close();
    window.DeckyPluginLoader.routerHook = {}; // a Decky that keeps its pages elsewhere
    steam.modules = undefined;
    await stop(plugin);
    plugin = await start();
    await openHome();
    await act(() => tiles()[2].menu({ currentTarget: null }));
    await act(() => steam.menu.find((m) => m.name === 'Change artwork').pick());
    assert.deepEqual(calls.at(-1), ['page', '/steamgriddb/3']);
  } finally { delete window.DeckyPluginLoader; delete steam.modules; }
});

test("the sidebar shows the player's photo; the drawn figure without one", async () => {
  const profile = () => $('.ga-item[aria-label="Profile"]');
  resetSteam(many(3));
  delete window.friendStore;
  plugin = await start();
  await openHome();
  await wait(5);
  assert.ok(profile().querySelector('svg'));
  await leaveHome();
  window.friendStore = { currentUserSteamID: 7, GetFriendState: () => ({ persona: { BHasAvatarSet: () => true, avatar_url_full: 'https://a.example/full.jpg', avatar_url_medium: '' } }) };
  window.SteamClient.WebChat = { GetLocalAvatarBase64: async () => 'QUJD' };
  await openHome();
  await wait(5);
  const src = () => profile().querySelector('img')?.src;
  assert.equal(src(), 'https://a.example/full.jpg');
  await act(async () => { profile().querySelector('img').dispatchEvent(new window.Event('error')); });
  assert.equal(src(), 'data:image/png;base64,QUJD');
  await act(async () => { profile().querySelector('img').dispatchEvent(new window.Event('error')); });
  assert.ok(profile().querySelector('svg'));
  delete window.friendStore;
});
