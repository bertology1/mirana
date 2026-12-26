import { Press } from './parts';
import { saleWords } from './sales';
import { openWeb } from './steam';

/** #437: art of our own, by season. Sky from dark, where the words are, to light; two layers of land; what falls or floats. */
const LOOKS: Record<string, { sky: string; far: string; near: string; bits: string; sun?: string }> = {
  winter: { sky: '#0d2a52, #1e5f8f 55%, #9fd0e0', far: '#e8f4f8', near: '#a9cfe0', bits: '#fff' },
  spring: { sky: '#12392f, #2c7a5c 55%, #cfe6a6', far: '#9cc983', near: '#5f9e62', bits: '#ffc9dd' },
  summer: { sky: '#3c1a40, #b04a3c 55%, #ffbf66', far: '#8a3050', near: '#4b1c3f', bits: '#ffe3a8', sun: '#fff0c0' },
  autumn: { sky: '#2b1420, #84381f 55%, #e59c48', far: '#b8552a', near: '#6e2a1c', bits: '#ffc46b' },
  other: { sky: '#17123c, #4a3a9c 55%, #a997f0', far: '#6d59c9', near: '#33277a', bits: '#e6e0ff' },
};
const BITS = [[980, 90, 6], [1120, 220, 9], [1290, 70, 5], [1450, 180, 8], [860, 250, 5], [1540, 60, 4], [1050, 330, 5], [1220, 150, 4]];

export function SaleBanner({ wishes, grab, onFocused }: { /** How many of the wishlist are on sale. */ wishes: number; grab: boolean; onFocused(): void }) {
  const s = saleWords();
  const c = LOOKS[s.look] ?? LOOKS.other;
  const mine = wishes > 0 && `${wishes} ${wishes === 1 ? 'game' : 'games'} on your wishlist ${wishes === 1 ? 'is' : 'are'} on sale`;
  return (
    <Press className="ga-sale" label={s.button} preferred grab={grab} onFocused={onFocused} onPress={() => openWeb(s.url)}>
      <div className="ga-scene" style={{ background: `linear-gradient(115deg, ${c.sky})` }} aria-hidden="true">
        <svg viewBox="0 0 1616 504" preserveAspectRatio="xMaxYMax slice">
          {c.sun && <circle cx="1340" cy="250" r="120" fill={c.sun} />}
          <path d="M920 504 L1200 280 L1340 390 L1480 190 L1616 300 V504Z" fill={c.far} />
          <path d="M1100 504 L1340 390 L1500 460 L1616 430 V504Z" fill={c.near} />
          <g fill={c.bits} opacity=".85">{BITS.map(([x, y, r]) => <circle key={x} cx={x} cy={y} r={r} />)}</g>
        </svg>
      </div>
      <span>{s.over}</span><b className="ga-title">{s.name}</b>
      <span>{[s.when, mine].filter(Boolean).join(' · ')}</span><span className="ga-browse">{s.button}</span>
    </Press>
  );
}
