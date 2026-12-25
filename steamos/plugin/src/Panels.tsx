import { useEffect, useState } from 'react';
import { when, type SteamGame } from './games';
import { gameNews, keptNews, type News } from './news';
import { useLive } from './parts';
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

const Bar = ({ percent }: { percent: number }) => <div className="ga-progress"><i style={{ width: `${percent}%` }} /></div>;

/** #419: the game's latest update, or how far its download is. */
function Update({ news, now }: { news: News | null; now: { percent: number | null; install: boolean } | null }) {
  if (now) {
    return (
      <section className="ga-info">
        <header><span>{now.install ? 'Installing' : 'Updating'}</span>{now.percent !== null && <span>{now.percent}%</span>}</header>
        <Bar percent={now.percent ?? 0} />
      </section>
    );
  }
  if (!news) return null;
  return (
    <section className="ga-info">
      <header><span>Game update</span><span>{when(news.at)}</span></header>
      <div className="ga-title">{news.title}</div>
      {news.text && <p>{news.text}</p>}
    </section>
  );
}

/** #420: how far the player is with the game's achievements. */
function Progress({ appid }: { appid: number }) {
  const [again, look] = useState(0);
  useEffect(() => onGameClosed(() => look((n) => n + 1)), []);
  const { value: all } = useAsked<Achievements>(appid, keptAchievements, achievements, again);
  if (!all) return null;
  return (
    <section className="ga-info">
      <header><span>Achievements</span><span>{all.earned} of {all.total}</span></header>
      <Bar percent={(all.earned / all.total) * 100} />
      {all.latest && <div className="ga-latest"><span>Latest:</span><b>{all.latest.name}</b><span>{when(all.latest.at)}</span></div>}
    </section>
  );
}

/** Under Stage Left's game info. To be read only: nothing here takes the focus. */
export function Panels({ game: { appid } }: { game: SteamGame }) {
  const news = useAsked<News>(appid, keptNews, gameNews);
  const now = useLive(loading);
  const mine = now?.appid === appid ? now : null;
  const top = !!mine || !!news.value;
  // The achievements take the update's place when there's none. They wait a moment to know, so they don't jump.
  const [waited, setWaited] = useState(0);
  useEffect(() => {
    const timer = setTimeout(() => setWaited(appid), WAIT_MS);
    return () => clearTimeout(timer);
  }, [appid]);
  const known = top || news.done || waited === appid;
  return (
    <div className={top ? 'ga-infos' : 'ga-infos ga-alone'} style={known ? undefined : { visibility: 'hidden' }}>
      <Update news={news.value} now={mine} />
      <Progress appid={appid} />
    </div>
  );
}
