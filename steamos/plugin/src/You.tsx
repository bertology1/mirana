import { Focusable } from '@decky/ui';
import { useCallback, useEffect, useMemo, useState, type RefObject } from 'react';
import { hours, when, type SteamGame } from './games';
import type { Device } from './device';
import { useRested } from './Home';
import { Kept } from './kept';
import { Picture, PREFERRED_CHILD, Press, Tile, useBehind, useLive, useSettings, Veil } from './parts';
import { goTo } from './Rail';
import { mostPlayed, MIN_QUALIFYING, pickUpAgain, notPlayedYet, qualifying, type Played } from './recommend';
import { settings } from './settings';
import { storeSays, type Like } from './shop';
import { leaveSpot, useSpots, type Spots } from './spots';
import { MightLike } from './StoreRows';
import { canPlay, downloads, gameNamed, install, installedApps, latestAchievement, menu, openDownloads, openGamePage, ownedGames, play, posters, type Earned } from './steam';
import { DeviceHealth, PowerByGame, powerGames } from './YourDevice';

/** #432: the latest achievement, to show at once. */
const lastEarned = new Kept<{ name: string; at: number; appid: number }>('game-atlas.earned', (v) => typeof v?.name === 'string' && typeof v.at === 'number' && v.appid > 0);
function earnedBefore(): Earned | undefined {
  const e = lastEarned.get()?.value;
  const game = e && gameNamed(e.appid);
  return game ? { name: e.name, at: e.at, game } : undefined;
}

const OWN = 'Owned, not played yet';
/** The one bought last first; one that isn't installed has the download sign, and A asks Steam to install it. */
function NotPlayed({ all, spots, onPicked }: { all: SteamGame[]; spots: Spots; onPicked(g: SteamGame): void }) {
  const at = spots.inRow('own', all.map((g) => String(g.appid)));
  const [picked, setPicked] = useState(Number(at));
  const [inRow, setInRow] = useState(true);
  const now = all.find((g) => g.appid === picked) ?? all[0];
  const coming = useLive(downloads).apps;
  useLive(installedApps);
  const isComing = (g: SteamGame) => coming.includes(g.appid);
  const press = (g: SteamGame) => (canPlay(g) ? play(g) : isComing(g) ? openDownloads() : install(g));
  const focus = useCallback((g: SteamGame) => { spots.seen(`own:${g.appid}`); setPicked(g.appid); setInRow(true); onPicked(g); }, [onPicked]);
  useEffect(() => onPicked(now), []);
  const hide = useCallback((g: SteamGame, from: EventTarget | null) => {
    const pick = () => {
      const i = all.indexOf(g);
      leaveSpot('you', 'own', (all[i + 1] ?? all[i - 1])?.appid); // the neighbour takes the focus
      settings.set({ hidden: [...settings.get().hidden, { appid: g.appid, tags: g.store_tag ?? [] }] });
    };
    if (!menu(g.display_name, [{ name: 'Not for me', pick }], from)) pick();
  }, [all]);
  return (
    <div className="ga-gallery ga-own" role="group" aria-label={OWN}>
      <div className="ga-heading"><h1 className="ga-title">{OWN}</h1>{!!now.rt_purchased_time && <span>Added {when(now.rt_purchased_time * 1000)}</span>}</div>
      <Veil>
        <Focusable className="ga-row" flow-children="row" navEntryPreferPosition={PREFERRED_CHILD} onBlur={() => setInRow(false)}>
          {all.map((g) => (
            <Tile key={g.appid} game={g} on={inRow && g === now} preferred={g === now} grab={spots.start === `own:${g.appid}`} aLabel={canPlay(g) ? 'Play' : isComing(g) ? 'Downloads' : 'Install'}
              tag={canPlay(g) ? undefined : isComing(g) ? 'Installing' : ''} onFocusGame={focus} onA={press} onX={openGamePage} onY={hide} yLabel="Not for me" />
          ))}
        </Focusable>
      </Veil>
    </div>
  );
}

