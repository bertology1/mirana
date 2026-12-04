import { useEffect, useMemo, useRef, useState } from 'react';
import { STORE_NAMES, type Game, type StoreId } from '../../shared/types';
import { useAction } from '../input';
import { ButtonHints } from './ButtonHints';
import { GameTile } from './GameTile';

const COLS = 6;
type Filter = 'all' | StoreId;
type Sort = 'recent' | 'title';

export function LibraryGrid({ games, active, onLaunch, onBack }: { games: Game[]; active: boolean; onLaunch(g: Game): void; onBack(): void }) {
  const filters = useMemo<Filter[]>(
    () => ['all', ...(['steam', 'xbox', 'epic', 'gog'] as StoreId[]).filter((s) => games.some((g) => g.store === s))],
    [games],
  );
  const [filterIdx, setFilterIdx] = useState(0);
  const [sort, setSort] = useState<Sort>('recent');
  const [index, setIndex] = useState(0);
  const gridRef = useRef<HTMLDivElement>(null);

  const filter = filters[filterIdx] ?? 'all';
  const shown = useMemo(() => {
    const list = filter === 'all' ? games : games.filter((g) => g.store === filter);
    return sort === 'title' ? [...list].sort((a, b) => a.title.localeCompare(b.title)) : list;
  }, [games, filter, sort]);

  useEffect(() => setIndex(0), [filter, sort]);
  useEffect(() => {
    gridRef.current?.children[index]?.scrollIntoView({ block: 'nearest', behavior: 'smooth' });
  }, [index]);

  useAction((a) => {
    const last = shown.length - 1;
    if (a === 'left') setIndex((i) => Math.max(0, i - 1));
    else if (a === 'right') setIndex((i) => Math.min(last, i + 1));
    else if (a === 'up') setIndex((i) => (i - COLS >= 0 ? i - COLS : i));
    else if (a === 'down') setIndex((i) => Math.min(last, i + COLS));
    else if (a === 'lb') setFilterIdx((f) => (f - 1 + filters.length) % filters.length);
    else if (a === 'rb') setFilterIdx((f) => (f + 1) % filters.length);
    else if (a === 'x') setSort((s) => (s === 'recent' ? 'title' : 'recent'));
    else if (a === 'a' && shown[index]) onLaunch(shown[index]);
    else if (a === 'b') onBack();
  }, active);

  return (
    <div className="library">
      <div className="library-header">
        <span className="btn-glyph btn-lb">LB</span>
        <div className="tabs">
          {filters.map((f, i) => (
            <button key={f} className={`tab${i === filterIdx ? ' active' : ''}`} onClick={() => setFilterIdx(i)}>
              {f === 'all' ? 'All' : STORE_NAMES[f]}
            </button>
          ))}
        </div>
        <span className="btn-glyph btn-rb">RB</span>
      </div>
      <div className="library-meta">
        {shown.length} games · sorted by {sort === 'recent' ? 'last played' : 'title'}
        {shown[index] && <span className="library-current">{shown[index].title}</span>}
      </div>
      <div className="library-grid" ref={gridRef} style={{ ['--cols' as string]: COLS }}>
        {shown.map((g, i) => (
          <div key={g.id} onClick={() => (i === index ? onLaunch(g) : setIndex(i))}>
            <GameTile game={g} size="small" selected={i === index} />
          </div>
        ))}
      </div>
      <ButtonHints hints={[['X', 'Sort'], ['B', 'Back'], ['A', 'Start']]} />
    </div>
  );
}
