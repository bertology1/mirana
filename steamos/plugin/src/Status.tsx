import { useEffect, useState } from 'react';
import { useLive } from './parts';
import { battery, clockText, hours24, network } from './steam';

const LOW = 0.2;
const ARCS = ['M9.1 16.1a4.4 4.4 0 0 1 5.8 0', 'M5.8 12.6a9.2 9.2 0 0 1 12.4 0', 'M2.5 9a14 14 0 0 1 19 0'];

function Clock() {
  const full = useLive(hours24);
  const [now, tick] = useState(() => Date.now());
  useEffect(() => {
    const timer = setTimeout(() => tick(Date.now()), 60_050 - (Date.now() % 60_000));
    return () => clearTimeout(timer);
  }, [now]);
  return <span>{clockText(new Date(now), full)}</span>;
}

/** #399: network, battery and time. To look at only: nothing here takes the focus or a touch. */
export function Status() {
  const net = useLive(network);
  const power = useLive(battery);
  const level = power && Math.min(1, Math.max(0, power.level));
  const line = { fill: 'none', stroke: 'currentColor', strokeWidth: 2.2, strokeLinecap: 'round', strokeLinejoin: 'round' } as const;
  return (
    <div className="ga-status">
      <svg role="img" aria-label={!net.online ? 'Offline' : net.wired ? 'Wired network' : 'Wi-Fi'} viewBox="0 0 24 24" {...line}>
        {net.wired ? <path d="M9 3h6v5H9zM3 16h6v5H3zM15 16h6v5h-6zM12 8v4M6 16v-4h12v4" />
          : <>{ARCS.map((d, i) => <path key={d} d={d} opacity={net.online && i < net.bars ? 1 : 0.35} />)}<path d="M12 19.6v.1" /></>}
        {!net.online && <path d="M4 3l16 18" />}
      </svg>
      {power && level !== null && (
        <span className={level <= LOW && !power.charging ? 'ga-low' : undefined}>
          <svg className="ga-battery" role="img" aria-label={power.charging ? 'Charging' : level <= LOW ? 'Battery low' : 'Battery'} viewBox="0 0 52 28">
            <rect x="1.5" y="1.5" width="44" height="25" rx="6" fill="none" stroke="currentColor" strokeWidth="3" />
            <rect x="47" y="9" width="4" height="10" rx="2" fill="currentColor" />
            <rect x="6" y="6" width={Math.max(3, 35 * level)} height="16" rx="3" fill="currentColor" opacity={power.charging ? 0.45 : 1} />
            {power.charging && <path d="M26 3L15 15.5h7L20 25l11-12.5h-7z" fill="currentColor" stroke="#0b0f14" strokeWidth="1.5" strokeLinejoin="round" />}
          </svg>
          {Math.round(level * 100)}%
        </span>
      )}
      <Clock />
    </div>
  );
}
