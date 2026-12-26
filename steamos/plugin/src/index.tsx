import { definePlugin, routerHook } from '@decky/api';
import { isValidElement, type ComponentType } from 'react';
import pkg from '../package.json';
import { keepDetails } from './details';
import { followPlaying } from './device';
import { healths, Home, Library } from './Atlas';
import { Health } from './health';
import { status as homeStatus } from './Home';
import { status as libraryStatus } from './Library';
import { locked, type ScreenProps, type Watch } from './standIn';
import { keepShop } from './shop';
import { Panel, type ScreenSwitch } from './Panel';
import { ourPages, type PageId } from './Rail';
import { followSessions } from './sessions';
import { settings, storage } from './settings';
import { followSteam, gameRunning, missingParts } from './steam';
import { removeStyle } from './style';
import { Updates } from './updates';

const Icon = () => (
  <svg viewBox="0 0 24 24" width="1em" height="1em" fill="currentColor"><path d="M3 5h5v14H3zM10 5h5v14h-5zM17 7h4v10h-4z" /></svg>
);

const MOST_MOVES = 10;

/** Puts one of our screens in place of Steam's. While it's off the route is left exactly as Steam made it. */
function replace(path: string, name: string, Ours: ComponentType<ScreenProps>, status: ScreenSwitch['status']) {
  const health = new Health(storage(`game-atlas.${name.toLowerCase()}`), name);
  const draw = (route: any) => {
    const steamScreen = route?.children;
    if (!health.active) return route;
    if (!isValidElement(steamScreen)) { status.waiting = `This version of Steam builds its ${name} in another way.`; return route; }
    if (steamScreen.type === (Ours as unknown)) return route;
    return { ...route, children: locked(<Ours steamScreen={steamScreen} health={health} watch={watch} />) };
  };
  let patch: any = null;
  const add = () => { if (!patch && !missingParts().includes('page routes')) patch = routerHook.addPatch(path, draw); };
  const remove = () => { if (patch) routerHook.removePatch(path, patch); patch = null; };
  if (health.active) add();

  // Patches are applied in the order they were added, and the last one decides. When another plugin has got hold of our screen, or it was
  // called and never came up because of that, ours goes to the end: the other plugin then only changes Steam's screen.
  let waiting: any;
  let moves = 0;
  const last = () => { status.others = (status.others ?? 0) + 1; if (patch && health.active && moves++ < MOST_MOVES) { remove(); add(); } };
  const watch: Watch = {
    called() { clearTimeout(waiting); waiting = setTimeout(last, 1500); },
    up(untouched) { clearTimeout(waiting); if (!untouched) waiting = setTimeout(last); },
  };
  return {
    health, status,
    change(on: boolean) {
      health.set(on); // a screen that's up changes at once
      remove();
      if (on) add();
    },
    unload() { clearTimeout(waiting); health.unload(); remove(); },
  };
}

export default definePlugin(() => {
  const unfollow = followSteam();
  const unrecord = followSessions(gameRunning.get);
  const untell = followPlaying();
  const screens = [replace('/library/home', 'Home', Home, homeStatus), replace('/library', 'Library', Library, libraryStatus)];
  // For You has no page of Steam's: it's a view of the others, there while either of them is ours.
  const forYou = new Health({ read: () => null, write() {} }, 'For You');
  const forYouOn = () => forYou.active && screens.some((s) => s.health.active);
  Object.assign(healths, { home: screens[0].health, library: screens[1].health, foryou: forYou });
  const pages = () => ourPages.set(new Set<PageId>([
    ...(screens[0].health.active ? ['home' as const] : []), ...(screens[1].health.active ? ['library' as const] : []), ...(forYouOn() ? ['foryou' as const] : []),
  ]));
  pages();
  const unwatch = [forYou, ...screens.map((s) => s.health)].map((h) => h.subscribe(pages));
  const updates = new Updates(pkg.version, storage('game-atlas.update-check'), gameRunning.get);
  const letGo = keepDetails(() => screens.some((s) => s.health.active));
  const close = keepShop(forYouOn);
  const first = setTimeout(() => void updates.daily(settings.get().beta), 60_000); // Steam has enough to do as it starts

  return {
    name: 'Game Atlas',
    icon: <Icon />,
    content: <Panel screens={screens} forYou={forYou} updates={updates} />,
    onDismount() {
      clearTimeout(first);
      letGo();
      close();
      unrecord();
      untell();
      unfollow();
      forYou.unload();
      screens.forEach((s) => s.unload());
      unwatch.forEach((stop) => stop());
      removeStyle();
    },
  };
});
