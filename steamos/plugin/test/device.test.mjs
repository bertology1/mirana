// For You's "Your device" (#425, #426), and the Python part that reads it.
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { afterEach, beforeEach, test } from 'node:test';
import { $, act, app, calls, openForYou, resetSteam, say, start, steam, stop, wait } from './steam.mjs';

let plugin = null;
let told = null;
let playing = [];
const full = { games: [{ appid: 2, watts: 24.2 }, { appid: 99, watts: 20 }, { appid: 1, watts: 12 }], battery: { full: 75, design: 80, health: 0.9375, cycles: 112 },
  internal: { free: 212e9, total: 1.0e12 }, sd: { free: 431e9, total: 512e9 }, report: 'BAT1 Discharging: power_now' };
const onError = console.error;
beforeEach(() => {
  localStorage.clear(); localStorage.setItem('game-atlas.update-check', String(Date.now())); console.error = () => {};
  told = full; playing = [];
  steam.backend = async (name, ...args) => { if (name === 'playing') { playing.push(args[0]); return; } if (!told) throw new Error('no such plugin'); return told; };
  resetSteam([app(1, 1), app(2, 2), app(3, 3)]);
});
afterEach(async () => { if (plugin) await stop(plugin); plugin = null; steam.backend = null; console.error = onError; });
const text = (q) => [...document.querySelectorAll(q)].map((e) => e.textContent);
const open = async () => { plugin = await start(); await openForYou(); await wait(20); };

test('the Python part', () => { execFileSync('python3', [new URL('./backend.py', import.meta.url).pathname], { stdio: 'pipe' }); });

test('games by power and the state of the device; A opens the game page', async () => {
  await open();
  assert.deepEqual(text('.ga-watts'), ['Game 224 Wabout 3.1 h', 'Game 112 Wabout 6.3 h']); // 99 isn't known to Steam
  assert.deepEqual([...document.querySelectorAll('.ga-watts .ga-progress i')].map((e) => Math.round(parseFloat(e.style.width))), [100, 50]);
  assert.deepEqual(text('.ga-figure'), ['Battery health94%Holds 75 of its original 80 Wh', 'Charge cycles112Full charges so far', 'Internal storage212 GB freeof 1 TB', 'SD card431 GB freeof 512 GB']);
  assert.equal(document.querySelectorAll('.ga-figure [tabindex], .ga-figure[tabindex]').length, 0);
  assert.match(text('.ga-sheet')[0], /Whole device while playing, on battery, last 30 days/);
  await act(() => $('.ga-watts').focus());
  assert.ok($('.ga-watts').classList.contains('ga-on'));
  await act(() => $('.ga-watts').click());
  assert.deepEqual(calls, [['page', '/library/app/2']]);
  assert.match($('#panel').textContent, /power: BAT1 Discharging/);
});

test('figures the device does not report are not there', async () => {
  told = { ...full, games: [], battery: { full: null, design: null, health: 0.9, cycles: null }, sd: null };
  await open();
  assert.deepEqual(text('.ga-figure'), ['Battery health90%', 'Internal storage212 GB freeof 1 TB']);
  assert.match($('.ga-empty-sheet').textContent, /Nothing here yet/);
  assert.equal($('.ga-empty-sheet').tabIndex, 0); // the D-pad gets here
  told = { ...told, battery: null, internal: null };
  await stop(plugin);
  await open();
  assert.equal(document.querySelectorAll('.ga-figure').length, 0);
  assert.match($('.ga-empty-sheet').textContent, /doesn't report a battery/);
});

test('without an answer from the Python part the rest of For You is as before', async () => {
  told = null;
  await open();
  assert.ok($('.ga-foryou'));
  assert.ok(!$('.ga-device'));
  assert.match($('#panel').textContent, /power: failed: no such plugin/);
});

test('the Python part is told which game runs, also one that ran before us', async () => {
  window.SteamUIStore = { MainRunningApp: app(3, 1) };
  plugin = await start();
  delete window.SteamUIStore;
  await wait(5);
  for (const e of [[1, true], [50, true], [1, false], [3, false]]) await say('life', { unAppID: e[0], bRunning: e[1] });
  await wait(5);
  assert.deepEqual(playing, [3, 1, 3, 0]);
});
