import type { SteamGame } from './games';
import { askDescription, gameRunning, installedGames, installedApps, logos, removedGames } from './steam';

/**
 * Descriptions and logos of the installed games, kept on the device: Home shows them at once, also after a restart and offline.
 * They're gathered in the background, one game at a time and never while a game runs, and go when the game is uninstalled.
 */
const KEY = 'game-atlas.descriptions';
const OLD = 7 * 86_400_000; // a description is asked again after a week: it can change, and so can Steam's language
const FIRST = 8_000; // Steam has enough to do as it starts
const GAP = 150;
const LOGOS = 'game-atlas-logos';
const logoKey = (appid: number) => `https://steamloopback.host/game-atlas/logo/${appid}`;

interface Kept { text: string; at: number }
let texts: Record<string, Kept> | null = null;
/** Addresses of the kept logos, in memory from the start so there's nothing to wait for. */
const pictures = new Map<number, { url: string; size: number }>();

function all(): Record<string, Kept> {
  if (!texts) {
    texts = {};
    try {
      for (const [id, k] of Object.entries<any>(JSON.parse(localStorage.getItem(KEY) ?? '{}') ?? {})) {
        if (typeof k?.text === 'string' && typeof k.at === 'number') texts[id] = { text: k.text, at: k.at };
      }
    } catch { /* damaged: gathered again */ }
  }
  return texts;
}
const save = () => { try { localStorage.setItem(KEY, JSON.stringify(all())); } catch { /* right for this session */ } };

export const keptDescription = (appid: number): string => all()[appid]?.text ?? '';

/** From what's kept, else from Steam; an installed game's is then kept. */
export async function description(g: SteamGame): Promise<string> {
  const kept = all()[g.appid];
  if (kept && (Date.now() - kept.at < OLD || gameRunning.get())) return kept.text;
  const text = await askDescription(g.appid);
  if (!text) return kept?.text ?? ''; // offline
  all()[g.appid] = { text, at: Date.now() };
  save();
  return text;
}

/** The game's logo: the kept one, then the places Steam has it. */
export function logoAddresses(g: SteamGame): string[] {
  const kept = pictures.get(g.appid);
  return kept ? [kept.url, ...logos(g)] : logos(g);
}

export const logosSize = (): number => [...pictures.values()].reduce((n, p) => n + p.size, 0);
function hold(appid: number, blob: Blob): void {
  const before = pictures.get(appid);
  pictures.set(appid, { url: URL.createObjectURL(blob), size: blob.size });
  if (before) URL.revokeObjectURL(before.url);
}

/** Looks whether the logo is still the kept one: the player can choose another. True when what was kept has been replaced. */
export async function refreshLogo(g: SteamGame): Promise<boolean> {
  if (typeof caches === 'undefined' || gameRunning.get()) return false;
  for (const url of logos(g)) {
    try {
      const answer = await fetch(url);
      if (!answer.ok || /^text\//.test(answer.headers.get('content-type') ?? '')) continue;
      const blob = await answer.blob();
      if (!blob.size) continue;
      const before = pictures.get(g.appid);
      if (before?.size === blob.size) return false;
      await (await caches.open(LOGOS)).put(logoKey(g.appid), new Response(blob));
      hold(g.appid, blob);
      return !!before;
    } catch { /* the next address */ }
  }
  return false;
}

async function readLogos(): Promise<void> {
  try {
    const cache = await caches.open(LOGOS);
    for (const request of await cache.keys()) {
      const appid = Number(request.url.split('/').pop());
      const blob = await (await cache.match(request))?.blob();
      if (blob?.size && !pictures.has(appid)) hold(appid, blob);
    }
  } catch { /* from Steam, as they're needed */ }
}

async function forget(games: SteamGame[]): Promise<void> {
  const here = new Set([...games.map((g) => g.appid), ...removedGames.get()]);
  const gone = Object.keys(all()).filter((id) => !here.has(+id));
  gone.forEach((id) => { delete all()[id]; });
  if (gone.length) save();
  for (const [appid, p] of [...pictures]) {
    if (here.has(appid)) continue;
    pictures.delete(appid);
    URL.revokeObjectURL(p.url);
    try { await (await caches.open(LOGOS)).delete(logoKey(appid)); } catch { /* next time */ }
  }
}

/** Keeps it all up to date while Steam runs. Returns how to stop. */
export function keepDetails(isOn: () => boolean, first = FIRST): () => void {
  let stopped = false;
  let round = 0;
  let timer: ReturnType<typeof setTimeout>;
  const pause = (ms: number) => new Promise((r) => setTimeout(r, ms));
  const reading = readLogos();
  const gather = async () => {
    const mine = ++round;
    const over = () => stopped || mine !== round;
    await reading;
    const games = isOn() ? installedGames() : [];
    if (!games.length) return; // off, or Steam's list isn't there: nothing is thrown away
    await forget(games);
    for (const g of games) {
      while (!over() && gameRunning.get()) await pause(5_000);
      if (over()) return;
      await description(g);
      await refreshLogo(g);
      await pause(GAP);
    }
  };
  const soon = (ms: number) => { clearTimeout(timer); timer = setTimeout(() => void gather().catch((e) => console.error('[Game Atlas] details', e)), ms); };
  soon(first);
  const unfollow = installedApps.subscribe(() => soon(first)); // installed or uninstalled
  return () => {
    stopped = true;
    clearTimeout(timer);
    unfollow();
    pictures.forEach((p) => URL.revokeObjectURL(p.url));
    pictures.clear();
  };
}
