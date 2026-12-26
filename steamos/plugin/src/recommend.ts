import type { SteamGame } from './games';
import type { NotForMe } from './settings';

/**
 * #390: For You's rules, those of the Windows app (GameAtlas.Core/ForYou/Recommender.cs), on what Steam knows: store tags, play time and
 * when. Everything is worked out here; nothing about play leaves the device.
 * - Only games played for 2 hours or more, beaten or marked as a favourite shape the suggestions. Merely installed ones never do.
 * - Suggested are games that haven't been played. "Not for me" hides a game and counts against games like it.
 * - With fewer than 3 games to go by there are no suggestions.
 */
export const MIN_QUALIFYING = 3;
const HALF_LIFE_DAYS = 180;

export interface Played {
  games: SteamGame[];
  isBeaten(g: SteamGame): boolean;
  favourites: ReadonlySet<number>;
  canPlay(g: SteamGame): boolean;
  hidden: NotForMe[];
}
export interface Suggestion { game: SteamGame; like: SteamGame; shared: number[] }

// Tags that say nothing about taste: Singleplayer, Multiplayer, Great Soundtrack, Atmospheric, 2D, 3D, Controller, Early Access, Free to Play
const GENERIC = new Set([4182, 3859, 1756, 4166, 3871, 4191, 7481, 493, 113]);
const tags = (list: number[] | undefined): number[] => [...new Set(list ?? [])].filter((t) => !GENERIC.has(t));

export const isPlayed = (g: SteamGame): boolean => (g.minutes_playtime_forever ?? 0) > 0 || (g.rt_last_time_played ?? 0) > 0;

export const qualifying = (p: Played): SteamGame[] =>
  p.games.filter((g) => (g.minutes_playtime_forever ?? 0) >= 120 || p.favourites.has(g.appid) || p.isBeaten(g));

/** How much a game says about the player's taste: hours (capped), beaten, favourite, and how recently. */
export function weight(g: SteamGame, p: Played, now: number): number {
  let w = 1 + Math.log(1 + Math.min((g.minutes_playtime_forever ?? 0) / 60, 60));
  if (p.isBeaten(g)) w += 1.5;
  if (p.favourites.has(g.appid)) w += 2;
  if (!g.rt_last_time_played) return w * 0.5;
  const age = Math.max(0, now / 1000 - g.rt_last_time_played) / 86_400;
  return w * (0.35 + 0.65 * 0.5 ** (age / HALF_LIFE_DAYS));
}

/** How well a game's tags fit what was played; the same measure as below. */
export function taste(p: Played, now: number): (list: number[]) => number {
  const likes = new Map<number, number>();
  qualifying(p).forEach((g) => { const w = weight(g, p, now); tags(g.store_tag).forEach((t) => likes.set(t, (likes.get(t) ?? 0) + w)); });
  p.hidden.forEach((h) => tags(h.tags).forEach((t) => likes.set(t, (likes.get(t) ?? 0) - 1.2)));
  const total = Math.max(1, ...likes.values());
  return (list) => tags(list).reduce((s, t) => s + (likes.get(t) ?? 0) / total, 0);
}

export function suggest(p: Played, now: number, max: number): Suggestion[] {
  const basis = qualifying(p);
  if (basis.length < MIN_QUALIFYING) return [];
  const weights = new Map(basis.map((g) => [g, weight(g, p, now)]));
  const taste = new Map<number, number>();
  const against = new Map<number, number>();
  const add = (to: Map<number, number>, list: number[], w: number) => list.forEach((t) => to.set(t, (to.get(t) ?? 0) + w));
  basis.forEach((g) => add(taste, tags(g.store_tag), weights.get(g)!));
  p.hidden.forEach((h) => add(against, tags(h.tags), 1.2));
  const total = Math.max(1, ...taste.values());

  const hidden = new Set(p.hidden.map((h) => h.appid));
  const shapes = new Set(basis);
  const found: (Suggestion & { score: number })[] = [];
  for (const g of p.games) {
    if (shapes.has(g) || hidden.has(g.appid) || isPlayed(g) || !p.canPlay(g)) continue;
    const own = tags(g.store_tag);
    let score = own.reduce((s, t) => s + ((taste.get(t) ?? 0) - (against.get(t) ?? 0)) / total, 0);
    if (g.metacritic_score) score += (g.metacritic_score - 70) / 100;
    if (score <= 0.5) continue;
    const both = (other: SteamGame) => own.filter((t) => other.store_tag?.includes(t));
    const like = basis.reduce((best, x) => (both(x).length * weights.get(x)! > both(best).length * weights.get(best)! ? x : best));
    const shared = both(like).sort((a, b) => taste.get(b)! - taste.get(a)!).slice(0, 3);
    if (shared.length) found.push({ game: g, like, shared, score });
  }
  // Best first, without the same game to go by over and over while there's enough else.
  const picked: Suggestion[] = [];
  const used = new Map<SteamGame, number>();
  for (const s of found.sort((a, b) => b.score - a.score)) {
    const times = used.get(s.like) ?? 0;
    if (times >= 2 && found.length > max * 2) continue;
    used.set(s.like, times + 1);
    picked.push(s);
    if (picked.length === max) break;
  }
  return picked;
}

/** #438: the player's own games without any time played, the one bought last first. */
export function notPlayedYet(p: Played, own: SteamGame[], max = 20): SteamGame[] {
  const hidden = new Set(p.hidden.map((h) => h.appid));
  return own.filter((g) => !isPlayed(g) && !hidden.has(g.appid) && !p.isBeaten(g))
    .sort((a, b) => (b.rt_purchased_time ?? 0) - (a.rt_purchased_time ?? 0) || b.appid - a.appid).slice(0, max);
}

/** #421: games to install, at most this many: For You's choice, then others that haven't been played, the best reviewed first. */
export function toInstall(p: Omit<Played, 'canPlay'>, owned: SteamGame[], max: number, now = Date.now()): SteamGame[] {
  if (max <= 0) return [];
  const here = new Set(owned);
  const hidden = new Set(p.hidden.map((h) => h.appid));
  const best = suggest({ ...p, canPlay: (g) => here.has(g) }, now, max).map((s) => s.game);
  const rest = owned.filter((g) => !isPlayed(g) && !hidden.has(g.appid) && !p.isBeaten(g) && !best.includes(g))
    .sort((a, b) => (b.metacritic_score ?? 0) - (a.metacritic_score ?? 0) || a.appid - b.appid);
  return [...best, ...rest].slice(0, max);
}

/** A game to go back to: played for an hour or more, not beaten, and left alone for two weeks. The last one played of those. */
export function pickUpAgain(p: Played, now = Date.now()): SteamGame | null {
  const before = now / 1000 - 14 * 86_400;
  return p.games
    .filter((g) => (g.minutes_playtime_forever ?? 0) >= 60 && g.rt_last_time_played && g.rt_last_time_played < before && !p.isBeaten(g) && p.canPlay(g))
    .sort((a, b) => b.rt_last_time_played! - a.rt_last_time_played!)[0] ?? null;
}

/** The most played games of the last two weeks, at most two. */
export const mostPlayed = (games: SteamGame[]): SteamGame[] =>
  games.filter((g) => (g.minutes_playtime_last_two_weeks ?? 0) > 0)
    .sort((a, b) => b.minutes_playtime_last_two_weeks! - a.minutes_playtime_last_two_weeks!).slice(0, 2);
