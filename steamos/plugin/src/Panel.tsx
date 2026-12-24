import { ButtonItem, PanelSection, PanelSectionRow, ToggleField } from '@decky/ui';
import { useState, useSyncExternalStore } from 'react';
import pkg from '../package.json';
import type { Health } from './health';
import { failsLeft, makeHomeFail, status } from './Home';
import { missingParts, panelReady } from './steam';

/** The Game Atlas panel in Quick Access: the switch, why it's off, and the version. */
export function Panel({ health, onChange }: { health: Health; onChange: (on: boolean) => void }) {
  const active = useSyncExternalStore(health.subscribe, () => health.active);
  const reason = useSyncExternalStore(health.subscribe, () => health.reason);
  const [, redraw] = useState(0);
  const fail = (times: number) => { makeHomeFail(times); redraw((n) => n + 1); };
  const missing = missingParts();
  const note = missing.length ? `Steam's own Home is showing: this version of Steam doesn't offer ${missing.join(', ')}.`
    : reason ? `Steam's own Home is showing. ${reason}`
    : active && status.waiting ? `Steam's own Home is showing. ${status.waiting}`
    : active && !status.seen ? 'Open Home to see it.' : '';
  const beta = pkg.channel === 'beta';
  const version = `Game Atlas ${pkg.version}${beta ? ' · Beta' : ''}`;
  if (!panelReady()) return <div style={{ padding: 16 }}>{version}<br />{note}</div>;
  return (
    <>
      <PanelSection title="Game Atlas">
        <PanelSectionRow>
          <ToggleField label="Game Atlas Home" description="Off shows Steam's own Home." checked={active} onChange={onChange} />
        </PanelSectionRow>
        {note && <PanelSectionRow><div role="status" style={{ fontSize: 13, lineHeight: 1.4 }}>{note}</div></PanelSectionRow>}
      </PanelSection>
      {beta && (
        <PanelSection title="For testing">
          <PanelSectionRow>
            <ButtonItem layout="below" disabled={!active} onClick={() => fail(1)}>Make Home fail once</ButtonItem>
          </PanelSectionRow>
          <PanelSectionRow>
            <ButtonItem layout="below" disabled={!active} onClick={() => fail(2)}
              description={active && failsLeft() ? "Open Library, then Home: Steam's Home should show." : "Checks that Steam's Home takes over after an error."}>
              Make Home fail twice
            </ButtonItem>
          </PanelSectionRow>
        </PanelSection>
      )}
      <PanelSection><PanelSectionRow><div style={{ fontSize: 13, opacity: 0.7 }}>{version}</div></PanelSectionRow></PanelSection>
    </>
  );
}
