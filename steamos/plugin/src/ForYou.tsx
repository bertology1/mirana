import { Focusable } from '@decky/ui';
import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { hours, when, type SteamGame } from './games';
import { askDevice, keptDevice, type Device } from './device';
import { DeviceHealth, PowerByGame } from './YourDevice';
import { useRested } from './Home';
import { Name, PREFERRED_CHILD, Press, Tile, useBehind, useLive, useSettings, Veil } from './parts';
import { goTo } from './Rail';
import { mostPlayed, MIN_QUALIFYING, pickUpAgain, qualifying, suggest, type Played, type Suggestion } from './recommend';
import { settings } from './settings';
import { arrived, look as lookAtStore, salesNow, trendsFor } from './shop';
import { OnSale, Trending } from './StoreRows';
import { Kept } from './kept';
import { canPlay, gameNamed, latestAchievement, loadPlayed, menu, onGameClosed, openGamePage, play, removedGames, tagName, type Earned } from './steam';

let lastApp: number | null = null;
/** #432: the latest achievement, to show at once. */
const lastEarned = new Kept<{ name: string; at: number; appid: number }>('game-atlas.earned', (v) => typeof v?.name === 'string' && typeof v.at === 'number' && v.appid > 0);
function earnedBefore(): Earned | undefined {
  const e = lastEarned.get()?.value;
  const game = e && gameNamed(e.appid);
  return game ? { name: e.name, at: e.at, game } : undefined;
}

const list = (words: string[]) => (words.length < 2 ? words.join('') : `${words.slice(0, -1).join(', ')} and ${words[words.length - 1]}`);

function Suggestions({ all, onPicked }: { all: Suggestion[]; onPicked(g: SteamGame): void }) {
  const [start] = useState(() => Math.max(0, all.findIndex((s) => s.game.appid === lastApp)));
  const [picked, setPicked] = useState(all[start].game.appid);
  const [inRow, setInRow] = useState(true);
  const now = all.find((s) => s.game.appid === picked) ?? all[0];
  const focus = useCallback((g: SteamGame) => { lastApp = g.appid; setPicked(g.appid); setInRow(true); onPicked(g); }, [onPicked]);
  useEffect(() => onPicked(now.game), []);
  const hide = useCallback((g: SteamGame, from: EventTarget | null) => {
    const pick = () => {
      const at = all.findIndex((s) => s.game === g);
      lastApp = (all[at + 1] ?? all[at - 1])?.game.appid ?? null; // the neighbour takes the focus
      settings.set({ hidden: [...settings.get().hidden, { appid: g.appid, tags: g.store_tag ?? [] }] });
    };
    if (!menu(g.display_name, [{ name: 'Not for me', pick }], from)) pick();
  }, [all]);
  const shared = now.shared.map(tagName).filter(Boolean);
  return (
    <>
      <div className="ga-might"><h1 className="ga-title">You might like</h1><span>Installed games you haven't played</span></div>
      <Veil>
        <Focusable className="ga-row ga-six" flow-children="row" navEntryPreferPosition={PREFERRED_CHILD} onBlur={() => setInRow(false)}>
          {all.map((s, i) => (
            <Tile key={s.game.appid} game={s.game} on={inRow && s === now} preferred={s === now} grab={i === start} aLabel="Play"
              onFocusGame={focus} onA={play} onX={openGamePage} onY={hide} yLabel="Not for me" />
          ))}
        </Focusable>
      </Veil>
      <div className="ga-why">
        <Name game={now.game} />
        <p>{now.reason}</p>
        {shared.length > 0 && <p>Both are {list(shared)}</p>}
      </div>
    </>
  );
}

