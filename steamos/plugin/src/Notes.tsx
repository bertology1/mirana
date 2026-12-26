import { ButtonItem, Focusable, ModalRoot, Navigation, PanelSectionRow, showModal } from '@decky/ui';
import { useCallback, useState, type ReactNode } from 'react';
import pkg from '../package.json';
import notes from '../WHATS-NEW.md';
import { useSettings } from './parts';
import { storage } from './settings';
import { openWeb } from './steam';
import { addStyle } from './style';

/** #442: which version's notes were opened last. */
const seen = storage('game-atlas.notes-seen');
const newest = notes.find((r) => r.lines.length);
const latest = newest ? newest.version || pkg.version : '';
const dated = (date: string) => (date ? new Date(`${date}T12:00:00`).toLocaleDateString(undefined, { day: 'numeric', month: 'short', year: 'numeric' }) : '');

/** Part of a window's text. It can be selected, so up and down scroll, also when there's nothing for A to do. */
function Card({ first, action, onActivate, children }: { first?: boolean; action?: string; onActivate?(): void; children: ReactNode }) {
  const [on, setOn] = useState(false);
  const focus = (e?: any) => { setOn(true); (e?.currentTarget as HTMLElement | undefined)?.scrollIntoView?.({ block: 'nearest', behavior: 'smooth' }); };
  return (
    <Focusable className={on ? 'ga-note-card ga-on' : 'ga-note-card'} noFocusRing {...({ autoFocus: first } as object)} onActivate={onActivate ?? (() => {})} onOKActionDescription={action ?? ''}
      onGamepadFocus={focus} onFocus={focus} onGamepadBlur={() => setOn(false)} onBlur={() => setOn(false)}>{children}</Focusable>
  );
}

function Version({ release: r, first }: { release: (typeof notes)[number]; first: boolean }) {
  const version = r.version || pkg.version;
  return (
    <Card first={first}>
      <div className="ga-note-head"><h2>{version}</h2><span>{dated(r.date)}</span>{version === pkg.version && <span className="ga-note-here">Installed</span>}</div>
      {r.lines.map(([kind, what]) => <div key={what} className="ga-note-line"><span className={kind === 'New' ? 'ga-up' : undefined}>{kind}</span><span>{what}</span></div>)}
      {!r.lines.length && <div>Nothing you can see.</div>}
    </Card>
  );
}
const Versions = () => <>{notes.map((r, i) => <Version key={r.version} release={r} first={!i} />)}</>;

/** #446: the policy as it was when this build was made; the workflow puts these tags on its commit. */
const POLICY = `https://github.com/bertology1/mirana/blob/${(pkg as { beta?: boolean }).beta ? 'steamos-beta' : `steamos-v${pkg.version}`}/PRIVACY.md#game-atlas-for-steamos`;
/** #445. When what's sent, or to whom, changes, this and PRIVACY.md change with it; test/notes.test.mjs has the places we contact. */
function PrivacyText({ close }: { close?(): void }) {
  const read = () => { close?.(); Navigation?.CloseSideMenus?.(); openWeb(POLICY); };
  return (
    <>
      <Card first>
        <div>Game Atlas doesn't collect your data. There's no account, analytics or tracking, and your play and device stats stay on this device.</div>
        <div>To show games, sales and updates, it connects to Steam and GitHub. Your public wishlist is looked up by your Steam account number.</div>
      </Card>
      <Card action="Open" onActivate={read}>
        <div>Read the full privacy policy</div>
        <div className="ga-note-where">PRIVACY.md at github.com/bertology1/mirana</div>
      </Card>
    </>
  );
}

type Text = (p: { close?(): void }) => ReactNode;
function Page({ title, text: Text, close }: { title: string; text: Text; close?(): void }) {
  const { font, text } = useSettings();
  const styled = useCallback((el: HTMLElement | null) => { if (el) addStyle(el.ownerDocument); }, []);
  return (
    <div ref={styled} className={`ga-notes${font === 'bitcount' ? ' ga-bitcount' : ''}`} style={{ '--t': text / 100 } as object}>
      <h1>{title}</h1>
      <Focusable className="ga-note-cards" flow-children="column"><Text close={close} /></Focusable>
    </div>
  );
}

/** Steam gives it `closeModal`, which B calls; the focus then goes back to the row. */
const Window = ({ closeModal, title, text }: { closeModal?(): void; title: string; text: Text }) => <ModalRoot closeModal={closeModal} bAllowFullSize><Page title={title} text={text} close={closeModal} /></ModalRoot>;

/** A row in the panel that opens a text in a window. */
function Row({ name, title = name, text, onOpen, children }: { name: string; title?: string; text: Text; onOpen?(): void; children?: ReactNode }) {
  const [here, setHere] = useState(false);
  const open = () => {
    onOpen?.();
    try {
      if (!showModal || !ModalRoot) throw new Error('no window');
      showModal(<Window title={title} text={text} />);
    } catch (e) { console.error('[Game Atlas]', name, e); setHere(!here); } // this version of Steam has no windows for us: in the panel, then
  };
  return (
    <>
      <PanelSectionRow><ButtonItem layout="below" onClick={open}>{name}{children}</ButtonItem></PanelSectionRow>
      {here && <PanelSectionRow><Page title={title} text={text} /></PanelSectionRow>}
    </>
  );
}

/** With a dot until this version's notes were opened. */
export function WhatsNew() {
  const [dot, setDot] = useState(() => { try { return !!latest && seen.read() !== latest; } catch { return false; } });
  const opened = () => { setDot(false); try { seen.write(latest); } catch { /* the dot comes back */ } };
  return (
    <Row name="What's new" text={Versions} onOpen={opened}>
      {dot && <span role="img" aria-label=", not read yet" className="ga-dot" style={{ display: 'inline-block', width: 8, height: 8, borderRadius: 4, background: '#7a5cff', marginLeft: 8, verticalAlign: 'middle' }} />}
    </Row>
  );
}
export const Privacy = () => <Row name="Privacy" title="Your privacy" text={PrivacyText} />;
