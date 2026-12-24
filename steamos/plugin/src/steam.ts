import { routerHook } from '@decky/api';
import { ButtonItem, Focusable, Navigation, PanelSection, PanelSectionRow, ToggleField } from '@decky/ui';
import { beatenGames, categories, gameId, genreTag, plain, recentGames, type Collection, type SteamGame } from './games';

/** Steam's own objects. Read when needed: they can be missing, or change with a Steam update. */
const steam = () => window as any;

/** #386: the parts of Steam our Home can't do without. Empty when all are there. */
export function missingParts(): string[] {
  const w = steam();
  const parts: [string, unknown][] = [
    ['controller focus', Focusable],
    ['page routes', routerHook?.addPatch],
    ['page navigation', Navigation?.Navigate],
    ['starting games', w.SteamClient?.Apps?.RunGame],
    ['the game list', w.collectionStore && w.appStore],
  ];
  return parts.filter(([, part]) => !part).map(([name]) => name);
}

/** The panel can be drawn with Steam's controls; without them it's plain text. */
export const panelReady = () => !!PanelSection && !!PanelSectionRow && !!ToggleField && !!ButtonItem;

const tryIt = <T,>(f: () => T, otherwise: T): T => { try { return f() ?? otherwise; } catch { return otherwise; } };

/** A value that others can follow, for useSyncExternalStore. */
export class Live<T> {
  private listeners = new Set<() => void>();
  constructor(private value: T) {}
  get = (): T => this.value;
  set(value: T): void { if (value === this.value) return; this.value = value; this.listeners.forEach((l) => l()); }
  subscribe = (l: () => void): (() => void) => { this.listeners.add(l); return () => { this.listeners.delete(l); }; };
}

/** A game is running: nothing of ours moves then. */
export const gameRunning = new Live(false);
/** Plugged in, or no battery. Unknown counts as on battery. */
export const pluggedIn = new Live(false);
/** Games on a library folder that isn't there now, such as a removed SD card. */
export const removedGames = new Live<ReadonlySet<number>>(new Set());
/** Button names as printed on this device. */
export const buttons = new Live({ l2: 'LT', r2: 'RT' });

/** Follows what Steam says about games, power and storage. Returns how to stop. */
export function followSteam(): () => void {
  const c = steam().SteamClient;
  const hooks: any[] = [];
  const follow = (f: () => any) => { try { hooks.push(f()); } catch { /* that part stays as it is */ } };
  const running = new Set<number>();
  gameRunning.set(tryIt(() => !!steam().SteamUIStore?.IsAnyAppRunning?.(), false));
  follow(() => c?.GameSessions?.RegisterForAppLifetimeNotifications?.((e: any) => {
    if (e?.bRunning) running.add(e.unAppID); else running.delete(e?.unAppID);
    gameRunning.set(running.size > 0);
  }));
  follow(() => c?.System?.RegisterForBatteryStateChanges?.((b: any) => pluggedIn.set(b?.bHasBattery === false || b?.eACState === 2 || b?.eACState === 3)));
  const folders = () => {
    c?.InstallFolder?.GetInstallFolders?.()?.then((all: any[]) => {
      removedGames.set(new Set((all ?? []).filter((f) => f?.bIsMounted === false).flatMap((f) => (f.vecApps ?? []).map((a: any) => a.nAppID))));
    })?.catch?.(() => {});
  };
  follow(() => c?.InstallFolder?.RegisterForInstallFolderChanges?.(folders));
  tryIt(folders, undefined);
  // The Steam Deck's processors are made for it alone: 0405 (LCD) and 0932 (OLED).
  tryIt(() => c?.System?.GetSystemInfo?.()?.then((i: any) => {
    if (/Custom APU 0(405|932)/i.test(i?.sCPUName ?? '')) buttons.set({ l2: 'L2', r2: 'R2' });
  })?.catch?.(() => {}), undefined);
  return () => hooks.forEach((h) => { try { h?.unregister?.(); } catch { /* already gone */ } });
}

/** The games the player hasn't hidden. */
function visibleGames(): SteamGame[] {
  const w = steam();
  const visible = w.collectionStore?.allGamesCollection?.visibleApps;
  return visible?.length ? [...visible]
    : (w.appStore?.allApps ?? []).filter((g: SteamGame) => !w.collectionStore?.BIsHidden?.(g.appid));
}

/** The row on Home; empty while Steam is still loading its library, or with no games. */
export function loadGames(): SteamGame[] {
  const gone = removedGames.get();
  return recentGames(visibleGames().filter((g) => !gone.has(g?.appid)));
}

/** Steam has loaded its list, so "no games" really means none. */
export const libraryLoaded = (): boolean => !!steam().appStore?.allApps?.length || steam().appStore?.m_bIsInitialized === true;

export interface Library { categories: Collection[]; isBeaten: (g: SteamGame) => boolean }

