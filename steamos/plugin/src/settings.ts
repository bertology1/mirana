import type { Store } from './health';

export type Layout = 'shelf' | 'footlights' | 'wall' | 'stage';
/** #397, in the order the panel steps through them. */
export const LAYOUTS: [Layout, string][] = [
  ['shelf', 'Top Shelf'], ['footlights', 'Footlights'], ['wall', 'Wall of Fame'], ['stage', 'Stage Left'],
];
export type Font = 'bitcount' | 'inter';
/** A game marked Not for me in For You (#390), with its tags, so games like it count less. */
export interface NotForMe { appid: number; tags: number[] }

/** #389: what the player chose in Quick Access. Kept in Steam's own storage, so an update of the plugin keeps it (#392). */
export interface Settings {
  motion: boolean;
  font: Font;
  /** Text size in percent. */
  text: number;
  layout: Layout;
  /** Square tiles in Stage Left. */
  square: boolean;
  beta: boolean;
  /** A test (#408): a splash while a game starts. */
  splash: boolean;
  hidden: NotForMe[];
}

export const TEXT_SIZES = [100, 125, 150];
const DEFAULTS: Settings = { motion: true, font: 'bitcount', text: 100, layout: 'shelf', square: false, beta: false, splash: false, hidden: [] };
const after = <T,>(list: T[], now: T): T => list[(list.indexOf(now) + 1) % list.length];

export class SettingsStore {
  private now: Settings;
  private listeners = new Set<() => void>();

  constructor(private store: Store) { this.now = SettingsStore.parse(store.read()); }

  static parse(text: string | null): Settings {
    let s: any = {};
    try { s = JSON.parse(text ?? '{}') ?? {}; } catch { /* damaged: defaults */ }
    const flag = (k: 'motion' | 'beta' | 'square' | 'splash') => (typeof s[k] === 'boolean' ? s[k] : DEFAULTS[k]);
    return {
      motion: flag('motion'), beta: flag('beta'), square: flag('square'), splash: flag('splash'),
      // 0.2 had a "Pixel font" switch for titles: off meant the plain font.
      font: s.font === 'inter' || (s.font === undefined && s.pixel === false) ? 'inter' : DEFAULTS.font,
      text: TEXT_SIZES.includes(s.text) ? s.text : DEFAULTS.text,
      layout: LAYOUTS.some(([id]) => id === s.layout) ? s.layout : DEFAULTS.layout,
      hidden: (Array.isArray(s.hidden) ? s.hidden : []).filter((h: any) => Number.isInteger(h?.appid) && Array.isArray(h.tags)),
    };
  }

  get = (): Settings => this.now;

  set(change: Partial<Settings>): void {
    this.now = { ...this.now, ...change };
    try { this.store.write(JSON.stringify(this.now)); } catch { /* right for this session */ }
    this.listeners.forEach((l) => l());
  }

  nextTextSize(): void { this.set({ text: after(TEXT_SIZES, this.now.text) }); }
  nextLayout(): void { this.set({ layout: after(LAYOUTS.map(([id]) => id), this.now.layout) }); }

  subscribe = (l: () => void): (() => void) => { this.listeners.add(l); return () => { this.listeners.delete(l); }; };
}

const kept = (key: string): Store => ({ read: () => localStorage.getItem(key), write: (t) => localStorage.setItem(key, t) });
export const storage = kept;
export const settings = new SettingsStore(kept('game-atlas.settings'));
