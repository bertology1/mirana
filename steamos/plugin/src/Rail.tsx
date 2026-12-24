import { Focusable } from '@decky/ui';
import { useEffect, useRef, useState, useSyncExternalStore, type ReactNode } from 'react';
import { buttons, Live, loadPhoto, openForYou, openHome, openLibrary, openProfile, openSettings, photo } from './steam';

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
  settings: 'M12 9a3 3 0 1 0 0 6 3 3 0 0 0 0-6zM12 2v3M12 19v3M2 12h3M19 12h3M4.9 4.9L7 7M17 17l2.1 2.1M4.9 19.1L7 17M17 7l2.1-2.1',
  profile: 'M12 12a4 4 0 1 0 0-8 4 4 0 0 0 0 8zM4 21c0-4 4-6 8-6s8 2 8 6',
};
const PAGES: { id: PageId; name: string; open(): void }[] = [
  { id: 'home', name: 'Home', open: openHome },
  { id: 'library', name: 'Library', open: openLibrary },
  { id: 'foryou', name: 'For You', open: openForYou },
];

/** The player's photo; the drawn figure until there's one, or when none loads. */
function Photo({ urls, otherwise }: { urls: readonly string[]; otherwise: ReactNode }) {
  const [at, setAt] = useState(0);
  return at < urls.length ? <img className="ga-photo" src={urls[at]} alt="" onError={() => setAt(at + 1)} /> : otherwise;
}

function Item({ icon, name, urls, now, onFocused, onPress }: {
  icon: keyof typeof ICONS; name: string; urls?: readonly string[]; now?: boolean; onFocused(): void; onPress(from: EventTarget | null): void;
}) {
  const [on, setOn] = useState(false);
  const focus = () => { setOn(true); onFocused(); };
  const drawn = <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><path d={ICONS[icon]} /></svg>;
  return (
    <Focusable
      className={['ga-item', now && 'ga-now', on && 'ga-on'].filter(Boolean).join(' ')}
      noFocusRing
      preferredFocus={now}
      aria-label={name}
      {...({ role: 'button', 'aria-current': now ? 'page' : undefined } as object)}
      onGamepadFocus={focus}
      onFocus={focus}
      onGamepadBlur={() => setOn(false)}
      onBlur={() => setOn(false)}
      onActivate={(e) => onPress(e?.currentTarget ?? null)}
      onOKActionDescription="Open"
    >
      {urls ? <Photo key={urls.join()} urls={urls} otherwise={drawn} /> : drawn}
      <span>{name}</span>
    </Focusable>
  );
}

/**
 * #396: the sidebar, and the page beside it. The two are neighbours in one row, so Left from the first column goes to the sidebar and
 * Right comes back by Steam's own rules. It shows names while the focus is in it.
 */
export function Rail({ page, onSame, children }: { page: PageId; onSame?(from: EventTarget | null): void; children: ReactNode }) {
  const ours = useSyncExternalStore(ourPages.subscribe, ourPages.get);
  const names = useSyncExternalStore(buttons.subscribe, buttons.get);
  const face = useSyncExternalStore(photo.subscribe, photo.get);
  useEffect(() => { loadPhoto(); }, []);
  const [open, setOpen] = useState(false);
  const content = useRef<HTMLDivElement>(null);
  /** Where the focus was on the page. */
  const was = useRef<HTMLElement | null>(null);
  const moved = useRef(0);
  const left = useRef({ at: -1e9, held: false });

  const back = () => {
    const el = was.current?.isConnected ? was.current : content.current?.querySelector<HTMLElement>('.ga-tile, .ga-button, .ga-chip');
    setOpen(false);
    el?.focus();
  };
  const go = (id: PageId, start: () => void) => (from: EventTarget | null) => {
    if (id !== page) start();
    else if (onSame) onSame(from);
    else back();
  };
  const onButton = (e: any) => {
    const b = e?.detail?.button;
    if (b === DIR_LEFT) left.current = { at: performance.now(), held: !!e.detail.is_repeat };
    if ((b !== BUMPER_LEFT && b !== BUMPER_RIGHT) || e.detail.is_repeat) return;
    e.stopPropagation?.();
    const list = PAGES.filter((p) => p.id === page || ours.has(p.id));
    list[list.findIndex((p) => p.id === page) + (b === BUMPER_LEFT ? -1 : 1)]?.open();
  };
  // Holding Left stops at the first column; only a new press comes in here. This goes by where the focus was, and never by
  // onGamepadDirection: with that on an element, Steam leaves every direction to it and the D-pad stops working there.
  const inside = () => {
    const now = performance.now();
    const held = now - left.current.at < 50 ? left.current.held : now - moved.current < HELD_MS;
    if (!open && held && was.current?.isConnected) setTimeout(back); // once Steam has finished its own move
    else setOpen(true);
  };
  return (
    <Focusable className="ga-frame" flow-children="row" onButtonDown={onButton} navEntryPreferPosition={PREFERRED_CHILD}>
      <Focusable
        className={open ? 'ga-rail ga-open' : 'ga-rail'}
        flow-children="column"
        navEntryPreferPosition={PREFERRED_CHILD}
        onCancelButton={open ? back : undefined}
        onCancelActionDescription={open ? 'Close' : undefined}
      >
        <b className="ga-key">{names.l1}</b>
        {PAGES.filter((p) => p.id !== 'foryou' || ours.has('foryou')).map((p) => (
          <Item key={p.id} icon={p.id} name={p.name} now={p.id === page} onFocused={inside} onPress={go(p.id, p.open)} />
        ))}
        <b className="ga-key">{names.r1}</b>
        <div className="ga-space" />
        <Item icon="settings" name="Settings" onFocused={inside} onPress={openSettings} />
        <Item icon="profile" name="Profile" urls={face} onFocused={inside} onPress={openProfile} />
      </Focusable>
      <Focusable className="ga-content" preferredFocus>
        <div ref={content} style={{ display: 'contents' }} onFocus={(e) => { was.current = e.target as HTMLElement; moved.current = performance.now(); setOpen(false); }}>{children}</div>
      </Focusable>
      {open && <div className="ga-dim" onClick={back} />}
    </Focusable>
  );
}
