import { useEffect, useMemo, useState } from 'react';
import type { Game } from '../../shared/types';
import { artUrl } from '../api';
import { useAction } from '../input';
import { ButtonHints } from './ButtonHints';
import { GameTile } from './GameTile';

const RECENT_COUNT = 12;

export type DockAction = 'library' | 'sync' | 'settings' | 'power';
const DOCK: { id: DockAction; label: string; icon: string }[] = [
  { id: 'library', label: 'All Games', icon: '▦' },
  { id: 'sync', label: 'Sync Library', icon: '⟳' },
  { id: 'settings', label: 'Settings', icon: '⚙' },
  { id: 'power', label: 'Exit', icon: '⏻' },
];

interface Props {
  games: Game[];
  active: boolean;
  syncing: boolean;
  onLaunch(g: Game): void;
  onDock(a: DockAction): void;
}

export function Home({ games, active, syncing, onLaunch, onDock }: Props) {
  const recent = useMemo(() => games.slice(0, RECENT_COUNT), [games]);
  const itemCount = recent.length + 1; // + "All Games" tile
  const [index, setIndex] = useState(0);
  const [zone, setZone] = useState<'games' | 'dock'>('games');
  const [dockIndex, setDockIndex] = useState(0);

  useEffect(() => setIndex((i) => Math.min(i, itemCount - 1)), [itemCount]);

  const selectedGame: Game | undefined = recent[index];

  useAction((a) => {
    if (zone === 'games') {
      if (a === 'left') setIndex((i) => Math.max(0, i - 1));
      else if (a === 'right') setIndex((i) => Math.min(itemCount - 1, i + 1));
      else if (a === 'down') setZone('dock');
      else if (a === 'a') selectedGame ? onLaunch(selectedGame) : onDock('library');
      else if (a === 'y') onDock('sync');
      else if (a === 'start') onDock('settings');
      else if (a === 'b') setIndex(0);
    } else {
      if (a === 'left') setDockIndex((i) => Math.max(0, i - 1));
      else if (a === 'right') setDockIndex((i) => Math.min(DOCK.length - 1, i + 1));
      else if (a === 'up' || a === 'b') setZone('games');
      else if (a === 'a') onDock(DOCK[dockIndex].id);
    }
  }, active);

  const hero = artUrl(selectedGame?.art.hero ?? selectedGame?.art.cover);

  return (
    <div className="home">
      <div className="home-backdrop" style={hero ? { backgroundImage: `url("${hero}")` } : undefined} />

      <div className="home-title" aria-live="polite">
        {zone === 'games' ? (selectedGame?.title ?? 'All Games') : DOCK[dockIndex].label}
      </div>

      <div className="carousel" style={{ ['--i' as string]: index }}>
        <div className="carousel-track">
          {recent.map((g, i) => (
            <div key={g.id} className="carousel-item" onClick={() => (i === index ? onLaunch(g) : setIndex(i))}>
              <GameTile game={g} selected={zone === 'games' && i === index} />
            </div>
          ))}
          <div className="carousel-item" onClick={() => onDock('library')}>
            <div className={`tile tile-large tile-all${zone === 'games' && index === recent.length ? ' selected' : ''}`}>
              <div className="tile-inner">
                <span className="tile-all-icon">▦</span>
                <span>All Games</span>
                <span className="tile-all-count">{games.length}</span>
              </div>
            </div>
          </div>
        </div>
        {games.length === 0 && (
          <div className="empty">{syncing ? 'Looking for your games…' : 'No games found yet. Press Y to sync your stores.'}</div>
        )}
      </div>

      <nav className="dock">
        {DOCK.map((d, i) => (
          <button
            key={d.id}
            className={`dock-btn${zone === 'dock' && i === dockIndex ? ' selected' : ''}${d.id === 'sync' && syncing ? ' spinning' : ''}`}
            onClick={() => onDock(d.id)}
            aria-label={d.label}
          >
            <span>{d.icon}</span>
          </button>
        ))}
      </nav>

      <ButtonHints
        left={syncing ? <span className="sync-note">Syncing stores…</span> : null}
        hints={zone === 'games' ? [['Y', 'Sync'], ['☰', 'Settings'], ['A', selectedGame ? 'Start' : 'Open']] : [['B', 'Back'], ['A', 'OK']]}
      />
    </div>
  );
}
