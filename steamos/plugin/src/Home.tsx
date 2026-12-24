import { Focusable } from '@decky/ui';
import { Component, memo, useEffect, useMemo, useState, useSyncExternalStore, type ReactNode } from 'react';
import { focusIndex, playedLine, type SteamGame } from './games';
import type { Health } from './health';
import { loadGames, missingParts, onGameClosed, openGamePage, play, posters } from './steam';

const PREFERRED_CHILD = 4; // NavEntryPositionPreferences.PREFERRED_CHILD
const SETTLED_MS = 5000;
const LOAD_TRIES = 40; // 20 s

/** The game focused last, for coming back from a game, its page, or sleep. */
let lastApp: number | null = null;

/** For testers: how many more times our Home fails when it's drawn (#386). Kept, so it can also fail after a restart. */
const FAIL_KEY = 'game-atlas.fail';
export const failsLeft = (): number => Number(localStorage.getItem(FAIL_KEY)) || 0;
export const makeHomeFail = (times: number): void => localStorage.setItem(FAIL_KEY, String(times));

const css = `
.ga-home { position: absolute; top: 0; left: 0; width: 100%; height: 100vh; box-sizing: border-box; overflow: hidden; color: #fff;
  padding: calc(var(--basicui-header-height, 40px) + 4px) 0 calc(var(--gamepadui-current-footer-height, 40px) + 8px);
  background: radial-gradient(120% 90% at 75% 0%, #1c1836 0%, #0b0e14 60%); display: flex; flex-direction: column; }
.ga-row { display: flex; gap: 21px; padding: 32px 38px 32px; overflow-x: auto; overflow-y: hidden; scrollbar-width: none; scroll-padding: 0 60px; flex: none; }
.ga-row::-webkit-scrollbar { display: none; }
.ga-tile { flex: none; width: 149px; height: 224px; border-radius: 8px; background: #1b2130; position: relative; transition: transform .16s ease-out;
  box-shadow: 0 6px 14px rgba(0,0,0,.45); outline: none; }
.ga-tile img { width: 100%; height: 100%; object-fit: cover; border-radius: 8px; display: block; }
.ga-tile.ga-on { transform: scale(1.04); box-shadow: 0 0 0 2px #fff, 0 0 20px 4px rgba(122,92,255,.6); }
.ga-name { position: absolute; inset: 0; display: flex; align-items: center; justify-content: center; text-align: center; padding: 12px;
  font-size: 18px; line-height: 1.25; font-weight: 700; overflow: hidden; overflow-wrap: anywhere;
  background: linear-gradient(160deg, #4a3a9c, #1a2036); border-radius: 8px; }
.ga-about { padding: 0 40px; }
.ga-title { font-size: 30px; font-weight: 700; line-height: 1.2; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.ga-line { font-size: 16px; color: #c3c9d6; margin-top: 6px; }
@media (prefers-reduced-motion: reduce) { .ga-tile { transition: none; } }
`;

/** A poster; the next address when one fails, and the game's name when none works. */
function Poster({ game }: { game: SteamGame }) {
  const urls = useMemo(() => posters(game), [game.appid]);
  const [at, setAt] = useState(0);
  return at < urls.length
    ? <img src={urls[at]} alt="" draggable={false} onError={() => setAt(at + 1)} />
    : <div className="ga-name">{game.display_name}</div>;
}

