import { Focusable } from '@decky/ui';
import { useCallback, useLayoutEffect, useMemo, useRef, useState, type FocusEvent } from 'react';
import { rowsToDraw, type SteamGame } from './games';
import { MAINTAIN_X, PREFERRED_CHILD, Tile, useLive, type TileProps } from './parts';
import { mostlySquare } from './shapes';
import { Live } from './steam';

export interface GridShape { columns: number; left: number; gapX: number; gapY: number; ratio: number; pad: number }
/** Numbers of the 1920 × 1200 mockup, as are those in the styles. */
export const SIX: GridShape = { columns: 6, left: 240, gapX: 24, gapY: 24, ratio: 1.5, pad: 36 };
export const FOUR: GridShape = { columns: 4, left: 827, gapX: 24, gapY: 24, ratio: 1.502, pad: 64 };
const RIGHT = 66;
/** The fades where tiles are cut off (#429). */
const FADES = [56, 96];

/** #430: how many rows of Stage Left show for half or more before any scrolling; 0 until it has been on screen. */
export const rowsSeen = new Live(0);
export function halfSeen(m: { pad: number; stepY: number; height: number }, height: number): number {
  return Math.max(1, Math.floor((height - m.pad - m.height / 2) / m.stepY) + 1);
}

/** Tile sizes on a page this large: the width left beside the sidebar is always filled. */
export function measure(shape: GridShape, width: number, height: number, square = false) {
  const ratio = square ? 1 : shape.ratio;
  const u = Math.min(width / 1920, height / 1200);
  const [left, gapX] = [shape.left * u, shape.gapX * u];
  const w = Math.max(1, (width - left - RIGHT * u - gapX * (shape.columns - 1)) / shape.columns);
  return { left, width: w, height: w * ratio, stepX: w + gapX, stepY: w * ratio + shape.gapY * u, pad: shape.pad * u, fades: FADES.map((n) => n * u) };
}

/** A grid of posters that draws only the rows near the screen, for libraries of any size. */
export function Grid({ games, shape, square: always = false, start, grab, isAway, tag, empty, onFocusGame, label, onA, onX }: {
  /** Square tiles whatever the artwork, cut to fit; otherwise square when most artwork is. */
  square?: boolean;
  games: SteamGame[]; shape: GridShape; start: number; grab: boolean; empty: string;
  tag?(g: SteamGame): string | undefined;
  isAway?(g: SteamGame): boolean; label(g: SteamGame): string; onFocusGame(g: SteamGame): void; onA: TileProps['onA']; onX: TileProps['onX'];
}) {
  const box = useRef<HTMLDivElement>(null);
  const [size, setSize] = useState({ width: 0, height: 0, page: 0, styled: false });
  const first = Math.min(start, games.length - 1); // there can be fewer than there were
  const [picked, setPicked] = useState(games[first]?.appid ?? null);
  const [inGrid, setInGrid] = useState(grab);
  const [top, setTop] = useState(0);
  const most = useLive(mostlySquare);
  const square = always || most;
  const m = useMemo(() => measure(shape, size.width, size.page, square), [shape, size, square]);
  const { columns } = shape;
  const rows = Math.ceil(games.length / columns);
  const at = Math.max(0, games.findIndex((g) => g.appid === picked));
  const row = Math.floor(at / columns);
  const goal = (r: number) => (r === 0 ? 0 : Math.max(0, m.pad + r * m.stepY - (size.height - m.height) / 2));

  useLayoutEffect(() => {
    const el = box.current;
    const win = el?.ownerDocument.defaultView;
    if (!el || !win) return;
    const look = () => setSize((old) => {
      // Without our styles, which come after the first look, the box is only as tall as what's in it: that says nothing.
      const styled = win.getComputedStyle(el).overflowY === 'auto';
      const now = { width: el.clientWidth || win.innerWidth, height: (styled && el.clientHeight) || win.innerHeight, page: win.innerHeight, styled };
      return now.width === old.width && now.height === old.height && now.page === old.page && now.styled === old.styled ? old : now;
    });
    look();
    // The first time, our styles come only after this, and the text size changes the height too: keep watching.
    const watch = (win as any).ResizeObserver ? new (win as any).ResizeObserver(look) : null;
    watch?.observe(el);
    win.addEventListener('resize', look);
    return () => { watch?.disconnect(); win.removeEventListener('resize', look); };
  }, []);

  // The first row is whole until something is above it, and the last when nothing is below.
  const veil = () => {
    const el = box.current;
    if (!el) return;
    const rest = [el.scrollTop, el.scrollHeight - el.clientHeight - el.scrollTop];
    ['--cut', '--end'].forEach((name, i) => el.style.setProperty(name, `${Math.round(Math.min(m.fades[i], Math.max(0, rest[i])))}px`));
  };
  useLayoutEffect(veil, [m, rows]);
  // Back where the player was, before anything is seen.
  useLayoutEffect(() => {
    if (!box.current || !size.width) return;
    box.current.scrollTop = goal(row);
    setTop(goal(row));
    veil();
    if (shape === FOUR && size.styled) rowsSeen.set(halfSeen(m, size.height));
  }, [size, square]);

  const focus = useCallback((g: SteamGame) => {
    onFocusGame(g);
    setPicked(g.appid);
    setInGrid(true);
    const r = Math.floor(games.indexOf(g) / columns);
    const el = box.current;
    if (!el || r < 0) return;
    // A glide starts over with every press, so with the D-pad held it falls behind: never let it be more than a row away.
    const by = goal(r) - el.scrollTop;
    if (Math.abs(by) > m.stepY) el.scrollTop = goal(r) - Math.sign(by) * m.stepY;
    el.scrollTo?.({ top: goal(r), behavior: 'smooth' });
  }, [games, m, size, onFocusGame]);
  const leave = (e: FocusEvent) => { if (e.relatedTarget && !box.current?.contains(e.relatedTarget as Node)) setInGrid(false); };

  const above = Math.floor(top / m.stepY);
  const draw = size.width ? rowsToDraw(rows, above, Math.ceil(size.height / m.stepY) + 1, row) : [];
  // A row number only changes twice or so per screen scrolled, so the grid isn't drawn again for every pixel.
  const scrolled = () => {
    const t = box.current?.scrollTop ?? 0;
    veil();
    if (Math.floor(t / m.stepY) !== above) setTop(t);
  };
  return (
    <div ref={box} className="ga-grid" onScroll={scrolled} onBlur={leave}>
      {!games.length && <div className="ga-empty">{empty}</div>}
      <Focusable flow-children="column" navEntryPreferPosition={PREFERRED_CHILD} style={{ position: 'relative', height: m.pad * 2 + rows * m.stepY }}>
        {draw.map((r) => (
          <Focusable key={r} className="ga-line" flow-children="row" navEntryPreferPosition={MAINTAIN_X} preferredFocus={r === row}
            style={{ top: m.pad + r * m.stepY, height: m.height }}>
            {games.slice(r * columns, (r + 1) * columns).map((g, c) => (
              <Tile key={g.appid} game={g} left={m.left + c * m.stepX} width={m.width} height={m.height} cell={always ? 'fill' : square ? 'square' : 'poster'}
                on={inGrid && g.appid === picked} preferred={g.appid === picked} grab={grab && r * columns + c === first} away={isAway?.(g)}
                aLabel={label(g)} tag={tag?.(g)} onFocusGame={focus} onA={onA} onX={onX} />
            ))}
          </Focusable>
        ))}
      </Focusable>
    </div>
  );
}
