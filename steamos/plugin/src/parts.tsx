import { Focusable } from '@decky/ui';
import {
  Component, createContext, memo, useCallback, useContext, useEffect, useLayoutEffect, useMemo, useRef, useState, useSyncExternalStore, type ReactNode,
} from 'react';
import { timePlayed, type SteamGame } from './games';
import { Backdrop } from './Backdrop';
import { openGameMenu } from './gameMenu';
import type { Health } from './health';
import { settings } from './settings';
import { Rail, type PageId } from './Rail';
import { logoAddresses, refreshLogo } from './details';
import { genre, posters, type Live } from './steam';
import { Status } from './Status';
import { isSquare, sawShape } from './shapes';
import { addStyle, barIsClear, findBar, restoreBar, watchSteamPage, watchSteamTime, type Bar } from './style';

export const [MAINTAIN_Y, PREFERRED_CHILD] = [3, 4]; // NavEntryPositionPreferences
export const MAINTAIN_X = 2;
const SETTLED_MS = 5000;

export const useLive = <T,>(live: Live<T>): T => useSyncExternalStore(live.subscribe, live.get);
export const useSettings = () => useSyncExternalStore(settings.subscribe, settings.get);

/** For testers: how many more times a screen fails when it's drawn (#386). Kept, so it can also fail after a restart. */
const failKey = (screen: string) => `game-atlas.fail.${screen}`;
export const failsLeft = (screen: string): number => Number(localStorage.getItem(failKey(screen))) || 0;
const makeFail = (screen: string, times: number): void => localStorage.setItem(failKey(screen), String(times));

const TRIGGER_LEFT = 7; // GamepadButton
const TRIGGER_RIGHT = 8;
/** L2 and R2 step through what a view is divided in. */
export const triggers = (step: (by: 1 | -1) => void) => (e: any): void => {
  const b = e?.detail?.button;
  if ((b !== TRIGGER_LEFT && b !== TRIGGER_RIGHT) || e.detail.is_repeat) return;
  e.stopPropagation?.();
  step(b === TRIGGER_LEFT ? -1 : 1);
};

/** Steam's bottom bar, as last seen. */
let lastBar: Bar = { colour: '#000', height: null };
/** For a bug report: what we found of it. */
export const barFound = (): string => (lastBar.height === null ? 'not found' : `${lastBar.colour} ${Math.round(lastBar.height)} px${lastBar.clear ? ', see-through' : ''}`);

interface Shell { behind(game: SteamGame | null, still: boolean): void; same: { current: ((from: EventTarget | null) => void) | null } }
const ShellOf = createContext<Shell>({ behind() {}, same: { current: null } });
/** The game behind this view. Without one, what's there stays. */
export function useBehind(game: SteamGame | null, still = false): void {
  const { behind } = useContext(ShellOf);
  useLayoutEffect(() => behind(game, still), [game, still]);
}
/** What A on this view's own item in the sidebar does. */
export function useSame(f: (from: EventTarget | null) => void): void {
  const { same } = useContext(ShellOf);
  useLayoutEffect(() => { same.current = f; return () => { if (same.current === f) same.current = null; }; });
}

/** Tells Health that a view is up. */
export function Up({ health, children }: { health: Health; children: ReactNode }) {
  if (failsLeft(health.screen) > 0) throw new Error(`Test: the Game Atlas ${health.screen} was asked to fail.`);
  useEffect(() => {
    health.begin();
    const timer = setTimeout(() => health.settled(), SETTLED_MS);
    return () => { clearTimeout(timer); health.left(); };
  }, []);
  return children;
}