function Row({ games, health }: { games: SteamGame[]; health: Health }) {
  const start = focusIndex(games, lastApp);
  const [on, setOn] = useState(games[start].appid);
  if (failsLeft() > 0) throw new Error('Test: the Game Atlas Home was asked to fail.');

  useEffect(() => {
    health.begin();
    const timer = setTimeout(() => health.settled(), SETTLED_MS);
    return () => { clearTimeout(timer); health.left(); };
  }, []);

  const focus = (i: number, tile?: EventTarget | null) => {
    lastApp = games[i].appid;
    setOn(games[i].appid);
    (tile as HTMLElement | null)?.scrollIntoView?.({ inline: 'nearest', block: 'nearest', behavior: 'smooth' });
  };
  const game = games.find((g) => g.appid === on) ?? games[0];
  return (
    <div className="ga-home">
      <style>{css}</style>
      <Focusable className="ga-row" flow-children="row" navEntryPreferPosition={PREFERRED_CHILD}>
        {games.map((g, i) => (
          <Focusable
            key={g.appid}
            className={g === game ? 'ga-tile ga-on' : 'ga-tile'}
            noFocusRing
            preferredFocus={i === start}
            {...({ autoFocus: i === start } as object)}
            aria-label={g.display_name}
            onGamepadFocus={(e) => focus(i, e?.currentTarget)}
            onFocus={(e) => focus(i, e?.currentTarget)}
            onActivate={() => { focus(i); play(g); }}
            onOKActionDescription="Play"
            onSecondaryButton={() => { focus(i); openGamePage(g); }}
            onSecondaryActionDescription="Game page"
          >
            <Poster game={g} />
          </Focusable>
        ))}
      </Focusable>
      <div className="ga-about">
        <div className="ga-title">{game.display_name}</div>
        <div className="ga-line">{playedLine(game)}</div>
      </div>
    </div>
  );
}

/** An error in our Home hands the screen to Steam's (#386). */
class Guard extends Component<{ steamHome: ReactNode; health: Health; children: ReactNode }, { failed: boolean }> {
  state = { failed: false };
  static getDerivedStateFromError() { return { failed: true }; }
  componentDidCatch(error: Error) {
    if (failsLeft() > 0) makeHomeFail(failsLeft() - 1); // not where it's thrown: React draws once more before giving up
    console.error('[Game Atlas] Home', error);
    this.props.health.fail(`The Game Atlas Home had an error: ${error?.message ?? error}`);
  }
  render() { return this.state.failed ? this.props.steamHome : this.props.children; }
}

/** What stops our Home from showing although it's on; for the panel. */
export const status = { seen: false, waiting: '' };

/**
 * Stands where Steam's Home was. Steam's is drawn exactly as Steam made it while ours is off, broken or not ready;
 * while ours is up Steam's isn't loaded at all, so the controller can't reach it.
 */
function Gate({ steamHome, health }: { steamHome: ReactNode; health: Health }) {
  const active = useSyncExternalStore(health.subscribe, () => health.active);
  const [games, setGames] = useState<SteamGame[]>(() => (health.active ? read() : []));
  status.seen = true;

  // Right after Steam starts its library isn't loaded yet: look again for a while, then leave Steam's Home be.
  useEffect(() => {
    if (!active || games.length) return;
    let tries = 0;
    const timer = setInterval(() => {
      const found = read();
      if (found.length) setGames(found);
      if (found.length || ++tries >= LOAD_TRIES) clearInterval(timer);
    }, 500);
    return () => clearInterval(timer);
  }, [active, games.length]);

  // A game that just closed moves to the front.
  useEffect(() => (active ? onGameClosed(() => setGames((old) => { const now = read(); return now.length ? now : old; })) : undefined), [active]);

  if (!active || !games.length) return <>{steamHome}</>;
  return <Guard steamHome={steamHome} health={health}><Row games={games} health={health} /></Guard>;
}

function read(): SteamGame[] {
  try {
    const missing = missingParts();
    const games = missing.length ? [] : loadGames();
    status.waiting = missing.length ? `This version of Steam doesn't offer ${missing.join(', ')}.`
      : games.length ? '' : 'No installed Steam game has been played yet.';
    return games;
  } catch (e) {
    console.error('[Game Atlas] games', e);
    status.waiting = "Steam's game list couldn't be read.";
    return [];
  }
}

const Screen = memo(Gate);

/** Other plugins that change Home wrap this function and then look inside what it draws, where they expect a memo component. */
export function Home(props: { steamHome: ReactNode; health: Health }) {
  return <Screen {...props} />;
}
