import { routerHook } from '@decky/api';
import { ButtonItem, findModuleExport, Focusable, Menu, MenuItem, Navigation, PanelSection, PanelSectionRow, showContextMenu, ToggleField } from '@decky/ui';
import { createElement } from 'react';
import { KeptByGame } from './kept';
import { beatenGames, categories, gameId, genreTag, goByFolders, isGame, isInstalled, plain, recentGames, wallGames, type Collection, type SteamGame } from './games';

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
/** Null without a battery, and until Steam has told. `level` is 0 to 1. */
export const battery = new Live<{ level: number; charging: boolean } | null>(null);
/** `bars`: 0 to 3. Steam's own word where it gives one, else what the browser knows. */
export const network = new Live({ online: true, wired: false, bars: 3 });
/** Steam's 24-hour clock setting. Off means: as is usual for the language. */
export const hours24 = new Live(false);
export function clockText(at: Date, full: boolean): string {
  const how: Intl.DateTimeFormatOptions = { hour: 'numeric', minute: '2-digit', ...(full ? { hourCycle: 'h23' } : {}) };
  const language = tryIt(() => steam().LocalizationManager.GetPreferredLocales()[0], undefined as string | undefined);
  try { return new Intl.DateTimeFormat(language, how).format(at); } catch { return new Intl.DateTimeFormat(undefined, how).format(at); }
}
/** Games on a library folder that isn't there now, such as a removed SD card. */
export const removedGames = new Live<ReadonlySet<number>>(new Set());
/** Every game in the library folders. Changes when one is installed or uninstalled. */
export const installedApps = new Live<ReadonlySet<number>>(new Set());
/** Button names as printed on this device. */
export const buttons = new Live({ l1: 'LB', r1: 'RB', l2: 'LT', r2: 'RT' });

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
  told = nothingTold();
  loading.set(null);
  follow(() => c?.Downloads?.RegisterForDownloadItems?.((...args: any[]) => {
    const list = args.map(unpack).find(Array.isArray) ?? null;
    const odd = list?.find((i: any) => i && typeof i.queue_index !== 'number');
    told.shape = !list ? `not a list: ${args.map((a) => a?.constructor?.name ?? String(a)).join(', ')}` : `${list.length} told${odd ? ` with ${Object.keys(odd).slice(0, 12).join(' ')}` : ''}`;
    told.list = list;
    lookAtDownloads();
  }));
  follow(() => c?.Downloads?.RegisterForDownloadOverview?.((o: any) => {
    const idle = !o?.update_appid || o.update_state === 0 || /^(None|Stopping)$/.test(String(o.update_state));
    lookAtLoading(idle ? null : o);
    const now = idle ? 'none' : `${o.update_appid} ${o.update_state}${o.paused ? ' paused' : ''}`;
    if (now === told.now) return; // told many times a second
    Object.assign(told, { now, current: idle ? 0 : Number(o.update_appid), paused: !!o?.paused });
    lookAtDownloads();
  }));
  follow(() => c?.System?.RegisterForBatteryStateChanges?.((b: any) => {
    const onPower = b?.eACState === 2 || b?.eACState === 3;
    pluggedIn.set(b?.bHasBattery === false || onPower);
    battery.set(b?.bHasBattery === false || typeof b?.flLevel !== 'number' ? null : { level: b.flLevel, charging: onPower });
  }));
  hooks.push(followNetwork(c?.System?.Network, follow));
  tryIt(() => c?.FriendSettings?.RegisterForSettingsChanges?.((s: any) => {
    const on = tryIt(() => (typeof s === 'string' ? JSON.parse(s) : s).b24HourClock, undefined);
    if (on !== undefined) hours24.set(on === true || Number(on) === 1);
  }), undefined);
  const folders = () => {
    c?.InstallFolder?.GetInstallFolders?.()?.then((all: any[]) => {
      const apps = (list: any[]) => new Set<number>(list.flatMap((f) => (f?.vecApps ?? []).map((a: any) => a.nAppID)));
      const set = (live: Live<ReadonlySet<number>>, now: Set<number>) => { // told often during a download: only a change counts
        if (now.size !== live.get().size || [...now].some((id) => !live.get().has(id))) live.set(now);
      };
      set(removedGames, apps((all ?? []).filter((f) => f?.bIsMounted === false)));
      set(installedApps, apps(all ?? []));
    })?.catch?.(() => {});
  };
  follow(() => c?.InstallFolder?.RegisterForInstallFolderChanges?.(folders));
  tryIt(folders, undefined);
  // The Steam Deck's processors are made for it alone: 0405 (LCD) and 0932 (OLED).
  tryIt(() => c?.System?.GetSystemInfo?.()?.then((i: any) => {
    if (/Custom APU 0(405|932)/i.test(i?.sCPUName ?? '')) buttons.set({ l1: 'L1', r1: 'R1', l2: 'L2', r2: 'R2' });
  })?.catch?.(() => {}), undefined);
  return () => hooks.forEach((h) => { try { h?.unregister?.(); } catch { /* already gone */ } });
}

