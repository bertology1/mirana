import { definePlugin, routerHook } from '@decky/api';
import { isValidElement } from 'react';
import { Health } from './health';
import { Home, status } from './Home';
import { Panel } from './Panel';
import { missingParts } from './steam';

const HOME = '/library/home';
const KEY = 'game-atlas.home';

const Icon = () => (
  <svg viewBox="0 0 24 24" width="1em" height="1em" fill="currentColor"><path d="M3 5h5v14H3zM10 5h5v14h-5zM17 7h4v10h-4z" /></svg>
);

export default definePlugin(() => {
  const health = new Health({ read: () => localStorage.getItem(KEY), write: (t) => localStorage.setItem(KEY, t) });

  // #385: our Home in place of Steam's. While it's off the route is left exactly as Steam made it.
  const replaceHome = (route: any) => {
    const steamHome = route?.children;
    if (!health.active) return route;
    if (!isValidElement(steamHome)) { status.waiting = 'This version of Steam builds its Home in another way.'; return route; }
    if (steamHome.type === (Home as unknown)) return route;
    return { ...route, children: <Home steamHome={steamHome} health={health} /> };
  };
  let patch: any = null;
  const add = () => { if (!patch && !missingParts().includes('page routes')) patch = routerHook.addPatch(HOME, replaceHome); };
  const remove = () => { if (patch) routerHook.removePatch(HOME, patch); patch = null; };
  if (health.active) add();

  const change = (on: boolean) => {
    health.set(on); // a Home that's on screen changes at once
    remove();
    if (on) add();
  };

  return {
    name: 'Game Atlas',
    icon: <Icon />,
    content: <Panel health={health} onChange={change} />,
    onDismount() { health.unload(); remove(); },
  };
});
