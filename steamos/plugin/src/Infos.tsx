import { useEffect, useMemo, useState } from 'react';
import { age, hours, type SteamGame } from './games';
import { gameNews, keptNews, type News } from './news';
import { useLive } from './parts';
import { isPlayed } from './recommend';
import { played, week } from './sessions';
import { achievements, keptAchievements, loading, onGameClosed, type Achievements } from './steam';

const REST_MS = 500;
const WAIT_MS = 2000;

/** What's known of this game now, then what Steam says once the player has rested on it. Never another game's. */
function useAsked<T>(appid: number, kept: (appid: number) => T | null, ask: (appid: number) => Promise<T | null>, again = 0): { value: T | null; done: boolean } {
  const [got, setGot] = useState<{ appid: number; value: T | null } | null>(null);
  useEffect(() => {
    let here = true;
    const timer = setTimeout(() => ask(appid).then((value) => { if (here) setGot({ appid, value }); }, () => {}), REST_MS);
    return () => { here = false; clearTimeout(timer); };
  }, [appid, again]);
  const value = got?.appid === appid ? got.value : kept(appid);
  return { value, done: got?.appid === appid || value !== null };
}

const Sign = ({ path }: { path: string }) => (
  <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><path d={path} /></svg>
);

/** #428: the outlines' heights. They stand for nothing, so they are the same for every game. */
const OUTLINES = [44, 69, 56, 88, 62, 100, 75];
/** Why there's nothing to show. Steam also knows of play before this was kept, or on another device. */
function why(g: SteamGame, now = new Date(Date.now())): string {
  if (!isPlayed(g)) return 'Play to see your play time';
  const from = new Date(now.getFullYear(), now.getMonth(), now.getDate() - 6).getTime() / 1000;
  return (g.rt_last_time_played ?? 0) >= from || (g.minutes_playtime_last_two_weeks && !g.rt_last_time_played) ? 'Nothing recorded here' : 'No play in the last 7 days';
}

/** #423: the last seven days. */
function Week({ game }: { game: SteamGame }) {
  const { appid } = game;
  const turn = useLive(played);
  const days = useMemo(() => week(appid), [appid, turn]);
  const most = Math.max(...days.map((d) => d.minutes));
  if (!most) {
    return (
      <div className="ga-week ga-blank">
        <div className="ga-info"><span className="ga-soft-text">Last 7 days</span></div>
        <div className="ga-hint">{why(game)}</div>
        <div className="ga-days" aria-hidden="true">
          {days.map((d, i) => <div key={i} className="ga-day"><div className="ga-column"><i style={{ height: `${OUTLINES[i]}%` }} /></div><b>{d.letter}</b></div>)}
        </div>
      </div>
    );
  }
  const best = days.findIndex((d) => d.minutes === most);
  return (
    <div className="ga-week">
      <div className="ga-info"><span className="ga-soft-text">Last 7 days</span><span>{hours(days.reduce((n, d) => n + d.minutes, 0))}</span></div>
      <div className="ga-days">
        {days.map((d, i) => (
          <div key={i} className={i === 6 ? 'ga-day ga-today' : 'ga-day'}>
            <div className="ga-column">
              {i === best && <span>{hours(d.minutes)}</span>}
              <i className={d.minutes ? undefined : 'ga-nought'} style={d.minutes ? { height: `${Math.max(4, (d.minutes / most) * 100)}%` } : undefined} />
            </div>
            <b>{d.letter}</b>
          </div>
        ))}
      </div>
    </div>
  );
}

/** #422: under Stage Left's game info, a line for the latest update or the download, and one for the achievements. To be read only: nothing takes the focus. */
export function Infos({ game }: { game: SteamGame }) {
  const { appid } = game;
  const news = useAsked<News>(appid, keptNews, gameNews);
  const [again, look] = useState(0);
  useEffect(() => onGameClosed(() => look((n) => n + 1)), []);
  const { value: all } = useAsked<Achievements>(appid, keptAchievements, achievements, again);
  const now = useLive(loading);
  const mine = now?.appid === appid ? now : null;
  // What's below the first line moves up without it. It all waits a moment to know, so it doesn't jump.
  const [waited, setWaited] = useState(0);
  useEffect(() => {
    const timer = setTimeout(() => setWaited(appid), WAIT_MS);
    return () => clearTimeout(timer);
  }, [appid]);
  const known = !!mine || news.done || waited === appid;
  const first = mine ? [mine.install ? 'Installing' : 'Updating', mine.percent === null ? '' : `${mine.percent}%`] : news.value && [news.value.title, age(news.value.at)];
  return (
    <div className="ga-infos" style={known ? undefined : { visibility: 'hidden' }}>
      {first && <div className="ga-info"><Sign path="M21 12a9 9 0 1 1-3-6.7M21 4v5h-5" /><span className="ga-cut">{first[0]}</span><span className={mine ? undefined : 'ga-soft-text'}>{first[1]}</span></div>}
      {all && (
        <div className="ga-info" role="img" aria-label={`Achievements: ${all.earned} of ${all.total}`}>
          <Sign path="M8 4h8v6a4 4 0 0 1-8 0V4zM8 6H4v1a4 4 0 0 0 4 4M16 6h4v1a4 4 0 0 1-4 4M12 14v4M8 20h8" />
          <div className="ga-progress"><i style={{ width: `${(all.earned / all.total) * 100}%` }} /></div>
          <span>{all.earned}/{all.total}</span>
        </div>
      )}
      <Week game={game} />
    </div>
  );
}