function followNetwork(net: any, follow: (f: () => any) => void): { unregister(): void } {
  let test = 0; // EConnectivityTestResult: 1 is connected, 0 not known
  let devices: any[] | null = null;
  const tell = () => {
    const up = devices?.filter((d) => d?.estate === 5 && (d.etype === 1 || d.etype === 2)); // connected; by cable or Wi-Fi
    const wired = !!up?.some((d) => d.etype === 1);
    const point = up?.find((d) => d.etype === 2)?.wireless?.aps?.find((a: any) => a?.is_active);
    const online = (test ? test === 1 : navigator.onLine !== false) && !(up && devices!.length && !up.length);
    const now = { online, wired, bars: typeof point?.estrength === 'number' ? Math.min(3, point.estrength) : 3 };
    if (JSON.stringify(now) !== JSON.stringify(network.get())) network.set(now);
  };
  follow(() => net?.RegisterForConnectivityTestChanges?.((t: any) => { if (t && !t.bChecking) { test = t.eConnectivityTestResult ?? 0; tell(); } }));
  // The list of devices comes packed; Steam has the class that reads it.
  let reader: any;
  follow(() => net?.RegisterForDeviceChanges?.((data: any) => {
    try {
      reader ??= findModuleExport?.((e: any) => typeof e?.deserializeBinary === 'function' && /CMsgNetworkDevicesData/.test(String(e.prototype?.getClassName))) ?? null;
      const list = reader?.deserializeBinary(data)?.toObject()?.devices;
      if (Array.isArray(list)) { devices = list; tell(); }
    } catch { /* only on or off, then */ }
  }));
  const w = steam();
  w.addEventListener('online', tell);
  w.addEventListener('offline', tell);
  tell();
  return { unregister() { w.removeEventListener('online', tell); w.removeEventListener('offline', tell); } };
}

/** The games the player hasn't hidden. */
function visibleGames(): SteamGame[] {
  const w = steam();
  const visible = w.collectionStore?.allGamesCollection?.visibleApps;
  const games = visible?.length ? [...visible]
    : (w.appStore?.allApps ?? []).filter((g: SteamGame) => !w.collectionStore?.BIsHidden?.(g.appid));
  goByFolders(games, installedApps.get());
  return games;
}

/** For keeping their details; empty while Steam is still loading its library. */
export const installedGames = (): SteamGame[] => tryIt(() => visibleGames().filter((g) => isGame(g) && isInstalled(g)), []);

/** The games on Home; empty while Steam is still loading its library, or with no games. */
export function loadGames(all: boolean): SteamGame[] {
  const gone = removedGames.get();
  const here = visibleGames().filter((g) => !gone.has(g?.appid));
  return all ? wallGames(here) : recentGames(here);
}

