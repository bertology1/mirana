import { routerHook } from '@decky/api';
import { Focusable } from '@decky/ui';
import { Component, useEffect, useLayoutEffect, useRef, type ReactNode } from 'react';
import type { SteamGame } from './games';
import { useLive, useSettings } from './parts';
import { settings } from './settings';
import { followLaunch, Live, onPlay } from './steam';
import { addStyle } from './style';

/**
 * #408, a test: a plain splash from A until the game is there. Off unless it's switched on in the panel. It must never cover a prompt or
 * hold the player up, so it goes at the first sign of one, and in any case after a while. What happened is kept for the panel, to learn
 * from on a device what Steam says and when.
 */
const LIMIT_MS = 30_000;
/** The process runs before its window is up. When nothing tells about the window, this is long enough after. */
const RUNNING_MS = 10_000;
const NAME = 'GameAtlasSplash';
/** Steam's steps on the way to a game that have something to read or press. */
const ASKS = /Show(?!Interstitial)|Eula|Conflict|Pending|Fail|Cancel|Error/i;
/** Steps every start goes through, mostly at once. Only when Steam stays at one is there something to see (#414). */
const MAY_ASK = /Interstitial|Shader/i;
const STAYS_MS = 1000;
const DIALOGS = '.DialogContent, .ModalPosition, [class*="ModalOverlayContent"], [role="dialog"], [role="alertdialog"], dialog[open]';

const up = new Live<SteamGame | null>(null);
/** What happened last time, for the panel. */
export const splashLog = new Live('');
let stop: (() => void) | null = null;
let lines: string[] = [];
let began = 0;
let running = false;

function note(what: string): void {
  if (lines.length >= 40) return;
  lines.push(`${((performance.now() - began) / 1000).toFixed(1)} s ${what}`);
  splashLog.set(lines.join('; '));
}

const nameOf = (el: Element): string => `${el.tagName.toLowerCase()} ${el.getAttribute('class') ?? ''}`.trim().slice(0, 50);

function close(why: string): void {
  if (!up.get()) return;
  note(`closed: ${why}`);
  up.set(null);
}

function start(game: SteamGame): void {
  close('another game');
  stop?.();
  began = performance.now();
  lines = [];
  running = false;
  let timers: ReturnType<typeof setTimeout>[] = [];
  let staying: ReturnType<typeof setTimeout> | undefined;
  const unfollow = followLaunch({
    asks: (what) => { note(`Steam asks: ${what}`); close('a prompt'); },
    error: (what) => { note(`error: ${what}`); close('an error'); },
    step: (what) => {
      note(what);
      clearTimeout(staying);
      if (ASKS.test(what)) close('a prompt');
      else if (MAY_ASK.test(what)) timers.push(staying = setTimeout(() => close(`Steam stayed at ${what}`), STAYS_MS));
    },
    running: (on) => {
      note(on ? 'running' : 'ended');
      running = on;
      if (on) timers.push(setTimeout(() => close('running for a while'), RUNNING_MS)); else close('the game ended');
    },
    // Heard wherever the focus is. A moment later, so the press isn't also a B on the page below.
    back: () => timers.push(setTimeout(() => close('B'), 150)),
  });
  if (!unfollow) { splashLog.set("not shown: this version of Steam doesn't tell about its prompts"); return; }
  timers.push(setTimeout(() => close('time limit'), LIMIT_MS));
  stop = () => { unfollow(); timers.forEach(clearTimeout); timers = []; stop = null; };
  // Followed on after it closed, to see what comes late.
  timers.push(setTimeout(() => stop?.(), LIMIT_MS * 2));
  note('shown');
  up.set(game);
}

function Plain({ game }: { game: SteamGame }) {
  const el = useRef<HTMLDivElement>(null);
  const { font } = useSettings();
  useLayoutEffect(() => {
    const page = el.current!.ownerDocument;
    const win = page.defaultView!;
    addStyle(page);
    const before = page.activeElement as HTMLElement | null;
    const splash = el.current!;
    splash.querySelector<HTMLElement>('.ga-starting')?.focus({ preventScroll: true }); // not autoFocus: that comes before we know where the focus was
    const dialogs = () => [...page.querySelectorAll(DIALOGS)].filter((d) => !splash.contains(d) && d.getClientRects().length > 0);
    const there = new Set(dialogs());
    let last = page.activeElement;
    let over = '';
    const watch = setInterval(() => {
      const dialog = dialogs().find((d) => !there.has(d));
      if (dialog) { note(`a dialog came up: ${nameOf(dialog)}`); return close('a prompt'); }
      // Whether it's seen at all: Steam's own launch screen may lie over it.
      const top = page.elementFromPoint?.(win.innerWidth / 2, win.innerHeight / 2) ?? null;
      const cover = top && !splash.contains(top) ? nameOf(top) : '';
      if (cover !== over) note(cover ? `covered by ${cover}` : 'on top again');
      over = cover;
      const now = page.activeElement;
      if (now !== last && now && !splash.contains(now)) note(`focus went to ${nameOf(now)}`);
      last = now;
    }, 150);
    // Which of these tells that the game's window is up is one of the questions.
    const away = (what: string) => () => { note(what); if (running) close(what); };
    const [blur, hidden] = [away('window lost the focus'), () => { if (page.visibilityState === 'hidden') away('window hidden')(); }];
    win.addEventListener('blur', blur);
    page.addEventListener('visibilitychange', hidden);
    return () => {
      clearInterval(watch);
      win.removeEventListener('blur', blur);
      page.removeEventListener('visibilitychange', hidden);
      const had = splash.contains(page.activeElement);
      setTimeout(() => { if ((had || page.activeElement === page.body) && before?.isConnected) before.focus({ preventScroll: true }); });
    };
  }, []);
  return (
    <div ref={el} className={font === 'bitcount' ? 'ga-root ga-bitcount ga-splash' : 'ga-root ga-splash'}>
      <Focusable className="ga-starting" noFocusRing {...({ role: 'status' } as object)} onActivate={() => {}} onClick={() => close('a tap')}
        onOKActionDescription="" onCancelButton={() => close('B')} onCancelActionDescription="Back to Game Atlas">
        <h1 className="ga-title">{game.display_name}</h1>
        <p>Starting…</p>
        <p className="ga-hint"><b className="ga-key">B</b> Back to Game Atlas</p>
      </Focusable>
    </div>
  );
}

class Safe extends Component<{ children: ReactNode }, { failed: boolean }> {
  state = { failed: false };
  static getDerivedStateFromError() { return { failed: true }; }
  componentDidCatch(e: Error) { note(`failed: ${e?.message ?? e}`); up.set(null); }
  render() { return this.state.failed ? null : this.props.children; }
}

function Splash() {
  const game = useLive(up);
  // Whatever happened, it never outlives its switch.
  useEffect(() => () => close('switched off'), []);
  return game && <Safe><Plain key={game.appid} game={game} /></Safe>;
}

export const canSplash = (): boolean => typeof (routerHook as any)?.addGlobalComponent === 'function';

/** Nothing of it is in Steam while it's switched off. Returns how to take it out. */
export function splashFollowsSwitch(): () => void {
  let there = false;
  const set = (on: boolean) => {
    if (on === there || !canSplash()) return;
    there = on;
    if (on) { routerHook.addGlobalComponent(NAME, Splash); onPlay(start); return; }
    onPlay(null);
    close('switched off');
    stop?.();
    routerHook.removeGlobalComponent(NAME);
  };
  const look = () => set(settings.get().splash);
  look();
  const unwatch = settings.subscribe(look);
  return () => { unwatch(); set(false); };
}
