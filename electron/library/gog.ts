import path from 'node:path';
import type { Game } from '../../shared/types';
import { regQuery, regValue, type RegKey } from './winutil';

const GOG_GAMES_KEY = 'HKLM\\SOFTWARE\\WOW6432Node\\GOG.com\\Games';

/** Each GOG install writes a subkey under GOG.com\Games with gameID/gameName/exe/... */
export function gogKeysToGames(keys: RegKey[], galaxyExe?: string): Game[] {
  const games: Game[] = [];
  for (const k of keys) {
    const v = k.values;
    const id = v.gameID;
    const title = v.gameName ?? v.GAMENAME;
    if (!id || !title) continue;
    // Skip DLC entries (they reference a different root game).
    if (v.dependsOn && v.dependsOn !== id) continue;
    const exe = v.exe || v.EXE;
    const installDir = v.path || v.PATH;
    let launch: Game['launch'] | undefined;
    if (galaxyExe && installDir) {
      launch = {
        kind: 'exe',
        path: galaxyExe,
        args: ['/command=runGame', `/gameId=${id}`, `/path=${installDir}`],
        cwd: path.dirname(galaxyExe),
      };
    } else if (exe) {
      launch = { kind: 'exe', path: exe, args: splitArgs(v.launchParam ?? ''), cwd: v.workingDir || installDir };
    }
    if (!launch) continue;
    games.push({ id: `gog:${id}`, store: 'gog', storeGameId: id, title, installDir, launch, art: {} });
  }
  return games;
}

function splitArgs(s: string): string[] {
  return (s.match(/"[^"]*"|\S+/g) ?? []).map((a) => a.replace(/^"|"$/g, ''));
}

export async function scanGog(): Promise<Game[]> {
  const keys = (await regQuery(GOG_GAMES_KEY, true)).filter((k) => /\\Games\\\d+$/i.test(k.path));
  const galaxyDir = await regValue('HKLM\\SOFTWARE\\WOW6432Node\\GOG.com\\GalaxyClient\\paths', 'client');
  const galaxyExe = galaxyDir ? path.join(galaxyDir, 'GalaxyClient.exe') : undefined;
  if (!keys.length && !galaxyExe) throw new Error('GOG Galaxy is not installed');
  return gogKeysToGames(keys, galaxyExe);
}
