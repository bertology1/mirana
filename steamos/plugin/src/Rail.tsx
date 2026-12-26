import { Focusable } from '@decky/ui';
import { useEffect, useLayoutEffect, useRef, useState, useSyncExternalStore, type ReactNode } from 'react';
import { downloads, Live, loadPhoto, lookAtDownloads, openHome, openLibrary, openDownloads, openProfile, openStore, openSteamSettings, photo } from './steam';
import { arrive, leaveFor } from './swipe';

export type PageId = 'home' | 'library' | 'foryou';
// GamepadButton
const BUMPER_LEFT = 5;
const BUMPER_RIGHT = 6;
const DIR_LEFT = 11;
/** Reaching the sidebar this soon after the last move means Left is being held. */
const HELD_MS = 250;
const PREFERRED_CHILD = 4;

/** The pages that are ours now: L1 and R1 go to these only, as Steam's own screens can't bring you back. */
export const ourPages = new Live<ReadonlySet<PageId>>(new Set());

const ICONS = {
  home: 'M4 11l8-7 8 7M6 10v10h5v-6h2v6h5V10',
  library: 'M5 4v16M10 4v16M15 5l4 15',
  foryou: 'M12 3l2.6 5.6 6 .7-4.5 4.1 1.2 6L12 16.4 6.7 19.4l1.2-6L3.4 9.3l6-.7z',
  store: 'M5 8h14l-1 12H6L5 8zM9 8V6a3 3 0 0 1 6 0v2',
  downloads: 'M12 4v11M7 10.5l5 5 5-5M5 20h14',
  settings: 'M19.41 10.29 L21.90 10.61 L21.90 13.39 L19.41 13.71 L18.45 16.03 L19.99 18.02 L18.02 19.99 L16.03 18.45 L13.71 19.41 L13.39 21.90 L10.61 21.90 L10.29 19.41 L7.97 18.45 L5.98 19.99 L4.01 18.02 L5.55 16.03 L4.59 13.71 L2.10 13.39 L2.10 10.61 L4.59 10.29 L5.55 7.97 L4.01 5.98 L5.98 4.01 L7.97 5.55 L10.29 4.59 L10.61 2.10 L13.39 2.10 L13.71 4.59 L16.03 5.55 L18.02 4.01 L19.99 5.98 L18.45 7.97ZM12 8.8a3.2 3.2 0 1 0 0 6.4a3.2 3.2 0 0 0 0-6.4z',
  profile: 'M12 12a4 4 0 1 0 0-8 4 4 0 0 0 0 8zM4 21c0-4 4-6 8-6s8 2 8 6',
};
const PAGES: { id: PageId; name: string }[] = [{ id: 'home', name: 'Home' }, { id: 'library', name: 'Library' }, { id: 'foryou', name: 'For You' }];
/** The page of Steam's that has this view's name; For You has none. */
export const openPage = (id: PageId): void => (id === 'library' ? openLibrary() : openHome());

let change: ((to: PageId) => void) | null = null;
/** Tells the screen that's up which view is asked for. Returns how to stop. */
export function followView(f: (to: PageId) => void): () => void {
  change = f;
  return () => { if (change === f) change = null; };
}

/** A picture in place of a sign, such as the player's photo; the drawn sign until there's one, or when none loads. */
function Photo({ urls, otherwise }: { urls: readonly string[]; otherwise: ReactNode }) {
  const [at, setAt] = useState(0);
  return at < urls.length ? <img className="ga-photo" src={urls[at]} alt="" onError={() => setAt(at + 1)} /> : otherwise;
}

/** To another view, as one swipe in the sidebar's order (#431). One that isn't ours now is Steam's own page. */
export function goTo(from: PageId, to: PageId): void {
  const at = (id: PageId) => PAGES.findIndex((p) => p.id === id);
  leaveFor(to, at(to) > at(from));
  if (change && ourPages.get().has(to)) change(to); else openPage(to);
}

function Item({ icon, name, urls, now, count = 0, onFocused, onPress }: {
  icon: keyof typeof ICONS; name: string; urls?: readonly string[]; now?: boolean; count?: number; onFocused(): void; onPress(from: EventTarget | null): void;
}) {
  const [on, setOn] = useState(false);
  const focus = () => { setOn(true); onFocused(); };
  const drawn = <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><path d={ICONS[icon]} /></svg>;
  return (
    <Focusable
      className={['ga-item', now && 'ga-now', on && 'ga-on'].filter(Boolean).join(' ')}
      noFocusRing
      preferredFocus={now}
      aria-label={count ? `${name}, ${count}` : name}
      {...({ role: 'button', 'aria-current': now ? 'page' : undefined } as object)}
      onGamepadFocus={focus}
      onFocus={focus}
      onGamepadBlur={() => setOn(false)}
      onBlur={() => setOn(false)}
      onActivate={(e) => onPress(e?.currentTarget ?? null)}
      onOKActionDescription={`Open ${name}`}
    >
      {urls ? <Photo key={urls.join()} urls={urls} otherwise={drawn} /> : drawn}
      {count > 0 && <span className="ga-count" aria-hidden="true">{count > 99 ? '99+' : count}</span>}
    </Focusable>
  );
}