/** What stays while the views change (#431): styles, text size and font, the backdrop, the sidebar and the status. */
export function Root({ page, rooted, children }: { page: PageId; rooted: boolean; children: ReactNode }) {
  const [behind, setBehind] = useState<{ game: SteamGame; still: boolean } | null>(null);
  const shell = useMemo<Shell>(() => ({
    behind: (game, still) => setBehind((old) => (game ? { game, still } : old && { ...old, still })),
    same: { current: null },
  }), []);
  const { text, font } = useSettings();
  const el = useRef<HTMLDivElement>(null);
  const [bar, setBar] = useState(lastBar);
  const [twice, setTwice] = useState(false);
  useLayoutEffect(() => { if (el.current) addStyle(el.current.ownerDocument); }, []);
  // Steam's bottom bar may not be drawn yet when we are, and it can be drawn anew. Before the first paint, so it doesn't flash between our pages.
  useLayoutEffect(() => {
    const page = el.current!.ownerDocument;
    // What was found and made see-through stays as it is; a further part of the bar can still turn up.
    const look = () => {
      if (page.visibilityState === 'hidden' || !el.current) return;
      const b = findBar(el.current);
      if (b) setBar(lastBar = b);
      else if (!barIsClear(page)) lastBar = { ...lastBar, clear: false }; // for a bug report
    };
    look();
    // Never given up: whatever went wrong once, the next look puts it right.
    const watch = setInterval(() => { if (!barIsClear(page)) look(); }, 2000);
    const timers = [600, 2500].map((ms) => setTimeout(look, ms));
    const unwatch = watchSteamPage(el.current!, look, () => !barIsClear(page));
    return () => { timers.forEach(clearTimeout); clearInterval(watch); unwatch(); restoreBar(page); };
  }, []);
  useLayoutEffect(() => watchSteamTime(el.current!, setTwice), []);
  const names = ['ga-root', font === 'bitcount' && 'ga-bitcount', text > 100 && 'ga-big', text >= 150 && 'ga-large'].filter(Boolean).join(' ');
  return (
    <div ref={el} className={names} style={{ '--t': text / 100, ...(bar.height !== null && { '--foot': `${bar.height}px` }) } as object}>
      {behind && <Backdrop game={behind.game} still={behind.still} />}
      <Rail page={page} rooted={rooted} onSame={(from) => { shell.same.current?.(from); return !!shell.same.current; }}>
        <ShellOf.Provider value={shell}>{children}</ShellOf.Provider>
      </Rail>
      {!twice && <Status />}
    </div>
  );
}

/** An error in our screen hands it back to Steam's (#386). */
export class Guard extends Component<{ steamScreen: ReactNode; health: Health; children: ReactNode }, { failed: boolean }> {
  state = { failed: false };
  static getDerivedStateFromError() { return { failed: true }; }
  componentDidCatch(error: Error) {
    const { health } = this.props;
    const left = failsLeft(health.screen);
    if (left > 0) makeFail(health.screen, left - 1); // not where it's thrown: React draws once more before giving up
    console.error(`[Game Atlas] ${health.screen}`, error);
    health.fail(`The Game Atlas ${health.screen} had an error: ${error?.message ?? error}`);
  }
  render() { return this.state.failed ? this.props.steamScreen : this.props.children; }
}

/** The first picture that loads, or `otherwise` when none does. */
export function Picture({ urls, alt = '', otherwise, onShape, onPicture }: {
  urls: string[]; alt?: string; otherwise: ReactNode; onShape?(width: number, height: number): void; onPicture?(img: HTMLImageElement): void;
}) {
  const [at, setAt] = useState(0);
  return at < urls.length ? <img src={urls[at]} alt={alt} draggable={false} decoding="async" onError={() => setAt(at + 1)}
    onLoad={(onShape || onPicture) && ((e) => { onShape?.(e.currentTarget.naturalWidth, e.currentTarget.naturalHeight); onPicture?.(e.currentTarget); })} /> : <>{otherwise}</>;
}

/** Where the picture isn't blank, by address. */
const inkOf = new Map<string, string>();
function sawInk(img: HTMLImageElement): boolean {
  const url = img.getAttribute('src')!;
  if (inkOf.has(url)) return false;
  let ink = 'none';
  try {
    const w = Math.min(200, img.naturalWidth);
    const h = Math.max(1, Math.round((w * img.naturalHeight) / img.naturalWidth));
    const canvas = Object.assign(img.ownerDocument.createElement('canvas'), { width: w, height: h });
    const c = canvas.getContext('2d', { willReadFrequently: true })!;
    c.drawImage(img, 0, 0, w, h);
    const { data } = c.getImageData(0, 0, w, h);
    let [left, top, right, bottom] = [w, h, -1, -1];
    for (let i = 3, n = 0; i < data.length; i += 4, n++) {
      if (data[i] < 40) continue;
      const [x, y] = [n % w, Math.floor(n / w)];
      left = Math.min(left, x); right = Math.max(right, x); top = Math.min(top, y); bottom = Math.max(bottom, y);
    }
    if (right >= 0) ink = `inset(${[top / h, 1 - (right + 1) / w, 1 - (bottom + 1) / h, left / w].map((v) => `${(v * 100).toFixed(1)}%`).join(' ')})`;
  } catch { /* from another site, so it can't be read: shown whole */ }
  inkOf.set(url, ink);
  if (inkOf.size > 2000) inkOf.clear();
  return ink !== 'none';
}

