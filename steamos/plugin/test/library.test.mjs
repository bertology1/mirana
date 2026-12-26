// The Library, the settings and the updates of the built plugin, in a stand-in for Steam.
import assert from 'node:assert/strict';
import { afterEach, beforeEach, test } from 'node:test';
import { $, act, app, calls, leaveHome, openHome, openLibrary, patchCount, resetSteam, say, start, steam, steamHome, stop, tiles, wait } from './steam.mjs';

let plugin = null;
const onError = console.error;
const realFetch = globalThis.fetch;
const many = (n) => Array.from({ length: n }, (_, i) => app(i + 1, 1, { display_name: `Game ${String(i + 1).padStart(4, '0')}` }));
beforeEach(() => {
  localStorage.clear();
  localStorage.setItem('game-atlas.update-check', String(Date.now()));
  steam.folders = []; steam.deckyFetch = undefined; steam.cpu = 'AMD Custom APU 0405';
  console.error = () => {};
});
// Where the player was is remembered for as long as Steam runs: each test starts at All, on the first game.
afterEach(async () => {
  if (plugin) await stop(plugin);
  plugin = null; console.error = onError; globalThis.fetch = realFetch; delete window.DeckyBackend;
});
const begin = async (apps, change) => { resetSteam(apps); change?.(); plugin = await start(); await openLibrary(); };
const names = () => tiles().map((t) => t.getAttribute('aria-label'));
const title = () => $('.ga-head h1').textContent;
const count = () => $('.ga-head span').textContent;
const press = (button) => act(() => $('.ga-lib').press({ detail: { button }, stopPropagation() {} }));
const L2 = 7, R2 = 8;
const chip = (name) => act(() => [...document.querySelectorAll('.ga-chip')].find((c) => c.textContent === name).click());
const button = (text) => [...document.querySelectorAll('#panel button')].find((b) => b.textContent.includes(text));
const toggle = (name) => act(() => $(`#panel input[aria-label="${name}"]`).click());

test("our Library replaces Steam's, sorted by name", async () => {
  await begin([app(1, 1, { display_name: 'Zed' }), app(2, 1, { display_name: 'Abe' }), app(3, 1, { app_type: 1073741824 })]);
  assert.equal(steamHome.mounted, 0);
  assert.deepEqual(names(), ['Abe', 'Zed']);
  assert.equal(count(), '2 games');
  assert.equal(document.activeElement.getAttribute('aria-label'), 'Abe');
});

test('L2 and R2 step through the categories, Updates only when there is one', async () => {
  await begin([app(1, 1), app(2, 1, { local_per_client_data: { installed: false } })], () => {
    window.collectionStore.userCollections = [{ id: 'uc-1', displayName: 'Cosy', visibleApps: [window.appStore.allApps[1]] }];
  });
  const seen = [];
  for (let i = 0; i < 5; i++) { seen.push(title()); await press(R2); }
  assert.deepEqual(seen, ['All games', 'Installed', 'Favourites', 'Cosy', 'All games']);
  await press(L2);
  assert.equal(title(), 'All games');
  await leaveHome();
  window.appStore.allApps[0].local_per_client_data.display_status = 20;
  await openLibrary();
  await press(R2); await press(R2);
  assert.equal(title(), 'Updates');
  await press(L2); await press(L2);
});

test('chips: not played, in progress, beaten, Deck Verified', async () => {
  const never = { rt_last_time_played: 0, minutes_playtime_forever: 0 };
  await begin([app(1, 1), app(2, 1, never), app(3, 1), app(4, 1, { steam_deck_compat_category: 3 })], () => {
    window.collectionStore.userCollections = [{ id: 'uc', displayName: 'Beaten!', visibleApps: [window.appStore.allApps[2]] }];
    window.appAchievementProgressCache = { GetAchievementProgress: (id) => (id === 4 ? 100 : 20) };
  });
  await chip('Not played'); assert.deepEqual(names(), ['Game 2']);
  await chip('In progress'); assert.deepEqual(names(), ['Game 1']);
  await chip('Beaten'); assert.deepEqual(names(), ['Game 3', 'Game 4']);
  await chip('Deck Verified'); assert.deepEqual(names(), ['Game 4']);
  await chip('All');
  delete window.appAchievementProgressCache;
});