/** #388: everything the Library shows. */
export function loadLibrary(removed: ReadonlySet<number>): Library {
  const store = steam().collectionStore;
  const all = visibleGames();
  const own: Collection[] = tryIt(() => [...store.userCollections]
    .filter((c: any) => c?.id !== 'favorite' && c?.id !== 'hidden')
    .map((c: any) => ({ id: `own:${c.id}`, name: String(c.displayName ?? ''), games: [...(c.visibleApps ?? [])] })), []);
  const favourites = tryIt(() => [...store.GetCollection('favorite').visibleApps], [] as SteamGame[]);
  const beaten = beatenGames(own);
  const progress = steam().appAchievementProgressCache;
  const allEarned = (id: number) => tryIt(() => {
    const p = progress.GetAchievementProgress(id);
    return (typeof p === 'number' ? p : p?.all_unlocked ? 100 : p?.percentage ?? 0) >= 100;
  }, false);
  return { categories: categories(all, favourites, own, removed), isBeaten: (g) => beaten.has(g.appid) || allEarned(g.appid) };
}

const local = (u: string) => (/^[a-z]+:/i.test(u) ? u : `https://steamloopback.host/${u.replace(/^\//, '')}`);
function addresses(asks: (() => any)[]): string[] {
  const urls = asks.flatMap((f) => tryIt(() => { const r = f(); return Array.isArray(r) ? r : [r]; }, [] as any[]));
  return [...new Set(urls.filter((u): u is string => typeof u === 'string' && !!u))].map(local);
}

/** Poster addresses to try in order: the player's own art, Steam's, then the usual place for it. */
export function posters(g: SteamGame): string[] {
  const s = steam().appStore;
  return addresses([
    () => s.GetCustomVerticalCapsuleURLs?.(g),
    () => s.GetVerticalCapsuleURLForApp?.(g),
    () => s.GetCachedVerticalCapsuleURL?.(g),
    () => s.GetPregeneratedVerticalCapsuleForApp?.(g),
    () => `/assets/${g.appid}/library_600x900.jpg`,
  ]);
}

/** Wide pictures for behind Home, from this device only: Steam's last address is on the web. */
export function heroes(g: SteamGame): string[] {
  return addresses([
    () => (steam().appDetailsStore?.GetHeroImages?.(g)?.rgHeroImages ?? []).slice(0, 4),
    () => steam().appStore?.GetCustomHeroImageURLs?.(g),
    () => `/assets/${g.appid}/library_hero.jpg`,
  ]);
}

export function genre(g: SteamGame): string {
  const tag = genreTag(g);
  return tag ? tryIt(() => String(steam().appStore.GetLocalizationForStoreTag(tag) ?? ''), '') : '';
}

/** Steam's short description, asking Steam for it when it isn't there yet. */
export async function description(appid: number): Promise<string> {
  const s = steam().appDetailsStore;
  const now = () => tryIt(() => plain(s.GetDescriptions(appid)?.strSnippet), '');
  if (now()) return now();
  try { await s?.RequestDescriptionsData?.(appid); } catch { /* without it */ }
  return now();
}

/** Calls back shortly after a game closes, once Steam has written down the session. Returns how to stop. */
export function onGameClosed(callback: () => void): () => void {
  let timer: ReturnType<typeof setTimeout> | undefined;
  let hook: any;
  try {
    hook = steam().SteamClient?.GameSessions?.RegisterForAppLifetimeNotifications?.((e: any) => {
      if (e?.bRunning !== false) return;
      clearTimeout(timer);
      timer = setTimeout(callback, 1500);
    });
  } catch { /* the order is right again the next time Home opens */ }
  return () => { clearTimeout(timer); try { hook?.unregister?.(); } catch { /* already gone */ } };
}

let lastStart = 0;

/** A: Steam starts the game, as from its own library (Proton, cloud saves and controller layout included). */
export function play(g: SteamGame): void {
  if (Date.now() - lastStart < 1500) return; // one press can arrive as both a button and a click
  lastStart = Date.now();
  try {
    steam().SteamClient.Apps.RunGame(gameId(g), '', -1, 100); // 100: from the library's game page
  } catch (e) {
    console.error('[Game Atlas] RunGame', e);
    openGamePage(g); // Steam's own Play button is there
  }
}

/** X: Steam's page for the game. */
export function openGamePage(g: SteamGame): void {
  Navigation.Navigate(`/library/app/${g.appid}`);
}

/** The page Steam is on is the Library itself, not one under it such as a game's page. Unknown counts as the Library. */
export const onLibraryPage = (): boolean => tryIt(() => {
  const path = steam().SteamUIStore.WindowStore.GamepadUIMainWindowInstance.m_locationPathname;
  return typeof path !== 'string' || /^\/library(\/tab(\/.*)?)?\/?$/.test(path);
}, true);

export const openHome = (): void => Navigation.Navigate('/library/home');
export const openLibrary = (): void => Navigation.Navigate('/library');
