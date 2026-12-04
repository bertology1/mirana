import { contextBridge, ipcRenderer } from 'electron';
import type { Library, MiranaApi, UpdateStatus } from '../shared/types';

const api: MiranaApi & { onLibraryUpdated(cb: (l: Library) => void): () => void } = {
  getLibrary: () => ipcRenderer.invoke('library:get'),
  syncLibrary: () => ipcRenderer.invoke('library:sync'),
  launchGame: (id) => ipcRenderer.invoke('game:launch', id),
  getSettings: () => ipcRenderer.invoke('settings:get'),
  saveSettings: (s) => ipcRenderer.invoke('settings:save', s),
  getHomeAppStatus: () => ipcRenderer.invoke('homeapp:status'),
  registerHomeApp: () => ipcRenderer.invoke('homeapp:register'),
  unregisterHomeApp: () => ipcRenderer.invoke('homeapp:unregister'),
  getVersion: () => ipcRenderer.invoke('app:version'),
  getUpdateStatus: () => ipcRenderer.invoke('update:status'),
  checkForUpdates: () => ipcRenderer.invoke('update:check'),
  installUpdate: () => ipcRenderer.send('update:install'),
  onUpdateStatus: (cb) => {
    const h = (_e: unknown, s: UpdateStatus) => cb(s);
    ipcRenderer.on('update:status', h);
    return () => ipcRenderer.removeListener('update:status', h);
  },
  quit: () => ipcRenderer.send('app:quit'),
  minimize: () => ipcRenderer.send('app:minimize'),
  onLibraryUpdated: (cb) => {
    const h = (_e: unknown, l: Library) => cb(l);
    ipcRenderer.on('library:updated', h);
    return () => ipcRenderer.removeListener('library:updated', h);
  },
};

contextBridge.exposeInMainWorld('mirana', api);
