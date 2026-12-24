import { Focusable } from '@decky/ui';
import {
  Component, memo, useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState, useSyncExternalStore, type ReactNode,
} from 'react';
import type { SteamGame } from './games';
import type { Health } from './health';
import { settings } from './settings';
import { DIR_LEFT, Rail, type PageId } from './Rail';
import { posters, type Live } from './steam';
import { addStyle } from './style';

export const PREFERRED_CHILD = 4; // NavEntryPositionPreferences
export const MAINTAIN_X = 2;
const SETTLED_MS = 5000;

export const useLive = <T,>(live: Live<T>): T => useSyncExternalStore(live.subscribe, live.get);
export const useSettings = () => useSyncExternalStore(settings.subscribe, settings.get);

/** For testers: how many more times a screen fails when it's drawn (#386). Kept, so it can also fail after a restart. */
const failKey = (screen: string) => `game-atlas.fail.${screen}`;
export const failsLeft = (screen: string): number => Number(localStorage.getItem(failKey(screen))) || 0;
export const makeFail = (screen: string, times: number): void => localStorage.setItem(failKey(screen), String(times));

/** The outside of our screens: styles, text size and font, the sidebar, and the word to Health that it's up. */
export function Root({ health, page, behind, onSame, children }: {
  health: Health; page: PageId; behind?: ReactNode; onSame?(from: EventTarget | null): void; children: ReactNode;
}) {
  const { text, font } = useSettings();
  const el = useRef<HTMLDivElement>(null);
  if (failsLeft(health.screen) > 0) throw new Error(`Test: the Game Atlas ${health.screen} was asked to fail.`);
  useLayoutEffect(() => { if (el.current) addStyle(el.current.ownerDocument); }, []);
  useEffect(() => {
    health.begin();
    const timer = setTimeout(() => health.settled(), SETTLED_MS);
    return () => { clearTimeout(timer); health.left(); };
  }, []);
  const names = ['ga-root', font === 'bitcount' && 'ga-bitcount', text > 100 && 'ga-big'].filter(Boolean).join(' ');
  return (
    <div ref={el} className={names} style={{ '--t': text / 100 } as object}>
      {behind}
      <Rail page={page} onSame={onSame}>{children}</Rail>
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
export function Picture({ urls, otherwise }: { urls: string[]; otherwise: ReactNode }) {
  const [at, setAt] = useState(0);
  return at < urls.length ? <img src={urls[at]} alt="" draggable={false} decoding="async" onError={() => setAt(at + 1)} /> : <>{otherwise}</>;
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
  /** In the first column: Left opens the sidebar from here. */
  first?: boolean;
  aLabel: string;
  left?: number;
  width?: number;
  height?: number;
  onFocusGame(g: SteamGame, tile: HTMLElement | null): void;
  onA(g: SteamGame): void;
  onX(g: SteamGame): void;
  /** ☰, and what it's called in Steam's bar. */
  onMenu?(g: SteamGame, from: EventTarget | null): void;
  menuLabel?: string;
}

/** Holding Left stops at the first column: only a new press goes on to the sidebar (#396). */
export const stopHeldLeft = (e: any): void => {
  if (e?.detail?.button === DIR_LEFT && e.detail.is_repeat) { e.stopPropagation?.(); e.preventDefault?.(); }
};

/** One game: its poster, or its name when it has none. */
export const Tile = memo(function Tile(p: TileProps) {
  const { game: g } = p;
  const urls = useMemo(() => posters(g), [g.appid]);
  const focus = useCallback((e?: { currentTarget?: EventTarget | null }) => p.onFocusGame(g, (e?.currentTarget as HTMLElement) ?? null), [g, p.onFocusGame]);
  return (
    <Focusable
      className={['ga-tile', p.on && 'ga-on', p.away && 'ga-away'].filter(Boolean).join(' ')}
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
      onMenuButton={p.onMenu && ((e) => { focus(); p.onMenu!(g, e?.currentTarget ?? null); })}
      onMenuActionDescription={p.onMenu && p.menuLabel}
      onGamepadDirection={p.first ? stopHeldLeft : undefined}
    >
      <Picture key={g.appid} urls={urls} otherwise={<div className="ga-made"><div className="ga-title">{g.display_name}</div></div>} />
      {p.away && <div className="ga-away-note">SD card not in</div>}
    </Focusable>
  );
});

/** A button that shows its own focus, drawn like the mockup's. */
export function Press({ className, label, preferred, grab, first, onPress, onX, onFocused, children }: {
  className: string; label?: string; preferred?: boolean; grab?: boolean; first?: boolean; onPress(): void; onX?(): void; onFocused?(): void; children: ReactNode;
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
      onGamepadDirection={first ? stopHeldLeft : undefined}
    >
      {children}
    </Focusable>
  );
}
