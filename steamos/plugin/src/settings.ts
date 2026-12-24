import type { Store } from './health';

/** #389: what the player chose in Quick Access. Kept in Steam's own storage, so an update of the plugin keeps it (#392). */
export interface Settings {
  motion: boolean;
  pixel: boolean;
  /** Text size in percent. */
  text: number;
  beta: boolean;
}

export const TEXT_SIZES = [100, 125, 150];
const DEFAULTS: Settings = { motion: true, pixel: true, text: 100, beta: false };

export class SettingsStore {
  private now: Settings;
  private listeners = new Set<() => void>();

  constructor(private store: Store) { this.now = SettingsStore.parse(store.read()); }

  static parse(text: string | null): Settings {
    let s: any = {};
    try { s = JSON.parse(text ?? '{}') ?? {}; } catch { /* damaged: defaults */ }
    const flag = (k: 'motion' | 'pixel' | 'beta') => (typeof s[k] === 'boolean' ? s[k] : DEFAULTS[k]);
    return { motion: flag('motion'), pixel: flag('pixel'), beta: flag('beta'), text: TEXT_SIZES.includes(s.text) ? s.text : DEFAULTS.text };
  }

  get = (): Settings => this.now;

  set(change: Partial<Settings>): void {
    this.now = { ...this.now, ...change };
    try { this.store.write(JSON.stringify(this.now)); } catch { /* right for this session */ }
    this.listeners.forEach((l) => l());
  }

  nextTextSize(): void { this.set({ text: TEXT_SIZES[(TEXT_SIZES.indexOf(this.now.text) + 1) % TEXT_SIZES.length] }); }

  subscribe = (l: () => void): (() => void) => { this.listeners.add(l); return () => { this.listeners.delete(l); }; };
}

const kept = (key: string): Store => ({ read: () => localStorage.getItem(key), write: (t) => localStorage.setItem(key, t) });
export const storage = kept;
export const settings = new SettingsStore(kept('game-atlas.settings'));
