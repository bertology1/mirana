// Stage Left: the lines under the game info (#419, #420, #422), the week (#423) and games to install in the empty spots (#421).
import assert from 'node:assert/strict';
import { afterEach, beforeEach, test } from 'node:test';
import { $, act, app, calls, leaveHome, openHome, resetSteam, say, start, steam, stop, tiles, wait } from './steam.mjs';

let plugin = null;
let asked = [];
const onError = console.error;
const DAY = 86_400;
const now = Math.floor(Date.now() / 1000);
const item = (title, days, more = {}) => ({ title, date: now - days * DAY, contents: '\\· New [b]islands[/b] &amp; fixes. {STEAM_CLAN_IMAGE}/12/ab.png https://example.com/x', ...more });
let news = {};
beforeEach(() => {
  localStorage.clear();
  localStorage.setItem('game-atlas.update-check', String(Date.now()));
  localStorage.setItem('game-atlas.settings', '{"layout":"stage"}');
  asked = []; news = {};
  Object.assign(steam, { folders: [], earned: {}, menu: null, deckyFetch: async (url) => {
    const id = new URL(url).searchParams.get('appid');
    asked.push(Number(id));
    return { ok: true, status: 200, json: async () => ({ appnews: { appid: Number(id), newsitems: news[id] ?? [] } }) };
  } });
  console.error = () => {};
});
afterEach(async () => { if (plugin) await stop(plugin); plugin = null; steam.deckyFetch = undefined; console.error = onError; });
const infos = () => [...document.querySelectorAll('.ga-info')].map((e) => e.textContent);
const names = () => tiles().map((t) => t.getAttribute('aria-label'));
const tags = () => tiles().map((t) => { const e = t.querySelector('.ga-tag'); return e ? e.textContent || 'badge' : ''; });
const many = (n, from = 1, more) => Array.from({ length: n }, (_, i) => app(i + from, i + 1, more));
const away = (n, from, more = {}) => Array.from({ length: n }, (_, i) => app(i + from, 0, { rt_last_time_played: 0, minutes_playtime_forever: 0, local_per_client_data: { installed: false }, ...more }));

test('a line for the latest update and one for the achievements; neither takes the focus', async () => {
  news = { 1: [item('Weekend sale', 1), item('The Storm Season patch', 2), item('Update 1.2', 30)], 2: [item('Meet the team', 3), item('DEV DIVE | 2026 Recap, Development Update', 4)] };
  steam.earned = { 1: [{ bAchieved: true, strName: 'First Steps' }, { bAchieved: true }, { bAchieved: false }, { bAchieved: false }], 2: [{ bAchieved: false }] };
  resetSteam(many(12));
  plugin = await start();
  await openHome();
  assert.deepEqual(infos(), []);
  await wait(800);
  assert.deepEqual(infos(), ['The Storm Season patch2d', '2/4']);
  assert.equal($('.ga-progress i').style.width, '50%');
  assert.equal(document.querySelectorAll('.ga-infos [tabindex]').length, 0);
  await act(() => tiles()[1].focus());
  assert.deepEqual(infos(), []); // never the last game's
  await wait(800);
  assert.equal($('.ga-infos').style.visibility, '');
  assert.deepEqual(infos(), ['0/1']); // no update among its news, nothing unlocked
  await act(() => tiles()[2].focus());
  await wait(800);
  assert.deepEqual(infos(), []);
  await act(() => tiles()[0].focus());
  assert.equal(infos().length, 2); // known already, so there at once
  assert.deepEqual(asked, [1, 2, 3]);
});

test('passing over games asks nothing; offline or without an answer there is no update panel', async () => {
  resetSteam(many(12, 20));
  plugin = await start();
  await openHome();
  for (const i of [1, 2, 3, 4]) { await act(() => tiles()[i].focus()); await wait(60); }
  assert.deepEqual(asked, []);
  await say('internet', { eConnectivityTestResult: 4, bChecking: false });
  await wait(700);
  assert.deepEqual([asked, infos()], [[], []]);
  await say('internet', { eConnectivityTestResult: 1, bChecking: false });
  steam.deckyFetch = async () => { throw new Error('no'); };
  await act(() => tiles()[5].focus());
  await wait(700);
  assert.deepEqual(infos(), []);
});