function Cards({ played, grab, onFocused }: { played: Played; grab: boolean; onFocused(): void }) {
  const [earned, setEarned] = useState<Earned | null | undefined>(earnedBefore); // undefined: still asking Steam
  const again = useMemo(() => pickUpAgain(played), [played]);
  const most = useMemo(() => mostPlayed(played.games), [played]);
  useEffect(() => {
    let here = true;
    const recent = played.games.filter((g) => g.rt_last_time_played).sort((a, b) => b.rt_last_time_played! - a.rt_last_time_played!).slice(0, 5);
    latestAchievement(recent).then((e) => {
      if (e) lastEarned.set({ name: e.name, at: e.at, appid: e.game.appid });
      if (here) setEarned((old) => e ?? old ?? null);
    });
    return () => { here = false; };
  }, [played]);
  const top = most[0]?.minutes_playtime_last_two_weeks ?? 1;
  const cards = [
    again && (
      <Press key="again" game={again} className="ga-card" label="Play" grab={grab} onFocused={onFocused} onPress={() => play(again)} onX={() => openGamePage(again)}>
        <h2>Pick up again</h2><div className="ga-title">{again.display_name}</div>
        <p>{hours(again.minutes_playtime_forever ?? 0)} played, last {when(again.rt_last_time_played! * 1000)}</p>
      </Press>
    ),
    most.length > 0 && (
      <Press key="most" game={most[0]} className="ga-card" label="Game page" grab={grab && !again} onFocused={onFocused} onPress={() => openGamePage(most[0])}>
        <h2>Most played, last 2 weeks</h2>
        {most.map((g) => (
          <div key={g.appid} className="ga-bar">
            <span>{g.display_name}</span><span>{hours(g.minutes_playtime_last_two_weeks!)}</span>
            <i><i style={{ width: `${Math.max(2, (g.minutes_playtime_last_two_weeks! / top) * 100)}%` }} /></i>
          </div>
        ))}
      </Press>
    ),
    earned && (
      <Press key="earned" game={earned.game} className="ga-card" label="Game page" grab={grab && !again && !most.length} onFocused={onFocused} onPress={() => openGamePage(earned.game)}>
        <h2>Latest achievement</h2><div className="ga-title">{earned.name}</div>
        <p>{earned.game.display_name}, {when(earned.at)}</p>
      </Press>
    ),
  ].filter(Boolean);
  // Nothing at all to show: there's still something to focus, and a way on.
  if (!cards.length && grab && earned === null) return <div className="ga-cards"><Press className="ga-button" label="Open" grab onFocused={onFocused} onPress={() => goTo('foryou', 'library')}>Open Library</Press></div>;
  if (!cards.length) return null;
  return <Focusable className="ga-cards" flow-children="row">{cards}</Focusable>;
}

/** #390. Only built when it's opened, so it costs Home nothing. */
export function ForYou() {
  const { hidden } = useSettings();
  const removed = useLive(removedGames);
  const [again, look] = useState(0);
  useEffect(() => onGameClosed(() => look((n) => n + 1)), []);
  const played: Played = useMemo(() => ({ ...loadPlayed(), canPlay, hidden }), [hidden, removed, again]);
  const all = useMemo(() => suggest(played), [played]);
  const [picked, setPicked] = useState<SteamGame | null>(null);
  useBehind(useRested(picked));
  const [device, setDevice] = useState<Device | null>(keptDevice);
  useEffect(() => {
    let here = true;
    void askDevice().then((d) => { if (here && d) setDevice((old) => (old && !again ? { ...d, games: old.games } : d)); }); // the list keeps its order while it's in use
    return () => { here = false; };
  }, [again]);
  // What the store told is taken once, on opening, so nothing moves while it's in use; only what was never there comes in when it does.
  const news = useLive(arrived);
  const [store, setStore] = useState(() => ({ sales: salesNow(), trends: trendsFor(played) }));
  useEffect(() => { void lookAtStore(); }, []);
  useEffect(() => {
    if (news) setStore((old) => ({ sales: old.sales.length ? old.sales : salesNow(), trends: old.trends.length ? old.trends : trendsFor(played) }));
  }, [news]);
  // Up to three screens: the suggestions, then the store's rows, then the power by game.
  const pages = useRef<HTMLDivElement>(null);
  const shop = useRef<HTMLDivElement>(null);
  const power = useRef<HTMLDivElement>(null);
  const [up, toShop, toPower] = useMemo(() => [null, shop, power].map((part) => () => {
    const all = pages.current?.parentElement;
    const to = part?.current ? pages.current!.offsetTop + part.current.offsetTop : 0;
    if (all && Math.abs(all.scrollTop - to) > 1) all.scrollTo?.({ top: to, behavior: 'smooth' });
  }), []);
  const pick = useCallback((g: SteamGame) => { setPicked(g); up(); }, []);
  const few = qualifying(played).length < MIN_QUALIFYING;
  return (
      <Focusable className="ga-foryou" flow-children="column" onCancelButton={() => goTo('foryou', 'home')} onCancelActionDescription="Home">
        {all.length > 0 && <Suggestions key={all.map((s) => s.game.appid).join()} all={all} onPicked={pick} />}
        {few && (
          <div className="ga-few"><h1 className="ga-title">Not enough to go by yet</h1>
            <p>Suggestions show here once you've played {MIN_QUALIFYING} games for 2 hours or more, or marked them as favourites.</p></div>
        )}
        {device && <DeviceHealth device={device} />}
        <Cards played={played} grab={!all.length} onFocused={up} />
        <div ref={pages} className="ga-below">
          {(store.sales.length > 0 || store.trends.length > 0) && (
            <div ref={shop} className="ga-shop">
              {store.sales.length > 0 && <OnSale all={store.sales} onFocused={toShop} />}
              {store.trends.length > 0 && <Trending all={store.trends} onFocused={toShop} />}
            </div>
          )}
          <div ref={power}>{device && <PowerByGame device={device} onFocused={toPower} />}</div>
        </div>
      </Focusable>
  );
}
