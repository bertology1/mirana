import { useEffect, useRef, useState } from 'react';
import { STORE_NAMES, type HomeAppStatus, type Library, type Settings, type StoreId, type UpdateStatus } from '../../shared/types';
import { api } from '../api';
import { useAction } from '../input';
import { ButtonHints } from './ButtonHints';

interface Props {
  active: boolean;
  settings: Settings;
  library: Library;
  syncing: boolean;
  onChange(s: Settings): void;
  onSync(): void;
  onBack(): void;
  onToast(msg: string): void;
  update: UpdateStatus | null;
}

type Row = { key: string; label: string; detail?: string; value?: string; onActivate(): void; disabled?: boolean };

export function SettingsScreen({ active, settings, library, syncing, onChange, onSync, onBack, onToast, update }: Props) {
  const [index, setIndex] = useState(0);
  const [home, setHome] = useState<HomeAppStatus | null>(null);
  const [busy, setBusy] = useState(false);
  const listRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    listRef.current?.querySelectorAll('.row')[index]?.scrollIntoView({ block: 'nearest', behavior: 'smooth' });
  }, [index]);

  useEffect(() => {
    if (active) api.getHomeAppStatus().then(setHome);
  }, [active]);

  const resultFor = (s: StoreId) => library.results.find((r) => r.store === s);

  const toggleHome = async () => {
    if (busy) return;
    setBusy(true);
    try {
      const next = home?.registered ? await api.unregisterHomeApp() : await api.registerHomeApp();
      setHome(next);
      if (next.message) onToast(next.message);
    } finally {
      setBusy(false);
    }
  };

  const homeDetail = !home
    ? 'Checking…'
    : !home.supported
      ? home.message ?? 'Requires Windows 11 24H2 or later.'
      : !home.developerMode
        ? 'Developer Mode is off. Turn it on in Settings › System › For developers.'
        : home.registered
          ? 'Registered. Pick Mirana in Settings › Gaming › Full screen experience › Home app.'
          : 'Adds Mirana to the Full screen experience home app list.';

  const rows: Row[] = [
    {
      key: 'sync',
      label: syncing ? 'Syncing…' : 'Sync library now',
      detail: library.syncedAt ? `Last synced ${new Date(library.syncedAt).toLocaleString()}` : 'Never synced',
      onActivate: onSync,
      disabled: syncing,
    },
    ...(Object.keys(STORE_NAMES) as StoreId[]).map<Row>((s) => {
      const r = resultFor(s);
      return {
        key: `store-${s}`,
        label: STORE_NAMES[s],
        detail: !settings.enabledStores[s] ? 'Not synced' : !r ? 'Not synced yet' : r.ok ? `${r.count} installed games` : r.error,
        value: settings.enabledStores[s] ? 'On' : 'Off',
        onActivate: () => onChange({ ...settings, enabledStores: { ...settings.enabledStores, [s]: !settings.enabledStores[s] } }),
      };
    }),
    {
      key: 'startup',
      label: 'Start Mirana when Windows starts',
      value: settings.launchOnStartup ? 'On' : 'Off',
      onActivate: () => onChange({ ...settings, launchOnStartup: !settings.launchOnStartup }),
    },
    {
      key: 'home',
      label: busy ? 'Working…' : home?.registered ? 'Remove from Xbox home apps' : 'Set as Xbox full screen home app',
      detail: homeDetail,
      value: home?.registered ? 'Registered' : undefined,
      onActivate: toggleHome,
      disabled: busy || !home?.supported,
    },
    { key: 'exit', label: 'Exit Mirana', onActivate: () => api.quit() },
    updateRow(update, onToast),
  ];

  useAction((a) => {
    if (a === 'up') setIndex((i) => Math.max(0, i - 1));
    else if (a === 'down') setIndex((i) => Math.min(rows.length - 1, i + 1));
    else if (a === 'a' && !rows[index].disabled) rows[index].onActivate();
    else if (a === 'b' || a === 'start') onBack();
  }, active);

  const sections: [string, number, number][] = [['Library', 0, 5], ['System', 5, rows.length - 1], ['About', rows.length - 1, rows.length]];

  return (
    <div className="settings">
      <h1>Settings</h1>
      <div className="settings-list" ref={listRef}>
        {sections.map(([title, from, to]) => (
          <section key={title}>
            <h2>{title}</h2>
            {rows.slice(from, to).map((r, j) => {
              const i = from + j;
              return (
                <button
                  key={r.key}
                  className={`row${i === index ? ' selected' : ''}${r.disabled ? ' disabled' : ''}`}
                  onClick={() => (setIndex(i), !r.disabled && r.onActivate())}
                >
                  <span className="row-text">
                    <span className="row-label">{r.label}</span>
                    {r.detail && <span className="row-detail">{r.detail}</span>}
                  </span>
                  {r.value && <span className={`row-value${r.value === 'Off' ? ' off' : ''}`}>{r.value}</span>}
                </button>
              );
            })}
          </section>
        ))}
      </div>
      <ButtonHints hints={[['B', 'Back'], ['A', 'Select']]} />
    </div>
  );
}

function updateRow(u: UpdateStatus | null, onToast: (m: string) => void): Row {
  const version = u ? `Mirana ${u.currentVersion}` : 'Mirana';
  const checked = u?.checkedAt ? ` · checked ${new Date(u.checkedAt).toLocaleTimeString([], { hour: 'numeric', minute: '2-digit' })}` : '';
  const check = () =>
    api.checkForUpdates().then((s) => {
      if (s.state === 'up-to-date') onToast('Mirana is up to date');
      else if (s.state === 'error') onToast(`Update check failed: ${s.error}`);
    });
  switch (u?.state) {
    case 'ready':
      return { key: 'update', label: `Restart to update to ${u.version}`, detail: `${version} · update downloaded`, value: 'Ready', onActivate: () => api.installUpdate() };
    case 'downloading':
      return { key: 'update', label: `Downloading ${u.version ?? 'update'}…`, detail: version, value: `${u.progress ?? 0}%`, onActivate: () => undefined, disabled: true };
    case 'checking':
      return { key: 'update', label: 'Checking for updates…', detail: version, onActivate: () => undefined, disabled: true };
    case 'unsupported':
      return { key: 'update', label: 'Check for updates', detail: `${version} · updates are only available in the installed app`, onActivate: () => undefined, disabled: true };
    case 'error':
      return { key: 'update', label: 'Check for updates', detail: `${version} · last check failed: ${u.error}`, onActivate: check };
    default:
      return { key: 'update', label: 'Check for updates', detail: `${version}${u?.state === 'up-to-date' ? ' · up to date' : ''}${checked}`, onActivate: check };
  }
}