test('1,500 games: only a few rows are drawn, and the focused one always is', async () => {
  await begin(many(1500));
  assert.ok(tiles().length < 60, `${tiles().length} tiles`);
  for (let i = 0; i < 40; i++) {
    const at = names().indexOf(document.activeElement.getAttribute('aria-label'));
    await act(() => tiles()[at + 6].focus());
  }
  assert.equal(document.activeElement.getAttribute('aria-label'), 'Game 0241');
  assert.ok(tiles().length < 80, `${tiles().length} tiles`);
  await leaveHome();
  await openLibrary();
  assert.equal(document.activeElement.getAttribute('aria-label'), 'Game 0241');
  assert.ok($('.ga-grid').scrollTop > 1000);
  await press(R2); await press(L2);
});

test('A plays an installed game and opens the page of one that is not; B goes Home', async () => {
  await begin([app(1, 1), app(2, 1, { local_per_client_data: { installed: false } })]);
  assert.deepEqual(tiles().map((t) => t.dataset.a), ['Play', 'Game page']);
  await act(() => tiles()[1].click());
  await act(() => tiles()[0].click());
  await act(() => $('.ga-lib').back());
  assert.ok($('.ga-home'));
  assert.deepEqual(calls, [['page', '/library/app/2'], ['run', '1', '', -1, 100]]);
});

test('games on a removed SD card stay, dimmed', async () => {
  steam.folders = [{ bIsMounted: false, vecApps: [{ nAppID: 2 }] }];
  await begin([app(1, 1), app(2, 1, { local_per_client_data: { installed: false } })]);
  await press(R2);
  assert.equal(title(), 'Installed');
  assert.deepEqual(names(), ['Game 1', 'Game 2']);
  assert.ok(tiles()[1].classList.contains('ga-away'));
  steam.folders = []; steam.deckyFetch = undefined;
  await say('folders');
  assert.deepEqual(names(), ['Game 1']);
  await press(L2);
});

test("a page under the Library, such as a game's, stays Steam's", async () => {
  const at = (path) => { window.SteamUIStore = { WindowStore: { GamepadUIMainWindowInstance: { m_locationPathname: path } } }; };
  at('/library/app/1');
  await begin(many(3));
  assert.ok($('#steam-screen'));
  await leaveHome();
  at('/library/tab/AllGames');
  await openLibrary();
  assert.ok($('.ga-lib'));
  delete window.SteamUIStore;
});

test('button names match the device', async () => {
  await begin(many(3));
  assert.equal($('.ga-head .ga-key').textContent, 'L2');
  await stop(plugin);
  steam.cpu = 'AMD Ryzen Z1 Extreme';
  await begin(many(3));
  assert.equal($('.ga-head .ga-key').textContent, 'LT');
});

