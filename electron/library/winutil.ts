import { execFile } from 'node:child_process';

export const isWindows = process.platform === 'win32';

export function run(cmd: string, args: string[], timeoutMs = 30_000): Promise<string> {
  return new Promise((resolve, reject) => {
    execFile(cmd, args, { windowsHide: true, timeout: timeoutMs, maxBuffer: 64 * 1024 * 1024 }, (err, stdout, stderr) => {
      if (err) reject(new Error(stderr?.toString().trim() || err.message));
      else resolve(stdout.toString());
    });
  });
}

export function powershell(script: string, timeoutMs = 60_000): Promise<string> {
  return run(
    'powershell.exe',
    ['-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-Command', script],
    timeoutMs,
  );
}

export interface RegKey {
  path: string;
  values: Record<string, string>;
}

/**
 * Parse `reg query <key> /s` output into keys with their values.
 * Lines look like:  "HKEY_LOCAL_MACHINE\\...\\Games\\1207658924" then
 * "    gameName    REG_SZ    Some Game".
 */
export function parseRegQuery(output: string): RegKey[] {
  const keys: RegKey[] = [];
  let cur: RegKey | null = null;
  for (const raw of output.split(/\r?\n/)) {
    if (!raw.trim()) continue;
    if (/^HKEY_/i.test(raw)) {
      cur = { path: raw.trim(), values: {} };
      keys.push(cur);
      continue;
    }
    const m = /^\s+(.+?)\s{4}(REG_\w+)\s{4}(.*)$/.exec(raw) ?? /^\s+(.+?)\s{4}(REG_\w+)\s*$/.exec(raw);
    if (m && cur) cur.values[m[1]] = (m[3] ?? '').trim();
  }
  return keys;
}

export async function regQuery(key: string, recursive = false): Promise<RegKey[]> {
  if (!isWindows) return [];
  try {
    return parseRegQuery(await run('reg.exe', ['query', key, ...(recursive ? ['/s'] : [])]));
  } catch {
    return []; // key not present
  }
}

export async function regValue(key: string, name: string): Promise<string | undefined> {
  const keys = await regQuery(key);
  return keys[0]?.values[name];
}
