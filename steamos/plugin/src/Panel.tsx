import { ButtonItem, PanelSection, PanelSectionRow, ToggleField } from '@decky/ui';
import { useCallback, useEffect, useRef, useState, useSyncExternalStore } from 'react';
import pkg from '../package.json';
import { artReport } from './art';
import { viewReport } from './Atlas';
import { askDevice, deviceReport } from './device';
import { menuReport } from './gameMenu';
import type { Health } from './health';
import { barFound, useLive, useSettings } from './parts';
import { newsReport } from './news';
import { Privacy, WhatsNew } from './Notes';
import { played, sessionsReport } from './sessions';
import { LAYOUTS, settings } from './settings';
import { shopReport, wishlistShared } from './shop';
import { downloadsReport, missingParts, panelReady } from './steam';
import { addStyle } from './style';
import { swipeReport } from './swipe';
import type { Updates } from './updates';

export interface ScreenSwitch {
  health: Health;
  /** `others`: times another plugin got hold of it. */
  status: { seen: boolean; waiting: string; others?: number };
  change(on: boolean): void;
}

const small = { fontSize: 13, lineHeight: 1.4 };

/** A screen's switch, and under it why Steam's own is showing although it's on (#386). */
function Switch({ screen: { health, status, change } }: { screen: ScreenSwitch }) {
  const active = useSyncExternalStore(health.subscribe, () => health.active);
  const reason = useSyncExternalStore(health.subscribe, () => health.reason);
  const missing = missingParts();
  const name = health.screen;
  const why = missing.length ? `This version of Steam doesn't offer ${missing.join(', ')}.` : reason || (active ? status.waiting : '');
  const note = why ? `Steam's own ${name} is showing. ${why}` : active && !status.seen ? `Open ${name} to see it.` : '';
  return (
    <>
      <PanelSectionRow>
        <ToggleField label={`Game Atlas ${name}`} description={`Off brings back Steam's ${name}`} checked={active} onChange={change} />
      </PanelSectionRow>
      {note && <PanelSectionRow><div role="status" style={small}>{note}</div></PanelSectionRow>}
    </>
  );
}

function UpdateRows({ updates }: { updates: Updates }) {
  const { beta } = useSettings();
  const s = useSyncExternalStore(updates.subscribe, updates.get);
  useEffect(() => { void updates.daily(beta); }, []);
  const text = { idle: '', checking: 'Checking…', current: 'Up to date', found: '', failed: s.note, asked: s.note }[s.step];
  return (
    <PanelSection title="Updates">
      {s.update && (
        <PanelSectionRow>
          <ButtonItem layout="below" onClick={() => void updates.install()} description={s.note}>
            {`Update to ${s.update.version}${s.update.beta ? ' (Beta)' : ''}`}
          </ButtonItem>
        </PanelSectionRow>
      )}
      <PanelSectionRow>
        <ButtonItem layout="below" disabled={s.step === 'checking'} onClick={() => void updates.check(beta)} description={s.update ? undefined : text}>
          Check for updates
        </ButtonItem>
      </PanelSectionRow>
      <PanelSectionRow>
        <ToggleField label="Beta updates" description="On gets early builds. Off waits for the next finished version." checked={beta}
          onChange={(on: boolean) => { settings.set({ beta: on }); void updates.check(on); }} />
      </PanelSectionRow>
    </PanelSection>
  );
}

/** #389: the Game Atlas panel in Quick Access. */
export function Panel({ screens, forYou, updates }: { screens: ScreenSwitch[]; forYou: Health; updates: Updates }) {
  useLive(played); // for the diagnostics
  const [, asked] = useState(0);
  useEffect(() => { void askDevice().then(() => asked(1)); }, []);
  const shared = useLive(wishlistShared);
  const lost = useSyncExternalStore(forYou.subscribe, () => forYou.reason);
  useSyncExternalStore(updates.subscribe, updates.get); // for the diagnostics
  const { motion, font, text, layout, square, hidden } = useSettings();
  const styled = useCallback((el: HTMLElement | null) => { if (el) addStyle(el.ownerDocument); }, []);
  const version = `Game Atlas ${pkg.version}${(pkg as { beta?: boolean }).beta ? ' · Beta' : ''}`;
  // For us, not for the player: in Steam's console, when something changes.
  const logged = useRef('');
  useEffect(() => {
    const line = `bottom bar ${barFound()}; changed by other plugins: ${screens.map((s) => `${s.health.screen} ${s.status.others ?? 0}`).join(', ')}; update check: ${updates.report}; game menu: ${menuReport}; news: ${newsReport()}; last session: ${sessionsReport()}; power: ${deviceReport()}; swipe: ${swipeReport()}; views: ${viewReport()}; store: ${shopReport()}; kept: ${artReport()}; downloads: ${downloadsReport()}`;
    if (line !== logged.current) console.info('[Game Atlas]', logged.current = line);
  });
  if (!panelReady()) return <div style={{ padding: 16 }}>{version}<br />Steam's own screens are showing: this version of Steam draws panels in another way.</div>;
  return (
    <div ref={styled} className={font === 'bitcount' ? 'ga-panel ga-bitcount' : 'ga-panel'}>
      <PanelSection>
        {screens.map((s) => <Switch key={s.health.screen} screen={s} />)}
        {lost && <PanelSectionRow><div role="status" style={small}>For You is off until Steam restarts. {lost}</div></PanelSectionRow>}
        <PanelSectionRow>
          <ButtonItem layout="below" label="Home layout" onClick={() => settings.nextLayout()}>{LAYOUTS.find(([id]) => id === layout)![1]}</ButtonItem>
        </PanelSectionRow>
        {layout === 'stage' && (
          <PanelSectionRow>
            <ToggleField label="Square artwork" description="For Stage Left. Tall posters are cut to fit" checked={square} onChange={(on: boolean) => settings.set({ square: on })} />
          </PanelSectionRow>
        )}
        {shared === false && !lost && (
          <PanelSectionRow><div style={small}>For You can show what's on sale from your wishlist, but Steam shares none for your account. If yours isn't empty, set your Steam profile › Edit Profile › Privacy Settings › Game details to Public.</div></PanelSectionRow>
        )}
        {hidden.length > 0 && (
          <PanelSectionRow>
            <ButtonItem layout="below" label="Hidden suggestions" description="Shows all of them again" onClick={() => settings.set({ hidden: [] })}>{`${hidden.length} hidden`}</ButtonItem>
          </PanelSectionRow>
        )}
        <PanelSectionRow>
          <ToggleField label="Backdrop motion" description="Off on battery" checked={motion} onChange={(on: boolean) => settings.set({ motion: on })} />
        </PanelSectionRow>
        <PanelSectionRow>
          <ButtonItem layout="below" label="Text font" onClick={() => settings.set({ font: font === 'inter' ? 'bitcount' : 'inter' })}>{font === 'inter' ? 'Inter' : 'Bitcount'}</ButtonItem>
        </PanelSectionRow>
        <PanelSectionRow>
          <ButtonItem layout="below" label="Text size" onClick={() => settings.nextTextSize()}>{`${text}%`}</ButtonItem>
        </PanelSectionRow>
      </PanelSection>
      <UpdateRows updates={updates} />
      <PanelSection title="About">
        <WhatsNew />
        <Privacy />
        <PanelSectionRow><div style={{ ...small, opacity: 0.7 }}>{version}</div></PanelSectionRow>
      </PanelSection>
    </div>
  );
}
