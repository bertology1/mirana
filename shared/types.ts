export type StoreId = 'steam' | 'epic' | 'gog' | 'xbox';

export const STORE_NAMES: Record<StoreId, string> = {
  steam: 'Steam',
  epic: 'Epic Games',
  gog: 'GOG',
  xbox: 'Xbox',
};

/** How a game is started. Kept as data so the renderer never builds commands. */
export type LaunchTarget =
  | { kind: 'uri'; uri: string }
  | { kind: 'exe'; path: string; args?: string[]; cwd?: string }
  | { kind: 'appx'; aumid: string };

export interface Game {
  /** Stable id: `<store>:<store-specific id>` */
  id: string;
  store: StoreId;
  storeGameId: string;
  title: string;
  installDir?: string;
  launch: LaunchTarget;
  /** Absolute local paths or https URLs. Local paths are served via mirana-img://. */
  art: {
    cover?: string; // portrait / square-ish capsule
    hero?: string; // wide background
    icon?: string;
  };
  lastPlayed?: number; // epoch ms
}

export interface StoreSyncResult {
  store: StoreId;
  ok: boolean;
  count: number;
  error?: string;
}

export interface Library {
  games: Game[];
  syncedAt?: number;
  results: StoreSyncResult[];
}

export interface Settings {
  enabledStores: Record<StoreId, boolean>;
  launchOnStartup: boolean;
}

export const DEFAULT_SETTINGS: Settings = {
  enabledStores: { steam: true, epic: true, gog: true, xbox: true },
  launchOnStartup: false,
};

export interface HomeAppStatus {
  supported: boolean; // running on Windows 11 24H2+
  developerMode: boolean;
  registered: boolean;
  message?: string;
}

/** API exposed on window.mirana by the preload script. */
export interface MiranaApi {
  getLibrary(): Promise<Library>;
  syncLibrary(): Promise<Library>;
  launchGame(id: string): Promise<{ ok: boolean; error?: string }>;
  getSettings(): Promise<Settings>;
  saveSettings(s: Settings): Promise<Settings>;
  getHomeAppStatus(): Promise<HomeAppStatus>;
  registerHomeApp(): Promise<HomeAppStatus>;
  unregisterHomeApp(): Promise<HomeAppStatus>;
  quit(): void;
  minimize(): void;
}