test("an error in our Library shows Steam's and leaves our Home alone", async () => {
  await begin(many(3));
  await act(() => button('Library fail').click());
  await leaveHome();
  await openLibrary();
  assert.ok($('#steam-screen'));
  assert.match($('#panel').textContent, /Steam's own Library is showing.*had an error/);
  await leaveHome();
  await openHome();
  assert.ok($('.ga-root'));
});

test("the Library's switch works on its own, on screen", async () => {
  await begin(many(3));
  await toggle('Game Atlas Library');
  assert.ok($('#steam-screen'));
  assert.equal(patchCount(), 1);
  await toggle('Game Atlas Library');
  assert.ok($('.ga-lib'));
});

test('text size and font apply at once and are kept', async () => {
  await begin(many(3));
  assert.ok($('.ga-root.ga-bitcount'));
  await act(() => button('100%').click());
  await act(() => button('Bitcount').click());
  assert.equal($('.ga-root').style.getPropertyValue('--t'), '1.25');
  assert.equal($('.ga-bitcount'), null);
  await act(() => button('Inter').click());
  assert.ok($('.ga-root.ga-bitcount'));
  await stop(plugin);
  plugin = await start();
  await openHome();
  assert.equal($('.ga-root').style.getPropertyValue('--t'), '1.25');
});

test('the backdrop moves only when plugged in, on, and with no game running', async () => {
  resetSteam(many(3));
  plugin = await start();
  await openHome();
  const moving = () => !!$('.ga-moving');
  assert.equal(moving(), false);
  await say('power', { bHasBattery: true, eACState: 2 }); assert.equal(moving(), true);
  await say('life', { unAppID: 9, bRunning: true }); assert.equal(moving(), false);
  await say('life', { unAppID: 9, bRunning: false }); assert.equal(moving(), true);
  await say('power', { bHasBattery: true, eACState: 1 }); assert.equal(moving(), false);
  await say('power', { bHasBattery: false }); assert.equal(moving(), true);
  await toggle('Backdrop motion'); assert.equal(moving(), false);
});

test("Home shows the game's facts and Steam's description", async () => {
  resetSteam([app(7, 1, { store_tag: [4182, 21], minutes_playtime_forever: 41 * 60 })]);
  plugin = await start();
  await openHome();
  await wait(10);
  assert.equal($('.ga-facts').textContent, '41 htag21');
  assert.equal($('.ga-text').textContent, 'About 7 & more');
});

// ---- Updates ----
const zip = (tag, digest = 'a'.repeat(64)) => [{ name: 'GameAtlas-SteamOS.zip', digest: `sha256:${digest}`,
  browser_download_url: `https://github.com/bertology1/mirana/releases/download/${tag}/GameAtlas-SteamOS.zip` }];
const beta = (v) => ({ tag_name: 'steamos-beta', name: `Game Atlas for SteamOS, beta ${v}`, assets: zip('steamos-beta') });
const stable = (v) => ({ tag_name: `steamos-v${v}`, name: `Game Atlas for SteamOS ${v}`, assets: zip(`steamos-v${v}`) });
const windows = { tag_name: 'test-9.9.999.0', name: 'Test build', assets: [{ name: 'GameAtlas_x64.msix' }] };
function github(betaRelease, others, status = 200) {
  const asked = [];
  globalThis.fetch = async (url) => {
    asked.push(url);
    const body = url.endsWith('steamos-beta') ? betaRelease : others;
    return { ok: status === 200 && !!body, status: body ? status : 404, json: async () => body };
  };
  return asked;
}
const checkNow = async () => { await act(async () => button('Check for updates').click()); await wait(10); };

test('beta updates are off at first: only finished versions are offered', async () => {
  resetSteam(many(3));
  plugin = await start();
  github(beta('9.0.2'), [windows, stable('0.0.1')]);
  await checkNow();
  assert.match($('#panel').textContent, /Up to date/);
  github(beta('9.0.2'), [windows, stable('9.0.1')]);
  await checkNow();
  assert.ok(button('Update to 9.0.1'));
});

test('following betas: the highest version wins, beta or finished', async () => {
  resetSteam(many(3));
  plugin = await start();
  github(beta('9.0.10'), [stable('9.0.9')]);
  await toggle('Beta updates');
  await wait(10);
  assert.ok(button('Update to 9.0.10 (Beta)'));
  github(beta('9.0.10'), [stable('9.0.11')]);
  await checkNow();
  assert.ok(button('Update to 9.0.11'));
});

test('nothing installs until chosen; Decky gets the address, version and checksum', async () => {
  resetSteam(many(3));
  const asked = [];
  window.DeckyBackend = { call: async (...a) => { asked.push(a); } };
  plugin = await start();
  github(null, [stable('9.0.1')]);
  await checkNow();
  assert.equal(asked.length, 0);
  await act(async () => button('Update to').click());
  assert.deepEqual(asked, [['utilities/install_plugin', zip('steamos-v9.0.1')[0].browser_download_url, 'Game Atlas', '9.0.1', 'a'.repeat(64), 2]]);
});

test("without Decky's help the link is shown; without GitHub it says so", async () => {
  resetSteam(many(3));
  plugin = await start();
  github(null, [stable('9.0.1')]);
  await checkNow();
  await act(async () => button('Update to').click());
  assert.match($('#panel').textContent, /Install Plugin from URL: https:\/\/github/);
  github(null, [], 500);
  await checkNow();
  assert.match($('#panel').textContent, /GitHub answered with an error \(500\)/);
});

test('it checks by itself at most once a day, and never while a game runs', async () => {
  const asked = github(null, []);
  resetSteam(many(3));
  plugin = await start();
  assert.equal(asked.length, 0);
  await stop(plugin);
  localStorage.setItem('game-atlas.update-check', String(Date.now() - 25 * 3600_000));
  window.SteamUIStore = { IsAnyAppRunning: () => true };
  plugin = await start();
  assert.equal(asked.length, 0);
  await stop(plugin);
  delete window.SteamUIStore;
  plugin = await start();
  await wait(10);
  assert.equal(asked.length, 1);
  await stop(plugin);
  plugin = await start();
  assert.equal(asked.length, 1);
});

test('the list next to the download comes first, through Decky; the API is only asked without it', async () => {
  resetSteam(many(3));
  plugin = await start();
  const api = github(null, [], 403);
  steam.deckyFetch = async (url) => { assert.match(url, /steamos-beta\/updates\.json$/); return { ok: true, status: 200, json: async () => [beta('9.0.10'), stable('9.0.9')] }; };
  await checkNow();
  assert.ok(button('Update to 9.0.9'));
  await toggle('Beta updates');
  await wait(10);
  assert.ok(button('Update to 9.0.10 (Beta)'));
  assert.equal(api.length, 0);
  steam.deckyFetch = undefined; // an older Decky
  await checkNow();
  assert.match($('#panel').textContent, /too many requests from your network.*Copy download link/);
  assert.match($('#panel').textContent, /update check: file: .*; API: GitHub answered 403/);
  globalThis.fetch = steam.deckyFetch = async () => { throw new TypeError('Failed to fetch'); };
  await checkNow();
  assert.match($('#panel').textContent, /Couldn't reach GitHub/);
});

test('after a failed check it waits an hour before trying again by itself', async () => {
  localStorage.removeItem('game-atlas.update-check');
  const api = github(null, [], 403);
  resetSteam(many(3));
  plugin = await start();
  await wait(10);
  const before = api.length;
  assert.ok(before > 0);
  await act(async () => plugin.content.props.updates.daily(true));
  assert.equal(api.length, before);
});

const LINK = 'https://github.com/bertology1/mirana/releases/download/steamos-beta/GameAtlas-SteamOS.zip';
const copyLink = () => act(async () => { button('Copy download link').click(); });
test('Copy download link: by copy command, else the clipboard, else the link in text', async () => {
  let copied = '';
  const clipboard = (writeText) => Object.defineProperty(window.navigator, 'clipboard', { value: { writeText }, configurable: true });
  document.execCommand = () => {
    const e = new window.Event('copy', { bubbles: true, cancelable: true });
    e.clipboardData = { setData: (_, text) => { copied = text; } };
    document.dispatchEvent(e);
    return true;
  };
  clipboard(async () => { throw new Error('refused'); });
  plugin = await start();
  await copyLink();
  assert.equal(copied, LINK);
  assert.match($('#panel').textContent, /Copied\. Paste it/);
  copied = '';
  document.execCommand = () => false;
  clipboard(async (text) => { copied = text; });
  await copyLink();
  assert.equal(copied, LINK);
  clipboard(async () => { throw new Error('refused'); });
  await copyLink();
  assert.ok($('#panel').textContent.includes(`Steam didn't allow copying. The link is ${LINK}`));
});