test('while the selected game downloads, its progress takes the place of the update', async () => {
  news = { 41: [item('Hotfix', 0)] };
  resetSteam(many(12, 41));
  plugin = await start();
  await openHome();
  await wait(800);
  assert.deepEqual(infos(), ['Hotfixtoday']);
  const going = { update_appid: 41, update_state: 'Updating', paused: false, update_bytes_to_download: 200, update_bytes_downloaded: 91 };
  await say('loading', going);
  assert.deepEqual(infos(), ['Updating45%']);
  await say('loading', { ...going, update_bytes_downloaded: 120 });
  assert.deepEqual(infos(), ['Updating60%']);
  await say('loading', { ...going, update_appid: 42 });
  assert.deepEqual(infos(), ['Hotfixtoday']); // another game's download
  await say('loading', { update_appid: 0, update_state: 'None' });
  assert.deepEqual(infos(), ['Hotfixtoday']);
});

test('the numbers are those of Steam\'s own store where it has them', async () => {
  resetSteam(many(12, 61));
  steam.earned = { 61: [{ bAchieved: true, strName: 'One', rtUnlocked: now }] };
  Object.assign(window.appDetailsStore, { RequestAchievements: async () => {}, GetAchievements: () => ({ nAchieved: 18, nTotal: 40 }) });
  plugin = await start();
  await openHome();
  await wait(800);
  assert.deepEqual(infos(), ['18/40']);
});

test('empty spots show games to install: only the player\'s own, installed ones first, one screen at most', async () => {
  const borrowed = { ...app(90, 0), local_per_client_data: { installed: false }, rt_last_time_played: 0, minutes_playtime_forever: 0, BIsBorrowed: () => true };
  const played = app(91, 5, { local_per_client_data: { installed: false } });
  const liked = away(1, 80, { store_tag: [122, 1742] });
  const here = many(5, 1, { store_tag: [122, 1742], minutes_playtime_forever: 600 });
  const apps = [borrowed, played, ...away(20, 100), ...liked, ...here];
  resetSteam(apps);
  plugin = await start();
  await openHome();
  assert.equal(tiles().length, 12);
  assert.deepEqual(names().slice(0, 6), ['Game 1', 'Game 2', 'Game 3', 'Game 4', 'Game 5', 'Game 80']); // the one like what's played goes first
  assert.ok(!names().includes('Game 90') && !names().includes('Game 91'));
  assert.deepEqual(tags().map(Boolean), [...Array(5).fill(false), ...Array(7).fill(true)]);
  assert.deepEqual([tiles()[0].dataset.a, tiles()[5].dataset.a, tags()[5]], ['Play', 'Install', 'badge']);
  await act(() => tiles()[5].focus());
  await act(() => tiles()[5].click());
  assert.deepEqual(calls, [['install', 80]]); // Steam asks; nothing is started

  // Downloading, then installed: it joins the others, still selected.
  await say('downloads', true, [{ appid: 80, queue_index: 0, active: true }]);
  assert.deepEqual([tags()[5], tiles()[5].dataset.a], ['Installing', 'Downloads']);
  apps.find((a) => a.appid === 80).local_per_client_data = { installed: true };
  await say('downloads', true, []);
  for (let i = 0; i < 20 && tags()[5]; i++) await wait(200);
  assert.deepEqual([names()[5], tags()[5], tiles()[5].dataset.a], ['Game 80', '', 'Play']);
  assert.equal(document.activeElement.getAttribute('aria-label'), 'Game 80');
  assert.equal(tiles().length, 12);
});

test('no games to install when the installed ones fill the screen, nor in the other layouts', async () => {
  resetSteam([...many(12), ...away(9, 100)]);
  plugin = await start();
  await openHome();
  assert.deepEqual([tiles().length, tags().some(Boolean)], [12, false]);
  await leaveHome();
  localStorage.setItem('game-atlas.settings', '{"layout":"wall"}');
  resetSteam([...many(3), ...away(9, 100)]);
  await stop(plugin);
  plugin = await start();
  await openHome();
  assert.equal(tiles().length, 3);
});

// ---- The last seven days (#423)
const realNow = Date.now;
/** The clock at this hour of the day so many days ago; it goes on from there. */
const clock = (back, hour) => { const d = new Date(realNow()); const at = new Date(d.getFullYear(), d.getMonth(), d.getDate() - back, hour).getTime() - realNow(); Date.now = () => realNow() + at; };
const days = () => [...document.querySelectorAll('.ga-day')].map((d) => d.querySelector('i').style.height);
const best = () => [...document.querySelectorAll('.ga-column span')].map((e) => e.textContent);
const life = (appid, bRunning) => say('life', { unAppID: appid, bRunning });

