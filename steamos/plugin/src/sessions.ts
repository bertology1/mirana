import { Live, onGameLife, playtime } from './steam';

/**
 * #423: how long each game was played, by day, from the day this came. Steam only tells the total, so its counter is read as a game starts
 * and again once it has closed; what it grew by is the session, without the time asleep. Kept on this device alone, and what's played on
 * another isn't in it. Nothing runs during a game.
 */
const KEY = 'game-atlas.sessions';
const KEEP_MS = 60 * 86_400_000;
/** Steam can need a moment to bring its counter up to date. */
const LOOKS_MS = [1_500, 6_000, 20_000, 60_000];
const FIRST_MS = 30_000;

/** Times in ms; `minutes` by Steam's counter. */
interface Session { appid: number; from: number; to: number; minutes: number }
/** A game that has started. `count`: the counter then. `to`: closed, though the counter may still have to follow. */
interface Open { appid: number; from: number; count: number; to?: number }
interface Kept { done: Session[]; open: Open[] }

let kept: Kept | null = null;
/** Goes up with every change. */
export const played = new Live(0);
let last = 'none yet';
/** For a bug report: whether the counter is up to date when a game closes, and leaves out sleep. */
export const sessionsReport = (): string => last;

const number = (...all: unknown[]) => all.every((n) => typeof n === 'number' && Number.isFinite(n));
function all(): Kept {
  if (kept) return kept;
  kept = { done: [], open: [] };
  try {
    const was = JSON.parse(localStorage.getItem(KEY) ?? '{}');
    kept.done = (was?.done ?? []).filter((s: any) => number(s?.appid, s?.from, s?.to, s?.minutes));
    kept.open = (was?.open ?? []).filter((o: any) => number(o?.appid, o?.from, o?.count));
  } catch { /* damaged: from now on, then */ }
  return kept;
}
function save(): void {
  const k = all();
  k.done = k.done.filter((s) => s.to > Date.now() - KEEP_MS);
  try { localStorage.setItem(KEY, JSON.stringify(k)); } catch { /* right for as long as Steam runs */ }
  played.set(played.get() + 1);
}

/** Writes down what the counter has grown by since the game started; again when it grows further. True when it has grown. */
function settle(o: Open, count: number | null): boolean {
  if (o.to === undefined || count === null) return false;
  const clock = Math.ceil((o.to - o.from) / 60_000);
  const minutes = Math.min(count - o.count, clock); // more than there was time for was played elsewhere
  const late = Math.round((Date.now() - o.to) / 1000);
  if (minutes <= 0) { last = `${o.appid}: ${clock} min by the clock, the counter not grown after ${late} s`; return false; }
  const k = all();
  const before = k.done.find((s) => s.appid === o.appid && s.from === o.from);
  if (before && before.minutes >= minutes) return true;
  if (before) before.minutes = minutes; else k.done.push({ appid: o.appid, from: o.from, to: o.to, minutes });
  last = `${o.appid}: ${clock} min by the clock, ${count - o.count} by the counter, seen after ${late} s`;
  save();
  return true;
}
/** For the last time. When it ended may not be known: then the time it was played for, from its start. */
function end(o: Open, count: number | null): void {
  if (o.to === undefined && count !== null) o.to = Math.min(Date.now(), o.from + Math.max(1, count - o.count) * 60_000);
  settle(o, count);
}
const close = (o: Open) => { const k = all(); k.open = k.open.filter((x) => x !== o); save(); };

export function followSessions(running: () => boolean): () => void {
  kept = null;
  let stopped = false;
  const old = new Set(all().open.filter((o) => o.to === undefined)); // from before Steam or this plugin started anew
  const timers = new Set<ReturnType<typeof setTimeout>>();
  const later = (f: () => unknown, ms: number) => { const t = setTimeout(() => { timers.delete(t); void f(); }, ms); timers.add(t); };
  const open = (appid: number) => all().open.find((o) => o.appid === appid);

  const started = async (appid: number, from: number) => {
    const before = open(appid);
    if (before && before.to === undefined && !old.has(before)) return; // told twice, as with a game that has a launcher
    const count = await playtime(appid);
    if (stopped) return;
    if (before) { end(before, count); close(before); }
    if (count === null) return;
    all().open.push({ appid, from, count });
    save();
  };
  const look = async (o: Open, final: boolean) => {
    if (stopped || !all().open.includes(o)) return;
    const grown = settle(o, await playtime(o.appid));
    if (final && grown && all().open.includes(o)) close(o); // not grown yet: looked at again as the game or Steam next starts
  };
  const closed = (appid: number, to: number) => {
    const o = open(appid);
    if (!o || o.to !== undefined) return;
    o.to = to;
    save();
    LOOKS_MS.forEach((ms, i) => later(() => look(o, i === LOOKS_MS.length - 1), ms));
  };

  // One at a time, so a game that closes at once isn't closed before it's written down as started.
  let line: Promise<unknown> = Promise.resolve();
  const unfollow = onGameLife((appid, runs) => {
    const at = Date.now();
    line = line.then(() => (stopped ? undefined : runs ? started(appid, at) : closed(appid, at))).catch((e) => console.error('[Game Atlas] sessions', e));
  });
  // Steam or the device went down with a game open.
  later(async () => {
    for (const o of [...all().open]) {
      if (o.to === undefined && running()) continue; // still on
      const count = await playtime(o.appid);
      if (stopped || count === null) continue;
      end(o, count);
      close(o);
    }
  }, FIRST_MS);
  return () => { stopped = true; unfollow(); timers.forEach(clearTimeout); };
}

export interface Day { minutes: number; letter: string }
/** The last seven days, today last; null when the game wasn't played in them. A session past midnight is shared out by the clock. */
export function week(appid: number, now = Date.now()): Day[] | null {
  const mine = all().done.filter((s) => s.appid === appid);
  if (!mine.length) return null;
  const today = new Date(now);
  const day = (back: number) => new Date(today.getFullYear(), today.getMonth(), today.getDate() - back); // also right when the clocks change
  const days = [6, 5, 4, 3, 2, 1, 0].map((back) => {
    const [from, to] = [day(back).getTime(), day(back - 1).getTime()];
    const minutes = mine.reduce((sum, s) => {
      const share = Math.min(to, s.to) - Math.max(from, s.from);
      return share > 0 ? sum + (s.minutes * share) / Math.max(1, s.to - s.from) : sum;
    }, 0);
    return { minutes: Math.round(minutes), letter: day(back).toLocaleDateString(undefined, { weekday: 'narrow' }) };
  });
  return days.some((d) => d.minutes) ? days : null;
}
