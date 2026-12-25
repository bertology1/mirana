import { Focusable } from '@decky/ui';
import type { ReactNode } from 'react';
import { lasts, size, watts, type Device, type Space } from './device';
import { Press } from './parts';
import { gameNamed, openGamePage } from './steam';

const MOST = 5;
const Bar = ({ share }: { share: number }) => <div className="ga-progress"><i style={{ width: `${Math.min(100, Math.max(1, share * 100))}%` }} /></div>;

/** #426: a figure the device doesn't report isn't there. */
function Figure({ name, value, more, share }: { name: string; value: ReactNode; more?: string | false; share?: number }) {
  return (
    <div className="ga-figure">
      <span>{name}</span><b className="ga-title">{value}</b>{more && <p>{more}</p>}{share !== undefined && <Bar share={share} />}
    </div>
  );
}
const Room = ({ name, space }: { name: string; space: Space | null }) =>
  space && <Figure name={name} value={`${size(space.free)} free`} more={`of ${size(space.total)}`} share={1 - space.free / space.total} />;

/** #425, #426: below the cards. Only the games take the focus; without any, their panel does, so the D-pad still gets here. */
export function YourDevice({ device: d, onFocused }: { device: Device; onFocused(): void }) {
  const games = d.games.flatMap((g) => { const game = gameNamed(g.appid); return game ? [{ ...g, game }] : []; }).slice(0, MOST);
  const b = d.battery;
  const heading = <><h2>Power by game</h2><p className="ga-soft-text">Whole device while playing, on battery, last 30 days</p></>;
  return (
    <div className="ga-device">
      <h1 className="ga-title">Your device</h1>
      <div className="ga-panels">
        {games.length > 0 ? (
          <Focusable className="ga-sheet" flow-children="column">
            {heading}
            {games.map((g) => (
              <Press key={g.appid} game={g.game} className="ga-watts" label="Game page" onPress={() => openGamePage(g.game)} onFocused={onFocused}>
                <div><span>{g.game.display_name}</span><span>{watts(g.watts)}</span>{b?.full && <span>{lasts(b.full, g.watts)}</span>}</div>
                <Bar share={g.watts / games[0].watts} />
              </Press>
            ))}
          </Focusable>
        ) : (
          <Press className="ga-sheet ga-empty-sheet" onPress={() => {}} onFocused={onFocused}>
            {heading}
            <p>{b ? 'Nothing here yet. Play a game on battery for 30 minutes in all, and it shows here.' : "This device doesn't report a battery, so there's nothing to record."}</p>
          </Press>
        )}
        {(b?.health || b?.cycles || d.internal || d.sd) && (
          <div className="ga-sheet">
            <h2>Device health</h2>
            {b?.health && <Figure name="Battery health" value={`${Math.round(b.health * 100)}%`} share={b.health}
              more={!!b.full && !!b.design && `Holds ${+b.full.toFixed(b.design < 60 ? 1 : 0)} of its original ${+b.design.toFixed(b.design < 60 ? 1 : 0)} Wh`} />}
            {b?.cycles && <Figure name="Charge cycles" value={b.cycles} more="Full charges so far" />}
            <Room name="Internal storage" space={d.internal} />
            <Room name="SD card" space={d.sd} />
          </div>
        )}
      </div>
    </div>
  );
}
