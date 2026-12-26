// #431: Home, Library and For You as one screen, and what stays of it.
import assert from 'node:assert/strict';
import { afterEach, beforeEach, test } from 'node:test';
import { $, act, again, app, awayAndBack, calls, leaveHome, openHome, openLibrary, resetSteam, show, start, steam, stop, tiles, wait, diagnostics } from './steam.mjs';

let plugin = null;
const onError = console.error;
beforeEach(() => {
  localStorage.clear();
  localStorage.setItem('game-atlas.update-check', String(Date.now()));
  Object.assign(steam, { folders: [], earned: {}, menu: null, noHistory: false });
  console.error = () => {};
});
afterEach(async () => { if (plugin) await stop(plugin); plugin = null; console.error = onError; });
const many = (n) => Array.from({ length: n }, (_, i) => app(i + 1, i + 1));
const press = (b) => act(() => $('.ga-frame').press({ detail: { button: b }, stopPropagation() {} }));
const L1 = 5, R1 = 6;
const view = () => ['home', 'lib', 'foryou'].filter((v) => $(`.ga-content > .ga-moves > .ga-${v}`)).join();
const focused = () => document.activeElement.getAttribute('aria-label') ?? document.activeElement.textContent;
const begin = async (n = 5) => { resetSteam(many(n)); plugin = await start(); };

test('the sidebar, status and backdrop are the same ones after every switch, and Steam stays on its page', async () => {
  const Real = window.Image;
  window.Image = class { set src(u) { this.url = u; setTimeout(() => this.onload?.()); } get src() { return this.url; } };
  try {
    await begin();
    await openHome();
    await wait(30);
    const stays = ['.ga-root', '.ga-rail', '.ga-status', '.ga-back'].map((q) => [q, $(q)]);
    assert.ok(stays.every(([, el]) => el));
    const seen = [];
    for (const b of [R1, R1, R1, L1, L1, L1]) { await press(b); seen.push(view()); assert.ok(stays.every(([q, el]) => $(q) === el)); }
    assert.deepEqual(seen, ['lib', 'foryou', 'foryou', 'lib', 'home', 'home']);
    assert.deepEqual(calls, []);
    assert.equal($('.ga-item.ga-now').getAttribute('aria-label'), 'Home');
  } finally { window.Image = Real; }
});

test('each view keeps its selected game, and takes the focus', async () => {
  await begin();
  await openHome();
  await act(() => tiles()[2].focus());
  const home = focused();
  await press(R1);
  await act(() => tiles()[3].focus());
  const library = focused();
  await show('Home');
  assert.equal(focused(), home);
  await press(R1);
  assert.equal(focused(), library);
});

test("B from a game's page finds the same view and game; Steam's own buttons open the view they're named after", async () => {
  await begin();
  await openHome();
  await press(R1);
  await act(() => tiles()[3].focus());
  const was = focused();
  await awayAndBack();
  assert.deepEqual([view(), focused()], ['lib', was]);
  await again('/library/home'); // Steam's Home button, while on its Home page
  assert.equal(view(), 'home');
  await press(R1);
  await openHome(); // the same from elsewhere
  assert.equal(view(), 'home');
  await openLibrary();
  assert.equal(view(), 'lib');
  await act(() => $('.ga-lib').back());
  assert.equal(view(), 'home');
  assert.equal(typeof $('.ga-frame').back, 'function'); // B on Home goes no further there
  await again('/library');
  assert.equal(view(), 'lib');
  await openHome();
  assert.equal($('.ga-frame').back, undefined); // Steam's own way on its Home page
});

test("without Steam's history the page's last view comes back", async () => {
  steam.noHistory = true;
  await begin();
  await openHome();
  await press(R1);
  await awayAndBack();
  assert.equal(view(), 'lib');
  await act(() => [...document.querySelectorAll('#panel button')].find((b) => /Bitcount/.test(b.textContent)).click()); // draws the panel anew
  assert.match(diagnostics(), /views: by page/);
});

test("an error in the Library, shown on Steam's Home page, opens Steam's Library; going back finds Home", async () => {
  await begin();
  await openHome();
  localStorage.setItem('game-atlas.fail.Library', '1');
  await press(R1);
  assert.deepEqual(calls, [['page', '/library']]);
  await openLibrary();
  assert.ok($('#steam-screen'));
  await openHome();
  assert.equal(view(), 'home');
});

test('a second press does not wait for the first swipe', async () => {
  const running = [];
  window.HTMLElement.prototype.animate = function () { const a = { play() {}, pause() {}, cancel() { a.off = true; } }; running.push(a); return a; };
  window.requestAnimationFrame = (f) => setTimeout(f, 8);
  window.cancelAnimationFrame = clearTimeout;
  try {
    await begin();
    await openHome();
    await press(R1);
    const first = running.length;
    await press(R1);
    assert.equal(view(), 'foryou');
    assert.ok(first > 0 && running.slice(0, first).every((a) => a.off));
    assert.ok($('.ga-leaving .ga-lib') && !$('.ga-leaving .ga-home'));
  } finally { await leaveHome(); delete window.HTMLElement.prototype.animate; delete window.requestAnimationFrame; delete window.cancelAnimationFrame; }
});
