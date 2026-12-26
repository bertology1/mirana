import { Focusable } from '@decky/ui';
import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react';
import { askDevice, keptDevice, type Device } from './device';
import { Press, triggers, useLive, useSettings } from './parts';
import { goTo } from './Rail';
import { MIN_QUALIFYING, qualifying, type Played } from './recommend';
import { ComingUp, SaleBanner } from './SaleBanner';
import { settings } from './settings';
import { arrived, likesFor, look as lookAtStore, MOST_LIKES, MOST_TRENDS, salesNow, storeSays, trendsFor, wishlistSays, type Like, type Sale, type Trend } from './shop';
import { leaveSpot, useSpots } from './spots';
import { MightLike, OnSale, Trending, type Offered } from './StoreRows';
import { buttons, canPlay, listOf, loadPlayed, onGameClosed, removedGames } from './steam';
import { You } from './You';

/** #436: in the order L2 and R2 step through them. */
const TABS = [['deals', 'Deals'], ['discover', 'Discover'], ['you', 'You']] as const;
type Tab = (typeof TABS)[number][0];
let lastTab: Tab = 'deals';

interface Store { sales: Sale[]; trends: Trend[]; likes: Like[]; because: string }
const readStore = (p: Played): Store => {
  const trends = trendsFor(p);
  const { likes, because } = likesFor(p, trends);
  return { sales: salesNow(), trends, likes, because: because.length ? `Because you play ${listOf(because.map((g) => g.display_name))}` : '' };
};

function Deals({ store }: { store: Store }) {
  const spots = useSpots('deals', ['banner:it', ...store.sales.map((s) => `sales:${s.appid}`)], true);
  const [title, text] = store.sales.length ? ['', ''] : wishlistSays();
  return (
    <Focusable className="ga-deals" flow-children="column">
      <SaleBanner wishes={store.sales.length} grab={spots.start === 'banner:it'} onFocused={() => spots.seen('banner:it')} />
      <OnSale all={store.sales} spots={spots} otherwise={<><b>{title}</b><p>{text}</p></>} />
      <ComingUp />
    </Focusable>
  );
}

function Discover({ store, take, few, onHide }: { store: Store; /** Takes the focus. */ take: boolean; few: boolean; onHide(row: 'trends' | 'likes', x: Offered): void }) {
  const spots = useSpots('discover', [...store.trends.map((t) => `trends:${t.appid}`), ...store.likes.map((l) => `likes:${l.appid}`)], take);
  const says = storeSays();
  if (!store.trends.length && !store.likes.length) {
    return <div className="ga-discover"><div className="ga-few"><h1 className="ga-title">Nothing to show yet</h1><p>{says}</p>
      <Press className="ga-button" label="Open" grab={take} onPress={() => goTo('foryou', 'library')}>Open Library</Press></div></div>;
  }
  return (
    <Focusable className="ga-discover" flow-children="column">
      <Trending all={store.trends} spots={spots} onHide={(t) => onHide('trends', t)} otherwise={<p>{says}</p>} />
      <MightLike all={store.likes} note={store.because} spots={spots} onHide={(l) => onHide('likes', l)}
        otherwise={<p>{few ? `Games show here once you've played ${MIN_QUALIFYING} games for 2 hours or more, or marked them as favourites.` : says}</p>} />
    </Focusable>
  );
}

/** #390, #436: three tabs, each on one screen. Only built when it's opened, so it costs Home nothing. */
export function ForYou() {
  const { hidden } = useSettings();
  const names = useLive(buttons);
  const removed = useLive(removedGames);
  const [tab, setTab] = useState<Tab>(lastTab);
  const [again, look] = useState(0);
  const [hides, setHides] = useState(0);
  useEffect(() => onGameClosed(() => look((n) => n + 1)), []);
  const played: Played = useMemo(() => ({ ...loadPlayed(), canPlay, hidden }), [hidden, removed, again]);
  const [device, setDevice] = useState<Device | null>(keptDevice);
  useEffect(() => {
    let here = true;
    void askDevice().then((d) => { if (here && d) setDevice((old) => (old && !again ? { ...d, games: old.games } : d)); }); // the list keeps its order while it's in use
    return () => { here = false; };
  }, [again]);
  // What the store told is taken once, on opening, so nothing moves while it's in use; only what was never there comes in when it does.
  const news = useLive(arrived);
  const [store, setStore] = useState(() => readStore(played));
  useEffect(() => { void lookAtStore(); }, []);
  useEffect(() => {
    if (!news) return;
    const now = readStore(played);
    setStore((old) => ({ sales: old.sales.length ? old.sales : now.sales, trends: old.trends.length ? old.trends : now.trends,
      ...(old.likes.length ? { likes: old.likes, because: old.because } : { likes: now.likes.filter((l) => !old.trends.some((t) => t.appid === l.appid)), because: now.because }) }));
  }, [news]);
  /** Not for me: it goes from both rows, and what comes next fills up the end. */
  const hide = useCallback((row: 'trends' | 'likes', x: Offered) => {
    const left = { ...settings.get(), hidden: [...settings.get().hidden, { appid: x.appid, tags: x.tags ?? [] }] };
    const now = readStore({ ...played, hidden: left.hidden });
    const at = store[row].findIndex((o) => o.appid === x.appid);
    leaveSpot('discover', row, (store[row][at + 1] ?? store[row][at - 1])?.appid);
    const fill = <T extends Offered>(old: T[], more: T[], others: Offered[], most: number) => {
      const stay = old.filter((o) => o.appid !== x.appid);
      return [...stay, ...more.filter((m) => ![...stay, ...others].some((o) => o.appid === m.appid))].slice(0, Math.min(most, old.length));
    };
    setStore((old) => {
      const trends = fill(old.trends, now.trends, old.likes, MOST_TRENDS);
      return { ...old, trends, likes: fill(old.likes, now.likes, trends, MOST_LIKES) };
    });
    setHides((n) => n + 1);
    settings.set({ hidden: left.hidden });
  }, [played, store]);

  // Discover is drawn anew when its games arrive or one goes. It takes the focus then only if it had it: never from the sidebar.
  const el = useRef<HTMLDivElement>(null);
  const discover = `${store.trends.length > 0 || store.likes.length > 0} ${hides}`;
  const inside = useRef(true);
  useLayoutEffect(() => {
    const page = el.current!.ownerDocument;
    const see = () => { inside.current = !page.activeElement?.closest('.ga-rail'); };
    page.addEventListener('focusin', see);
    return () => page.removeEventListener('focusin', see);
  }, []);

  const show = (id: Tab) => { lastTab = id; inside.current = true; setTab(id); };
  const step = (by: number) => { const i = TABS.findIndex(([id]) => id === tab); show(TABS[(i + by + TABS.length) % TABS.length][0]); };
  return (
    <Focusable className="ga-foryou" onButtonDown={triggers(step)} onCancelButton={() => goTo('foryou', 'home')} onCancelActionDescription="Home">
      <div className="ga-tabs" ref={el}>
        <b className="ga-key">{names.l2}</b>
        {TABS.map(([id, name]) => <span key={id} className={id === tab ? 'ga-tab ga-picked' : 'ga-tab'} aria-current={id === tab ? 'page' : undefined} onClick={() => show(id)}>{name}</span>)}
        <b className="ga-key">{names.r2}</b>
      </div>
      {tab === 'deals' && <Deals store={store} />}
      {tab === 'discover' && <Discover key={discover} store={store} take={inside.current} few={qualifying(played).length < MIN_QUALIFYING} onHide={hide} />}
      {tab === 'you' && <You played={played} device={device} />}
    </Focusable>
  );
}
