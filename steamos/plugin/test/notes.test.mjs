// #442, #443: the release notes, in the panel and as a file.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { afterEach, beforeEach, test } from 'node:test';
import { next, page, parse, problem, stamp } from '../notes.mjs';
import { $, act, app, resetSteam, start, steam, stop } from './steam.mjs';

const { version } = JSON.parse(readFileSync(new URL('../package.json', import.meta.url), 'utf8'));
const OLD = '## 1.0.1 · 2026-01-02\n- Fixed: C\n';
const TEXT = `<!-- how to -->\n\n## Next\n- New: A\n- Inside: B\n\n${OLD}`;
let plugin = null;
beforeEach(() => { localStorage.clear(); localStorage.setItem('game-atlas.update-check', String(Date.now())); steam.noWindows = false; resetSteam([app(1, 1)]); });
afterEach(async () => { await steam.close?.(); steam.close = null; if (plugin) await stop(plugin); plugin = null; });
const row = () => [...document.querySelectorAll('#panel button')].find((b) => /What's new/.test(b.textContent));

test("the row opens the notes, newest first with the installed one marked; the dot is gone after, also after a restart", async () => {
  plugin = await start();
  assert.ok(row().querySelector('.ga-dot'));
  await act(() => row().click());
  const cards = [...document.querySelectorAll('#window .ga-note-card')];
  const kept = parse(readFileSync(new URL('../WHATS-NEW.md', import.meta.url), 'utf8'));
  assert.equal(cards.length, kept.length);
  assert.equal(cards[0].querySelector('h2').textContent, kept[0].version || version);
  assert.deepEqual(cards.map((c) => !!c.querySelector('.ga-note-here')), kept.map((r) => (r.version || version) === version));
  assert.ok(cards.every((c) => c.tabIndex === 0)); // each can be reached
  assert.equal(document.activeElement === cards[0], true);
  assert.equal(/Inside/.test($('#window').textContent), false);
  assert.equal(!!row().querySelector('.ga-dot'), false);
  await stop(plugin); plugin = await start();
  assert.equal(!!row().querySelector('.ga-dot'), false);
  localStorage.setItem('game-atlas.notes-seen', '0.0.1'); // as after an update
  await stop(plugin); plugin = await start();
  assert.ok(row().querySelector('.ga-dot'));
});

test('without windows in this version of Steam the notes open in the panel', async () => {
  steam.noWindows = true;
  const onError = console.error; console.error = () => {};
  plugin = await start();
  await act(() => row().click());
  console.error = onError;
  assert.ok($('#panel .ga-note-card'));
  await act(() => row().click());
  assert.equal($('#panel .ga-note-card'), null);
});

test('a build names what is next, the page leaves out what nobody can see', () => {
  const built = stamp(TEXT, '1.0.2', '2026-01-03');
  assert.deepEqual(parse(built).map((r) => [r.version, r.date, r.lines.length]), [['1.0.2', '2026-01-03', 2], ['1.0.1', '2026-01-02', 1]]);
  assert.equal(page(built, 'About.'), '## 1.0.2 · 2026-01-03\n\n- **New:** A\n\n## 1.0.1 · 2026-01-02\n\n- **Fixed:** C\n\n---\n\nAbout.');
  assert.deepEqual(parse(next(TEXT, '1.0.2', '2026-01-03')).map((r) => [r.version, r.lines.length]), [['', 0], ['1.0.2', 2], ['1.0.1', 1]]);
  assert.throws(() => stamp(OLD, '1.0.2', '2026-01-03'), /no "## Next"/);
  assert.throws(() => parse('## Next\n- Newer: A'), /line 2/);
});

test('code without a new line fails, and so does one under what is already out', () => {
  assert.equal(problem(TEXT, null, true), '');
  assert.equal(problem(TEXT, TEXT, false), '');
  assert.match(problem(TEXT, TEXT, true), /without a new line/);
  assert.match(problem(TEXT.replace('- New: A', '- New: A\n- Fixed: D'), TEXT, true), /already had/);
  const after = next(TEXT, '1.0.2', '2026-01-03');
  assert.match(problem(after, TEXT, true), /without a new line/);
  assert.equal(problem(after.replace('## Next\n', '## Next\n- Inside: E\n'), TEXT, true), '');
});
