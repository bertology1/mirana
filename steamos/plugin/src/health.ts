/**
 * #386: whether Game Atlas may draw one of Steam's screens (Home, Library). It stands aside for the rest of the session after an error, and stays
 * off after two failed starts in a row, until the player turns it back on. A start that took all of Steam down with it
 * is noticed the next time: it began and never ended.
 */
export interface Saved {
  on: boolean;
  /** Failed starts in a row. */
  failures: number;
  /** Our screen is being drawn and hasn't proved itself yet. */
  begun: boolean;
  /** Why it's off, for the panel. */
  reason: string;
}

export interface Store {
  read(): string | null;
  write(text: string): void;
}

export const FAILURES_BEFORE_OFF = 2;

export class Health {
  private saved: Saved;
  private stopped = false;
  private unloaded = false;
  private listeners = new Set<() => void>();

  constructor(private store: Store, readonly screen: string) {
    this.saved = Health.parse(store.read());
    if (this.saved.begun) this.count(`Steam closed while the Game Atlas ${screen} was opening.`);
  }

  static parse(text: string | null): Saved {
    let s: Partial<Saved> = {};
    try { s = JSON.parse(text ?? '{}') ?? {}; } catch { /* damaged settings: start afresh */ }
    return {
      on: s.on !== false,
      failures: Number.isInteger(s.failures) ? Math.max(0, s.failures!) : 0,
      begun: s.begun === true,
      reason: typeof s.reason === 'string' ? s.reason : '',
    };
  }

  /** Our screen may be drawn now. */
  get active(): boolean { return this.saved.on && !this.stopped && !this.unloaded; }
  get reason(): string { return this.active ? '' : this.saved.reason; }

  /** The player's switch. On also forgets what went wrong before. */
  set(on: boolean): void {
    this.stopped = false;
    this.save({ on, failures: 0, begun: false, reason: '' });
  }

  /** It is on screen. */
  begin(): void { this.save({ ...this.saved, begun: true }); }
  /** It has been up long enough to trust. */
  settled(): void { this.save({ ...this.saved, begun: false, failures: 0, reason: '' }); }
  /** The player left before that: neither good nor bad. */
  left(): void { if (this.saved.begun) this.save({ ...this.saved, begun: false }); }

  /** An error while drawing: Steam's own screen from now on. */
  fail(reason: string): void {
    if (this.stopped) return;
    this.stopped = true;
    this.count(reason);
  }

  /** The plugin is being removed or reloaded: Steam's screens come back at once, and the setting stays. */
  unload(): void {
    this.unloaded = true;
    this.left();
    this.changed();
  }

  subscribe = (listener: () => void): (() => void) => {
    this.listeners.add(listener);
    return () => { this.listeners.delete(listener); };
  };

  private count(reason: string): void {
    const failures = this.saved.failures + 1;
    const off = failures >= FAILURES_BEFORE_OFF;
    this.save({
      on: this.saved.on && !off, failures, begun: false,
      reason: off ? `${reason} It failed twice in a row, so it stays off until you turn it back on.` : reason,
    });
  }

  private save(next: Saved): void {
    this.saved = next;
    try { this.store.write(JSON.stringify(next)); } catch { /* storage full or blocked: still right for this session */ }
    this.changed();
  }

  private changed(): void { this.listeners.forEach((l) => l()); }
}