/**
 * #396: the sidebar, and the page beside it. The two are neighbours in one row, so Left from the first column goes to the sidebar and
 * Right or B comes back. Icons only: Steam's bar names the one in focus.
 */
export function Rail({ page, rooted, onSame, children }: {
  page: PageId; /** On Steam's Home page. */ rooted: boolean; /** The marked item was pressed; false when there's nothing to do for it. */ onSame(from: EventTarget | null): boolean; children: ReactNode;
}) {
  const ours = useSyncExternalStore(ourPages.subscribe, ourPages.get);
  const face = useSyncExternalStore(photo.subscribe, photo.get);
  const loading = useSyncExternalStore(downloads.subscribe, downloads.get);
  useEffect(() => {
    loadPhoto();
    lookAtDownloads(); // Steam doesn't tell when a game's status changes
    const timer = setInterval(lookAtDownloads, 2000);
    return () => clearInterval(timer);
  }, []);
  const inRail = useRef(false);
  const content = useRef<HTMLDivElement>(null);
  const leaving = useRef<HTMLDivElement>(null);
  useLayoutEffect(() => arrive(page, content.current!, leaving.current!), [page]);
  /** Where the focus was on the page. */
  const was = useRef<HTMLElement | null>(null);
  const moved = useRef(0);
  const left = useRef({ at: -1e9, held: false });

  const back = () => {
    const el = was.current?.isConnected ? was.current : content.current?.querySelector<HTMLElement>('.ga-tile, .ga-button, .ga-chip');
    inRail.current = false;
    el?.focus();
  };
  const go = (id: PageId) => (from: EventTarget | null) => {
    if (id !== page) goTo(page, id);
    else if (!onSame(from)) back();
  };
  const onButton = (e: any) => {
    const b = e?.detail?.button;
    if (b === DIR_LEFT) left.current = { at: performance.now(), held: !!e.detail.is_repeat };
    if ((b !== BUMPER_LEFT && b !== BUMPER_RIGHT) || e.detail.is_repeat) return;
    e.stopPropagation?.();
    const list = PAGES.filter((p) => p.id === page || ours.has(p.id));
    const next = list[list.findIndex((p) => p.id === page) + (b === BUMPER_LEFT ? -1 : 1)];
    if (next) goTo(page, next.id);
  };
  // Holding Left stops at the first column; only a new press comes in here. This goes by where the focus was, and never by
  // onGamepadDirection: with that on an element, Steam leaves every direction to it and the D-pad stops working there.
  const inside = () => {
    const now = performance.now();
    const held = now - left.current.at < 50 ? left.current.held : now - moved.current < HELD_MS;
    if (!inRail.current && held && was.current?.isConnected) setTimeout(back); // once Steam has finished its own move
    else inRail.current = true;
  };
  return (
    <Focusable className="ga-frame" flow-children="row" onButtonDown={onButton} navEntryPreferPosition={PREFERRED_CHILD}
      {...(page === 'home' && !rooted && { onCancelButton: () => {} })} /* B on Home ends there, also when it's shown on the Library's page */>
      <Focusable
        className="ga-rail"
        flow-children="column"
        navEntryPreferPosition={PREFERRED_CHILD}
        onCancelButton={back}
        onCancelActionDescription="Back"
      >
        {PAGES.filter((p) => p.id !== 'foryou' || ours.has('foryou')).map((p) => (
          <Item key={p.id} icon={p.id} name={p.name} now={p.id === page} onFocused={inside} onPress={go(p.id)} />
        ))}
        <div className="ga-divider" />
        <Item icon="store" name="Store" onFocused={inside} onPress={openStore} />
        <Item icon="downloads" name="Downloads" urls={loading.icon} count={loading.count} onFocused={inside} onPress={openDownloads} />
        <div className="ga-space" />
        <Item icon="settings" name="Settings" onFocused={inside} onPress={openSteamSettings} />
        <Item icon="profile" name="Profile" urls={face} onFocused={inside} onPress={openProfile} />
      </Focusable>
      <svg width="0" height="0" style={{ position: 'absolute' }} aria-hidden="true">
        {[8, 4, 2].map((n) => <filter key={n} id={`ga-blur-${n}`} x="0" y="-5%" width="100%" height="110%"><feGaussianBlur stdDeviation={`0 ${n}`} /></filter>)}
      </svg>
      <div ref={leaving} className="ga-leaving" aria-hidden="true" {...({ inert: '' } as object)} />
      <Focusable className="ga-content" preferredFocus>
        <div ref={content} className="ga-moves" onFocus={(e) => { was.current = e.target as HTMLElement; moved.current = performance.now(); inRail.current = false; }}>{children}</div>
      </Focusable>
    </Focusable>
  );
}
