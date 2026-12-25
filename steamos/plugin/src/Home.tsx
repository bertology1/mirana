import { Focusable } from '@decky/ui';
import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState, useSyncExternalStore, type FocusEvent, type ReactNode } from 'react';
import { Backdrop } from './Backdrop';
import { description, keptDescription } from './details';
import { focusIndex, type SteamGame } from './games';
import { FOUR, Grid, SIX, type GridShape } from './Grid';
import type { Health } from './health';
import { Panels } from './Panels';
import { toInstall } from './recommend';
import type { Layout, NotForMe } from './settings';
import { mostlySquare } from './shapes';
import { standIn } from './standIn';
import { Facts, Guard, Name, PREFERRED_CHILD, Press, Root, Tile, useLive, useSettings, Veil } from './parts';
import {
  downloads, install, installedApps, libraryLoaded, loadGames, loadPlayed, missingParts, onGameClosed, openDownloads, openGamePage, openLibrary, ownedGames, play,
} from './steam';

const LOAD_TRIES = 40; // 20 s
const REST_MS = 250;

/** The game focused last, for coming back from a game, its page, or sleep, and for another layout. */
let lastApp: number | null = null;
/** Each layout's own place, for when it doesn't show that game. */
const places: Partial<Record<Layout, number>> = {};

/** The value, once it has stopped changing for a moment: the picture and text wait until the player rests on a game. */
export function useRested<T>(value: T): T {
  const [rested, setRested] = useState(value);
  useEffect(() => {
    if (value === rested) return;
    const timer = setTimeout(() => setRested(value), REST_MS);
    return () => clearTimeout(timer);
  }, [value]);
  return rested;
}

/** As many lines as there's room for between the facts and the panels below, never part of one. */
function useLines(on: boolean) {
  const el = useRef<HTMLDivElement>(null);
  useLayoutEffect(() => {
    const room = el.current;
    const text = room?.firstElementChild as HTMLElement | null;
    const win = room?.ownerDocument.defaultView as any;
    if (!on || !room || !text || !win) return;
    const look = () => {
      const line = parseFloat(win.getComputedStyle(text).lineHeight);
      if (!room.clientHeight || !line) return;
      const lines = Math.min(7, Math.floor((room.clientHeight + 1) / line));
      text.style.setProperty('-webkit-line-clamp', String(Math.max(1, lines)));
      text.style.visibility = lines ? '' : 'hidden';
    };
    look();
    const watch = win.ResizeObserver ? new win.ResizeObserver(look) : null;
    watch?.observe(room);
    return () => watch?.disconnect();
  }, [on]);
  return el;
}

function About({ game, panels = false }: { game: SteamGame; panels?: boolean }) {
  const room = useLines(panels);
  const rested = useRested(game);
  const [text, setText] = useState({ appid: 0, text: '' });
  useEffect(() => {
    let here = true;
    description(rested).then((t) => { if (here) setText({ appid: rested.appid, text: t }); });
    return () => { here = false; };
  }, [rested.appid]);
  return (
    <>
      <Name game={game} />
      <Facts game={game} />
      <div ref={room} className="ga-room"><p className="ga-text">{text.appid === game.appid ? text.text : keptDescription(game.appid)}</p></div>
      {panels && <Panels game={game} />}
    </>
  );
}

function Row({ games, start, now, on, onFocus, onLeave }: {
  games: SteamGame[]; start: number; now: SteamGame; on: boolean; onFocus(g: SteamGame): void; onLeave(): void;
}) {
  const focus = useCallback((g: SteamGame, tile: HTMLElement | null) => {
    onFocus(g);
    // Gliding is for the next tile. With the D-pad held it falls behind, so a tile that's out of sight is shown at once.
    const at = tile?.getBoundingClientRect();
    const width = tile?.ownerDocument.defaultView?.innerWidth ?? 0;
    const near = !!at && at.left > -at.width && at.right < width + at.width;
    tile?.scrollIntoView?.({ inline: 'nearest', block: 'nearest', behavior: near ? 'smooth' : 'auto' });
  }, [onFocus]);
  return (
    <Veil>
      <Focusable className="ga-row" flow-children="row" navEntryPreferPosition={PREFERRED_CHILD}
        onBlur={(e: FocusEvent) => { if (e.relatedTarget && !e.currentTarget.contains(e.relatedTarget as Node)) onLeave(); }}>
        {games.map((g, i) => (
          <Tile key={g.appid} game={g} on={on && g === now} preferred={g === now} grab={i === start} aLabel="Play"
            onFocusGame={focus} onA={play} onX={openGamePage} />
        ))}
      </Focusable>
    </Veil>
  );
}

