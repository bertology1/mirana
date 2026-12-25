// The launch splash (#408), a test that's off until switched on.
import assert from 'node:assert/strict';
import { afterEach, beforeEach, test } from 'node:test';
import { $, act, app, calls, globals, openHome, resetSteam, say, start, steam, stop, tiles, wait } from './steam.mjs';

let plugin = null;
let later = [];
const real = globalThis.setTimeout;
beforeEach(() => {
  localStorage.clear();
  localStorage.setItem('game-atlas.update-check', String(Date.now()));
  steam.tells = true;
  later = [];
  globalThis.setTimeout = (f, ms, ...a) => { if (ms >= 5000) later.push({ f, ms }); return real(f, ms, ...a); };
});
afterEach(async () => { if (plugin) await stop(plugin); plugin = null; steam.tells = false; globalThis.setTimeout = real; });
const on = () => localStorage.setItem('game-atlas.settings', JSON.stringify({ splash: true }));
const splash = () => $('.ga-splash h1')?.textContent ?? null;
let at = Date.now();
const now = Date.now;
/** Starts the first game, as if long after the one before. */
async function begin() {
  Date.now = () => (at += 5000);
  resetSteam([app(1, 1), app(2, 2)]);
  plugin = await start();
  await openHome();
  await act(() => tiles()[0].click());
  Date.now = now;
  assert.deepEqual(calls.at(-1).slice(0, 2), ['run', '1']); // the game starts, splash or not
}
const elapse = (ms) => act(async () => later.filter((t) => t.ms === ms).forEach((t) => t.f()));

test('off by default: nothing of it is there', async () => {
  await begin();
  assert.equal(splash(), null);
  assert.equal(globals.size, 0);
});

test('switched on, it shows the game; B closes it and the focus is back on the game', async () => {
  on();
  await begin();
  assert.equal(splash(), 'Game 1');
  assert.ok($('.ga-splash').contains(document.activeElement));
  await act(() => $('.ga-starting').back());
  assert.equal(splash(), null);
  await wait(20);
  assert.equal(document.activeElement?.getAttribute("aria-label") ?? document.activeElement?.tagName, "Game 1");
  assert.equal(calls.filter((c) => c[0] === 'run').length, 1);
});

for (const [name, ...news] of [
  ['a question to the player', 'asks', 1, '1', 'LaunchApp', 'CloudConflict', '1'],
  ['an error', 'error', 1, '1', 'LaunchApp', '#AppError_51', ''],
  ['a licence agreement', 'step', 1, '1', 'LaunchApp', 'ShowEula', ''],
  ['the game ending at once', 'life', { unAppID: 1, bRunning: false }],
]) test(`it goes for ${name}`, async () => {
  on();
  await begin();
  await say('step', 1, '1', 'LaunchApp', 'UpdatingAppInfo', '');
  assert.equal(splash(), 'Game 1');
  await say(...news);
  assert.equal(splash(), null);
  assert.match($('#panel').textContent, /Last start: .*UpdatingAppInfo.*closed/);
});

test('it stays through the steps every start goes through, unless Steam stays at one (#414)', async () => {
  on();
  await begin();
  for (const step of ['ProcessingShaderCache', 'ShowInterstitials', 'CreatingProcess']) await say('step', 1, '1', 'LaunchApp', step, '');
  await wait(1100);
  assert.equal(splash(), 'Game 1');
  await say('step', 1, '1', 'LaunchApp', 'ProcessingShaderCache', '');
  await wait(1100);
  assert.equal(splash(), null);
});

test('it goes for a dialog Steam says nothing about', async () => {
  on();
  await begin();
  const dialog = document.createElement('div');
  dialog.setAttribute('role', 'dialog');
  dialog.getClientRects = () => [{}];
  document.body.append(dialog);
  await wait(200);
  dialog.remove();
  assert.equal(splash(), null);
});

test("it goes when the game's window takes over, and after a time limit in any case", async () => {
  on();
  await begin();
  await act(() => window.dispatchEvent(new window.Event('blur')));
  assert.equal(splash(), 'Game 1'); // not running yet: that's something else
  await say('life', { unAppID: 1, bRunning: true });
  assert.equal(splash(), 'Game 1');
  await act(() => window.dispatchEvent(new window.Event('blur')));
  assert.equal(splash(), null);
  await stop(plugin);
  await begin();
  assert.equal(splash(), 'Game 1');
  await elapse(30_000);
  assert.equal(splash(), null);
});

test("no splash when Steam doesn't tell about its prompts, and none after it's switched off", async () => {
  on();
  steam.tells = false;
  await begin();
  assert.equal(splash(), null);
  await stop(plugin);
  steam.tells = true;
  await begin();
  assert.equal(splash(), 'Game 1');
  await act(() => $('#panel input[aria-label="Launch splash"]').click());
  assert.equal(splash(), null);
  assert.equal(globals.size, 0);
});
