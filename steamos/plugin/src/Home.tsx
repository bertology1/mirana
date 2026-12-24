import { Focusable } from '@decky/ui';
import { memo, useCallback, useEffect, useMemo, useState, useSyncExternalStore, type ReactNode } from 'react';
import { focusIndex, playedParts, type SteamGame } from './games';
import { FOUR, Grid, SIX, type GridShape } from './Grid';
import type { Health } from './health';
import type { Layout } from './settings';
import { Guard, Picture, PREFERRED_CHILD, Press, Root, Tile, useLive, useSettings } from './parts';
import {
  description, gameRunning, genre, heroes, libraryLoaded, loadGames, missingParts, onGameClosed, openGamePage, openLibrary, play, pluggedIn,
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

/** The game's wide picture, drifting slowly when plugged in, never while a game runs. */
export function Backdrop({ game }: { game: SteamGame }) {
  const { motion } = useSettings();
  const plugged = useLive(pluggedIn);
  const running = useLive(gameRunning);
  const urls = useMemo(() => heroes(game), [game.appid]);
  return (
    <div className={motion && plugged && !running ? 'ga-back ga-moving' : 'ga-back'} aria-hidden="true">
      <Picture key={game.appid} urls={urls} otherwise={null} />
    </div>
  );
}

function About({ game }: { game: SteamGame }) {
  const rested = useRested(game);
  const [text, setText] = useState({ appid: 0, text: '' });
  useEffect(() => {
    let here = true;
    description(rested.appid).then((t) => { if (here) setText({ appid: rested.appid, text: t }); });
    return () => { here = false; };
  }, [rested.appid]);
  const facts = useMemo(() => [...playedParts(game), genre(game)].filter(Boolean), [game]);
  return (
    <>
      <h1 className="ga-title">{game.display_name}</h1>
      <div className="ga-facts">{facts.map((f) => <span key={f}>{f}</span>)}</div>
      <p className="ga-text">{text.appid === game.appid ? text.text : ''}</p>
    </>
  );
}

function Actions({ game, onFocused }: { game: SteamGame; onFocused(): void }) {
  return (
    <Focusable className="ga-actions" flow-children="row">
      <Press className="ga-button ga-main" label="Play" first onPress={() => play(game)} onFocused={onFocused}>Play</Press>
      <Press className="ga-button" label="Open" onPress={() => openGamePage(game)} onFocused={onFocused}>Game page</Press>
    </Focusable>
  );
}

function Row({ games, start, now, on, onFocus }: { games: SteamGame[]; start: number; now: SteamGame; on: boolean; onFocus(g: SteamGame): void }) {
  const focus = useCallback((g: SteamGame, tile: HTMLElement | null) => {
    onFocus(g);
    // Gliding is for the next tile. With the D-pad held it falls behind, so a tile that's out of sight is shown at once.
    const at = tile?.getBoundingClientRect();
    const width = tile?.ownerDocument.defaultView?.innerWidth ?? 0;
    const near = !!at && at.left > -at.width && at.right < width + at.width;
    tile?.scrollIntoView?.({ inline: 'nearest', block: 'nearest', behavior: near ? 'smooth' : 'auto' });
  }, [onFocus]);
  return (
    <Focusable className="ga-row" flow-children="row" navEntryPreferPosition={PREFERRED_CHILD}>
      {games.map((g, i) => (
        <Tile key={g.appid} game={g} on={on && g === now} preferred={g === now} grab={i === start} first={i === 0} aLabel="Play"
          onFocusGame={focus} onA={play} onX={openGamePage} />
      ))}
    </Focusable>
  );
}

/** #397: the four layouts. The same game, details and buttons, arranged in another way. */
function Games({ games, layout, health }: { games: SteamGame[]; layout: Layout; health: Health }) {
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
  const row = <Row games={games} start={start} now={game} on={inTiles} onFocus={focus} />;
  const about = <div className="ga-about"><About game={game} /><Actions game={game} onFocused={leave} /></div>;
  const grid = (shape: GridShape) => (
    <Grid games={games} shape={shape} start={start} grab empty="" label={() => 'Play'} onFocusGame={focus} onA={play} onX={openGamePage} />
  );
  const page = {
    shelf: () => <Focusable className="ga-page" flow-children="column">{row}{about}</Focusable>,
    footlights: () => <Focusable className="ga-page" flow-children="column">{about}{row}</Focusable>,
    wall: () => (
      <div className="ga-page">
        <div className="ga-strip"><h1 className="ga-title">{game.display_name}</h1><div>{playedParts(game).reverse().join(' · ')}</div></div>
        {grid(SIX)}
      </div>
    ),
    stage: () => <Focusable className="ga-page" flow-children="row" navEntryPreferPosition={PREFERRED_CHILD}>{about}<Focusable className="ga-side" preferredFocus>{grid(FOUR)}</Focusable></Focusable>,
  }[layout];
  return (
    <Root health={health} page="home" behind={<Backdrop game={rested} />}>
      <div className={`ga-home ga-${layout}`}>{page()}</div>
    </Root>
  );
}

/** Steam has no installed games. The page fills by itself: the next look finds them. */
function None() {
  return (
    <Focusable className="ga-none">
      <h1 className="ga-title">No games installed</h1>
      <div>Install a game from your library and it shows here.</div>
      <Press className="ga-button ga-main" label="Open" grab first onPress={openLibrary}>Open Library</Press>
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
  const { layout } = useSettings();
  const [again, look] = useState(0);
  // Read together with the layout, so a layout is never drawn with another one's games.
  const games = useMemo(() => (active ? read(layout) ?? [] : []), [active, layout, again]);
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
      {games.length ? <Games key={layout} games={games} layout={layout} health={health} /> : <Root health={health} page="home"><None /></Root>}
    </Guard>
  );
}
const Screen = memo(Gate);

/** Other plugins that change Home wrap this function and then look inside what it draws, where they expect a memo component. */
export function Home(props: { steamScreen: ReactNode; health: Health }) {
  return <Screen {...props} />;
}
