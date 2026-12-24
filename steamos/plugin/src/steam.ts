import { ButtonItem, Focusable, Navigation, PanelSection, PanelSectionRow, ToggleField } from '@decky/ui';
import { routerHook } from '@decky/api';
import { gameId, recentGames, type SteamGame } from './games';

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

/** The recently played games; empty while Steam is still loading its library. */
export function loadGames(): SteamGame[] {
  const w = steam();
  const visible = w.collectionStore?.allGamesCollection?.visibleApps; // without the games the player hid
  const all = visible?.length ? visible
    : (w.appStore?.allApps ?? []).filter((g: SteamGame) => !w.collectionStore?.BIsHidden?.(g.appid));
  return recentGames(all);
}

/** Poster addresses to try in order: the player's own art, Steam's, then the usual place for it. */
export function posters(g: SteamGame): string[] {
  const s = steam().appStore;
  const urls: (string | null | undefined)[] = [];
  const ask = (f: () => any) => { try { const r = f(); urls.push(...(Array.isArray(r) ? r : [r])); } catch { /* the next one */ } };
  ask(() => s.GetCustomVerticalCapsuleURLs?.(g));
  ask(() => s.GetVerticalCapsuleURLForApp?.(g));
  ask(() => s.GetPregeneratedVerticalCapsuleForApp?.(g));
  ask(() => `/assets/${g.appid}/library_600x900.jpg`);
  return [...new Set(urls.filter((u): u is string => !!u))]
    .map((u) => (/^[a-z]+:/i.test(u) ? u : `https://steamloopback.host/${u.replace(/^\//, '')}`));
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
