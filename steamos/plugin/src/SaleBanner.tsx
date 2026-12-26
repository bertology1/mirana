import { useState, type ReactNode } from 'react';
import { artOf } from './art';
import { Press } from './parts';
import { artOfSale, comingUp, comingWords, saleWords, type BigSale } from './sales';
import { openWeb } from './steam';

/** Art of our own, by season or colour, for when Steam's isn't there: sky from dark, where the words are, to light; two layers of land; what falls. */
const LOOKS: Record<string, { sky: string; far: string; near: string; bits: string; sun?: string }> = {
  winter: { sky: '#0d2a52, #1e5f8f 55%, #9fd0e0', far: '#e8f4f8', near: '#a9cfe0', bits: '#fff' },
  spring: { sky: '#12392f, #2c7a5c 55%, #cfe6a6', far: '#9cc983', near: '#5f9e62', bits: '#ffc9dd' },
  summer: { sky: '#3c1a40, #b04a3c 55%, #ffbf66', far: '#8a3050', near: '#4b1c3f', bits: '#ffe3a8', sun: '#fff0c0' },
  autumn: { sky: '#2b1420, #84381f 55%, #e59c48', far: '#b8552a', near: '#6e2a1c', bits: '#ffc46b' },
  violet: { sky: '#2a2154, #6d58b8', far: '#a899dc', near: '#5b48a0', bits: '#e6e0ff' },
  amber: { sky: '#4f2a17, #b06a35', far: '#dcae78', near: '#8a5228', bits: '#ffe2b8' },
  teal: { sky: '#0f3b42, #2f8f8a', far: '#8fd0c4', near: '#226b6b', bits: '#d6fff5' },
  rose: { sky: '#4c1630, #b04a6a', far: '#e2a0b2', near: '#8a2f4e', bits: '#ffe0ea' },
  other: { sky: '#17123c, #4a3a9c 55%, #a997f0', far: '#6d59c9', near: '#33277a', bits: '#e6e0ff' },
};
const BITS = [[300, 70, 6], [118, 200, 9], [1010, 70, 5], [860, 60, 8], [560, 44, 5], [200, 110, 4], [720, 90, 5], [980, 190, 4]];

/** Steam's art over ours, once it's loaded; with the name in the art, ours is there for a screen reader only. */
function Scene({ look, art, titled, sides, children }: { look: string; art?: string; titled?: boolean; /** For beside it on a wide screen: the same without words. */ sides?: string; children: ReactNode }) {
  const [tried, setTried] = useState(0);
  const [loaded, setLoaded] = useState(false);
  const url = artOf(art ?? '')[tried];
  return (
    <>
      <Drawn look={look}>{url && titled && loaded && <img src={artOf(sides ?? '')[0] ?? url} alt="" className="ga-sides" />}{url && <img src={url} alt="" className={loaded ? 'ga-loaded' : undefined} onLoad={() => setLoaded(true)} onError={() => { setLoaded(false); setTried(tried + 1); }} />}</Drawn>
      <div className={titled && loaded && url ? 'ga-name ga-hidden' : 'ga-name'}>{children}</div>
    </>
  );
}
const Drawn = ({ look, children }: { look: string; children: ReactNode }) => {
  const c = LOOKS[look] ?? LOOKS.other;
  return (
    <div className="ga-scene" style={{ background: `linear-gradient(115deg, ${c.sky})` }}>
      <svg viewBox="0 0 1080 504" preserveAspectRatio="xMidYMax slice">
        {c.sun && <circle cx="930" cy="280" r="96" fill={c.sun} />}
        <path d="M0 504 V230 L150 340 L290 280 L560 504Z M640 504 L930 250 L1080 380 V504Z" fill={c.far} />
        <path d="M0 504 V400 L150 340 L330 504Z M800 504 L930 400 L1080 450 V504Z" fill={c.near} />
        <g fill={c.bits} opacity=".85">{BITS.map(([x, y, r]) => <circle key={x} cx={x} cy={y} r={r} />)}</g>
      </svg>
      {children}
    </div>
  );
};

/** #437 */
export function SaleBanner({ wishes, grab, onFocused }: { /** How many of the wishlist are on sale. */ wishes: number; grab: boolean; onFocused(): void }) {
  const s = saleWords();
  return (
    <Press className="ga-sale" label={s.button} preferred grab={grab} onFocused={onFocused} onPress={() => openWeb(s.url)}>
      <Scene key={artOfSale(s.sale)?.wide} look={s.look} art={artOfSale(s.sale)?.wide} sides={artOfSale(s.sale)?.plain} titled><h1 className="ga-title">{s.name}</h1></Scene>
      <div className="ga-foot">
        <div><span>{s.when}</span>{wishes > 0 && <span>{`${wishes} wishlist ${wishes === 1 ? 'game' : 'games'} on sale`}</span>}</div>
        <span className="ga-browse">{s.button}</span>
      </div>
    </Press>
  );
}

/** #439: only to look at, so nothing in it takes the focus. */
export function ComingUp() {
  const all = comingUp();
  if (!all.length) return null;
  const big = (s: BigSale) => s.look in SEASONS;
  return (
    <aside className="ga-coming" aria-label="Coming up">
      <h1 className="ga-title">Coming up</h1>
      {all.map((s, i) => {
        const { wait, dates } = comingWords(s);
        return (
          <div key={s.name + s.starts} className={i === 0 && big(s) ? 'ga-event ga-first' : 'ga-event'}>
            <div><Scene key={artOfSale(s)?.plain} look={s.look} art={artOfSale(s)?.plain}><h2 className="ga-title">{s.name}</h2></Scene></div>
            <p><span>{wait}</span><span>{dates}</span></p>
          </div>
        );
      })}
    </aside>
  );
}
const SEASONS = { winter: 1, spring: 1, summer: 1, autumn: 1 };
