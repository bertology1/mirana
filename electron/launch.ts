import { shell } from 'electron';
import { spawn } from 'node:child_process';
import type { LaunchTarget } from '../shared/types';

export async function launch(target: LaunchTarget): Promise<void> {
  switch (target.kind) {
    case 'uri':
      await shell.openExternal(target.uri);
      return;
    case 'appx':
      // AUMID activation through the shell's AppsFolder works for any packaged app.
      spawn('explorer.exe', [`shell:AppsFolder\\${target.aumid}`], { detached: true, stdio: 'ignore' }).unref();
      return;
    case 'exe':
      await new Promise<void>((resolve, reject) => {
        const child = spawn(target.path, target.args ?? [], {
          cwd: target.cwd,
          detached: true,
          stdio: 'ignore',
          windowsHide: false,
        });
        child.once('error', reject);
        child.once('spawn', () => {
          child.unref();
          resolve();
        });
      });
  }
}
