import { DEFAULT_SETTINGS, type Game, type HomeAppStatus, type Library, type MiranaApi, type Settings, type UpdateStatus } from '../shared/types';

type Bridge = MiranaApi & { onLibraryUpdated?(cb: (l: Library) => void): () => void };

declare global {
  interface Window {
    mirana?: Bridge;
  }
}

/** Local artwork paths go through the mirana-img:// protocol registered by the main process. */
export function artUrl(src?: string): string | undefined {
  if (!src) return undefined;
  if (/^(https?|data|mirana-img):/i.test(src)) return src;
  return `mirana-img://local/${encodeURIComponent(src)}`;
}

// ---- Demo backend so the UI runs in a normal browser (`npm run dev:web`). ----
const DEMO_TITLES: [Game['store'], string][] = [
  ['steam', 'Starfall Odyssey'], ['xbox', 'Iron Tide'], ['epic', 'Neon Drift'],
  ['gog', 'The Lantern Keeper'], ['steam', 'Hollow Peaks'], ['steam', 'Circuit Breakers'],
  ['xbox', 'Skyward Rally'], ['epic', 'Moss & Marrow'], ['gog', 'Sunken Archive'],
  ['steam', 'Pixel Harvest'], ['xbox', 'Frontier Legion'], ['epic', 'Void Runner'],
  ['steam', 'Tidebound'], ['gog', 'Clockwork Saints'], ['steam', 'Ember Hearts'],
];

function demoLibrary(): Library {
  const now = Date.now();
  const games: Game[] = DEMO_TITLES.map(([store, title], i) => ({
    id: `${store}:demo${i}`,
    store,
    storeGameId: `demo${i}`,
    title,
    launch: { kind: 'uri', uri: 'about:blank' },
    art: {},
    lastPlayed: now - i * 3_600_000,
  }));
  return {
    games,
    syncedAt: now,
    results: (['steam', 'epic', 'gog', 'xbox'] as const).map((s) => ({
      store: s, ok: true, count: games.filter((g) => g.store === s).length,
    })),
  };
}

let demoSettings: Settings = structuredClone(DEFAULT_SETTINGS);
const demoHome: HomeAppStatus = {
  supported: false, developerMode: false, registered: false,
  message: 'Demo mode: run the Windows build to register Mirana as the home app.',
};
let demoUpdate: UpdateStatus = { state: 'up-to-date', currentVersion: '0.1.0', checkedAt: Date.now() };
const demoUpdateListeners = new Set<(s: UpdateStatus) => void>();
const setDemoUpdate = (s: UpdateStatus) => {
  demoUpdate = s;
  demoUpdateListeners.forEach((cb) => cb(s));
};
const wait = <T,>(v: T, ms = 300) => new Promise<T>((r) => setTimeout(() => r(v), ms));

const demo: Bridge = {
  getLibrary: () => wait(demoLibrary(), 50),
  syncLibrary: () => wait(demoLibrary(), 1200),
  launchGame: () => wait({ ok: true }),
  getSettings: () => wait(demoSettings, 10),
  saveSettings: (s) => wait((demoSettings = s), 10),
  getHomeAppStatus: () => wait(demoHome),
  registerHomeApp: () => wait(demoHome),
  unregisterHomeApp: () => wait(demoHome),
  getVersion: () => wait('0.1.0', 10),
  getUpdateStatus: () => wait(demoUpdate, 10),
  checkForUpdates: async () => {
    // Demo: pretend a new version is found and downloaded.
    setDemoUpdate({ ...demoUpdate, state: 'checking' });
    await wait(null, 600);
    for (let p = 0; p <= 100; p += 25) {
      setDemoUpdate({ ...demoUpdate, state: 'downloading', version: '0.2.0', progress: p });
      await wait(null, 250);
    }
    setDemoUpdate({ ...demoUpdate, state: 'ready', version: '0.2.0', progress: 100 });
    return demoUpdate;
  },
  installUpdate: () => setDemoUpdate({ state: 'up-to-date', currentVersion: '0.2.0', checkedAt: Date.now() }),
  onUpdateStatus: (cb) => {
    demoUpdateListeners.add(cb);
    return () => demoUpdateListeners.delete(cb);
  },
  quit: () => undefined,
  minimize: () => undefined,
};

export const api: Bridge = window.mirana ?? demo;
export const isDemo = !window.mirana;
