import { Focusable } from '@decky/ui';
import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react';
import { Buzz } from './Buzz';
import { askDevice, keptDevice, type Device } from './device';
import { triggers, useLive, useSettings } from './parts';
import { goTo } from './Rail';
import type { Played } from './recommend';
import { ComingUp, SaleBanner } from './SaleBanner';
import { settings } from './settings';
import { arrived, CHARTS, chartsNow, likesFor, look as lookAtStore, salesNow, wishlistSays, type Charts, type Like, type Sale } from './shop';
import { leaveSpot, useSpots } from './spots';
import { OnSale } from './StoreRows';
import { buttons, canPlay, loadPlayed, onGameClosed, removedGames } from './steam';
import { You } from './You';

/** #436: in the order L2 and R2 step through them. */
const TABS = [['deals', 'Deals'], ['buzz', 'Buzz'], ['you', 'You']] as const;
type Tab = (typeof TABS)[number][0];
let lastTab: Tab = 'deals';

interface Store { sales: Sale[]; charts: Charts; likes: Like[] }
const readStore = (p: Played): Store => ({ sales: salesNow(), charts: chartsNow(), likes: likesFor(p) });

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

/** #390, #436: three tabs, each on one screen. Only built when it's opened, so it costs Home nothing. */
export function ForYou() {
  const { hidden } = useSettings();
  const names = useLive(buttons);
  const removed = useLive(removedGames);
  const [tab, setTab] = useState<Tab>(lastTab);
  const [again, look] = useState(0);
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
    const charts = (old: Charts) => Object.fromEntries(CHARTS.map((c) => [c, old[c].length ? old[c] : now.charts[c]])) as Charts;
    setStore((old) => ({ sales: old.sales.length ? old.sales : now.sales, charts: charts(old.charts), likes: old.likes.length ? old.likes : now.likes }));
  }, [news]);
  /** Not for me: it goes from the row, and what comes next fills up the end. */
  const hide = useCallback((x: Like) => {
    const hidden = [...settings.get().hidden, { appid: x.appid, tags: x.tags }];
    const at = store.likes.findIndex((l) => l.appid === x.appid);
    leaveSpot('you', 'likes', (store.likes[at + 1] ?? store.likes[at - 1])?.appid);
    const stay = store.likes.filter((l) => l !== x);
    const more = likesFor({ ...played, hidden }).filter((m) => !stay.some((l) => l.appid === m.appid));
    setStore({ ...store, likes: [...stay, ...more].slice(0, store.likes.length) });
    settings.set({ hidden });
  }, [played, store]);

  // Buzz and You are drawn anew when their games arrive. They take the focus then only if they had it: never from the sidebar.
  const el = useRef<HTMLDivElement>(null);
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
      {tab === 'buzz' && <Buzz key={String(CHARTS.some((c) => store.charts[c].length))} charts={store.charts} take={inside.current} />}
      {tab === 'you' && <You played={played} device={device} likes={store.likes} onHide={hide} take={inside} />}
    </Focusable>
  );
}
