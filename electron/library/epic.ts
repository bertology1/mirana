import fs from 'node:fs/promises';
import path from 'node:path';
import type { Game } from '../../shared/types';

export interface EpicManifest {
  DisplayName: string;
  AppName: string;
  CatalogNamespace: string;
  CatalogItemId: string;
  InstallLocation: string;
  LaunchExecutable?: string;
  AppCategories?: string[];
  bIsIncompleteInstall?: boolean;
  MainGameAppName?: string;
}

export function epicManifestDir(): string {
  const programData = process.env.ProgramData ?? 'C:\\ProgramData';
  return path.join(programData, 'Epic', 'EpicGamesLauncher', 'Data', 'Manifests');
}

/** Convert one parsed .item manifest into a Game, or undefined if it is not a launchable game. */
export function epicManifestToGame(m: EpicManifest): Game | undefined {
  if (!m.AppName || !m.DisplayName || m.bIsIncompleteInstall) return undefined;
  // DLC manifests point at their parent game.
  if (m.MainGameAppName && m.MainGameAppName !== m.AppName) return undefined;
  const cats = m.AppCategories ?? [];
  if (cats.length && !cats.includes('games')) return undefined;
  const key = encodeURIComponent(`${m.CatalogNamespace}:${m.CatalogItemId}:${m.AppName}`);
  return {
    id: `epic:${m.AppName}`,
    store: 'epic',
    storeGameId: m.AppName,
    title: m.DisplayName,
    installDir: m.InstallLocation,
    launch: { kind: 'uri', uri: `com.epicgames.launcher://apps/${key}?action=launch&silent=true` },
    art: {},
  };
}

export async function scanEpic(): Promise<Game[]> {
  const dir = epicManifestDir();
  let files: string[];
  try {
    files = (await fs.readdir(dir)).filter((f) => f.toLowerCase().endsWith('.item'));
  } catch {
    throw new Error('Epic Games Launcher is not installed');
  }
  const games: Game[] = [];
  for (const f of files) {
    try {
      const m = JSON.parse(await fs.readFile(path.join(dir, f), 'utf8')) as EpicManifest;
      const g = epicManifestToGame(m);
      if (g) games.push(g);
    } catch {
      /* skip */
    }
  }
  return games;
}
