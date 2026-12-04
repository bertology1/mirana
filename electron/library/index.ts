import fs from 'node:fs/promises';
import path from 'node:path';
import type { Game, Library, Settings, StoreId, StoreSyncResult } from '../../shared/types';
import { scanEpic } from './epic';
import { scanGog } from './gog';
import { scanSteam } from './steam';
import { scanXbox } from './xbox';

const SCANNERS: Record<StoreId, () => Promise<Game[]>> = {
  steam: scanSteam,
  epic: scanEpic,
  gog: scanGog,
  xbox: scanXbox,
};

export class LibraryService {
  private library: Library = { games: [], results: [] };
  private loaded = false;
  private syncing: Promise<Library> | null = null;

  constructor(private readonly cacheFile: string) {}

  async get(): Promise<Library> {
    if (!this.loaded) {
      try {
        this.library = JSON.parse(await fs.readFile(this.cacheFile, 'utf8')) as Library;
      } catch {
        /* first run */
      }
      this.loaded = true;
    }
    return this.library;
  }

  find(id: string): Game | undefined {
    return this.library.games.find((g) => g.id === id);
  }

  /** Re-scan every enabled store in parallel. One store failing never blocks the others. */
  sync(settings: Settings): Promise<Library> {
    if (this.syncing) return this.syncing;
    this.syncing = (async () => {
      const prev = await this.get();
      const prevById = new Map(prev.games.map((g) => [g.id, g]));
      const stores = (Object.keys(SCANNERS) as StoreId[]).filter((s) => settings.enabledStores[s]);
      const settled = await Promise.allSettled(stores.map((s) => SCANNERS[s]()));

      const games: Game[] = [];
      const results: StoreSyncResult[] = settled.map((r, i) => {
        const store = stores[i];
        if (r.status === 'fulfilled') {
          for (const g of r.value) {
            // Keep our own play history if the store doesn't report one.
            const old = prevById.get(g.id);
            games.push({ ...g, lastPlayed: Math.max(g.lastPlayed ?? 0, old?.lastPlayed ?? 0) || undefined });
          }
          return { store, ok: true, count: r.value.length };
        }
        return { store, ok: false, count: 0, error: String(r.reason?.message ?? r.reason) };
      });

      this.library = { games: sortGames(games), results, syncedAt: Date.now() };
      await this.save();
      return this.library;
    })().finally(() => {
      this.syncing = null;
    });
    return this.syncing;
  }

  async markPlayed(id: string): Promise<void> {
    const g = this.find(id);
    if (!g) return;
    g.lastPlayed = Date.now();
    this.library.games = sortGames(this.library.games);
    await this.save();
  }

  private async save(): Promise<void> {
    await fs.mkdir(path.dirname(this.cacheFile), { recursive: true });
    await fs.writeFile(this.cacheFile, JSON.stringify(this.library, null, 2));
  }
}

/** Most recently played first, then alphabetical — the order the home carousel shows. */
export function sortGames(games: Game[]): Game[] {
  return [...games].sort(
    (a, b) => (b.lastPlayed ?? 0) - (a.lastPlayed ?? 0) || a.title.localeCompare(b.title),
  );
}
