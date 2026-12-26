// A stand-in for Steam and Decky, just large enough to run the built plugin: routes, focusable tiles, the game list.
import { JSDOM } from 'jsdom';

const dom = new JSDOM('<!doctype html><div id="page"></div><div id="panel"></div>', { url: 'https://steamloopback.host/' });
globalThis.window = dom.window;
for (const k of ['document', 'localStorage', 'HTMLElement', 'Node']) Object.defineProperty(globalThis, k, { value: dom.window[k], configurable: true });
globalThis.IS_REACT_ACT_ENVIRONMENT = true;
const React = (await import('react')).default;
const jsx = await import('react/jsx-runtime');
const { createRoot } = await import('react-dom/client');
const h = React.createElement;
Object.assign(globalThis, { SP_REACT: React, SP_JSX: jsx });

const day = 86_400;
const now = Math.floor(Date.now() / 1000);
export const app = (appid, days, more = {}) => ({
  appid, display_name: `Game ${appid}`, app_type: 1, gameid: String(appid), rt_last_time_played: now - days * day,
  minutes_playtime_forever: 90, local_per_client_data: { installed: true }, ...more,
});

export const calls = [];
// What the panel writes to Steam's console for us; kept here instead of printed.
let told = '';
export const diagnostics = () => told;
const info = console.info;
console.info = (...a) => { if (a[0] === '[Game Atlas]') told = String(a[1]); else info(...a); };
const hooks = {};
const hook = (name, now) => (f) => { hooks[name] = f; now?.(f); return { unregister: () => { delete hooks[name]; } }; };
/** Steam telling the plugin something: life (a game), power, folders. */
export const say = (name, ...value) => act(async () => { hooks[name]?.(...value); });
export const steam = { folders: [], cpu: 'AMD Custom APU 0405' };
const Focusable = ({ children, onActivate, onSecondaryButton, preferredFocus, autoFocus, onGamepadFocus, onOKActionDescription,
  onSecondaryActionDescription, onGamepadBlur, onButtonDown, onCancelButton, onCancelActionDescription, onGamepadDirection, onMenuButton, onMenuActionDescription, onOptionsButton, onOptionsActionDescription, noFocusRing, navEntryPreferPosition, 'flow-children': flow, ...rest }) =>
  h('div', { ...rest, 'data-a': onOKActionDescription, ref: (el) => { if (!el) return; el.press = onButtonDown; el.back = onCancelButton; el.menu = onMenuButton; el.y = onOptionsButton; if (onGamepadDirection) steam.deaf = true; if (autoFocus && !el.done) { el.done = true; el.focus(); } },
    tabIndex: onActivate ? 0 : undefined, onClick: onActivate, onContextMenu: onSecondaryButton,
    'data-preferred': preferredFocus ? '' : undefined }, children);
const box = ({ title, children }) => h('section', null, title, children);
globalThis.DFL = {
  Focusable, PanelSection: box, PanelSectionRow: box,
  Navigation: { Navigate: (p) => calls.push(['page', p]), CloseSideMenus: () => calls.push(['menus closed']), OpenQuickAccessMenu: (t) => calls.push(['quick', t]), NavigateToSteamWeb: (u) => calls.push(['web', u]) },
  Menu: ({ children }) => h('menu', null, children), MenuItem: ({ children, onSelected }) => h('button', { onClick: onSelected }, children),
  findModuleExport: (fits) => steam.modules?.flatMap((m) => Object.values(m)).find((e) => fits(e)),
  findModuleByExport: (fits) => steam.modules?.find((m) => Object.values(m).some((e) => fits(e))),
  fakeRenderComponent: (f) => { steam.hooksGone = true; const r = f({}); steam.hooksGone = false; return r; }, // as Decky's: an error leaves them gone
  showContextMenu: (m) => { steam.shown = m; steam.menu = [m.props.children].flat().map((i) => ({ name: i.props.children, now: i.props.selected, pick: i.props.onSelected })); },
  ModalRoot: ({ children }) => h('div', { id: 'window' }, children),
  showModal: (m) => { if (steam.noWindows) throw new Error('none'); const el = document.body.appendChild(document.createElement('div')); const root = createRoot(el); const close = () => { root.unmount(); el.remove(); }; steam.close = () => act(close); root.render(React.cloneElement(m, { closeModal: close })); },
  ToggleField: ({ label, checked, onChange }) => h('input', { type: 'checkbox', 'aria-label': label, checked, onChange: () => onChange(!checked) }),
  ButtonItem: ({ label, description, children, onClick, disabled, layout }) => h('div', { 'data-layout': layout ?? 'inline' }, label, h('button', { onClick, disabled }, children), description),
};

