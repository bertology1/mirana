import { call } from '@decky/api';
import { Kept } from './kept';
import { onGameLife, runningGame } from './steam';

/** What main.py tells. Null: the device doesn't report it. */
export interface Space { free: number; total: number }
export interface Device {
  /** Those with enough recorded, heaviest first; watts of the whole device. */
  games: { appid: number; watts: number }[];
  /** Watt-hours; `health` is a share, 1 as new. */
  battery: { full: number | null; design: number | null; health: number | null; cycles: number | null } | null;
  internal: Space | null;
  sd: Space | null;
  report: string;
}

/** #432: what it told last, to show at once. */
const kept = new Kept<Device>('game-atlas.device', (v) => Array.isArray(v?.games));
export const keptDevice = (): Device | null => kept.get()?.value ?? null;
let report = 'not asked';
export const deviceReport = (): string => report;

/** Null when our Python part doesn't answer. */
export async function askDevice(): Promise<Device | null> {
  try {
    const told = await call<[], Device>('device');
    if (!Array.isArray(told?.games)) throw new Error('no answer');
    report = told.report;
    kept.set(told);
    return told;
  } catch (e: any) {
    report = `failed: ${e?.message ?? e}`;
    return null;
  }
}

/** Tells main.py which game runs, so it takes readings during one and never else. Returns how to stop. */
export function followPlaying(): () => void {
  const now = runningGame();
  const running = now ? [now] : [];
  let timer: ReturnType<typeof setTimeout>;
  const tell = (again = true) => {
    clearTimeout(timer);
    void Promise.resolve().then(() => call<[number], void>('playing', running[running.length - 1] ?? 0))
      .catch(() => { if (again) timer = setTimeout(() => tell(false), 10_000); }); // it may still be starting
  };
  tell();
  const unfollow = onGameLife((appid, runs) => {
    const at = running.indexOf(appid);
    if (at >= 0) running.splice(at, 1);
    if (runs) running.push(appid);
    tell();
  });
  return () => { clearTimeout(timer); unfollow(); };
}

/** "24 W", "about 3.1 h", "212 GB", "1 TB". */
export const watts = (w: number): string => `${Math.round(w)} W`;
export const lasts = (full: number, w: number): string => { const h = full / w; return `about ${h < 10 ? +h.toFixed(1) : Math.round(h)} h`; };
export const size = (bytes: number): string => {
  const gb = bytes / 1e9;
  return gb < 999.5 ? `${gb < 10 ? +gb.toFixed(1) : Math.round(gb)} GB` : `${+(gb / 1000).toFixed(1)} TB`;
};
