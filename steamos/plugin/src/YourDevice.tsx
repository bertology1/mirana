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
      <span>{name}</span><div><b className="ga-title">{value}</b>{more && <span>{more}</span>}</div>{share !== undefined && <Bar share={share} />}
    </div>
  );
}
const Room = ({ name, space }: { name: string; space: Space | null }) =>
  space && <Figure name={name} value={size(space.free)} more={`free of ${size(space.total)}`} share={1 - space.free / space.total} />;

/** #426: on the first screen, beside why a game is suggested. To be read only. */
export function DeviceHealth({ device: { battery: b, internal, sd } }: { device: Device }) {
  if (!b?.health && !b?.cycles && !internal && !sd) return null;
  const wh = (n: number) => +n.toFixed(b!.design! < 60 ? 1 : 0);
  return (
    <div className="ga-health" role="group" aria-label="Device health">
      {b?.health && <Figure name="Battery health" value={`${Math.round(b.health * 100)}%`} share={b.health} more={!!b.full && !!b.design && `${wh(b.full)} of ${wh(b.design)} Wh`} />}
      {b?.cycles && <Figure name="Charge cycles" value={b.cycles} />}
      <Room name="Internal storage" space={internal} />
      <Room name="SD card" space={sd} />
    </div>
  );
}

/** #425: below the cards. The games take the focus; without any, their panel does, so the D-pad still gets here. */
export function PowerByGame({ device: { games: told, battery: b }, onFocused }: { device: Device; onFocused(): void }) {
  const games = told.flatMap((g) => { const game = gameNamed(g.appid); return game ? [{ ...g, game }] : []; }).slice(0, MOST);
  if (!b && !games.length) return null; // nothing to record
  const note = <p className="ga-soft-text">Whole device while playing, on battery, last 30 days</p>;
  return (
    <div className="ga-device">
      <h1 className="ga-title">Power by game</h1>
      {games.length > 0 ? (
        <Focusable className="ga-sheet" flow-children="column">
          {note}
          {games.map((g) => (
            <Press key={g.appid} game={g.game} className="ga-watts" label="Game page" onPress={() => openGamePage(g.game)} onFocused={onFocused}>
              <div><span>{g.game.display_name}</span><span>{watts(g.watts)}</span>{b?.full && <span>{lasts(b.full, g.watts)}</span>}</div>
              <Bar share={g.watts / games[0].watts} />
            </Press>
          ))}
        </Focusable>
      ) : (
        <Press className="ga-sheet ga-empty-sheet" onPress={() => {}} onFocused={onFocused}>
          {note}
          <p>Nothing here yet. Play a game on battery for 30 minutes in all, and it shows here.</p>
        </Press>
      )}
    </div>
  );
}