/** The focused game's name: its logo, or the name in text when it has none. */
export function Name({ game }: { game: SteamGame }) {
  const [again, look] = useState(0);
  const urls = useMemo(() => logoAddresses(game), [game.appid, again]);
  // The kept logo shows at once; a moment later we look whether the player has chosen another.
  useEffect(() => {
    let here = true;
    const timer = setTimeout(() => refreshLogo(game).then((other) => { if (here && other) look((n) => n + 1); }), 1200);
    return () => { here = false; clearTimeout(timer); };
  }, [game.appid]);
  // Stage Left lines the logo up with the tiles, so blank space around it in the picture doesn't count there (#424).
  const [, seen] = useState(0);
  const inked = urls.map((u) => inkOf.get(u)).find(Boolean);
  return (
    <h1 className="ga-name" aria-label={game.display_name} style={inked ? { '--ink': inked } as object : undefined}>
      <Picture key={`${game.appid}.${again}`} urls={urls} alt={game.display_name} onPicture={(img) => { if (sawInk(img)) seen((n) => n + 1); }} otherwise={<span className="ga-title">{game.display_name}</span>} />
    </h1>
  );
}

const FACTS = {
  clock: 'M12 3a9 9 0 1 0 0 18a9 9 0 0 0 0-18zM12 7v5l3.5 2',
  tag: 'M20.6 13.4l-7.2 7.2a2 2 0 0 1-2.8 0L3 13V3h10l7.6 7.6a2 2 0 0 1 0 2.8zM7.5 7.5h.01',
};
/** The time played and the genre, each with its icon, always on one line. */
export function Facts({ game }: { game: SteamGame }) {
  const facts = [['clock', timePlayed(game)], ['tag', genre(game)]] as const;
  return (
    <div className="ga-facts">
      {facts.map(([icon, text]) => text && (
        <span key={icon}>
          <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><path d={FACTS[icon]} /></svg>
          <b>{text}</b>
        </span>
      ))}
    </div>
  );
}

export interface TileProps {
  game: SteamGame;
  /** Shown as focused. */
  on: boolean;
  /** Where focus goes when it enters the row. */
  preferred: boolean;
  /** Takes the focus when it appears. */
  grab: boolean;
  away?: boolean;
  aLabel: string;
  /** On the artwork, for a game that isn't installed: a download sign, with these words if there are any. */
  tag?: string;
  left?: number;
  width?: number;
  height?: number;
  /** The shape of a grid's cells; in a row each tile has its picture's. */
  cell?: 'square' | 'poster' | 'fill';
  onFocusGame(g: SteamGame, tile: HTMLElement | null): void;
  onA(g: SteamGame): void;
  onX(g: SteamGame): void;
  /** Y, and what it's called in Steam's bar. */
  onY?(g: SteamGame, from: EventTarget | null): void;
  yLabel?: string;
}

/**
 * Around a row that scrolls sideways: it fades out before the sidebar, as softly as the place of the selected game allows, and at the
 * right edge for as long as there's more to come (#429).
 */
export function Veil({ children }: { children: ReactNode }) {
  const el = useRef<HTMLDivElement>(null);
  useLayoutEffect(() => {
    const here = el.current!;
    const win = here.ownerDocument.defaultView!;
    let tile: Element | null = null;
    const set = () => {
      tile = here.querySelector('.ga-tile.ga-on') ?? (tile?.isConnected ? tile : null);
      const u = Math.min(win.innerWidth / 1920, win.innerHeight / 1200);
      const left = tile ? tile.getBoundingClientRect().left - 12 * u : 0;
      here.style.setProperty('--veil', `${Math.round(Math.min(400 * u, Math.max(228 * u, left)))}px`);
      const row = here.firstElementChild;
      const rest = row ? row.scrollWidth - row.clientWidth - row.scrollLeft : 0;
      here.style.setProperty('--lead', `${Math.round(Math.min(60 * u, row?.scrollLeft ?? 0))}px`);
      here.style.setProperty('--cut', `${Math.round(Math.min(160 * u, Math.max(0, rest)))}px`);
    };
    const focused = (e: Event) => { tile = (e.target as Element).closest?.('.ga-tile') ?? tile; win.requestAnimationFrame?.(set); };
    here.addEventListener('scroll', set, { capture: true, passive: true });
    here.addEventListener('focusin', focused);
    // Our styles come after this the first time, and the screen can change.
    const Watch = (win as any).ResizeObserver;
    const watch = Watch ? new Watch(set) : null;
    if (here.firstElementChild) watch?.observe(here.firstElementChild);
    return () => { watch?.disconnect(); here.removeEventListener('scroll', set, { capture: true }); here.removeEventListener('focusin', focused); };
  }, []);
  return <div ref={el} className="ga-veil">{children}</div>;
}

