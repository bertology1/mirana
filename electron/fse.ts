import { app } from 'electron';
import fs from 'node:fs/promises';
import os from 'node:os';
import path from 'node:path';
import type { HomeAppStatus } from '../shared/types';
import { run } from './library/winutil';

/**
 * Registration as the Windows "Full screen experience" home app is done by
 * register-fse-home.ps1 (shipped in resources/fse). See that script for details.
 */
function scriptPath(): string {
  return app.isPackaged
    ? path.join(process.resourcesPath, 'fse', 'register-fse-home.ps1')
    : path.join(app.getAppPath(), 'scripts', 'register-fse-home.ps1');
}

function windowsBuild(): number {
  return Number(os.release().split('.')[2] ?? 0);
}

async function runScript(args: string[]): Promise<HomeAppStatus> {
  if (process.platform !== 'win32') {
    return { supported: false, developerMode: false, registered: false, message: 'Only available on Windows.' };
  }
  if (!app.isPackaged && !args.includes('-Status')) {
    return {
      ...(await runScript(['-Status'])),
      message: 'Build the app first (npm run dist), then register from the installed copy.',
    };
  }
  const exe = path.basename(process.execPath);
  const full = [
    '-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-File', scriptPath(),
    '-InstallDir', path.dirname(process.execPath), '-Executable', exe, '-Version', app.getVersion(),
    ...args,
  ];
  try {
    const out = await run('powershell.exe', full, 120_000);
    const json = out.trim().split(/\r?\n/).pop() ?? '{}';
    return JSON.parse(json) as HomeAppStatus;
  } catch (e) {
    // Exit code 2 = developer mode off; the script still printed status JSON.
    const msg = (e as Error).message;
    const jsonLine = msg.split(/\r?\n/).find((l) => l.trim().startsWith('{'));
    if (jsonLine) return JSON.parse(jsonLine) as HomeAppStatus;
    return {
      supported: windowsBuild() >= 26100,
      developerMode: false,
      registered: false,
      message: msg,
    };
  }
}

export const homeApp = {
  status: () => runScript(['-Status']),
  register: () => runScript([]),
  unregister: () => runScript(['-Unregister']),
};

/**
 * The home-app registration points at AppxManifest.xml inside the install folder.
 * An update (NSIS reinstall) wipes that folder, so after an update we quietly
 * re-register if the user had registered before — also bumping the package version.
 */
export async function repairHomeAppAfterUpdate(): Promise<void> {
  if (process.platform !== 'win32' || !app.isPackaged) return;
  const manifest = path.join(path.dirname(process.execPath), 'AppxManifest.xml');
  let manifestVersion: string | undefined;
  try {
    const xml = await fs.readFile(manifest, 'utf8');
    manifestVersion = /<Identity[^>]*\sVersion="([^"]+)"/.exec(xml)?.[1];
  } catch {
    /* missing after an update */
  }
  const wanted = toPackageVersion(app.getVersion());
  if (manifestVersion === wanted) return;
  const status = await homeApp.status();
  if (status.registered && status.developerMode) await homeApp.register();
}

export function toPackageVersion(v: string): string {
  const parts = v.split(/[^0-9]+/).filter(Boolean).slice(0, 4);
  while (parts.length < 4) parts.push('0');
  return parts.join('.');
}
