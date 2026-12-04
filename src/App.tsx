import { useCallback, useEffect, useRef, useState } from 'react';
import { DEFAULT_SETTINGS, type Game, type Library, type Settings } from '../shared/types';
import { api, isDemo } from './api';
import { Home, type DockAction } from './components/Home';
import { LibraryGrid } from './components/LibraryGrid';
import { SettingsScreen } from './components/SettingsScreen';
import { TopBar } from './components/TopBar';

type Screen = 'home' | 'library' | 'settings';

export function App() {
  const [screen, setScreen] = useState<Screen>('home');
  const [library, setLibrary] = useState<Library>({ games: [], results: [] });
  const [settings, setSettings] = useState<Settings>(DEFAULT_SETTINGS);
  const [syncing, setSyncing] = useState(false);
  const [launching, setLaunching] = useState<Game | null>(null);
  const [toast, setToast] = useState<string | null>(null);
  const toastTimer = useRef<number>(undefined);

  const showToast = useCallback((msg: string) => {
    setToast(msg);
    clearTimeout(toastTimer.current);
    toastTimer.current = window.setTimeout(() => setToast(null), 4000);
  }, []);

  useEffect(() => {
    api.getLibrary().then(setLibrary);
    api.getSettings().then(setSettings);
    return api.onLibraryUpdated?.(setLibrary);
  }, []);

  const sync = useCallback(async () => {
    if (syncing) return;
    setSyncing(true);
    try {
      const lib = await api.syncLibrary();
      setLibrary(lib);
      const failed = lib.results.filter((r) => !r.ok && !/not installed/i.test(r.error ?? ''));
      showToast(failed.length ? `Synced ${lib.games.length} games · ${failed.length} store(s) had errors` : `Synced ${lib.games.length} games`);
    } finally {
      setSyncing(false);
    }
  }, [syncing, showToast]);

  const launch = useCallback(async (g: Game) => {
    setLaunching(g);
    const res = await api.launchGame(g.id);
    if (!res.ok) showToast(`Couldn't start ${g.title}: ${res.error}`);
    setTimeout(() => setLaunching(null), res.ok ? 2500 : 0);
    if (res.ok) setLibrary(await api.getLibrary());
  }, [showToast]);

  const onDock = (a: DockAction) => {
    if (a === 'library') setScreen('library');
    else if (a === 'settings') setScreen('settings');
    else if (a === 'sync') sync();
    else if (a === 'power') api.quit();
  };

  const saveSettings = async (s: Settings) => setSettings(await api.saveSettings(s));

  return (
    <div className="app">
      <TopBar />
      {isDemo && <div className="demo-badge">Demo library</div>}
      <main className={`screen screen-${screen}`}>
        {screen === 'home' && (
          <Home games={library.games} active={!launching} syncing={syncing} onLaunch={launch} onDock={onDock} />
        )}
        {screen === 'library' && (
          <LibraryGrid games={library.games} active={!launching} onLaunch={launch} onBack={() => setScreen('home')} />
        )}
        {screen === 'settings' && (
          <SettingsScreen
            active={!launching}
            settings={settings}
            library={library}
            syncing={syncing}
            onChange={saveSettings}
            onSync={sync}
            onBack={() => setScreen('home')}
            onToast={showToast}
          />
        )}
      </main>
      {launching && (
        <div className="launch-overlay">
          <div className="launch-spinner" />
          <div>Starting {launching.title}…</div>
        </div>
      )}
      {toast && <div className="toast">{toast}</div>}
    </div>
  );
}
