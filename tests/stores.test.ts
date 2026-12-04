import { describe, expect, it } from 'vitest';
import { epicManifestToGame, type EpicManifest } from '../electron/library/epic';
import { gogKeysToGames } from '../electron/library/gog';
import { sortGames } from '../electron/library/index';
import { parseAppManifest, parseLibraryFolders } from '../electron/library/steam';
import { parseVdf, vget } from '../electron/library/vdf';
import { parseRegQuery } from '../electron/library/winutil';
import { xboxPackagesToGames } from '../electron/library/xbox';

describe('vdf', () => {
  it('parses nested objects, escapes and comments', () => {
    const v = parseVdf(`// header\n"Root"\n{\n  "a" "1"\n  "path" "C:\\\\Games"\n  "child" { "x" "y" }\n}`);
    expect(vget(v, 'root', 'a')).toBe('1');
    expect(vget(v, 'ROOT', 'path')).toBe('C:\\Games');
    expect(vget(v, 'Root', 'child', 'x')).toBe('y');
  });
});

describe('steam', () => {
  it('reads library folders (new format)', () => {
    const txt = `"libraryfolders"
{
  "0" { "path" "C:\\\\Program Files (x86)\\\\Steam" "apps" { "620" "123" } }
  "1" { "path" "D:\\\\SteamLibrary" }
}`;
    expect(parseLibraryFolders(txt)).toEqual(['C:\\Program Files (x86)\\Steam', 'D:\\SteamLibrary']);
  });

  it('reads library folders (legacy format)', () => {
    expect(parseLibraryFolders(`"LibraryFolders" { "TimeNextStatsReport" "1" "1" "E:\\\\Games" }`)).toEqual(['E:\\Games']);
  });

  it('reads an app manifest', () => {
    const m = parseAppManifest(`"AppState"
{
  "appid"  "620"
  "name"   "Portal 2"
  "StateFlags" "4"
  "installdir" "Portal 2"
  "LastPlayed" "1700000000"
}`);
    expect(m).toEqual({ appid: '620', name: 'Portal 2', installdir: 'Portal 2', fullyInstalled: true, lastPlayed: 1700000000000 });
  });
});

describe('epic', () => {
  const base: EpicManifest = {
    DisplayName: 'Fortnite', AppName: 'Fortnite', CatalogNamespace: 'fn', CatalogItemId: 'abc',
    InstallLocation: 'C:\\Epic\\Fortnite', AppCategories: ['public', 'games', 'applications'],
  };
  it('builds a launcher URI', () => {
    const g = epicManifestToGame(base)!;
    expect(g.id).toBe('epic:Fortnite');
    expect(g.launch).toEqual({ kind: 'uri', uri: 'com.epicgames.launcher://apps/fn%3Aabc%3AFortnite?action=launch&silent=true' });
  });
  it('skips DLC, non-games and incomplete installs', () => {
    expect(epicManifestToGame({ ...base, AppName: 'dlc1', MainGameAppName: 'Fortnite' })).toBeUndefined();
    expect(epicManifestToGame({ ...base, AppCategories: ['applications'] })).toBeUndefined();
    expect(epicManifestToGame({ ...base, bIsIncompleteInstall: true })).toBeUndefined();
  });
});

describe('gog', () => {
  const reg = `
HKEY_LOCAL_MACHINE\\SOFTWARE\\WOW6432Node\\GOG.com\\Games\\1207658924
    gameID    REG_SZ    1207658924
    gameName    REG_SZ    The Witcher 3: Wild Hunt
    exe    REG_SZ    D:\\GOG\\Witcher3\\bin\\x64\\witcher3.exe
    path    REG_SZ    D:\\GOG\\Witcher3
    workingDir    REG_SZ    D:\\GOG\\Witcher3\\bin\\x64
    launchParam    REG_SZ    -debug "a b"

HKEY_LOCAL_MACHINE\\SOFTWARE\\WOW6432Node\\GOG.com\\Games\\1640424747
    gameID    REG_SZ    1640424747
    gameName    REG_SZ    Witcher 3 DLC
    dependsOn    REG_SZ    1207658924
`;
  it('parses reg query output', () => {
    const keys = parseRegQuery(reg);
    expect(keys).toHaveLength(2);
    expect(keys[0].values.gameName).toBe('The Witcher 3: Wild Hunt');
  });
  it('launches directly without Galaxy, skipping DLC', () => {
    const games = gogKeysToGames(parseRegQuery(reg));
    expect(games).toHaveLength(1);
    expect(games[0].launch).toEqual({
      kind: 'exe', path: 'D:\\GOG\\Witcher3\\bin\\x64\\witcher3.exe', args: ['-debug', 'a b'], cwd: 'D:\\GOG\\Witcher3\\bin\\x64',
    });
  });
  it('launches through Galaxy when installed', () => {
    const [g] = gogKeysToGames(parseRegQuery(reg), 'C:\\GOG Galaxy\\GalaxyClient.exe');
    expect(g.launch.kind === 'exe' && g.launch.args).toEqual(['/command=runGame', '/gameId=1207658924', '/path=D:\\GOG\\Witcher3']);
  });
});

describe('xbox', () => {
  it('builds an AUMID launch target', () => {
    const [g] = xboxPackagesToGames([
      { PackageFamilyName: 'Microsoft.Forza_8wekyb3d8bbwe', AppId: 'Game', Name: 'Forza', InstallLocation: 'C:\\XboxGames\\Forza\\Content', Logo: 'Logo.png' },
      { PackageFamilyName: 'X_1', AppId: 'App', Name: 'ms-resource:AppName', InstallLocation: 'C:\\x' },
    ]);
    expect(g.launch).toEqual({ kind: 'appx', aumid: 'Microsoft.Forza_8wekyb3d8bbwe!Game' });
    expect(g.title).toBe('Forza');
  });
});

describe('sortGames', () => {
  it('orders by last played, then title', () => {
    const mk = (title: string, lastPlayed?: number) => ({ id: title, title, lastPlayed }) as never;
    expect(sortGames([mk('b'), mk('a'), mk('z', 5), mk('y', 9)]).map((g: { title: string }) => g.title)).toEqual(['y', 'z', 'a', 'b']);
  });
});
