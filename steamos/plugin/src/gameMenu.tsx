import { findModuleByExport, Menu, MenuItem, showContextMenu } from '@decky/ui';
import { Component, type ComponentType, type ReactNode } from 'react';
import { isInstalled, type SteamGame } from './games';
import { canPlay, isFavourite, menu, openGamePage, openProperties, overview, play, setFavourite, uninstall } from './steam';

type Choice = { name: string; pick(): void };
type SteamMenu = ComponentType<{ overview: unknown; client: string; launchSource: number }>;

/** For a bug report: which menu came up last. */
export let menuReport = 'not opened';

const source = (f: unknown) => (typeof f === 'function' ? Function.prototype.toString.call(f) : '');
let found: SteamMenu | null | undefined;
/**
 * The menu Steam itself shows for a game on ☰. It has no public name: it's the small function that hands the page's navigator to the
 * menu, exported next to the code with the menu's class name. With more than one that fits, none is used: a wrong one is worse than ours.
 */
function steamMenu(): SteamMenu | null {
  if (found !== undefined) return found;
  try {
    const mod = findModuleByExport?.((e: unknown) => /\.LibraryContextMenu\b/.test(source(e)));
    const fits = new Set(Object.values(mod ?? {}).filter((e) => {
      const s = source(e);
      return s.length < 1000 && /navigator:/.test(s) && /createElement|jsx/.test(s) && !(e as any).prototype?.isReactComponent;
    }));
    found = fits.size === 1 ? ([...fits][0] as SteamMenu) : null;
  } catch (e) { console.error('[Game Atlas] game menu', e); found = null; }
  return found;
}

/** Without Steam's menu: the things it's opened for most. */
function ownChoices(g: SteamGame): Choice[] {
  const favourite = isFavourite(g);
  return [
    ...(canPlay(g) ? [{ name: 'Play', pick: () => play(g) }] : []),
    { name: 'Game page', pick: () => openGamePage(g) },
    { name: favourite ? 'Remove from favourites' : 'Add to favourites', pick: () => setFavourite(g, !favourite) },
    { name: 'Properties', pick: () => openProperties(g) },
    ...(isInstalled(g) ? [{ name: 'Uninstall', pick: () => uninstall(g) }] : []), // Steam asks first
  ];
}

/** Steam's menu needs something we don't give it after an update: ours takes its place. */
class OrOurs extends Component<{ game: SteamGame; children: ReactNode }, { failed: boolean }> {
  state = { failed: false };
  static getDerivedStateFromError() { return { failed: true }; }
  componentDidCatch(error: Error) {
    console.error('[Game Atlas] game menu', error);
    menuReport = `ours, after ${String(error?.message ?? error).slice(0, 80)}`;
    found = null;
  }
  render() {
    if (!this.state.failed) return this.props.children;
    const { game } = this.props;
    return <Menu label={game.display_name}>{ownChoices(game).map((c) => <MenuItem key={c.name} onSelected={c.pick}>{c.name}</MenuItem>)}</Menu>;
  }
}

/** ☰ on a game, as in Steam's own library. */
export function openGameMenu(g: SteamGame, from: EventTarget | null): void {
  const Theirs = steamMenu();
  if (Theirs && showContextMenu) {
    try {
      menuReport = "Steam's";
      showContextMenu(<OrOurs game={g}><Theirs overview={overview(g)} client="mostavailable" launchSource={100} /></OrOurs>, from ?? undefined);
      return;
    } catch (e) { console.error('[Game Atlas] game menu', e); }
  }
  menuReport = 'ours';
  if (!menu(g.display_name, ownChoices(g), from)) openGamePage(g);
}
