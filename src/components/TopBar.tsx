import { useEffect, useState } from 'react';

interface BatteryLike { level: number; charging: boolean; addEventListener(t: string, cb: () => void): void }

export function TopBar({ updateReady }: { updateReady?: boolean }) {
  const [now, setNow] = useState(() => new Date());
  const [battery, setBattery] = useState<{ level: number; charging: boolean } | null>(null);

  useEffect(() => {
    const t = setInterval(() => setNow(new Date()), 10_000);
    const nav = navigator as Navigator & { getBattery?: () => Promise<BatteryLike> };
    nav.getBattery?.().then((b) => {
      const update = () => setBattery({ level: b.level, charging: b.charging });
      update();
      b.addEventListener('levelchange', update);
      b.addEventListener('chargingchange', update);
    });
    return () => clearInterval(t);
  }, []);

  const pct = battery ? Math.round(battery.level * 100) : null;
  return (
    <header className="topbar">
      <div className="avatar" aria-hidden>☾</div>
      <div className="topbar-right">
        {updateReady && <span className="update-badge">Update ready</span>}
        <span className="clock">{now.toLocaleTimeString([], { hour: 'numeric', minute: '2-digit' })}</span>
        {pct !== null && (
          <span className="battery" title={`${pct}%`}>
            <span className="battery-pct">{pct}%</span>
            <span className="battery-body">
              <span className="battery-fill" style={{ width: `${pct}%` }} data-low={pct <= 20 || undefined} />
            </span>
            {battery?.charging && <span className="battery-bolt">⚡</span>}
          </span>
        )}
      </div>
    </header>
  );
}
