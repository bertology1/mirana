/** #432: something kept on the device, with when it was asked. It outlives sleep and restarts; damaged, it's as if it were never there. */
export class Kept<T> {
  private now: { at: number; value: T } | null | undefined;
  constructor(private key: string, private fits: (value: any) => boolean) {}

  get(): { at: number; value: T } | null {
    if (this.now === undefined) {
      this.now = null;
      try {
        const k = JSON.parse(localStorage.getItem(this.key) ?? 'null');
        if (typeof k?.at === 'number' && this.fits(k.value)) this.now = { at: k.at, value: k.value };
      } catch { /* damaged: asked again */ }
    }
    return this.now;
  }
  set(value: T, at = Date.now()): void {
    this.now = { at, value };
    try { localStorage.setItem(this.key, JSON.stringify(this.now)); } catch { /* right for this session */ }
  }
  /** Never asked, or this long ago. A clock that was set back counts as old. */
  isOld(ms: number): boolean {
    const age = Date.now() - (this.get()?.at ?? -Infinity);
    return age >= ms || age < 0;
  }
}

/** The same per game, for at most this many games. */
export class KeptByGame<T> {
  private all: Kept<Record<string, { at: number; value: T }>>;
  constructor(key: string, fits: (value: any) => boolean, private most = 400) {
    this.all = new Kept(key, (v) => !!v && typeof v === 'object' && Object.values<any>(v).every((k) => typeof k?.at === 'number' && fits(k.value)));
  }
  get = (appid: number): { at: number; value: T } | null => this.all.get()?.value[appid] ?? null;
  set(appid: number, value: T): void {
    const all: Record<string, { at: number; value: T }> = { ...this.all.get()?.value, [appid]: { at: Date.now(), value } };
    const ids = Object.keys(all);
    if (ids.length > this.most) ids.sort((a, b) => all[a].at - all[b].at).slice(0, ids.length - this.most).forEach((id) => { delete all[id]; });
    this.all.set(all);
  }
}
