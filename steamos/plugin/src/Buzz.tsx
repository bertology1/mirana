import { Focusable } from '@decky/ui';
import { useState } from 'react';
import { artOf } from './art';
import { badgeOf } from './games';
import { GenreIcon } from './genres';
import { MAINTAIN_Y, Picture, Press } from './parts';
import { goTo } from './Rail';
import { CHARTS, storeSays, type Chart, type Charts, type Ranked } from './shop';
import { useSpots, type Spots } from './spots';
import { menu, openStorePage, tagName } from './steam';
import { round } from './StoreRows';

const NAMES: Record<Chart, [string, string]> = { trending: ['Trending', 'Rising fast'], playing: ['Most played', 'Today'], sellers: ['Top sellers', 'This week'] };
/** "1.3M", "912K" */
const many = (n: number) => new Intl.NumberFormat('en', { notation: 'compact' }).format(n);

function about(chart: Chart, g: Ranked): string {
  if (chart === 'playing' && g.players) return `${many(g.players)} players`;
  const genre = badgeOf(g.tags);
  return g.price ? `${round(g.price)}${g.sale ? ` · -${g.sale.off}%` : ''}` : genre ? tagName(genre) : '';
}
const MOVES = (n: number | null): [string, string, string] => (n === null ? ['ga-up', 'New', 'new'] : n > 0 ? ['ga-up', `▲${n}`, `up ${n}`] : n < 0 ? ['', `▼${-n}`, `down ${-n}`] : ['', '–', 'unchanged']);

function Entry({ chart, game: g, rank, spots }: { chart: Chart; game: Ranked; rank: number; spots: Spots }) {
  const [on, setOn] = useState(false);
  const [urls] = useState(() => artOf(g.art));
  const spot = `${chart}:${g.appid}`;
  const focus = () => { setOn(true); spots.seen(spot); };
  const open = () => openStorePage(g.appid);
  const text = about(chart, g);
  const [up, moved, said] = MOVES(g.moved);
  const genre = badgeOf(g.tags);
  const mark = chart === 'trending' ? genre !== undefined && <GenreIcon tag={genre} /> : <span className={up}>{moved}</span>;
  return (
    <Focusable className={`ga-entry${rank === 1 ? ' ga-top1' : ''}${on ? ' ga-on' : ''}`} noFocusRing
      aria-label={[`${rank}. ${g.name}`, text, chart !== 'trending' && said].filter(Boolean).join(', ')} {...({ role: 'button', autoFocus: spots.start === spot } as object)}
      onGamepadFocus={focus} onFocus={focus} onGamepadBlur={() => setOn(false)} onBlur={() => setOn(false)}
      onActivate={open} onOKActionDescription="Store page"
      onMenuButton={(e?: any) => { menu(g.name, [{ name: 'Store page', pick: open }], e?.currentTarget ?? null); }} onMenuActionDescription="Menu">
      <b className="ga-rank">{rank === 1 ? '#1' : rank}</b>
      <div className="ga-shot"><Picture urls={urls} otherwise={null} /></div>
      <div className="ga-says"><span>{g.name}</span><span className={text.length > 14 ? 'ga-long' : undefined}>{text}</span></div>
      <div className="ga-mark">{mark}</div>
    </Focusable>
  );
}

/** #434: what's going on on Steam, on one screen: three of its charts side by side. Left and right go to the same height in the next one. */
export function Buzz({ charts, take }: { charts: Charts; /** Takes the focus. */ take: boolean }) {
  const spots = useSpots('buzz', CHARTS.flatMap((c) => charts[c].map((g) => `${c}:${g.appid}`)), take);
  if (!CHARTS.some((c) => charts[c].length)) {
    return <div className="ga-few"><h1 className="ga-title">Nothing to show yet</h1><p>{storeSays('playing')}</p>
      <Press className="ga-button" label="Open" grab={take} onPress={() => goTo('foryou', 'library')}>Open Library</Press></div>;
  }
  return (
    <Focusable className="ga-buzz" flow-children="row" navEntryPreferPosition={MAINTAIN_Y}>
      {CHARTS.map((c) => (
        <Focusable key={c} className="ga-chart" flow-children="column" navEntryPreferPosition={MAINTAIN_Y} aria-label={NAMES[c][0]} {...({ role: 'group' } as object)}>
          <div className="ga-heading"><h1 className="ga-title">{NAMES[c][0]}</h1><span>{NAMES[c][1]}</span></div>
          {charts[c].map((g, i) => <Entry key={g.appid} chart={c} game={g} rank={i + 1} spots={spots} />)}
          {!charts[c].length && <div className="ga-note">{storeSays(c)}</div>}
        </Focusable>
      ))}
    </Focusable>
  );
}