/** #397: the four layouts. The same game and details, arranged in another way. */
function Games({ games, more, layout, square, health }: { games: SteamGame[]; /** Not installed. */ more: SteamGame[]; layout: Layout; square: boolean; health: Health }) {
  const [start] = useState(() => { // focus is taken once, on opening
    const at = games.findIndex((g) => g.appid === lastApp);
    return at >= 0 ? at : focusIndex(games, places[layout] ?? null);
  });
  const [picked, setPicked] = useState(games[start].appid);
  const [inTiles, setInTiles] = useState(true);
  const game = games.find((g) => g.appid === picked) ?? games[0];
  const rested = useRested(game);
  const focus = useCallback((g: SteamGame) => {
    lastApp = places[layout] = g.appid;
    setPicked(g.appid);
    setInTiles(true);
  }, [layout]);
  const leave = () => setInTiles(false);
  const row = <Row games={games} start={start} now={game} on={inTiles} onFocus={focus} onLeave={leave} />;
  const about = <div className="ga-about"><About game={game} panels={layout === 'stage'} /></div>;
  const { apps: coming } = useLive(downloads);
  const isMore = (g: SteamGame) => more.includes(g);
  const isComing = (g: SteamGame) => coming.includes(g.appid);
  const press = (g: SteamGame) => (!isMore(g) ? play(g) : isComing(g) ? openDownloads() : install(g));
  const grid = (shape: GridShape) => (
    <Grid games={games} shape={shape} square={square && layout === 'stage'} start={start} grab empty="" label={(g) => (!isMore(g) ? 'Play' : isComing(g) ? 'Downloads' : 'Install')}
      tag={(g) => (isMore(g) ? (isComing(g) ? 'Installing' : 'Install') : undefined)} onFocusGame={focus} onA={press} onX={openGamePage} />
  );
  const page = {
    shelf: () => <div className="ga-page">{row}{about}</div>,
    footlights: () => <div className="ga-page">{about}{row}</div>,
    wall: () => (
      <div className="ga-page">
        <div className="ga-strip"><Name game={game} /><Facts game={game} /></div>
        {grid(SIX)}
      </div>
    ),
    stage: () => <div className="ga-page">{about}<div className="ga-side">{grid(FOUR)}</div></div>,
  }[layout];
  return (
    <Root health={health} page="home" behind={<Backdrop game={rested} />}>
      <div className={`ga-home ga-${layout}`}>{page()}</div>
    </Root>
  );
}

/** #421: the tiles on Stage Left's first screen, rows that show in part included: three rows of posters, four of squares. */
const screenful = (square: boolean) => FOUR.columns * (square ? 4 : 3);
function gamesToInstall(installed: number, square: boolean, hidden: NotForMe[]): SteamGame[] {
  const free = screenful(square) - installed;
  if (!installed || free <= 0) return [];
  try { return toInstall({ ...loadPlayed(), hidden }, ownedGames(), free); } catch (e) { console.error('[Game Atlas] games to install', e); return []; }
}

/** Steam has no installed games. The page fills by itself: the next look finds them. */
function None() {
  return (
    <Focusable className="ga-none">
      <h1 className="ga-title">No games installed</h1>
      <div>Install a game from your library and it shows here.</div>
      <Press className="ga-button ga-main" label="Open" grab onPress={openLibrary}>Open Library</Press>
    </Focusable>
  );
}

/** What stops our Home from showing although it's on; for the panel. */
export const status = { seen: false, waiting: '' };

const showsAll = (layout: Layout) => layout === 'wall' || layout === 'stage';

function read(layout: Layout): SteamGame[] | null {
  try {
    const missing = missingParts();
    status.waiting = missing.length ? `This version of Steam doesn't offer ${missing.join(', ')}.` : '';
    return missing.length ? null : loadGames(showsAll(layout));
  } catch (e) {
    console.error('[Game Atlas] games', e);
    status.waiting = "Steam's game list couldn't be read.";
    return null;
  }
}

/**
 * Stands where Steam's Home was. Steam's is drawn exactly as Steam made it while ours is off, broken or not ready;
 * while ours is up Steam's isn't loaded at all, so the controller can't reach it.
 */
function Gate({ steamScreen, health }: { steamScreen: ReactNode; health: Health }) {
  const active = useSyncExternalStore(health.subscribe, () => health.active);
  const { layout, square, hidden } = useSettings();
  const most = useLive(mostlySquare);
  const [again, look] = useState(0);
  const apps = useLive(installedApps); // a game was installed or uninstalled
  // Steam's folders list a game from the start of its download; that it's done shows as the queue changes, with the mark a moment later.
  const queue = useLive(downloads).apps.join();
  useEffect(() => {
    if (!active || layout !== 'stage') return;
    const timer = setTimeout(() => look((n) => n + 1), 3000);
    return () => clearTimeout(timer);
  }, [queue]);
  // Read together with the layout, so a layout is never drawn with another one's games.
  const games = useMemo(() => (active ? read(layout) ?? [] : []), [active, layout, again, apps]);
  const more = useMemo(() => (layout === 'stage' ? gamesToInstall(games.length, square || most, hidden) : []), [games, layout, square || most, hidden]);
  // With games to install on it, the page starts anew when one has been: its tile moves, and the focus with it.
  const turn = `${layout} ${more.length ? games.length : 'full'}`;
  const [none, setNone] = useState(false);
  status.seen = true;

  // Right after Steam starts its library isn't loaded yet: look again for a while. Only a loaded library can be empty.
  useEffect(() => {
    if (!active || games.length) return;
    let tries = 0;
    const timer = setInterval(() => {
      const found = read(layout);
      if (found?.length) { look((n) => n + 1); setNone(false); }
      else if (++tries >= LOAD_TRIES && found && libraryLoaded()) setNone(true);
      if (found?.length || (tries >= LOAD_TRIES && !(found && libraryLoaded()))) clearInterval(timer);
    }, none ? 5000 : 500);
    return () => clearInterval(timer);
  }, [active, games.length, none]);

  // A game that just closed moves to the front.
  useEffect(() => (active ? onGameClosed(() => look((n) => n + 1)) : undefined), [active]);

  if (!active || (!games.length && !none)) return <>{steamScreen}</>;
  return (
    <Guard steamScreen={steamScreen} health={health}>
      {games.length ? <Games key={turn} games={more.length ? [...games, ...more] : games} more={more} layout={layout} square={square} health={health} /> : <Root health={health} page="home"><None /></Root>}
    </Guard>
  );
}
export const Home = standIn(Gate);