function Cards({ played, again, most, spots, alone, take }: { played: Played; again: SteamGame | null; most: SteamGame[]; spots: Spots; /** Nothing else here can have the focus. */ alone: boolean; take: boolean }) {
  const [earned, setEarned] = useState<Earned | null | undefined>(earnedBefore); // undefined: still asking Steam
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
  const at = (id: string) => ({ grab: spots.start === `card:${id}`, preferred: spots.inRow('card', []) === id, onFocused: () => spots.seen(`card:${id}`) });
  const cards = [
    again && (
      <Press key="again" game={again} className="ga-card ga-again" label="Play" {...at('again')} onPress={() => play(again)} onX={() => openGamePage(again)}>
        <div className="ga-cover"><Picture urls={posters(again)} otherwise={null} /></div>
        <div><h2>Pick up again</h2><div className="ga-title">{again.display_name}</div>
          <p>{hours(again.minutes_playtime_forever ?? 0)} played</p><p>Last played {when(again.rt_last_time_played! * 1000)}</p></div>
      </Press>
    ),
    most.length > 0 && (
      <Press key="most" game={most[0]} className="ga-card" label="Game page" {...at('most')} onPress={() => openGamePage(most[0])}>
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
      <Press key="earned" game={earned.game} className="ga-card" label="Game page" {...at('earned')} grab={(alone && take) || spots.start === 'card:earned'} onPress={() => openGamePage(earned.game)}>
        <h2>Latest achievement</h2><div className="ga-title">{earned.name}</div>
        <p>{earned.game.display_name}, {when(earned.at)}</p>
      </Press>
    ),
  ].filter(Boolean);
  // Nothing at all to show: there's still something to focus, and a way on.
  if (!cards.length && alone && earned === null) return <div className="ga-cards"><Press className="ga-button" label="Open" grab={take} onPress={() => goTo('foryou', 'library')}>Open Library</Press></div>;
  if (!cards.length) return null;
  return <Focusable className="ga-cards" flow-children="row" navEntryPreferPosition={PREFERRED_CHILD}>{cards}</Focusable>;
}

/** #438: what's about the player and the device, on one screen: games to start and games to buy, three cards, and the power by game with the device's health. */
export function You({ played, device, likes, onHide, take }: { played: Played; device: Device | null; likes: Like[]; onHide(l: Like): void; /** Whether the focus is ours to take. */ take: RefObject<boolean> }) {
  const { text } = useSettings();
  const all = useMemo(() => notPlayedYet(played, ownedGames()), [played]);
  const again = useMemo(() => pickUpAgain(played), [played]);
  const most = useMemo(() => mostPlayed(played.games), [played]);
  const power = device ? powerGames(device, text >= 150 ? 3 : 4) : [];
  const [picked, setPicked] = useState<SteamGame | null>(null);
  useBehind(useRested(picked));
  const few = qualifying(played).length < MIN_QUALIFYING;
  const earned = earnedBefore();
  const can = [...all.map((g) => `own:${g.appid}`), ...likes.map((l) => `likes:${l.appid}`), ...(again ? ['card:again'] : []), ...(most.length ? ['card:most'] : []), ...(earned ? ['card:earned'] : []), ...power.map((g) => `power:${g.appid}`)];
  return <Shown key={[...all.map((g) => g.appid), '', ...likes.map((l) => l.appid)].join()} {...{ played, device, likes, onHide, take: !!take.current, all, again, most, power, few, can, onPicked: setPicked }} />;
}
/** Drawn anew when either row changes, so the focus has its place. */
function Shown({ played, device, likes, onHide, take, all, again, most, power, few, can, onPicked }: {
  played: Played; device: Device | null; likes: Like[]; onHide(l: Like): void; take: boolean; all: SteamGame[]; again: SteamGame | null; most: SteamGame[]; power: ReturnType<typeof powerGames>; few: boolean; can: string[]; onPicked(g: SteamGame): void;
}) {
  const spots = useSpots('you', can, take);
  return (
    <Focusable className="ga-you" flow-children="column">
      <Focusable flow-children="row">
        {all.length ? <NotPlayed all={all} spots={spots} onPicked={onPicked} />
          : <div className="ga-gallery ga-own"><div className="ga-heading"><h1 className="ga-title">{OWN}</h1></div><div className="ga-note">You've played every game you own, or marked it Not for me.</div></div>}
        <MightLike all={likes} spots={spots} onHide={onHide} otherwise={few ? `Games show here once you've played ${MIN_QUALIFYING} for 2 hours or more, or marked them as favourites.` : storeSays('likes')} />
      </Focusable>
      <Cards played={played} again={again} most={most} spots={spots} alone={!can.length} take={take} />
      {device && <div className="ga-device"><PowerByGame device={device} games={power} spots={spots} /><DeviceHealth device={device} /></div>}
    </Focusable>
  );
}