/** One game: its poster, or its name when it has none. */
export const Tile = memo(function Tile(p: TileProps) {
  const { game: g } = p;
  const urls = useMemo(() => posters(g), [g.appid]);
  const [square, setSquare] = useState(() => isSquare(g.appid));
  const shape = p.cell === 'fill' ? false : p.cell ? (p.cell === 'square') !== square && 'ga-odd' : square && 'ga-square';
  const focus = useCallback((e?: { currentTarget?: EventTarget | null }) => p.onFocusGame(g, (e?.currentTarget as HTMLElement) ?? null), [g, p.onFocusGame]);
  return (
    <Focusable
      className={['ga-tile', p.on && 'ga-on', p.away && 'ga-away', shape].filter(Boolean).join(' ')}
      style={p.width ? { left: p.left, width: p.width, height: p.height } : undefined}
      noFocusRing
      preferredFocus={p.preferred}
      {...({ autoFocus: p.grab } as object)}
      aria-label={g.display_name}
      onGamepadFocus={focus}
      onFocus={focus}
      onActivate={() => { focus(); p.onA(g); }}
      onOKActionDescription={p.aLabel}
      onSecondaryButton={() => { focus(); p.onX(g); }}
      onSecondaryActionDescription="Game page"
      onOptionsButton={p.onY && ((e) => { focus(); p.onY!(g, (e?.currentTarget as EventTarget) ?? null); })}
      onOptionsActionDescription={p.onY && p.yLabel}
      onMenuButton={(e) => { focus(); openGameMenu(g, (e?.currentTarget as EventTarget) ?? null); }}
      onMenuActionDescription="Menu"
    >
      <Picture key={g.appid} urls={urls} onShape={(w, h) => setSquare(sawShape(g.appid, w, h))} otherwise={<div className="ga-made"><div className="ga-title">{g.display_name}</div></div>} />
      {p.tag !== undefined && (
        <div className={p.tag ? 'ga-tag' : 'ga-tag ga-round'}>
          <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.4" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><path d="M12 4v11M7 10.5l5 5 5-5M5 20h14" /></svg>
          {p.tag}
        </div>
      )}
      {p.away && <div className="ga-away-note">SD card not in</div>}
    </Focusable>
  );
});

/** A button that shows its own focus, drawn like the mockup's. */
export function Press({ className, label, preferred, grab, game, onPress, onX, onFocused, children }: {
  /** The game it's about: ☰ opens its menu. */
  game?: SteamGame;
  className: string; label?: string; preferred?: boolean; grab?: boolean; onPress(): void; onX?(): void; onFocused?(): void; children: ReactNode;
}) {
  const [on, setOn] = useState(false);
  const focus = () => { setOn(true); onFocused?.(); };
  return (
    <Focusable
      className={on ? `${className} ga-on` : className}
      noFocusRing
      preferredFocus={preferred}
      {...({ autoFocus: grab, role: 'button' } as object)}
      onGamepadFocus={focus}
      onFocus={focus}
      onGamepadBlur={() => setOn(false)}
      onBlur={() => setOn(false)}
      onActivate={onPress}
      onOKActionDescription={label}
      onSecondaryButton={onX}
      onSecondaryActionDescription={onX && 'Game page'}
      onMenuButton={game && ((e) => openGameMenu(game, (e?.currentTarget as EventTarget) ?? null))}
      onMenuActionDescription={game && 'Menu'}
    >
      {children}
    </Focusable>
  );
}
