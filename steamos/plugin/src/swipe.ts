/**
 * #400, #407: changing pages is one move up or down. Steam takes the old page away at once, so a picture of it is what leaves.
 * Nothing here hangs on class names: Steam writes those of its focusable elements anew when the focus moves into them, which is just
 * when a page arrives. It starts once the new page has been painted, so a page that's slow to build doesn't use up the time unseen.
 */
export const SWIPE_MS = 220;
const FADE_MS = 120;
const TRAVEL = 90;
const SOON_MS = 3000;
/** Longest wait for a first frame, and for the end. */
const LATE_MS = 2000;
/** Fewer frames than this in one swipe, twice, and the blur stays off until a restart. */
const FRAMES = 7;

interface Move { to: string; down: boolean; at: number; copy: HTMLElement | null; scrolled: [number, number, number][] }
let move: Move | null = null;
let shown: HTMLElement | null = null;
let slow = 0;
let last = 'none yet';
/** For a bug report. */
export const swipeReport = (): string => last;

const SCROLLERS = '.ga-grid, .ga-row, .ga-chips';

/** The player asked for another page of ours. The one they're on is copied now, while it's surely there. */
export function leaveFor(to: string, down: boolean): void {
  move = { to, down, at: performance.now(), copy: null, scrolled: [] };
  last = `asked for ${to}, which didn't come`;
  if (!shown?.isConnected) return;
  try {
    move.scrolled = [...shown.querySelectorAll(SCROLLERS)].map((e, i): [number, number, number] => [i, e.scrollTop, e.scrollLeft]);
    move.copy = shown.cloneNode(true) as HTMLElement;
    move.copy.querySelectorAll('img').forEach((i) => { i.decoding = 'sync'; });
  } catch { move.copy = null; }
}

const blurs = (...by: number[]): Keyframe[] => by.map((n, i) => ({ filter: n ? `url(#ga-blur-${n})` : 'none', offset: i / (by.length - 1) }));

/** A page of ours is up, not yet painted: `page` is what moves in, `box` is for what moves out. Returns how to stop. */
export function arrive(name: string, page: HTMLElement, box: HTMLElement): () => void {
  shown = page;
  const gone = () => { if (shown === page) shown = null; };
  // Steam can build a page twice in a row: the move is only over once it was seen to its end.
  const mine = move && move.to === name && performance.now() - move.at < SOON_MS ? move : null;
  if (!mine) { move = null; return gone; }
  const win = page.ownerDocument.defaultView!;
  if (!page.animate || !win.requestAnimationFrame) { move = null; last = 'not possible here'; return gone; }

  if (mine.copy) {
    box.replaceChildren(mine.copy);
    const parts = mine.copy.querySelectorAll(SCROLLERS);
    for (const [i, top, left] of mine.scrolled) { if (parts[i]) [parts[i].scrollTop, parts[i].scrollLeft] = [top, left]; }
  }
  const still = !!win.matchMedia?.('(prefers-reduced-motion: reduce)').matches;
  const blurred = !still && slow < 2;
  const by = still ? 0 : TRAVEL * Math.min(win.innerWidth / 1920, win.innerHeight / 1200) * (mine.down ? 1 : -1);
  const how = { duration: still ? FADE_MS : SWIPE_MS, fill: 'both' as const };
  const at = (y: number, opacity: number): Keyframe => ({ transform: y ? `translateY(${y}px)` : 'none', opacity });
  const all = [
    page.animate([at(by, 0), at(0, 1)], { ...how, easing: still ? 'linear' : 'ease-out' }),
    box.animate([at(0, 1), at(-by, 0)], { ...how, easing: still ? 'linear' : 'ease-in' }),
    ...(blurred ? [page.animate(blurs(8, 4, 2, 0), how), box.animate(blurs(0, 2, 4, 8), how)] : []),
  ];
  all.forEach((a) => a.pause()); // the old page stands still until the new one is ready

  let frames = 0;
  let began = 0;
  let over = false;
  let count = 0;
  const end = () => {
    if (over) return;
    over = true;
    clearTimeout(late);
    win.cancelAnimationFrame(count);
    all.forEach((a) => a.cancel());
    box.replaceChildren();
  };
  const next = () => {
    if (over) return;
    frames++;
    if (frames === 2) { // the first frame has been painted
      began = performance.now();
      all.forEach((a) => a.play());
      all[0].onfinish = () => {
        if (over) return;
        const [seen, ms] = [frames - 2, Math.round(performance.now() - began)];
        if (blurred && seen < FRAMES) slow++;
        last = `${seen} frames in ${ms} ms${still ? ', reduced motion' : blurred ? '' : ', without blur'}${mine.copy ? '' : ', without the old page'}`;
        if (move === mine) move = null;
        end();
      };
    }
    count = win.requestAnimationFrame(next);
  };
  count = win.requestAnimationFrame(next);
  const late = setTimeout(() => { if (move === mine) move = null; last = `ended early after ${frames} frames`; end(); }, LATE_MS);
  return () => { end(); gone(); };
}
