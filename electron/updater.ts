import { app, type BrowserWindow } from 'electron';
import { autoUpdater } from 'electron-updater';
import type { UpdateStatus } from '../shared/types';

const CHECK_INTERVAL_MS = 4 * 60 * 60 * 1000;
const FIRST_CHECK_DELAY_MS = 15_000;

/**
 * Background updates from GitHub Releases (see "publish" in package.json).
 * Downloads quietly; installs when the user picks "Restart to update" or the
 * next time Mirana quits — never in the middle of a game.
 */
export class Updater {
  private status: UpdateStatus;
  private timer: NodeJS.Timeout | undefined;

  constructor(private readonly getWindow: () => BrowserWindow | null) {
    const supported = app.isPackaged && process.platform === 'win32';
    this.status = { state: supported ? 'idle' : 'unsupported', currentVersion: app.getVersion() };
    if (!supported) return;

    autoUpdater.autoDownload = true;
    autoUpdater.autoInstallOnAppQuit = true;
    autoUpdater.allowPrerelease = false;

    autoUpdater.on('checking-for-update', () => this.set({ state: 'checking', error: undefined }));
    autoUpdater.on('update-not-available', () => this.set({ state: 'up-to-date', checkedAt: Date.now() }));
    autoUpdater.on('update-available', (info) =>
      this.set({ state: 'downloading', version: info.version, progress: 0, checkedAt: Date.now() }),
    );
    autoUpdater.on('download-progress', (p) => this.set({ state: 'downloading', progress: Math.round(p.percent) }));
    autoUpdater.on('update-downloaded', (info) => this.set({ state: 'ready', version: info.version, progress: 100 }));
    autoUpdater.on('error', (e) => {
      // Keep a finished download installable even if a later check fails.
      if (this.status.state !== 'ready') this.set({ state: 'error', error: e?.message ?? String(e) });
    });
  }

  start(): void {
    if (this.status.state === 'unsupported') return;
    setTimeout(() => void this.check(), FIRST_CHECK_DELAY_MS);
    this.timer = setInterval(() => void this.check(), CHECK_INTERVAL_MS);
  }

  get(): UpdateStatus {
    return this.status;
  }

  async check(): Promise<UpdateStatus> {
    if (this.status.state === 'unsupported' || this.status.state === 'downloading' || this.status.state === 'ready') {
      return this.status;
    }
    try {
      await autoUpdater.checkForUpdates();
    } catch (e) {
      this.set({ state: 'error', error: (e as Error).message });
    }
    return this.status;
  }

  install(): void {
    if (this.status.state !== 'ready') return;
    clearInterval(this.timer);
    // isSilent = true: no installer UI; isForceRunAfter = true: relaunch Mirana afterwards.
    autoUpdater.quitAndInstall(true, true);
  }

  private set(patch: Partial<UpdateStatus>): void {
    this.status = { ...this.status, ...patch };
    this.getWindow()?.webContents.send('update:status', this.status);
  }
}
