import fs from 'node:fs/promises';
import path from 'node:path';
import type { Game } from '../../shared/types';
import { parseVdf, vget, type VdfObject } from './vdf';
import { regValue } from './winutil';

/** Steam app ids that are tools/runtimes rather than games. */
const NON_GAME_APPIDS = new Set([
  '228980', // Steamworks Common Redistributables
  '1070560', // Steam Linux Runtime
  '1391110', // Steam Linux Runtime - Soldier
  '1628350', // Steam Linux Runtime - Sniper
  '1493710', // Proton Experimental
  '250820', // SteamVR
  '1826330', // Steam Audio
]);

export async function findSteamRoot(): Promise<string | undefined> {
  const candidates = [
    await regValue('HKCU\\Software\\Valve\\Steam', 'SteamPath'),
    await regValue('HKLM\\SOFTWARE\\WOW6432Node\\Valve\\Steam', 'InstallPath'),
    'C:\\Program Files (x86)\\Steam',
  ].filter(Boolean) as string[];
  for (const c of candidates) {
    const p = path.normalize(c);
    if (await exists(path.join(p, 'steamapps'))) return p;
  }
  return undefined;
}

/** Returns library folder paths from libraryfolders.vdf (old and new formats). */
export function parseLibraryFolders(vdfText: string): string[] {
  const root = vget(parseVdf(vdfText), 'libraryfolders');
  if (!root || typeof root === 'string') return [];
  const out: string[] = [];
  for (const [key, val] of Object.entries(root)) {
    if (!/^\d+$/.test(key)) continue;
    if (typeof val === 'string') out.push(val); // legacy: "1" "D:\\SteamLibrary"
    else {
      const p = vget(val, 'path');
      if (typeof p === 'string') out.push(p);
    }
  }
  return out;
}

export interface AppManifest {
  appid: string;
  name: string;
  installdir: string;
  fullyInstalled: boolean;
  lastPlayed?: number;
}

export function parseAppManifest(acfText: string): AppManifest | undefined {
  const state = vget(parseVdf(acfText), 'AppState') as VdfObject | undefined;
  if (!state || typeof state === 'string') return undefined;
  const appid = vget(state, 'appid');
  const name = vget(state, 'name');
  if (typeof appid !== 'string' || typeof name !== 'string') return undefined;
  const flags = Number(vget(state, 'StateFlags') ?? 0);
  const lastPlayed = Number(vget(state, 'LastPlayed') ?? 0);
  return {
    appid,
    name,
    installdir: String(vget(state, 'installdir') ?? ''),
    // bit 2 (4) = fully installed
    fullyInstalled: (flags & 4) === 4,
    lastPlayed: lastPlayed > 0 ? lastPlayed * 1000 : undefined,
  };
}

export async function scanSteam(): Promise<Game[]> {
  const root = await findSteamRoot();
  if (!root) throw new Error('Steam is not installed');

  const libs = new Set<string>([root]);
  try {
    const txt = await fs.readFile(path.join(root, 'steamapps', 'libraryfolders.vdf'), 'utf8');
    for (const p of parseLibraryFolders(txt)) libs.add(path.normalize(p));
  } catch {
    /* single library */
  }

  const games: Game[] = [];
  for (const lib of libs) {
    const appsDir = path.join(lib, 'steamapps');
    let files: string[] = [];
    try {
      files = (await fs.readdir(appsDir)).filter((f) => /^appmanifest_\d+\.acf$/i.test(f));
    } catch {
      continue;
    }
    for (const f of files) {
      try {
        const m = parseAppManifest(await fs.readFile(path.join(appsDir, f), 'utf8'));
        if (!m || NON_GAME_APPIDS.has(m.appid) || /redistributable|proton|runtime/i.test(m.name)) continue;
        games.push({
          id: `steam:${m.appid}`,
          store: 'steam',
          storeGameId: m.appid,
          title: m.name,
          installDir: path.join(appsDir, 'common', m.installdir),
          launch: { kind: 'uri', uri: `steam://rungameid/${m.appid}` },
          art: await steamArt(root, m.appid),
          lastPlayed: m.lastPlayed,
        });
      } catch {
        /* skip unreadable manifest */
      }
    }
  }
  return games;
}

/** Prefer Steam's local library cache; fall back to the public CDN. */
async function steamArt(root: string, appid: string): Promise<Game['art']> {
  const cache = path.join(root, 'appcache', 'librarycache');
  const cdn = `https://shared.steamstatic.com/store_item_assets/steam/apps/${appid}`;
  const local = async (name: string): Promise<string | undefined> => {
    const flat = path.join(cache, `${appid}_${name}`); // older layout
    if (await exists(flat)) return flat;
    const dir = path.join(cache, appid); // newer layout (may nest one hashed folder)
    const direct = path.join(dir, name);
    if (await exists(direct)) return direct;
    try {
      for (const sub of await fs.readdir(dir, { withFileTypes: true })) {
        if (sub.isDirectory()) {
          const nested = path.join(dir, sub.name, name);
          if (await exists(nested)) return nested;
        }
      }
    } catch {
      /* none */
    }
    return undefined;
  };
  return {
    cover: (await local('library_600x900.jpg')) ?? `${cdn}/library_600x900.jpg`,
    hero: (await local('library_hero.jpg')) ?? `${cdn}/library_hero.jpg`,
    icon: await local('logo.png'),
  };
}

async function exists(p: string): Promise<boolean> {
  try {
    await fs.access(p);
    return true;
  } catch {
    return false;
  }
}
