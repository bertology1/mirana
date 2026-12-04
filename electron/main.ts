import { app, BrowserWindow, ipcMain, session } from 'electron';
import path from 'node:path';
import type { Settings } from '../shared/types';
import { homeApp, repairHomeAppAfterUpdate } from './fse';
import { registerImageProtocol, registerImageSchemePrivileges } from './images';
import { launch } from './launch';
import { LibraryService } from './library';
import { SettingsStore } from './settings';
import { Updater } from './updater';

registerImageSchemePrivileges();

if (!app.requestSingleInstanceLock()) app.quit();

const userData = app.getPath('userData');
const library = new LibraryService(path.join(userData, 'library.json'));
const settings = new SettingsStore(path.join(userData, 'settings.json'));
let win: BrowserWindow | null = null;
const updater = new Updater(() => win);

function createWindow(): void {
  win = new BrowserWindow({
    fullscreen: true,
    frame: false,
    backgroundColor: '#101218',
    autoHideMenuBar: true,
    show: false,
    webPreferences: {
      preload: path.join(__dirname, 'preload.js'),
      contextIsolation: true,
      nodeIntegration: false,
      sandbox: true,
      backgroundThrottling: false,
    },
  });
  win.once('ready-to-show', () => win?.show());

  // Never let the launcher navigate away or open popups.
  win.webContents.setWindowOpenHandler(() => ({ action: 'deny' }));
  win.webContents.on('will-navigate', (e) => e.preventDefault());

  const devUrl = process.env.VITE_DEV_SERVER_URL;
  if (devUrl) win.loadURL(devUrl);
  else win.loadFile(path.join(app.getAppPath(), 'dist', 'index.html'));
}

app.on('second-instance', () => {
  if (!win) return;
  if (win.isMinimized()) win.restore();
  win.focus();
});

app.whenReady().then(async () => {
  registerImageProtocol();
  session.defaultSession.setPermissionRequestHandler((_wc, _perm, cb) => cb(false));

  ipcMain.handle('library:get', () => library.get());
  ipcMain.handle('library:sync', async () => library.sync(await settings.get()));
  ipcMain.handle('game:launch', async (_e, id: string) => {
    const game = library.find(id);
    if (!game) return { ok: false, error: 'Game not found' };
    try {
      await launch(game.launch);
      await library.markPlayed(id);
      return { ok: true };
    } catch (e) {
      return { ok: false, error: (e as Error).message };
    }
  });
  ipcMain.handle('settings:get', () => settings.get());
  ipcMain.handle('settings:save', async (_e, s: Settings) => {
    const saved = await settings.set(s);
    app.setLoginItemSettings({ openAtLogin: saved.launchOnStartup });
    return saved;
  });
  ipcMain.handle('homeapp:status', () => homeApp.status());
  ipcMain.handle('homeapp:register', () => homeApp.register());
  ipcMain.handle('homeapp:unregister', () => homeApp.unregister());
  ipcMain.handle('update:status', () => updater.get());
  ipcMain.handle('update:check', () => updater.check());
  ipcMain.on('update:install', () => updater.install());
  ipcMain.handle('app:version', () => app.getVersion());
  ipcMain.on('app:quit', () => app.quit());
  ipcMain.on('app:minimize', () => win?.minimize());

  createWindow();
  updater.start();
  repairHomeAppAfterUpdate().catch(() => undefined);

  // Refresh the library in the background on every start.
  const lib = await library.get();
  if (!lib.syncedAt || Date.now() - lib.syncedAt > 60_000) {
    library.sync(await settings.get()).then((l) => win?.webContents.send('library:updated', l));
  }
});

app.on('window-all-closed', () => app.quit());
