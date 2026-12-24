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
let onLifetime = null;
const Focusable = ({ children, onActivate, onSecondaryButton, preferredFocus, autoFocus, onGamepadFocus, onOKActionDescription,
  onSecondaryActionDescription, noFocusRing, navEntryPreferPosition, 'flow-children': flow, ...rest }) =>
  h('div', { ...rest, tabIndex: onActivate ? 0 : undefined, onClick: onActivate, onContextMenu: onSecondaryButton,
    'data-preferred': preferredFocus ? '' : undefined }, children);
const box = ({ title, children }) => h('section', null, title, children);
globalThis.DFL = {
  Focusable, PanelSection: box, PanelSectionRow: box,
  Navigation: { Navigate: (p) => calls.push(['page', p]) },
  ToggleField: ({ label, checked, onChange }) => h('input', { type: 'checkbox', 'aria-label': label, checked, onChange: () => onChange(!checked) }),
  ButtonItem: ({ children, onClick, disabled }) => h('button', { onClick, disabled }, children),
};

export function resetSteam(apps) {
  calls.length = 0;
  Object.assign(window, {
    SteamClient: {
      Apps: { RunGame: (...a) => calls.push(['run', ...a]) },
      GameSessions: { RegisterForAppLifetimeNotifications: (f) => { onLifetime = f; return { unregister: () => { onLifetime = null; } }; } },
    },
    collectionStore: { allGamesCollection: { visibleApps: apps } },
    appStore: { allApps: apps, GetCustomVerticalCapsuleURLs: () => [], GetVerticalCapsuleURLForApp: (g) => `/assets/${g.appid}/poster.jpg` },
  });
}
export const gameClosed = () => onLifetime?.({ bRunning: false });

// Steam's Home counts how often it's loaded, to show it isn't there behind ours.
export const steamHome = { mounted: 0 };
function SteamHome() {
  React.useEffect(() => { steamHome.mounted++; return () => { steamHome.mounted--; }; }, []);
  return h('div', { id: 'steam-home' }, h('button', null, "Steam's own tile"));
}

const patches = new Set();
let page = null;
let panel = null;
let draw = () => {};
function Page() {
  const [, tick] = React.useReducer((n) => n + 1, 0);
  draw = tick;
  let route = { path: '/library/home', children: h(SteamHome) };
  for (const p of patches) route = p(route);
  return route.children;
}
window.__DECKY_SECRET_INTERNALS_DO_NOT_USE_OR_YOU_WILL_BE_FIRED_deckyLoaderAPIInit = {
  connect: () => ({
    _version: 3,
    routerHook: {
      addPatch: (_, p) => { patches.add(p); draw(); return p; },
      removePatch: (_, p) => { patches.delete(p); draw(); },
    },
  }),
};

export const act = (f) => React.act(f);
export const $ = (q) => document.querySelector(q);
export const tiles = () => [...document.querySelectorAll('.ga-tile')];
export const wait = (ms) => act(() => new Promise((r) => setTimeout(r, ms)));

export const openHome = () => act(() => { page = createRoot($('#page'), { onCaughtError() {} }); page.render(h(Page)); });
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
  if (plugin) plugin.onDismount(); else patches.clear();
}
export { patches };