test('a session counts by Steam\'s counter, on its own days, and outlives a restart', async () => {
  const apps = many(12, 1, { minutes_playtime_forever: 600 });
  resetSteam(apps);
  try {
    clock(1, 23);
    plugin = await start();
    await life(1, true);
    clock(0, 1); // two hours later, past midnight, one of them asleep
    await life(1, false);
    apps[0].minutes_playtime_forever = 660; // a moment behind
    await openHome();
    assert.ok(!$('.ga-week'));
    await wait(1700);
    assert.equal($('.ga-week .ga-info').textContent, 'Last 7 days1 h');
    assert.deepEqual(days(), ['', '', '', '', '', '100%', '100%']);
    assert.deepEqual(best(), ['30 min']); // one day has a value
    assert.ok($('.ga-day:last-child').classList.contains('ga-today'));
    assert.match($('#panel').textContent, /last session: 1: 120 min by the clock, 60 by the counter/);
    await act(() => tiles()[1].focus());
    assert.ok(!$('.ga-week')); // not played
    await stop(plugin);
    plugin = await start();
    await openHome();
    await act(() => tiles()[0].focus());
    assert.equal($('.ga-week .ga-info').textContent, 'Last 7 days1 h');
    Date.now = () => realNow() + 8 * DAY * 1000;
    await leaveHome();
    await openHome();
    assert.ok(!$('.ga-week')); // too long ago
  } finally { Date.now = realNow; }
});

test('a game told of twice is one session; play elsewhere, other things and a start we missed do not count', async () => {
  const apps = [...many(12, 1, { minutes_playtime_forever: 0 }), app(50, 1, { app_type: 4 })];
  resetSteam(apps);
  try {
    clock(0, 1);
    plugin = await start();
    for (const id of [1, 1, 50]) await life(id, true);
    clock(0, 2);
    apps[0].minutes_playtime_forever = 500; // more than there was time for: synced from another device
    apps[1].minutes_playtime_forever = 40;
    apps[12].minutes_playtime_forever = 40;
    for (const id of [1, 2, 50]) await life(id, false);
    await wait(1700);
    const { done } = JSON.parse(localStorage.getItem('game-atlas.sessions'));
    assert.deepEqual(done.map((s) => s.appid), [1]);
    assert.ok(done[0].minutes >= 59 && done[0].minutes <= 61);
  } finally { Date.now = realNow; }
});

test('Steam went down during a game: that session ends with what was played, not with the next close', async () => {
  const apps = many(12, 1, { minutes_playtime_forever: 90 });
  resetSteam(apps);
  try {
    clock(0, 12);
    const from = Date.now() - 3 * DAY * 1000;
    localStorage.setItem('game-atlas.sessions', JSON.stringify({ done: [], open: [{ appid: 1, from, count: 60 }] }));
    plugin = await start();
    await life(1, true);
    clock(0, 13);
    apps[0].minutes_playtime_forever = 100;
    await life(1, false);
    await wait(1700);
    const { done } = JSON.parse(localStorage.getItem('game-atlas.sessions'));
    assert.deepEqual(done.map((s) => s.minutes), [30, 10]);
    assert.equal(done[0].to - from, 30 * 60_000);
  } finally { Date.now = realNow; }
});

test('a damaged history starts anew, and Home still opens', async () => {
  localStorage.setItem('game-atlas.sessions', '{"done":[{"appid":1},null],"open":"x"');
  resetSteam(many(12));
  plugin = await start();
  await openHome();
  assert.equal(tiles().length, 12);
  assert.ok(!$('.ga-week'));
});

// jsdom can't work out our styles; that every text on every page follows was looked at in Chromium.
test('all text follows the chosen font, whatever Steam\'s styles say of an element such as <b>', async () => {
  resetSteam(many(12));
  plugin = await start();
  await openHome();
  const ours = [...document.querySelectorAll('style')].map((e) => e.textContent).find((t) => t.includes('.ga-day b'));
  assert.match(ours, /^\.ga-root \* \{ font-family: inherit; \}$/m);
  // Nothing on our pages names a font of its own, apart from the page itself.
  const named = [...ours.matchAll(/^([^@\n{]*)\{[^}]*font(?:-family)?:[^;}]*'/gm)].map((m) => m[1].trim());
  assert.deepEqual(named, ['.ga-root', '.ga-bitcount, .ga-panel.ga-bitcount *']);
});
