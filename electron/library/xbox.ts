import path from 'node:path';
import type { Game } from '../../shared/types';
import { powershell } from './winutil';

/**
 * Xbox / Microsoft Store PC games are MSIX packages. Games built with the GDK ship a
 * MicrosoftGame.config next to their manifest, which is how we tell them apart from apps.
 */
const SCRIPT = String.raw`
$ErrorActionPreference = 'SilentlyContinue'
$out = foreach ($p in Get-AppxPackage) {
  if ($p.IsFramework -or $p.SignatureKind -eq 'System' -or -not $p.InstallLocation) { continue }
  $cfg = Join-Path $p.InstallLocation 'MicrosoftGame.config'
  if (-not (Test-Path $cfg)) { continue }
  $m = Get-AppxPackageManifest $p
  $app = @($m.Package.Applications.Application)[0]
  if (-not $app) { continue }
  $name = $m.Package.Properties.DisplayName
  if ($name -like 'ms-resource:*') {
    try { [xml]$g = Get-Content $cfg; $name = $g.Game.ShellVisuals.DefaultDisplayName } catch {}
  }
  $ve = $app.VisualElements
  [pscustomobject]@{
    PackageFamilyName = $p.PackageFamilyName
    AppId = $app.Id
    Name = $name
    InstallLocation = $p.InstallLocation
    Logo = $ve.Square150x150Logo
    Wide = $ve.DefaultTile.Wide310x150Logo
  }
}
@($out) | ConvertTo-Json -Compress
`;

export interface XboxPackageInfo {
  PackageFamilyName: string;
  AppId: string;
  Name: string | null;
  InstallLocation: string;
  Logo?: string | null;
  Wide?: string | null;
}

export function xboxPackagesToGames(pkgs: XboxPackageInfo[]): Game[] {
  return pkgs
    .filter((p) => p.Name && !p.Name.startsWith('ms-resource:'))
    .map((p) => ({
      id: `xbox:${p.PackageFamilyName}`,
      store: 'xbox' as const,
      storeGameId: p.PackageFamilyName,
      title: p.Name as string,
      installDir: p.InstallLocation,
      launch: { kind: 'appx' as const, aumid: `${p.PackageFamilyName}!${p.AppId}` },
      art: {
        cover: p.Logo ? path.join(p.InstallLocation, p.Logo) : undefined,
        hero: p.Wide ? path.join(p.InstallLocation, p.Wide) : undefined,
      },
    }));
}

export async function scanXbox(): Promise<Game[]> {
  const json = (await powershell(SCRIPT, 120_000)).trim();
  if (!json) return [];
  const parsed = JSON.parse(json) as XboxPackageInfo | XboxPackageInfo[];
  return xboxPackagesToGames(Array.isArray(parsed) ? parsed : [parsed]);
}
