// #443: the release notes, WHATS-NEW.md. The panel (rollup.config.js) and the release pages (the workflow) are both made from it.
//   node notes.mjs next 1.0.41     names what's under "## Next" after the version it came out in, and opens a new one
//   node notes.mjs stamp 1.0.41    the same without a new one: for a build
//   node notes.mjs page            the text of a release page
//   node notes.mjs check <commit>  fails when the code changed since that commit, the last build, without a new line
import { execFileSync } from 'node:child_process';
import { readFileSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

const FILE = fileURLToPath(new URL('WHATS-NEW.md', import.meta.url));
const ABOUT = fileURLToPath(new URL('ABOUT.md', import.meta.url));
/** Inside: for a change nobody can see; it's never shown. */
const KINDS = ['New', 'Better', 'Fixed', 'Inside'];
const CODE = ['src', 'main.py', 'plugin.json'];
const ON_A_PAGE = 10;

/** [{ version, date, lines: [[kind, text]] }], the newest first. The version is empty for what isn't out yet. Throws at what it can't read. */
export function parse(text) {
  const all = [];
  text.replace(/<!--[\s\S]*?-->/g, (c) => c.replace(/[^\n]/g, '')).split(/\r?\n/).forEach((line, i) => {
    if (!line.trim()) return;
    const wrong = (why) => new Error(`WHATS-NEW.md, line ${i + 1}: ${why}`);
    const head = line.match(/^## (?:(Next)|(\d+\.\d+\.\d+) · (\d{4}-\d{2}-\d{2}))$/);
    if (head) {
      if (head[1] && all.length) throw wrong('"## Next" goes first');
      all.push({ version: head[2] ?? '', date: head[3] ?? '', lines: [] });
      return;
    }
    const note = line.match(/^- (\w+): (\S.*)$/);
    if (!note || !KINDS.includes(note[1]) || !all.length) throw wrong(`expected "## Next", "## 1.2.3 · 2026-12-31" or "- ${KINDS.join('|')}: what changed"`);
    all[all.length - 1].lines.push([note[1], note[2]]);
  });
  return all;
}
export const shown = (all) => all.map((r) => ({ ...r, lines: r.lines.filter(([kind]) => kind !== 'Inside') }));

export function stamp(text, version, date) {
  if (!/^\d+\.\d+\.\d+$/.test(version) || !/^\d{4}-\d{2}-\d{2}$/.test(date)) throw new Error(`not a version and a date: ${version} ${date}`);
  if (parse(text)[0]?.version !== '') throw new Error('WHATS-NEW.md has no "## Next"');
  return text.replace(/^## Next$/m, `## ${version} · ${date}`);
}
export const next = (text, version, date) => stamp(text, version, date).replace(/^## /m, '## Next\n\n## ');

/** The notes of the last versions, then what the app is and how to install it. */
export const page = (text, about) => `${shown(parse(text)).slice(0, ON_A_PAGE).map((r) => [`## ${r.version || 'Next'}${r.date && ` · ${r.date}`}`, '',
  ...(r.lines.length ? r.lines.map(([kind, what]) => `- **${kind}:** ${what}`) : ['Nothing you can see.'])].join('\n')).join('\n\n')}\n\n---\n\n${about}`;

/** What's wrong, or empty. `before`: the notes in the last build, null when it had none. */
export function problem(now, before, codeChanged) {
  const lines = (all) => (all[0]?.version === '' ? all[0].lines.map((l) => l.join(': ')) : []);
  const [mine, out] = [lines(parse(now)), before === null ? [] : lines(parse(before))];
  const old = mine.filter((l) => out.includes(l));
  if (codeChanged && !mine.some((l) => !out.includes(l))) return 'The code changed without a new line under "## Next" in WHATS-NEW.md. For a change nobody can see, write "- Inside: …".';
  if (codeChanged && old.length) return `Under "## Next" is what the last build already had ("${old[0]}"). First run: node notes.mjs next <the version of the last build>`;
  return '';
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const [what, arg, date = new Date().toISOString().slice(0, 10)] = process.argv.slice(2);
  const text = readFileSync(FILE, 'utf8');
  const git = (...a) => execFileSync('git', a, { cwd: fileURLToPath(new URL('.', import.meta.url)), encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe'] });
  if (what === 'stamp') writeFileSync(FILE, stamp(text, arg, date));
  else if (what === 'next') writeFileSync(FILE, next(text, arg, date));
  else if (what === 'page') process.stdout.write(page(text, readFileSync(ABOUT, 'utf8')));
  else if (what === 'check') {
    const changed = git('diff', '--name-only', arg, '--', ...CODE).trim() !== '';
    let before = null;
    // The file was another one until 1.0.40: then there's nothing to compare with.
    try { const t = git('show', `${arg}:./WHATS-NEW.md`); parse(t); before = t; } catch { /* a first time */ }
    const wrong = problem(text, before, changed);
    if (wrong) { console.error(`::error::${wrong}`); process.exit(1); }
    console.log(changed ? 'The code changed, and the notes say so.' : 'The code is as in the last build.');
  } else throw new Error('stamp, next, page or check');
}