/** Steam has loaded its list, so "no games" really means none. */
export const libraryLoaded = (): boolean => !!steam().appStore?.allApps?.length || steam().appStore?.m_bIsInitialized === true;

export interface Library { categories: Collection[]; isBeaten: (g: SteamGame) => boolean }

/** #390: what For You goes by. */
export function loadPlayed(): { games: SteamGame[]; isBeaten: (g: SteamGame) => boolean; favourites: ReadonlySet<number> } {
  const { categories: all, isBeaten } = loadLibrary(removedGames.get());
  const list = (id: string) => all.find((c) => c.id === id)?.games ?? [];
  return { games: list('all'), isBeaten, favourites: new Set(list('favourites').map((g) => g.appid)) };
}

/** #421: games of the player's own that aren't installed, for the empty spots of Stage Left. Not the family's, nor any on an SD card that's out. */
export function ownedGames(): SteamGame[] {
  const w = steam();
  const borrowed = (g: any) => tryIt(() => g.BIsBorrowed?.() === true, false) || tryIt(() => w.appStore.GetAppOverviewByAppID(g.appid).BIsBorrowed?.() === true, false);
  return tryIt(() => visibleGames().filter((g) => isGame(g) && !isInstalled(g) && !removedGames.get().has(g.appid) && !borrowed(g)), []);
}

/** Installed, and on storage that's there now. */
export const canPlay = (g: SteamGame): boolean => isInstalled(g) && !removedGames.get().has(g.appid);

export interface Earned { name: string; at: number; game: SteamGame }
/** The achievement earned last in these games. Steam is asked one game at a time, so ask about few. */
export async function latestAchievement(games: SteamGame[]): Promise<Earned | null> {
  let latest: Earned | null = null;
  for (const game of games) {
    try {
      const r = await steam().SteamClient.Apps.GetMyAchievementsForApp(String(game.appid));
      for (const a of r?.data?.rgAchievements ?? []) {
        if (a?.bAchieved && a.strName && a.rtUnlocked * 1000 > (latest?.at ?? 0)) latest = { name: a.strName, at: a.rtUnlocked * 1000, game };
      }
    } catch { /* without this game's */ }
  }
  return latest;
}

export interface Achievements { earned: number; total: number }
const known = new KeptByGame<Achievements | null>('game-atlas.achievements', (v) => v === null || (typeof v?.earned === 'number' && v.total > 0));
export const keptAchievements = (appid: number): Achievements | null => known.get(appid)?.value ?? null;
/** #420: null for a game without achievements. The numbers are Steam's own where it gives them, as on its page for the game. */
export async function achievements(appid: number): Promise<Achievements | null> {
  const w = steam();
  let list: any[] = [];
  let failed = false;
  try { list = (await w.SteamClient.Apps.GetMyAchievementsForApp(String(appid)))?.data?.rgAchievements ?? []; } catch { failed = true; /* the store below may know */ }
  try { await w.appDetailsStore?.RequestAchievements?.(appid); } catch { /* the list alone, then */ }
  const own = tryIt(() => w.appDetailsStore.GetAchievements(appid), null as any);
  const got = list.filter((a) => a?.bAchieved);
  const total = own?.nTotal || list.length;
  const now = total ? { earned: Math.min(total, own?.nTotal ? own.nAchieved ?? got.length : got.length), total } : null;
  if (!now && (failed || !network.get().online)) return keptAchievements(appid); // no answer never replaces one
  known.set(appid, now);
  return now;
}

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

/** A game's small square icon, or else its poster. Also for what isn't a game, such as Proton. */
function icons(appid: number): string[] {
  const g = tryIt(() => steam().appStore.GetAppOverviewByAppID(appid), null as any);
  return g ? addresses([() => steam().appStore.GetIconURLForApp?.(g), () => (g.icon_hash ? `/assets/${appid}/${g.icon_hash}.jpg` : ''), () => posters(g)]) : [];
}

