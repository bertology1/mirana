import { useState } from 'react';
import { STORE_NAMES, type Game } from '../../shared/types';
import { artUrl } from '../api';

/** Deterministic gradient so games without artwork still look intentional. */
function fallbackGradient(title: string): string {
  let h = 0;
  for (const c of title) h = (h * 31 + c.charCodeAt(0)) >>> 0;
  const a = h % 360;
  const b = (a + 40 + (h >> 8) % 80) % 360;
  return `linear-gradient(135deg, hsl(${a} 55% 38%), hsl(${b} 60% 22%))`;
}

export function GameTile({ game, selected, size = 'large' }: { game: Game; selected?: boolean; size?: 'large' | 'small' }) {
  const [broken, setBroken] = useState(false);
  const src = artUrl(game.art.cover);
  const showArt = src && !broken;
  return (
    <div className={`tile tile-${size}${selected ? ' selected' : ''}`} data-store={game.store}>
      <div className="tile-inner" style={showArt ? undefined : { background: fallbackGradient(game.title) }}>
        {showArt ? (
          <img src={src} alt="" draggable={false} onError={() => setBroken(true)} />
        ) : (
          <span className="tile-fallback-title">{game.title}</span>
        )}
        <span className={`store-chip store-${game.store}`}>{STORE_NAMES[game.store]}</span>
      </div>
    </div>
  );
}
