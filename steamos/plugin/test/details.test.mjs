// Descriptions and logos kept on the device, and what counts as installed.
import assert from 'node:assert/strict';
import { afterEach, beforeEach, test } from 'node:test';
import { $, app, leaveHome, openHome, resetSteam, say, start, steam, stop, tiles, wait } from './steam.mjs';

let plugin = null;
let asked = [];
let logo = {};
const cache = new Map();
globalThis.caches = window.caches = { open: async () => ({
  put: async (k, r) => { cache.set(k, await r.blob()); }, delete: async (k) => cache.delete(k),
  keys: async () => [...cache.keys()].map((url) => ({ url })), match: async (r) => new Response(cache.get(r.url)),
}) };
globalThis.fetch = async (url) => { const id = url.match(/assets\/(\d+)\/logo/)?.[1]; return logo[id] ? new Response(new Blob([logo[id]], { type: 'image/png' })) : new Response('', { status: 404 }); };
const onError = console.error;
const gone = { local_per_client_data: {} }; // as Steam has it: no mark at all
const library = (...apps) => {
  resetSteam(apps);
  window.appDetailsStore.GetDescriptions = (id) => { asked.push(id); return { strSnippet: `About ${id}` }; };
};
beforeEach(() => { localStorage.clear(); localStorage.setItem('game-atlas.update-check', String(Date.now())); asked = []; logo = {}; cache.clear(); steam.folders = []; console.error = () => {}; });
afterEach(async () => { if (plugin) await stop(plugin); plugin = null; console.error = onError; });
const names = () => tiles().map((t) => t.getAttribute('aria-label'));
const src = () => $('.ga-name img')?.getAttribute('src');

for (const layout of ['shelf', 'footlights', 'wall', 'stage']) {
  test(`a game without Steam's installed mark isn't on Home: ${layout}`, async () => {
    localStorage.setItem('game-atlas.settings', JSON.stringify({ layout }));
    library(app(1, 1), app(2, 0, gone), app(3, 2, { local_per_client_data: undefined }), app(4, 3, { local_per_client_data: { installed: false }, installed: true }));
    plugin = await start();
    await openHome();
    assert.deepEqual(names(), ['Game 1']);
  });
}

test('no game has the mark: the library folders say what is installed, and Home follows them', async () => {
  library(app(1, 1, gone), app(2, 0, gone), app(3, 2, gone));
  steam.folders = [{ bIsMounted: true, vecApps: [{ nAppID: 1 }, { nAppID: 3 }] }];
  plugin = await start();
  await openHome();
  assert.deepEqual(names(), ['Game 1', 'Game 3']);
  steam.folders = [{ bIsMounted: true, vecApps: [{ nAppID: 3 }] }];
  await say('folders');
  await wait(20);
  assert.deepEqual(names(), ['Game 3']);
});

test('details are gathered for installed games only, shown without asking after a restart, and dropped on uninstall', async () => {
  library(app(1, 1), app(2, 2), app(9, 0, gone));
  logo = { 1: 'one', 2: 'two' };
  plugin = await start();
  await wait(9_000);
  assert.deepEqual([...new Set(asked)], [1, 2]);
  assert.deepEqual(Object.keys(JSON.parse(localStorage.getItem('game-atlas.descriptions'))), ['1', '2']);
  assert.deepEqual([...cache.keys()].map((k) => k.split('/').pop()), ['1', '2']);

  await stop(plugin);
  asked = [];
  plugin = await start();
  await wait(20);
  await openHome();
  assert.match(src(), /^blob:/);
  assert.equal($('.ga-text').textContent, 'About 1');
  assert.deepEqual(asked, []);
  // Another logo chosen in Steam
  const before = src();
  logo[1] = 'another one';
  await wait(1_400);
  assert.match(src(), /^blob:/);
  assert.notEqual(src(), before);

  await stop(plugin);
  library(app(1, 1, gone), app(2, 2));
  plugin = await start();
  await wait(8_500);
  assert.deepEqual(Object.keys(JSON.parse(localStorage.getItem('game-atlas.descriptions'))), ['2']);
  assert.equal(cache.size, 1);
});

test('nothing is gathered while a game runs; damaged or missing storage is no problem', async () => {
  localStorage.setItem('game-atlas.descriptions', '{"1":5,oops');
  library(app(1, 1), app(2, 2));
  plugin = await start();
  await say('life', { unAppID: 1, bRunning: true });
  await wait(8_500);
  assert.deepEqual(asked, []);
  await say('life', { unAppID: 1, bRunning: false });
  await openHome();
  assert.equal($('.ga-text').textContent, 'About 1');
});

test('facts have icons, in the strip of Wall of Fame too', async () => {
  library(app(7, 1, { store_tag: [21] }));
  plugin = await start();
  await openHome();
  assert.equal(document.querySelectorAll('.ga-facts svg').length, 3);
  await leaveHome();
  await stop(plugin);
  localStorage.setItem('game-atlas.settings', '{"layout":"wall"}');
  plugin = await start();
  await openHome();
  assert.equal(document.querySelectorAll('.ga-strip .ga-facts svg').length, 3);
});
