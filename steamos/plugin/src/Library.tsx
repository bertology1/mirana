import { Focusable } from '@decky/ui';
import { memo, useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState, useSyncExternalStore, type FocusEvent, type ReactNode } from 'react';
import { CHIPS, isInstalled, matches, rowsToDraw, type Chip, type SteamGame } from './games';
import type { Health } from './health';
import { Guard, MAINTAIN_X, PREFERRED_CHILD, Press, Root, Tile, useLive } from './parts';
import { buttons, loadLibrary, missingParts, onGameClosed, onLibraryPage, openGamePage, openHome, play, removedGames, type Library as Loaded } from './steam';

const COLUMNS = 6;
const TRIGGER_LEFT = 7; // GamepadButton
const TRIGGER_RIGHT = 8;

/** Where the player was, for coming back from a game or its page. */
const last = { category: 'all', chip: 'all' as Chip, appid: null as number | null };

/** Poster sizes of the 1920-wide mockup, on a page this wide. */
export function measure(width: number) {
  const u = width / 1920;
  return { left: 64 * u, width: 265 * u, height: 398 * u, stepX: ((1920 - 128 - 265) / (COLUMNS - 1)) * u, stepY: 446 * u, pad: 28 * u };
}

function Grid({ games, start, grab, removed, empty }: {
  games: SteamGame[]; start: number; grab: boolean; removed: ReadonlySet<number>; empty: string;
}) {
  const box = useRef<HTMLDivElement>(null);
  const [size, setSize] = useState({ width: 0, height: 0 });
  const [picked, setPicked] = useState(games[start]?.appid ?? null);
  const [inGrid, setInGrid] = useState(grab);
  const [top, setTop] = useState(0);
  const m = useMemo(() => measure(size.width), [size.width]);
  const rows = Math.ceil(games.length / COLUMNS);
  const at = Math.max(0, games.findIndex((g) => g.appid === picked));
  const row = Math.floor(at / COLUMNS);
  const goal = (r: number) => Math.max(0, m.pad + r * m.stepY - (size.height - m.height) / 2);

  useLayoutEffect(() => {
    const el = box.current;
    const win = el?.ownerDocument.defaultView;
    if (!el || !win) return;
    const look = () => setSize({ width: el.clientWidth || win.innerWidth, height: el.clientHeight || win.innerHeight });
    look();
    win.addEventListener('resize', look);
    return () => win.removeEventListener('resize', look);
  }, []);

  // Back where the player was, before anything is seen.
  useLayoutEffect(() => {
    if (!box.current || !size.width) return;
    box.current.scrollTop = goal(row);
    setTop(goal(row));
  }, [size.width, size.height]);

  const focus = useCallback((g: SteamGame) => {
    last.appid = g.appid;
    setPicked(g.appid);
    setInGrid(true);
    const r = Math.floor(games.indexOf(g) / COLUMNS);
    const el = box.current;
    if (!el) return;
    // A glide starts over with every press, so with the D-pad held it falls behind: never let it be more than a row away.
    const by = goal(r) - el.scrollTop;
    if (Math.abs(by) > m.stepY) el.scrollTop = goal(r) - Math.sign(by) * m.stepY;
    el.scrollTo?.({ top: goal(r), behavior: 'smooth' });
  }, [games, m, size.height]);
  const leave = (e: FocusEvent) => { if (e.relatedTarget && !box.current?.contains(e.relatedTarget as Node)) setInGrid(false); };
  const press = useCallback((g: SteamGame) => (isInstalled(g) && !removed.has(g.appid) ? play(g) : openGamePage(g)), [removed]);

  const first = Math.floor(top / (m.stepY || 1));
  const draw = size.width ? rowsToDraw(rows, first, Math.ceil(size.height / m.stepY) + 1, row) : [];
  // A row number only changes twice or so per screen scrolled, so the grid isn't drawn again for every pixel.
  const scrolled = () => {
    const t = box.current?.scrollTop ?? 0;
    if (Math.floor(t / m.stepY) !== first) setTop(t);
  };
  return (
    <div ref={box} className="ga-grid" onScroll={scrolled} onBlur={leave}>
      {!games.length && <div className="ga-empty">{empty}</div>}
      <Focusable flow-children="column" navEntryPreferPosition={PREFERRED_CHILD} style={{ position: 'relative', height: m.pad * 2 + rows * m.stepY }}>
        {draw.map((r) => (
          <Focusable key={r} className="ga-line" flow-children="row" navEntryPreferPosition={MAINTAIN_X} preferredFocus={r === row}
            style={{ top: m.pad + r * m.stepY, height: m.height }}>
            {games.slice(r * COLUMNS, (r + 1) * COLUMNS).map((g, c) => (
              <Tile key={g.appid} game={g} left={m.left + c * m.stepX} width={m.width} height={m.height}
                on={inGrid && g.appid === picked} preferred={g.appid === picked} grab={grab && r * COLUMNS + c === start} away={removed.has(g.appid)}
                aLabel={isInstalled(g) && !removed.has(g.appid) ? 'Play' : 'Game page'} onFocusGame={focus} onA={press} onX={openGamePage} />
            ))}
          </Focusable>
        ))}
      </Focusable>
    </div>
  );
}

