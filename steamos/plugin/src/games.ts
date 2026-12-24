/** What the plugin reads from Steam's record of a game. Every field may be missing after a Steam update. */
export interface SteamGame {
  appid: number;
  display_name: string;
  sort_as?: string;
  app_type?: number;
  gameid?: string;
  installed?: boolean;
  rt_last_time_played?: number;
  rt_last_time_played_or_installed?: number;
  minutes_playtime_forever?: number;
  minutes_playtime_last_two_weeks?: number;
  metacritic_score?: number;
  steam_deck_compat_category?: number;
  store_tag?: number[];
  local_per_client_data?: { installed?: boolean; display_status?: number };
  GetGameID?(): string;
}

const GAME = 1; // EAppType.Game: no demos, tools, soundtracks or non-Steam shortcuts
export const ROW = 20;

export const isGame = (g: SteamGame | null | undefined): g is SteamGame => !!g && g.app_type === GAME && !!g.display_name;
/** Steam leaves `installed` out for a game that isn't, so only true counts. This device's own record goes before the general one. */
const marked = (g: SteamGame): boolean => (g.local_per_client_data ? g.local_per_client_data.installed : g.installed) === true;
let onDisk: ReadonlySet<number> | null = null;
/** Goes by the library folders when no game at all has the mark: Steam then keeps it somewhere else. */
export function goByFolders(all: Iterable<SteamGame>, folders: ReadonlySet<number>): void {
  onDisk = folders.size && ![...all].some(marked) ? folders : null;
}
export const isInstalled = (g: SteamGame): boolean => (onDisk ? onDisk.has(g.appid) : marked(g));
const recent = (g: SteamGame): number => g.rt_last_time_played_or_installed || g.rt_last_time_played || 0;

/** Installed Steam games, the last played or installed first. */
export function recentGames(all: Iterable<SteamGame>, max = ROW): SteamGame[] {
  return [...all].filter((g) => isGame(g) && isInstalled(g)).sort((a, b) => recent(b) - recent(a)).slice(0, max);
}

export function gameId(g: SteamGame): string {
  return g.GetGameID?.() || g.gameid || String(g.appid);
}

/** The game to focus: the one focused last if it's still there, else the first. */
export function focusIndex(games: SteamGame[], appid: number | null): number {
  return Math.max(0, games.findIndex((g) => g.appid === appid));
}

/** "45 min", "9.5 h", "41 h". */
export const hours = (minutes: number): string =>
  (minutes < 60 ? `${minutes} min` : `${(minutes / 60).toFixed(minutes < 600 ? 1 : 0).replace(/\.0$/, '')} h`);

export interface Fact { icon: 'clock' | 'calendar' | 'tag'; text: string }

/** "41 h played", "Last played yesterday"; or that it hasn't been played. */
export function playedParts(g: SteamGame, now = Date.now()): Fact[] {
  const at = (g.rt_last_time_played ?? 0) * 1000;
  const minutes = g.minutes_playtime_forever ?? 0;
  if (!at && !minutes) return [{ icon: 'clock', text: 'Not played yet' }];
  const parts: Fact[] = minutes ? [{ icon: 'clock', text: `${hours(minutes)} played` }] : [];
  if (!at) return parts;
  return [...parts, { icon: 'calendar', text: `Last played ${when(at, now)}` }];
}

/** "today", "yesterday", "12 days ago", "in October", "in October 2024". */
export function when(at: number, now = Date.now()): string {
  const day = (ms: number) => { const d = new Date(ms); return Date.UTC(d.getFullYear(), d.getMonth(), d.getDate()) / 86_400_000; };
  const days = day(now) - day(at);
  if (days < 30) return days <= 0 ? 'today' : days === 1 ? 'yesterday' : `${days} days ago`;
  const date = new Date(at);
  return `in ${date.toLocaleDateString(undefined, { month: 'long', ...(days > 330 ? { year: 'numeric' } : {}) })}`;
}

// Steam's most common tags that say what kind of game it is, rather than how it's played or who made it.
const GENRES = new Set([19, 21, 122, 9, 599, 701, 699, 1664, 1667, 597, 1625, 1743, 1774, 1716, 1662, 3799, 42804, 4231, 1677, 113 /* Free to Play */]);
/** The first of a game's tags that is a genre. */
export const genreTag = (g: SteamGame): number | undefined => g.store_tag?.find((t) => GENRES.has(t) && t !== 113);

