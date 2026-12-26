import { ButtonItem, Focusable, ModalRoot, PanelSectionRow, showModal } from '@decky/ui';
import { useCallback, useState } from 'react';
import pkg from '../package.json';
import notes from '../WHATS-NEW.md';
import { useSettings } from './parts';
import { storage } from './settings';
import { addStyle } from './style';

/** #442: which version's notes were opened last. */
const seen = storage('game-atlas.notes-seen');
const newest = notes.find((r) => r.lines.length);
const latest = newest ? newest.version || pkg.version : '';
const dated = (date: string) => (date ? new Date(`${date}T12:00:00`).toLocaleDateString(undefined, { day: 'numeric', month: 'short', year: 'numeric' }) : '');

function Version({ release: r, first }: { release: (typeof notes)[number]; first: boolean }) {
  const [on, setOn] = useState(false);
  const version = r.version || pkg.version;
  const focus = (e?: any) => { setOn(true); (e?.currentTarget as HTMLElement | undefined)?.scrollIntoView?.({ block: 'nearest', behavior: 'smooth' }); };
  // It can be selected, so up and down scroll; there's nothing for A to do.
  return (
    <Focusable className={on ? 'ga-note-card ga-on' : 'ga-note-card'} noFocusRing {...({ autoFocus: first } as object)} onActivate={() => {}} onOKActionDescription=""
      onGamepadFocus={focus} onFocus={focus} onGamepadBlur={() => setOn(false)} onBlur={() => setOn(false)}>
      <div className="ga-note-head"><h2>{version}</h2><span>{dated(r.date)}</span>{version === pkg.version && <span className="ga-note-here">Installed</span>}</div>
      {r.lines.map(([kind, what]) => <div key={what} className="ga-note-line"><span className={kind === 'New' ? 'ga-up' : undefined}>{kind}</span><span>{what}</span></div>)}
      {!r.lines.length && <div className="ga-note-line">Nothing you can see.</div>}
    </Focusable>
  );
}

function Notes() {
  const { font, text } = useSettings();
  const styled = useCallback((el: HTMLElement | null) => { if (el) addStyle(el.ownerDocument); }, []);
  return (
    <div ref={styled} className={`ga-notes${font === 'bitcount' ? ' ga-bitcount' : ''}`} style={{ '--t': text / 100 } as object}>
      <h1>What's new</h1>
      <Focusable className="ga-note-cards" flow-children="column">{notes.map((r, i) => <Version key={r.version} release={r} first={!i} />)}</Focusable>
    </div>
  );
}

/** Steam gives it `closeModal`, which B calls; the focus then goes back to the row. */
const Window = ({ closeModal }: { closeModal?(): void }) => <ModalRoot closeModal={closeModal} bAllowFullSize><Notes /></ModalRoot>;

/** The row in the panel, with a dot until this version's notes were opened. */
export function WhatsNew() {
  const [dot, setDot] = useState(() => { try { return !!latest && seen.read() !== latest; } catch { return false; } });
  const [here, setHere] = useState(false);
  const open = () => {
    setDot(false);
    try { seen.write(latest); } catch { /* the dot comes back */ }
    try {
      if (!showModal || !ModalRoot) throw new Error('no window');
      showModal(<Window />);
    } catch (e) { console.error('[Game Atlas] notes', e); setHere(!here); } // this version of Steam has no windows for us: in the panel, then
  };
  return (
    <>
      <PanelSectionRow>
        <ButtonItem layout="below" onClick={open}>
          What's new{dot && <span role="img" aria-label=", not read yet" className="ga-dot" style={{ display: 'inline-block', width: 8, height: 8, borderRadius: 4, background: '#7a5cff', marginLeft: 8, verticalAlign: 'middle' }} />}
        </ButtonItem>
      </PanelSectionRow>
      {here && <PanelSectionRow><Notes /></PanelSectionRow>}
    </>
  );
}
