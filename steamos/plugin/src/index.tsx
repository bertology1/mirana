import { definePlugin, routerHook } from '@decky/api';
import { isValidElement, type ComponentType, type ReactNode } from 'react';
import pkg from '../package.json';
import { ForYou } from './ForYou';
import { Health } from './health';
import { Home, status as homeStatus } from './Home';
import { Library, status as libraryStatus } from './Library';
import { Panel, type ScreenSwitch } from './Panel';
import { ourPages, type PageId } from './Rail';
import { settings, storage } from './settings';
import { FOR_YOU, followSteam, gameRunning, missingParts } from './steam';
import { removeStyle } from './style';
import { Updates } from './updates';

const Icon = () => (
  <svg viewBox="0 0 24 24" width="1em" height="1em" fill="currentColor"><path d="M3 5h5v14H3zM10 5h5v14h-5zM17 7h4v10h-4z" /></svg>
);

/** Puts one of our screens in place of Steam's. While it's off the route is left exactly as Steam made it. */
function replace(path: string, name: string, Ours: ComponentType<{ steamScreen: ReactNode; health: Health }>, status: ScreenSwitch['status']) {
  const health = new Health(storage(`game-atlas.${name.toLowerCase()}`), name);
  const draw = (route: any) => {
    const steamScreen = route?.children;
    if (!health.active) return route;
    if (!isValidElement(steamScreen)) { status.waiting = `This version of Steam builds its ${name} in another way.`; return route; }
    if (steamScreen.type === (Ours as unknown)) return route;
    return { ...route, children: <Ours steamScreen={steamScreen} health={health} /> };
  };
  let patch: any = null;
  const add = () => { if (!patch && !missingParts().includes('page routes')) patch = routerHook.addPatch(path, draw); };
  const remove = () => { if (patch) routerHook.removePatch(path, patch); patch = null; };
  if (health.active) add();
  return {
    health, status,
    change(on: boolean) {
      health.set(on); // a screen that's up changes at once
      remove();
      if (on) add();
    },
    unload() { health.unload(); remove(); },
  };
}

export default definePlugin(() => {
  const unfollow = followSteam();
  const screens = [replace('/library/home', 'Home', Home, homeStatus), replace('/library', 'Library', Library, libraryStatus)];
  // For You has a page of its own, there while either of the others is ours.
  const forYou = new Health({ read: () => null, write() {} }, 'For You');
  const forYouOn = () => forYou.active && screens.some((s) => s.health.active);
  let added = false;
  try { routerHook.addRoute(FOR_YOU, () => <ForYou health={forYou} isOn={forYouOn} />, { exact: true }); added = true; } catch (e) { console.error('[Game Atlas] For You', e); }
  const pages = () => ourPages.set(new Set<PageId>([
    ...(screens[0].health.active ? ['home' as const] : []), ...(screens[1].health.active ? ['library' as const] : []), ...(added && forYouOn() ? ['foryou' as const] : []),
  ]));
  pages();
  const unwatch = [forYou, ...screens.map((s) => s.health)].map((h) => h.subscribe(pages));
  const updates = new Updates(pkg.version, storage('game-atlas.update-check'), gameRunning.get);
  const first = setTimeout(() => void updates.daily(settings.get().beta), 60_000); // Steam has enough to do as it starts

  return {
    name: 'Game Atlas',
    icon: <Icon />,
    content: <Panel screens={screens} forYou={forYou} updates={updates} />,
    onDismount() {
      clearTimeout(first);
      unfollow();
      forYou.unload();
      screens.forEach((s) => s.unload());
      unwatch.forEach((stop) => stop());
      if (added) routerHook.removeRoute(FOR_YOU);
      removeStyle();
    },
  };
});
