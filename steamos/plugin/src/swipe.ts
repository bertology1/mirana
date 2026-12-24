/** #400: changing pages is one move up or down. Steam takes the old page away at once, so a picture of it is what leaves. */
export const SWIPE_MS = 220;
const SOON_MS = 3000;
/** Fewer frames than this in one swipe, twice, and the blur stays off until a restart. */
const FRAMES = 7;

let going: { to: string; down: boolean; at: number } | null = null;
let old: { copy: HTMLElement; scrolled: [number, number, number][] } | null = null;
let slow = 0;
/** For a bug report. */
export const swipeReport = (): string => (slow >= 2 ? 'without blur' : 'ok');

export function leaveFor(to: string, down: boolean): void {
  going = { to, down, at: performance.now() };
  old = null;
}
const underway = () => !!going && performance.now() - going.at < SOON_MS;

const SCROLLERS = '.ga-grid, .ga-row, .ga-chips';
/** Just before our page is taken away. */
export function keepLeaving(content: HTMLElement): void {
  if (!underway()) return;
  try {
    const scrolled = [...content.querySelectorAll(SCROLLERS)].map((e, i): [number, number, number] => [i, e.scrollTop, e.scrollLeft]);
    old = { copy: content.cloneNode(true) as HTMLElement, scrolled };
  } catch { old = null; }
}

/** Our next page is up, not yet painted. Returns how to stop. */
export function arrive(page: string, content: HTMLElement, box: HTMLElement): () => void {
  const by = underway() && going!.to === page ? going! : null;
  const leaving = old;
  going = old = null;
  if (!by) return () => {};
  const names = ['ga-swipe', by.down ? 'ga-down' : 'ga-up', slow >= 2 ? 'ga-sharp' : 'ga-blurred'];
  if (leaving) {
    leaving.copy.className = ''; // nothing may take it for the page itself
    box.replaceChildren(leaving.copy);
    const parts = leaving.copy.querySelectorAll(SCROLLERS);
    for (const [i, top, left] of leaving.scrolled) { if (parts[i]) [parts[i].scrollTop, parts[i].scrollLeft] = [top, left]; }
    box.classList.add(...names);
  }
  content.classList.add(...names);
  const win = content.ownerDocument.defaultView!;
  let frames = 0;
  let count = win.requestAnimationFrame?.(function next() { frames++; count = win.requestAnimationFrame(next); });
  const stop = () => {
    clearTimeout(timer);
    win.cancelAnimationFrame?.(count);
    content.classList.remove(...names);
    box.classList.remove(...names);
    box.replaceChildren();
  };
  const timer = setTimeout(() => { if (win.document.visibilityState !== 'hidden' && frames < FRAMES) slow++; stop(); }, SWIPE_MS + 40);
  return stop;
}
