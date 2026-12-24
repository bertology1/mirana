import { useEffect, useLayoutEffect, useRef, useState } from 'react';
import { ATLAS, matrix, pairFor, type Pair } from './duotone';
import type { SteamGame } from './games';
import { useLive, useSettings } from './parts';
import { smoke } from './smoke';
import { gameRunning, heroes, pluggedIn, posters } from './steam';

interface Art { appid: number; url: string; colours: string; poster: boolean; /** Was already behind the page before this one. */ there?: boolean }

/** What was behind our last page and how far it had drifted, so the next page goes on from there. */
let kept: { game: SteamGame; art: Art | null; times: (number | null)[] } | null = null;
export const lastShown = (): SteamGame | null => kept?.game ?? null;
const drifts = (el: HTMLElement) => ['.ga-art', '.ga-smoke i'].map((q) => el.querySelector<HTMLElement>(q)?.getAnimations?.()[0]);

/** The first of these that loads. */
function load(page: Window, urls: string[]): Promise<HTMLImageElement | null> {
  return urls.reduce<Promise<HTMLImageElement | null>>((before, url) => before.then((found) => found ?? new Promise((done) => {
    const img = new (page as any).Image() as HTMLImageElement;
    img.onload = () => done(img);
    img.onerror = () => done(null);
    img.src = url;
  })), Promise.resolve(null));
}

function coloursOf(img: HTMLImageElement, doc: Document): Pair {
  try {
    const small = doc.createElement('canvas');
    [small.width, small.height] = [64, 36];
    const draw = small.getContext('2d', { willReadFrequently: true })!;
    draw.drawImage(img, 0, 0, 64, 36);
    return pairFor(draw.getImageData(0, 0, 64, 36).data);
  } catch { return ATLAS; } // a picture from elsewhere can be shown but not read
}

let grain = '';
/** The Windows app's film grain (#205): specks that lighten or darken by up to 11 %, about 4 % on average. Made once. */
function grainTile(doc: Document): string {
  if (grain) return grain;
  try {
    const size = 256;
    const tile = doc.createElement('canvas');
    tile.width = tile.height = size;
    const draw = tile.getContext('2d')!;
    const px = draw.createImageData(size, size);
    const coarse = Array.from({ length: (size / 2) ** 2 }, () => Math.random() * 256);
    for (let i = 0; i < size * size; i++) {
      const n = (Math.random() * 512 + coarse[(Math.floor(i / size) >> 1) * (size / 2) + ((i % size) >> 1)]) / 3;
      px.data.fill(n >= 128 ? 255 : 0, i * 4, i * 4 + 3);
      px.data[i * 4 + 3] = (Math.abs(n - 128) / 128) * 0.11 * 255;
    }
    draw.putImageData(px, 0, 0);
    grain = tile.toDataURL();
  } catch { /* without grain */ }
  return grain;
}

/**
 * The Windows app's backdrop: the game's wide picture in two of its own colours, a little out of focus and with film grain, or its poster
 * blurred when it has none; shaded behind the text, and running into Steam's bottom bar through a band of smoke. The picture and the
 * smoke drift when plugged in, and stand still where they are otherwise. Only the drift is work for the GPU: the rest is drawn once.
 */
export function Backdrop({ game, still }: { game: SteamGame; /** Dimmed, and nothing moves: behind the Library. */ still?: boolean }) {
  const { motion } = useSettings();
  const plugged = useLive(pluggedIn);
  const running = useLive(gameRunning);
  const el = useRef<HTMLDivElement>(null);
  /** The picture, over the one before it while it fades in. */
  const [arts, setArts] = useState<Art[]>(() => (kept?.art ? [{ ...kept.art, there: true }] : []));
  const [specks, setSpecks] = useState(grain);

  useLayoutEffect(() => {
    const here = el.current!;
    drifts(here).forEach((a, i) => { const at = kept?.times[i]; if (a && at) try { a.currentTime = at; } catch { /* from the start */ } });
    return () => { if (kept) kept.times = drifts(here).map((a) => (typeof a?.currentTime === 'number' ? a.currentTime : null)); };
  }, []);
  useEffect(() => { kept = { game, art: arts[arts.length - 1] ?? null, times: kept?.times ?? [] }; }, [game, arts]);
  useEffect(() => { if (el.current) setSpecks(grainTile(el.current.ownerDocument)); }, []);
  useEffect(() => {
    const doc = el.current?.ownerDocument;
    const page = doc?.defaultView;
    if (!doc || !page) return;
    let here = true;
    const show = async () => {
      const wide = await load(page, heroes(game));
      const img = wide ?? (here ? await load(page, posters(game)) : null);
      if (!here) return;
      if (!img) { setArts([]); return; }
      const art = { appid: game.appid, url: img.src, colours: matrix(coloursOf(img, doc)), poster: !wide };
      setArts((old) => [...old.filter((a) => a.appid !== art.appid), { ...art, there: old.find((a) => a.appid === art.appid)?.there }].slice(-2));
    };
    void show();
    return () => { here = false; };
  }, [game.appid]);

  return (
    <div ref={el} className={still ? 'ga-back ga-still' : motion && plugged && !running ? 'ga-back ga-moving' : 'ga-back'} aria-hidden="true">
      <div className="ga-art">
        {arts.map((a) => (
          <div key={a.appid} className={['ga-picture', a.poster && 'ga-soft', a.there && 'ga-there'].filter(Boolean).join(' ')}>
            <svg width="0" height="0"><filter id={`ga-duo-${a.appid}`} colorInterpolationFilters="sRGB"><feColorMatrix type="matrix" values={a.colours} /></filter></svg>
            <img src={a.url} alt="" draggable={false} style={{ filter: `blur(var(--blur)) url(#ga-duo-${a.appid})` }} />
          </div>
        ))}
        {specks && arts.length > 0 && <div className="ga-grain" style={{ backgroundImage: `url(${specks})` }} />}
      </div>
      <div className="ga-shade" />
      <div className="ga-fade" />
      <div className="ga-smoke"><i style={{ maskImage: `url(${smoke})`, WebkitMaskImage: `url(${smoke})` }} /></div>
    </div>
  );
}