export function resetSteam(apps) {
  calls.length = 0;
  Object.assign(window, {
    SteamClient: {
      User: { GetIPCountry: async () => steam.country ?? 'US' },
      Apps: { RunGame: (...a) => calls.push(['run', ...a]), GetMyAchievementsForApp: async (id) => ({ data: { rgAchievements: steam.earned?.[id] ?? [] } }) },
      GameSessions: { RegisterForAppLifetimeNotifications: (f) => { const all = hooks.lives ??= new Set(); all.add(f); hooks.life = (e) => all.forEach((x) => x(e)); return { unregister: () => all.delete(f) }; } },
      System: { RegisterForBatteryStateChanges: hook('power'), GetSystemInfo: async () => ({ sCPUName: steam.cpu }),
        Network: { RegisterForConnectivityTestChanges: hook('internet'), RegisterForDeviceChanges: hook('devices') } },
      Installs: { OpenInstallWizard: (ids) => calls.push(['install', ...ids]) },
      FriendSettings: { RegisterForSettingsChanges: hook('friends') },
      Downloads: { RegisterForDownloadItems: hook('downloads'), RegisterForDownloadOverview: hook('loading') },
      InstallFolder: { RegisterForInstallFolderChanges: hook('folders'), GetInstallFolders: async () => steam.folders },
    },
    collectionStore: { allGamesCollection: { visibleApps: apps }, userCollections: [], GetCollection: () => ({ visibleApps: [] }) },
    appDetailsStore: { GetDescriptions: (id) => ({ strSnippet: `About <b>${id}</b> &amp; more` }) },
    appStore: { GetAppOverviewByAppID: (id) => apps.find((a) => a.appid === id), allApps: apps, GetLocalizationForStoreTag: (t) => `tag${t}`, GetCustomVerticalCapsuleURLs: () => [], GetVerticalCapsuleURLForApp: (g) => `/assets/${g.appid}/poster.jpg` },
  });
}
export const gameClosed = () => say('life', { unAppID: 1, bRunning: false });

// Steam's own screens count how often they're loaded, to show they aren't there behind ours.
export const steamHome = { mounted: 0 };
function SteamScreen() {
  React.useEffect(() => { steamHome.mounted++; return () => { steamHome.mounted--; }; }, []);
  return h('div', { id: 'steam-screen' }, h('button', null, "Steam's own tile"));
}

const routes = new Map();
const patches = new Map([['/library/home', new Set()], ['/library', new Set()]]);
export const patchCount = () => [...patches.values()].reduce((n, s) => n + s.size, 0);
const wrappers = new Map();
let page = null;
let panel = null;
let draw = () => {};
function Page({ path }) {
  const [, tick] = React.useReducer((n) => n + 1, 0);
  draw = tick;
  let route = { path, children: h(SteamScreen) };
  for (const p of patches.get(path) ?? []) {
    if (steam.deckyWraps) { // each patch gets the page behind a plain function of Decky's own
      const Type = route.children.type;
      if (!wrappers.has(Type)) wrappers.set(Type, (props) => h(Type, props));
      route = { ...route, children: { ...React.cloneElement(route.children), type: wrappers.get(Type) } };
    }
    route = p(route);
  }
  return route.children;
}
/** Steam's history, as its router has it: a new key for each step, the old one on the way back. */
const Router = React.createContext(null);
const heard = new Set();
let steps = [];
let nth = 0;
export const history = { get location() { return steps[steps.length - 1]; }, listen(f) { heard.add(f); return () => heard.delete(f); } };
const step = (path) => { steps.push({ pathname: path, key: `k${nth++}` }); heard.forEach((f) => f()); };
window.__DECKY_SECRET_INTERNALS_DO_NOT_USE_OR_YOU_WILL_BE_FIRED_deckyLoaderAPIInit = {
  connect: () => ({
    _version: 3,
    fetchNoCors: (url) => steam.deckyFetch(url),
    call: async (name, ...args) => { if (!steam.backend) throw new Error('no Python part'); return steam.backend(name, ...args); },
    routerHook: {
      addRoute: (path, c) => { routes.set(path, c); }, removeRoute: (path) => { routes.delete(path); },
      addPatch: (path, p) => { patches.get(path).add(p); draw(); return p; },
      removePatch: (path, p) => { patches.get(path).delete(p); draw(); },
    },
  }),
};

/** Another plugin changing one of Steam's pages after us. */
export const otherPlugin = (path, patch) => act(async () => { patches.get(path).add(patch); draw(); return () => patches.get(path).delete(patch); });

export function act(f) { return React.act(f); }
export const $ = (q) => document.querySelector(q);
export const tiles = () => [...document.querySelectorAll('.ga-tile')];
export const wait = (ms) => act(() => new Promise((r) => setTimeout(r, ms)));

const mount = (path) => { page = createRoot($('#page'), { onCaughtError() {} }); page.render(h(Router.Provider, { value: steam.noHistory ? {} : { history } }, h(Page, { path }))); };
export const open = async (path) => { if (page) await leaveHome(); await act(async () => { step(path); mount(path); }); };
/** Steam's button for the page it's already on. */
export const again = (path) => act(async () => { step(path); });
/** To another page of Steam's and back with B. */
export const awayAndBack = async (path = '/library/app/1') => {
  await act(async () => { step(path); }); await leaveHome();
  await act(async () => { steps.pop(); heard.forEach((f) => f()); mount(history.location.pathname); });
};
export const openHome = () => open('/library/home');
/** #431: a view of the page that's up, or of Steam's Home. */
export const show = (name) => act(() => $(`.ga-item[aria-label="${name}"]`).click());
export const openForYou = async () => { if (!page || !$('.ga-rail')) await openHome(); await show('For You'); };
/** #436: a tab of For You, with R2. */
export const tab = async (name) => { for (let i = 0; i < 3 && $('.ga-foryou') && $('.ga-tab.ga-picked')?.textContent !== name; i++) await act(() => $('.ga-foryou').press({ detail: { button: 8 }, stopPropagation() {} })); };
export const openYou = async () => { await openForYou(); await tab('You'); };
export const openLibrary = () => open('/library');
export const leaveHome = () => act(() => { page?.unmount(); page = null; });

let count = 0;
/** Decky loading the plugin after Steam starts. */
export async function start() {
  const make = (await import(`../dist/index.js?${count++}`)).default;
  const plugin = make();
  await act(() => { panel = createRoot($('#panel')); panel.render(plugin.content); });
  return plugin;
}
export async function stop(plugin) {
  await leaveHome();
  await act(() => { panel.unmount(); });
  plugin.onDismount();
}
