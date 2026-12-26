import { Component, useEffect, useLayoutEffect, useRef, useState, useSyncExternalStore, type ReactNode } from 'react';
import { ForYou } from './ForYou';
import type { Health } from './health';
import { HomeView, useHome } from './Home';
import { LibraryView, useLibrary } from './Library';
import { Guard, Root, Up, useLive } from './parts';
import { followView, openPage, ourPages, type PageId } from './Rail';
import { standIn } from './standIn';
import { onLibraryPage } from './steam';

/**
 * #431: Home, Library and For You are one screen with three views. It stands where Steam's Home is and where its Library is; from there on
 * only the view changes and Steam stays on its page, so nothing loads anew and Steam's history holds no steps of ours.
 */
type Own = 'home' | 'library';

/** The health of each view: an error in one leaves the others alone. Filled in by index.tsx. */
export const healths = {} as Record<PageId, Health>;

/** The view shown at each step of Steam's history. A step keeps its key, so B from a game's page finds its view again, while Steam's own
 * Home and Library buttons make a new step, which shows the view they're named after. */
const views = new Map<string, PageId>();
const MOST = 50;
let how = 'not opened';
/** For a bug report. */
export const viewReport = (): string => how;

interface History { location?: { key?: string; pathname?: string }; listen?(f: () => void): () => void }
/** Steam's history, from the router above us. Null when this version of Steam keeps it elsewhere: then the page's last view is shown. */
class Place extends Component<{ children(history: History | null): ReactNode }> {
  private history: History | null | undefined;
  private find(): History | null {
    try {
      for (let at = (this as any)._reactInternals; at; at = at.return) {
        const p = at.memoizedProps ?? at.pendingProps;
        const found = p?.value?.history ?? p?.history;
        if (typeof found?.listen === 'function' && found.location?.key) return found;
      }
    } catch { /* without it */ }
    return null;
  }
  render() {
    if (this.history === undefined) { this.history = this.find(); how = this.history ? "by Steam's history" : 'by page'; }
    return this.props.children(this.history);
  }
}

const isAt = (own: Own, path = ''): boolean => (own === 'home' ? /^\/library\/home\/?$/ : /^\/library(\/tab(\/.*)?)?\/?$/).test(path);

function useView(own: Own, history: History | null): [PageId, (to: PageId) => void] {
  const key = () => history?.location?.key ?? own;
  const step = useRef('');
  step.current ||= key();
  const [view, set] = useState<PageId>(() => views.get(step.current) ?? own);
  const [change] = useState(() => (to: PageId) => {
    views.delete(step.current); // the newest last
    views.set(step.current, to);
    if (views.size > MOST) views.delete(views.keys().next().value!);
    set(to);
  });
  // Steam's Home or Library button while already on that page: a new step, with nothing built anew.
  useEffect(() => history?.listen?.(() => {
    if (!isAt(own, history.location?.pathname) || key() === step.current) return;
    step.current = key();
    set(views.get(step.current) ?? own);
  }), []);
  return [view, change];
}

function Screen({ own, history, steamScreen, health }: { own: Own; history: History | null; steamScreen: ReactNode; health: Health }) {
  const active = useSyncExternalStore(health.subscribe, () => health.active) && (own === 'home' || onLibraryPage());
  const ours = useLive(ourPages);
  const [view, change] = useView(own, history);
  const home = useHome(active && view === 'home');
  const library = useLibrary(active && view === 'library');
  useLayoutEffect(() => (active ? followView(change) : undefined), [active]);

  const ready = view === 'home' ? !!home : view === 'library' ? !!library : true;
  // A view that's off, broken or empty, on the other's page: that's for Steam's own screen, which only its own page has.
  const lost = active && view !== own && (!ready || !ours.has(view));
  useEffect(() => {
    if (!lost) return;
    change(own);
    if (view !== 'foryou') openPage(view);
  }, [lost]);

  if (!active || !ready || lost) return <>{lost ? null : steamScreen}</>;
  return (
    <Guard steamScreen={steamScreen} health={health}>
      <Root page={view} rooted={own === 'home'}>
        <Guard key={view} steamScreen={null} health={healths[view]}>
          <Up health={healths[view]}>
            {view === 'home' ? <HomeView home={home!} /> : view === 'library' ? <LibraryView {...library!} /> : <ForYou />}
          </Up>
        </Guard>
      </Root>
    </Guard>
  );
}

const screen = (own: Own) => standIn((p) => <Place>{(history) => <Screen own={own} history={history} {...p} />}</Place>);
export const Home = screen('home');
export const Library = screen('library');
