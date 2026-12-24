/** What the plugin reads from Steam's record of a game. Every field may be missing after a Steam update. */
export interface SteamGame {
  appid: number;
  display_name: string;
  app_type?: number;
  gameid?: string;
  installed?: boolean;
  rt_last_time_played?: number;
  minutes_playtime_forever?: number;
  local_per_client_data?: { installed?: boolean };
  GetGameID?(): string;
}

const GAME = 1; // EAppType.Game: no demos, tools, soundtracks or non-Steam shortcuts
export const ROW = 20;

/** Installed Steam games that have been played, the latest first. */
export function recentGames(all: Iterable<SteamGame>, max = ROW): SteamGame[] {
  return [...all]
    .filter((g) => !!g && g.app_type === GAME && !!g.display_name && (g.rt_last_time_played ?? 0) > 0)
    .filter((g) => (g.local_per_client_data?.installed ?? g.installed) !== false)
    .sort((a, b) => (b.rt_last_time_played ?? 0) - (a.rt_last_time_played ?? 0))
    .slice(0, max);
}

export function gameId(g: SteamGame): string {
  return g.GetGameID?.() || g.gameid || String(g.appid);
}

/** The tile to focus: the one focused last if it's still there, else the first. */
export function focusIndex(games: SteamGame[], appid: number | null): number {
  return Math.max(0, games.findIndex((g) => g.appid === appid));
}

export function playedLine(g: SteamGame, now = Date.now()): string {
  const minutes = g.minutes_playtime_forever ?? 0;
  const time = minutes < 60 ? `${minutes} min played` : `${(minutes / 60).toFixed(minutes < 600 ? 1 : 0)} h played`;
  const day = (ms: number) => { const d = new Date(ms); return Date.UTC(d.getFullYear(), d.getMonth(), d.getDate()) / 86_400_000; };
  const days = day(now) - day((g.rt_last_time_played ?? 0) * 1000);
  const last = days <= 0 ? 'today' : days === 1 ? 'yesterday' : days < 30 ? `${days} days ago`
    : new Date((g.rt_last_time_played ?? 0) * 1000).toLocaleDateString(undefined, { month: 'short', year: 'numeric' });
  return `${time} · last played ${last}`;
}
