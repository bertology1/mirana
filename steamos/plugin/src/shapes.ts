import { Live } from './steam';

/**
 * Posters are 2:3, but a player can have square artwork, from SteamGridDB for one. In a row each tile takes its own picture's shape;
 * a grid needs one shape for all, which is the one most pictures have.
 */
const KEY = 'game-atlas.square';
const ENOUGH = 4;
const shapes = new Map<number, boolean>();

/** Most artwork is square. Kept, so a grid is drawn right from the start. */
export const mostlySquare = new Live(localStorage.getItem(KEY) === 'true');
export const isSquare = (appid: number): boolean => shapes.get(appid) ?? false;

export function sawShape(appid: number, width: number, height: number): boolean {
  const square = height > 0 && width / height > 0.85;
  if (shapes.get(appid) !== square) {
    shapes.set(appid, square);
    const most = [...shapes.values()].filter(Boolean).length * 2 > shapes.size;
    if (shapes.size >= ENOUGH && most !== mostlySquare.get()) { localStorage.setItem(KEY, String(most)); mostlySquare.set(most); }
  }
  return square;
}
