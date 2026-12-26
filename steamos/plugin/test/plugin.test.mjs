// The built plugin (npm run build first) in a stand-in for Steam.
import assert from 'node:assert/strict';
import { afterEach, beforeEach, test } from 'node:test';
import { $, act, app, calls, gameClosed, leaveHome, openHome, patchCount, resetSteam, start, steam, steamHome, stop, tiles, wait } from './steam.mjs';

let plugin = null;
const onError = console.error;
beforeEach(() => { localStorage.clear(); localStorage.setItem('game-atlas.update-check', String(Date.now())); steam.folders = []; steam.cpu = 'AMD Custom APU 0405'; resetSteam([app(1, 5), app(2, 0), app(3, 2)]); console.error = () => {}; });
afterEach(async () => { if (plugin) await stop(plugin); plugin = null; console.error = onError; });

const names = () => tiles().map((t) => t.getAttribute('aria-label'));
const ours = () => { assert.ok($('.ga-root')); assert.equal(steamHome.mounted, 0); };
const steams = () => { assert.ok($('#steam-screen')); assert.equal(steamHome.mounted, 1); assert.equal($('.ga-root'), null); };
const button = (text) => [...document.querySelectorAll('button')].find((b) => b.textContent.includes(text));
const toggle = (name = 'Game Atlas Home') => act(() => $(`#panel input[aria-label="${name}"]`).click());

test('our Home replaces Steam\'s, which is not loaded behind it', async () => {
  plugin = await start();
  await openHome();
  ours();
  assert.deepEqual(names(), ['Game 2', 'Game 3', 'Game 1']);
});

test('only installed Steam games, played or just installed', async () => {
  resetSteam([app(1, 1), app(2, 1, { local_per_client_data: { installed: false } }), app(3, 1, { app_type: 1073741824 }),
    app(4, 1, { app_type: 4 }), app(5, 1, { rt_last_time_played: 0, minutes_playtime_forever: 0, rt_last_time_played_or_installed: 9 })]);
  plugin = await start();
  await openHome();
  assert.deepEqual(names(), ['Game 1', 'Game 5']);
});

test('A starts the game once, X opens its page', async () => {
  plugin = await start();
  await openHome();
  await act(() => { tiles()[1].click(); tiles()[1].click(); });
  assert.deepEqual(calls, [['run', '3', '', -1, 100]]);
  await act(() => tiles()[2].dispatchEvent(new window.MouseEvent('contextmenu', { bubbles: true })));
  assert.deepEqual(calls[1], ['page', '/library/app/1']);
});

test('coming back focuses the same game', async () => {
  plugin = await start();
  await openHome();
  await act(() => tiles()[2].focus());
  await leaveHome();
  await openHome();
  assert.equal($('.ga-tile[data-preferred]').getAttribute('aria-label'), 'Game 1');
  assert.ok(tiles()[2].classList.contains('ga-on'));
});

test('a game that closed moves to the front and stays the focused one', async () => {
  plugin = await start();
  await openHome();
  await act(() => tiles()[2].focus());
  window.collectionStore.allGamesCollection.visibleApps[0].rt_last_time_played += 6 * 86_400;
  await gameClosed();
  await wait(1700);
  assert.deepEqual(names(), ['Game 1', 'Game 2', 'Game 3']);
  assert.equal($('.ga-on').getAttribute('aria-label'), 'Game 1');
});

test('the switch brings Steam\'s Home back and ours again, on screen', async () => {
  plugin = await start();
  await openHome();
  await toggle();
  steams();
  assert.equal(patchCount(), 1); // the Library's
  await toggle();
  ours();
});

test('off stays off after a restart, and the route is untouched', async () => {
  plugin = await start();
  await toggle();
  await stop(plugin);
  plugin = await start();
  assert.equal(patchCount(), 1);
  await openHome();
  steams();
});

test('removing the plugin brings Steam\'s Home back', async () => {
  plugin = await start();
  await openHome();
  await act(() => plugin.onDismount());
  steams();
});

test('an error in our Home shows Steam\'s, says why, and is retried at the next start', async () => {
  plugin = await start();
  await openHome();
  localStorage.setItem('game-atlas.fail.Home', '1');
  await leaveHome();
  await openHome();
  steams();
  assert.match($('#panel').textContent, /had an error: Test/);
  await stop(plugin);
  plugin = await start();
  await openHome();
  ours();
});

test('two failed starts in a row turn it off until the player turns it on', async () => {
  for (let i = 0; i < 2; i++) {
    plugin = await start();
    if (i === 0) localStorage.setItem('game-atlas.fail.Home', '2');
    await openHome();
    steams();
    await stop(plugin);
  }
  plugin = await start();
  await openHome();
  steams();
  assert.match($('#panel').textContent, /twice in a row/);
  await toggle();
  ours();
});

test('Steam closing while our Home opens counts as a failed start', async () => {
  for (let i = 0; i < 2; i++) {
    plugin = await start();
    await openHome();
    const saved = localStorage.getItem('game-atlas.home');
    await stop(plugin);
    localStorage.setItem('game-atlas.home', saved); // as it was the moment Steam went away
  }
  plugin = await start();
  await openHome();
  steams();
  assert.match($('#panel').textContent, /Steam closed while/);
});

test('five quiet seconds clear an earlier failure', async () => {
  localStorage.setItem('game-atlas.home', JSON.stringify({ on: true, failures: 1, begun: false, reason: 'x' }));
  plugin = await start();
  await openHome();
  await wait(5200);
  assert.equal(JSON.parse(localStorage.getItem('game-atlas.home')).failures, 0);
});

for (const [part, remove] of [
  ['starting games', () => { delete window.SteamClient.Apps.RunGame; }],
  ['the game list', () => { delete window.collectionStore; }],
]) {
  test(`without ${part}, Steam is left alone and the panel says so`, async () => {
    remove();
    plugin = await start();
    await openHome();
    steams();
    assert.ok($('#panel').textContent.includes(part));
  });
}

test('without Steam\'s focus control, Steam is left alone', async () => {
  const kept = DFL.Focusable;
  DFL.Focusable = undefined;
  try {
    plugin = await start();
    await openHome();
    steams();
    await stop(plugin);
    plugin = null;
  } finally { DFL.Focusable = kept; }
});

test('Steam\'s library loading late: ours appears once it\'s there', async () => {
  resetSteam([]);
  plugin = await start();
  await openHome();
  steams();
  resetSteam([app(9, 1)]);
  await wait(700);
  ours();
});

test('a poster that fails tries the next, then shows the name', async () => {
  plugin = await start();
  await openHome();
  for (let i = 0; i < 5 && $('.ga-tile img'); i++) await act(() => $('.ga-tile img').dispatchEvent(new window.Event('error')));
  assert.equal(tiles()[0].textContent, 'Game 2');
});

test('damaged settings start afresh', async () => {
  localStorage.setItem('game-atlas.home', '{oops');
  plugin = await start();
  await openHome();
  ours();
});