function Page({ library, removed }: { library: Loaded; removed: ReadonlySet<number> }) {
  const [category, setCategory] = useState(last.category);
  const [chip, setChip] = useState<Chip>(last.chip);
  /** Counts the times the grid takes the focus: on opening, and on a new category. Picking a chip leaves it on the chip. */
  const [grabs, setGrabs] = useState(1);
  const names = useLive(buttons);
  const all = library.categories;
  const index = Math.max(0, all.findIndex((c) => c.id === category));
  const now = all[index];
  const games = useMemo(() => now.games.filter((g) => matches(chip, g, library.isBeaten)), [library, now, chip]);
  const start = Math.max(0, games.findIndex((g) => g.appid === last.appid));

  const step = (by: number) => {
    const next = all[(index + by + all.length) % all.length];
    last.category = next.id;
    last.appid = null;
    setCategory(next.id);
    setGrabs((n) => n + 1);
  };
  const pick = (c: Chip) => { last.chip = c; last.appid = null; setChip(c); setGrabs(0); };
  const onButton = (e: any) => {
    const b = e?.detail?.button;
    if ((b !== TRIGGER_LEFT && b !== TRIGGER_RIGHT) || e.detail.is_repeat) return;
    e.stopPropagation?.();
    step(b === TRIGGER_LEFT ? -1 : 1);
  };
  const many = (n: number) => `${n.toLocaleString()} ${n === 1 ? 'game' : 'games'}`;
  return (
    <Focusable className="ga-lib" flow-children="column" onButtonDown={onButton} onCancelButton={openHome} onCancelActionDescription="Home">
      <div className="ga-head">
        <b className="ga-key">{names.l2}</b><h1 className="ga-title">{now.name}</h1><span>{many(games.length)}</span><b className="ga-key">{names.r2}</b>
      </div>
      <Focusable className="ga-chips" flow-children="row" navEntryPreferPosition={PREFERRED_CHILD}>
        {CHIPS.map(([id, name]) => (
          <Press key={id} className={id === chip ? 'ga-chip ga-picked' : 'ga-chip'} label="Show" preferred={id === chip}
            grab={id === chip && !games.length && grabs > 0} onPress={() => pick(id)}>{name}</Press>
        ))}
      </Focusable>
      <Grid key={`${now.id} ${chip} ${grabs}`} games={games} start={start} grab={grabs > 0} removed={removed}
        empty={chip === 'all' ? 'No games here.' : `No games here under “${CHIPS.find(([id]) => id === chip)![1]}”.`} />
    </Focusable>
  );
}

export const status = { seen: false, waiting: '' };

function read(removed: ReadonlySet<number>): Loaded | null {
  try {
    const missing = missingParts();
    const library = missing.length ? null : loadLibrary(removed);
    const any = !!library?.categories[0].games.length;
    status.waiting = missing.length ? `This version of Steam doesn't offer ${missing.join(', ')}.` : any ? '' : 'Steam lists no games yet.';
    return any ? library : null;
  } catch (e) {
    console.error('[Game Atlas] library', e);
    status.waiting = "Steam's game list couldn't be read.";
    return null;
  }
}

/** Stands where Steam's Library was, the way Home does: Steam's own while ours is off, broken or has nothing to show. */
function Gate({ steamScreen, health }: { steamScreen: ReactNode; health: Health }) {
  const active = useSyncExternalStore(health.subscribe, () => health.active);
  const removed = useLive(removedGames);
  const [again, look] = useState(0);
  const library = useMemo(() => (active ? read(removed) : null), [active, removed, again]);
  status.seen = true;
  useEffect(() => (active ? onGameClosed(() => look((n) => n + 1)) : undefined), [active]);
  if (!active || !library || !onLibraryPage()) return <>{steamScreen}</>;
  return <Guard steamScreen={steamScreen} health={health}><Root health={health}><Page library={library} removed={removed} /></Root></Guard>;
}
const Screen = memo(Gate);

export function Library(props: { steamScreen: ReactNode; health: Health }) {
  return <Screen {...props} />;
}
