import { Focusable } from '@decky/ui';
import { memo, useCallback, useEffect, useMemo, useState, useSyncExternalStore, type ReactNode } from 'react';
import { focusIndex, playedParts, type SteamGame } from './games';
import type { Health } from './health';
import { Guard, Picture, PREFERRED_CHILD, Press, Root, Tile, useLive, useSettings } from './parts';
import {
  description, gameRunning, genre, heroes, libraryLoaded, loadGames, missingParts, onGameClosed, openGamePage, openLibrary, play, pluggedIn,
} from './steam';

const LOAD_TRIES = 40; // 20 s
const REST_MS = 250;

/** The game focused last, for coming back from a game, its page, or sleep. */
let lastApp: number | null = null;

/** The value, once it has stopped changing for a moment: the picture and text wait until the player rests on a game. */
function useRested<T>(value: T): T {
  const [rested, setRested] = useState(value);
  useEffect(() => {
    if (value === rested) return;
    const timer = setTimeout(() => setRested(value), REST_MS);
    return () => clearTimeout(timer);
  }, [value]);
  return rested;
}

/** The game's wide picture, drifting slowly when plugged in, never while a game runs. */
function Backdrop({ game }: { game: SteamGame }) {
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

function Games({ games }: { games: SteamGame[] }) {
  const [start] = useState(() => focusIndex(games, lastApp)); // focus is taken once, on opening
  const [picked, setPicked] = useState(games[start].appid);
  const [inRow, setInRow] = useState(true);
  const game = games.find((g) => g.appid === picked) ?? games[0];
  const rested = useRested(game);
  const focus = useCallback((g: SteamGame, tile: HTMLElement | null) => {
    lastApp = g.appid;
    setPicked(g.appid);
    setInRow(true);
    // Gliding is for the next tile. With the D-pad held it falls behind, so a tile that's out of sight is shown at once.
    const at = tile?.getBoundingClientRect();
    const width = tile?.ownerDocument.defaultView?.innerWidth ?? 0;
    const near = !!at && at.left > -at.width && at.right < width + at.width;
    tile?.scrollIntoView?.({ inline: 'nearest', block: 'nearest', behavior: near ? 'smooth' : 'auto' });
  }, []);
  const leaveRow = () => setInRow(false);
  return (
    <>
      <Backdrop game={rested} />
      <Focusable className="ga-page" flow-children="column">
        <Focusable className="ga-row" flow-children="row" navEntryPreferPosition={PREFERRED_CHILD}>
          {games.map((g, i) => (
            <Tile key={g.appid} game={g} on={inRow && g === game} preferred={g === game} grab={i === start} aLabel="Play"
              onFocusGame={focus} onA={play} onX={openGamePage} />
          ))}
        </Focusable>
        <div className="ga-about">
          <About game={game} />
          <Focusable className="ga-actions" flow-children="row">
            <Press className="ga-button ga-main" label="Play" onPress={() => play(game)} onFocused={leaveRow}>Play</Press>
            <Press className="ga-button" label="Open" onPress={() => openGamePage(game)} onFocused={leaveRow}>Game page</Press>
          </Focusable>
        </div>
      </Focusable>
    </>
  );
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

function read(): SteamGame[] | null {
  try {
    const missing = missingParts();
    status.waiting = missing.length ? `This version of Steam doesn't offer ${missing.join(', ')}.` : '';
    return missing.length ? null : loadGames();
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
  const [games, setGames] = useState<SteamGame[]>(() => (health.active ? read() ?? [] : []));
  const [none, setNone] = useState(false);
  status.seen = true;

  // Right after Steam starts its library isn't loaded yet: look again for a while. Only a loaded library can be empty.
  useEffect(() => {
    if (!active || games.length) return;
    let tries = 0;
    const timer = setInterval(() => {
      const found = read();
      if (found?.length) { setGames(found); setNone(false); }
      else if (++tries >= LOAD_TRIES && found && libraryLoaded()) setNone(true);
      if (found?.length || (tries >= LOAD_TRIES && !(found && libraryLoaded()))) clearInterval(timer);
    }, none ? 5000 : 500);
    return () => clearInterval(timer);
  }, [active, games.length, none]);

  // A game that just closed moves to the front.
  useEffect(() => (active ? onGameClosed(() => setGames((old) => { const now = read(); return now?.length ? now : old; })) : undefined), [active]);

  if (!active || (!games.length && !none)) return <>{steamScreen}</>;
  return (
    <Guard steamScreen={steamScreen} health={health}>
      <Root health={health}>{games.length ? <Games games={games} /> : <None />}</Root>
    </Guard>
  );
}
const Screen = memo(Gate);

/** Other plugins that change Home wrap this function and then look inside what it draws, where they expect a memo component. */
export function Home(props: { steamScreen: ReactNode; health: Health }) {
  return <Screen {...props} />;
}