/** Wide pictures for behind Home, from this device only: Steam's last address is on the web. */
export function heroes(g: SteamGame): string[] {
  return addresses([
    () => (steam().appDetailsStore?.GetHeroImages?.(g)?.rgHeroImages ?? []).slice(0, 4),
    () => steam().appStore?.GetCustomHeroImageURLs?.(g),
    () => `/assets/${g.appid}/library_hero.jpg`,
  ]);
}

/** The game's logo, the player's own first; from this device only, like the pictures above. */
export function logos(g: SteamGame): string[] {
  return addresses([
    () => steam().appStore?.GetCustomLogoImageURLs?.(g),
    () => (steam().appDetailsStore?.GetLogoImages?.(g)?.rgLogoImages ?? []).slice(0, 4),
    () => `/assets/${g.appid}/logo.png`,
  ]);
}

export const tagName = (tag: number): string => tryIt(() => String(steam().appStore.GetLocalizationForStoreTag(tag) ?? ''), '');
export function genre(g: SteamGame): string {
  const tag = genreTag(g);
  return tag ? tagName(tag) : '';
}

/** Steam's own short description, asking Steam for it when it isn't there yet. */
export async function askDescription(appid: number): Promise<string> {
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

/** The Steam game that runs already, for when this plugin is loaded during one; else 0. */
export const runningGame = (): number => tryIt(() => { const g = steam().SteamUIStore.MainRunningApp; return g && isGame(g) ? g.appid : 0; }, 0);
/** A game Steam knows, installed or not. */
export const gameNamed = (appid: number): SteamGame | null => tryIt(() => { const g = steam().appStore.GetAppOverviewByAppID(appid); return g?.display_name ? g : null; }, null as any);
/** Tells of every Steam game that starts or closes. Returns how to stop. */
export function onGameLife(tell: (appid: number, runs: boolean) => void): () => void {
  const hook = tryIt(() => steam().SteamClient.GameSessions.RegisterForAppLifetimeNotifications((e: any) => {
    if (e?.unAppID > 0 && tryIt(() => isGame(steam().appStore.GetAppOverviewByAppID(e.unAppID)), false)) tell(e.unAppID, !!e.bRunning);
  }), null as any);
  return () => tryIt(() => hook?.unregister?.(), undefined);
}
/** Steam's own count of the minutes a game was played in all; the higher of its two places, as either can be behind. Null: not known. */
export async function playtime(appid: number): Promise<number | null> {
  const counts = [tryIt(() => { const g = steam().appStore.GetAppOverviewByAppID(appid); return g ? g.minutes_playtime_forever ?? 0 : null; }, null as any)];
  try { counts.push((await steam().SteamClient.Apps.GetPlaytime(appid))?.nPlaytimeForever); } catch { /* the one above */ }
  const known = counts.filter((n) => typeof n === 'number');
  return known.length ? Math.max(...known) : null;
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

/** A on a game that isn't installed: Steam's own question, which says how large it is and where it goes. Nothing downloads before the player's yes. */
export function install(g: SteamGame): void {
  if (Date.now() - lastStart < 1500) return;
  lastStart = Date.now();
  try {
    steam().SteamClient.Installs.OpenInstallWizard([g.appid]);
  } catch (e) {
    console.error('[Game Atlas] OpenInstallWizard', e);
    openGamePage(g); // Steam's own Install button is there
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

/** One of Steam's own pages, by Steam's own way there, or else by its address. */
function openSteam(page: 'Settings' | 'Downloads', path: string): void {
  const store = steam().SteamUIStore;
  const win = tryIt(() => store.GetFocusedWindowInstance(), null) ?? tryIt(() => store.WindowStore.GamepadUIMainWindowInstance, null);
  const way = win?.Navigator ?? win?.m_Navigator;
  if (typeof way?.[page] === 'function') { try { way[page](); return; } catch (e) { console.error('[Game Atlas]', page, e); } }
  Navigation.Navigate(path);
}
/** The device's settings, not ours: those are in the Decky panel (#413). */
export const openSteamSettings = (): void => openSteam('Settings', '/settings');
export const openDownloads = (): void => openSteam('Downloads', '/downloads');
export const openStore = (): void => Navigation.NavigateToSteamWeb?.('https://store.steampowered.com/');
/** A page of the store in Steam's own browser. */
export const openWeb = (url: string): void => Navigation.NavigateToSteamWeb?.(url);
/** A game's page in the store. */
/** "A, B and C" */
export const listOf = (words: string[]): string => (words.length < 2 ? words.join('') : `${words.slice(0, -1).join(', ')} and ${words[words.length - 1]}`);
export const openStorePage = (appid: number): void => Navigation.NavigateToSteamWeb?.(`https://store.steampowered.com/app/${appid}`);
/** The number of the player's account, as Steam's open web API wants it. Empty when it isn't known. */
export function steamID(): string {
  const w = steam();
  const all = [() => w.App.m_CurrentUser.strSteamID, () => w.friendStore.currentUserSteamID.ConvertTo64BitString()].map((f) => String(tryIt(f, '')));
  return all.find((id) => /^7656119\d{10}$/.test(id)) ?? '';
}
/** Two letters, for prices in the player's currency. Empty when Steam doesn't tell. */
export async function country(): Promise<string> {
  try { const c = await steam().SteamClient.User.GetIPCountry(); return /^[A-Z]{2}$/i.test(c) ? c.toUpperCase() : ''; } catch { return ''; }
}
export const downloads = new Live<{ count: number; /** Addresses to try for the icon of the one downloading now. */ icon: readonly string[]; apps: readonly number[] }>({ count: 0, icon: [], apps: [] });
function nothingTold() { return { list: null as any[] | null, current: 0, paused: false, now: 'nothing told', shape: 'nothing told' }; }
let told = nothingTold();
let found = '';
/** The download of the moment and how far it is. Null when nothing is downloading. */
export const loading = new Live<{ appid: number; percent: number | null; install: boolean } | null>(null);
function lookAtLoading(o: any): void {
  const all = Number(o?.update_bytes_to_download) || 0;
  const next = o && !o.paused ? { appid: Number(o.update_appid), percent: all ? Math.min(100, Math.floor(((Number(o.update_bytes_downloaded) || 0) / all) * 100)) : null, install: !!o.update_is_install } : null;
  if (JSON.stringify(next) !== JSON.stringify(loading.get())) loading.set(next);
}
const unpack = (x: any): any => (typeof x === 'string' ? tryIt(() => JSON.parse(x), null) : x && typeof x === 'object' && typeof x[Symbol.iterator] === 'function' && !ArrayBuffer.isView(x) ? [...x] : x);
// EDisplayStatus, what Steam's own Library says of a game: installing, updating, downloading; then paused and queued ones.
const BUSY = new Set([3, 6, 7]);
const WAITING = new Set([18, 19, 22, 23]);
/** Everything downloading or in the queue, games as well as Proton and other tools; what's only planned for later has no place there.
 * No one source has it all: Steam's list of downloads, its overview of the current one, and what its Library says of each. */
export function lookAtDownloads(): void {
  const listed = (told.list ?? []).filter((i) => i && !i.completed && (i.active || i.queue_index >= 0));
  const status = (g: any) => (g?.local_per_client_data ?? g?.per_client_data?.[0])?.display_status;
  const store = steam().appStore;
  const all = new Set<any>([...tryIt(() => [...store.allApps], []), ...tryIt(() => [...store.m_mapApps.values()], [])]);
  const busy: any[] = [];
  const waiting: any[] = [];
  all.forEach((g) => { const s = status(g); if (BUSY.has(s)) busy.push(g); else if (WAITING.has(s)) waiting.push(g); });
  const ids = new Set([told.current, ...[...listed, ...busy, ...waiting].map((x) => x.appid)].filter(Boolean).map(Number));
  const now = told.paused ? 0 : told.current || listed.find((i) => i.active && !i.paused)?.appid || busy[0]?.appid;
  found = `list ${told.shape}, ${listed.length} used, now ${told.now}, in the Library ${busy.length} and ${waiting.length}`;
  const next = { count: ids.size, icon: now ? icons(now) : [], apps: [...ids] as number[] };
  if (JSON.stringify(next) !== JSON.stringify(downloads.get())) downloads.set(next);
}
/** For a bug report. */
export const downloadsReport = (): string => `${found || 'not looked'}, shown ${downloads.get().count}, pictures ${downloads.get().icon.length}`;
/** The player's Steam profile. Steam knows who "my" is. */
export const openProfile = (): void => Navigation.NavigateToSteamWeb?.('https://steamcommunity.com/my/profile');

/** Steam's whole entry for a game. */
export const overview = (g: SteamGame): unknown => tryIt(() => steam().appStore.GetAppOverviewByAppID(g.appid), g);
export const isFavourite = (g: SteamGame): boolean => tryIt(() => steam().collectionStore.GetCollection('favorite').visibleApps.some((x: SteamGame) => x.appid === g.appid), false);
export const setFavourite = (g: SteamGame, on: boolean): void => { tryIt(() => steam().collectionStore.SetAppsAsFavorite([g.appid], on), undefined); };
export const openProperties = (g: SteamGame): void => { tryIt(() => steam().SteamClient.Apps.OpenAppSettingsDialog(g.appid, 'general'), undefined); };
/** Steam's own question comes first. */
export const uninstall = (g: SteamGame): void => { tryIt(() => steam().SteamClient.Installs.OpenUninstallWizard([g.appid], false), undefined); };

/** The page of the SteamGridDB plugin for a game's artwork, as it told Decky; null without the plugin. */
export function artworkPage(): string | null {
  const decky = steam().DeckyPluginLoader;
  const routes = tryIt(() => { const r = decky.routerHook.routerState; return [...(r._routes ?? r.publicState().routes).keys()] as string[]; }, []);
  const own = routes.find((r) => /^\/steamgriddb\/:appid/i.test(r));
  if (own) return own;
  return tryIt(() => decky.plugins.some((p: any) => /^steamgriddb$/i.test(p?.name)), false) ? '/steamgriddb/:appid' : null;
}
export function openArtwork(g: SteamGame): void {
  const page = artworkPage();
  if (page) Navigation.Navigate(page.replace(/:appid\??/, String(g.appid)).replace(/\/:[^/]+\?/g, ''));
}

/** Addresses of the player's photo to try in order. Empty when Steam has none yet. */
export const photo = new Live<readonly string[]>([]);
export async function loadPhoto(): Promise<void> {
  const persona = tryIt(() => { const s = steam().friendStore; return s.GetFriendState(s.currentUserSteamID).persona; }, null as any);
  const large = tryIt(() => persona.BHasAvatarSet(), false) ? addresses([() => persona.avatar_url_full, () => persona.avatar_url_medium]) : [];
  let small: unknown;
  try { small = await steam().SteamClient.WebChat.GetLocalAvatarBase64(); } catch { /* without it */ }
  const kept = typeof small === 'string' && small ? [small.startsWith('data:') ? small : `data:image/png;base64,${small}`] : [];
  const all = [...large, ...kept];
  if (all.length && all.join() !== photo.get().join()) photo.set(all);
}

/** Steam's own menu with these choices. False when this version of Steam doesn't offer it. */
export function menu(label: string, choices: { name: string; now?: boolean; pick(): void }[], from?: EventTarget | null): boolean {
  if (!showContextMenu || !Menu || !MenuItem) return false;
  try {
    showContextMenu(createElement(Menu, { label }, choices.map((c) =>
      createElement(MenuItem, { key: c.name, selected: c.now, onSelected: c.pick }, c.name))), from ?? undefined);
    return true;
  } catch (e) { console.error('[Game Atlas] menu', e); return false; }
}