/** Steam's short description as plain text. */
export function plain(text: string | null | undefined): string {
  const named: Record<string, string> = { amp: '&', lt: '<', gt: '>', quot: '"', apos: "'", nbsp: ' ' };
  return (text ?? '').replace(/<[^>]*>|\[\/?\w+[^\]]*\]/g, ' ')
    .replace(/&(#\d+|\w+);/g, (all, e: string) => (e[0] === '#' ? String.fromCodePoint(Math.min(+e.slice(1) || 32, 0x10ffff)) : named[e] ?? all))
    .replace(/\s+/g, ' ').trim();
}

// ---- Library (#388) ----

// EDisplayStatus: Updating, UpdatePaused, UpdateQueued, UpdateRequired, UpdateDisabled, UpdateFailed
const UPDATE = new Set([6, 18, 19, 20, 21, 39]);
export const hasUpdate = (g: SteamGame): boolean => isInstalled(g) && UPDATE.has(g.local_per_client_data?.display_status ?? 0);

/** Wall of Fame and Stage Left (#397): every installed game, the played ones first by when, then the rest A to Z. */
export function wallGames(all: Iterable<SteamGame>): SteamGame[] {
  const games = [...all].filter((g) => isGame(g) && isInstalled(g));
  const played = games.filter((g) => g.rt_last_time_played);
  return [...played.sort((a, b) => b.rt_last_time_played! - a.rt_last_time_played!), ...games.filter((g) => !g.rt_last_time_played).sort(byName)];
}

export interface Collection { id: string; name: string; games: SteamGame[] }

const byName = (a: SteamGame, b: SteamGame) => (a.sort_as || a.display_name).localeCompare(b.sort_as || b.display_name, undefined, { numeric: true });

/** What L2 and R2 step through: All, Installed, Updates when there is one, Favourites, then the player's own collections. */
export function categories(all: SteamGame[], favourites: SteamGame[], own: Collection[], removed: ReadonlySet<number>): Collection[] {
  const sorted = (list: SteamGame[]) => list.filter(isGame).sort(byName);
  const games = sorted(all);
  const updates = games.filter(hasUpdate);
  return [
    { id: 'all', name: 'All games', games },
    { id: 'installed', name: 'Installed', games: games.filter((g) => isInstalled(g) || removed.has(g.appid)) },
    ...(updates.length ? [{ id: 'updates', name: 'Updates', games: updates }] : []),
    { id: 'favourites', name: 'Favourites', games: sorted(favourites) },
    ...own.map((c) => ({ ...c, games: sorted(c.games) })).filter((c) => c.games.length),
  ];
}

export type Chip = 'all' | 'new' | 'progress' | 'beaten' | 'verified';
export const CHIPS: [Chip, string][] = [
  ['all', 'All'], ['new', 'Not played'], ['progress', 'In progress'], ['beaten', 'Beaten'], ['verified', 'Deck Verified'],
];

const BEATEN = /^\W*(beaten|completed|finished)\W*$/i;
/**
 * Steam doesn't record that a game was beaten. It counts as beaten when the player put it in a collection of their own called
 * Beaten, Completed or Finished, or earned all its achievements.
 */
export function beatenGames(own: Collection[]): Set<number> {
  return new Set(own.filter((c) => BEATEN.test(c.name)).flatMap((c) => c.games.map((g) => g.appid)));
}

export function matches(chip: Chip, g: SteamGame, beaten: (g: SteamGame) => boolean): boolean {
  const played = (g.minutes_playtime_forever ?? 0) > 0 || (g.rt_last_time_played ?? 0) > 0;
  switch (chip) {
    case 'new': return !played && !beaten(g);
    case 'progress': return played && !beaten(g);
    case 'beaten': return beaten(g);
    case 'verified': return g.steam_deck_compat_category === 3;
    default: return true;
  }
}

/** The rows of the grid to draw: those on screen with some to spare, and always the focused one, so focus is never lost. */
export function rowsToDraw(rows: number, first: number, visible: number, focused: number, spare = 3): number[] {
  const list: number[] = [];
  for (let r = Math.max(0, first - spare); r < Math.min(rows, first + visible + spare); r++) list.push(r);
  for (const r of [focused - 1, focused, focused + 1]) if (r >= 0 && r < rows && !list.includes(r)) list.push(r);
  return list.sort((a, b) => a - b);
}
