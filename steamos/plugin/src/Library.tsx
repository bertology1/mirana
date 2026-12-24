import { Focusable } from '@decky/ui';
import { memo, useCallback, useEffect, useMemo, useState, useSyncExternalStore, type ReactNode } from 'react';
import { CHIPS, isInstalled, matches, type Chip, type SteamGame } from './games';
import { Grid, SIX } from './Grid';
import type { Health } from './health';
import { Guard, Own, PREFERRED_CHILD, Press, Root, useLive, type ScreenProps } from './parts';
import { buttons, loadLibrary, menu, missingParts, onGameClosed, onLibraryPage, openGamePage, openHome, play, removedGames, type Library as Loaded } from './steam';

const TRIGGER_LEFT = 7; // GamepadButton
const TRIGGER_RIGHT = 8;

/** Where the player was, for coming back from a game or its page. */
const last = { category: 'all', chip: 'all' as Chip, appid: null as number | null };

function Page({ library, removed, health }: { library: Loaded; removed: ReadonlySet<number>; health: Health }) {
  const [category, setCategory] = useState(last.category);
  const [chip, setChip] = useState<Chip>(last.chip);
  /** Counts the times the grid takes the focus: on opening, and on a new category. Picking a chip leaves it on the chip. */
  const [grabs, setGrabs] = useState(1);
  const names = useLive(buttons);
  const all = library.categories;
  const index = Math.max(0, all.findIndex((c) => c.id === category));
  const now = all[index];
  const games = useMemo(() => now.games.filter((g) => matches(chip, g, library.isBeaten)), [library, now, chip]);
  const start = Math.max(0, games.findIndex((g) => g.appid === last.appid));

  const show = (id: string) => {
    last.category = id;
    last.appid = null;
    setCategory(id);
    setGrabs((n) => n + 1);
  };
  const step = (by: number) => show(all[(index + by + all.length) % all.length].id);
  /** A on Library in the sidebar, while in the Library: all categories in one menu. */
  const choose = (from: EventTarget | null) => { menu('Library', all.map((c) => ({ name: c.name, now: c === now, pick: () => show(c.id) })), from); };
  const canStart = useCallback((g: SteamGame) => isInstalled(g) && !removed.has(g.appid), [removed]);
  const isAway = useCallback((g: SteamGame) => removed.has(g.appid), [removed]);
  const press = useCallback((g: SteamGame) => (canStart(g) ? play(g) : openGamePage(g)), [canStart]);
  const focused = useCallback((g: SteamGame) => { last.appid = g.appid; }, []);
  const pick = (c: Chip) => { last.chip = c; last.appid = null; setChip(c); setGrabs(0); };
  const onButton = (e: any) => {
    const b = e?.detail?.button;
    if ((b !== TRIGGER_LEFT && b !== TRIGGER_RIGHT) || e.detail.is_repeat) return;
    e.stopPropagation?.();
    step(b === TRIGGER_LEFT ? -1 : 1);
  };
  const many = (n: number) => `${n.toLocaleString()} ${n === 1 ? 'game' : 'games'}`;
  return (
    <Root health={health} page="library" onSame={choose}>
    <Focusable className="ga-lib" flow-children="column" onButtonDown={onButton} onCancelButton={openHome} onCancelActionDescription="Home">
      <div className="ga-head">
        <b className="ga-key">{names.l2}</b><h1 className="ga-title">{now.name}</h1><span>{many(games.length)}</span><b className="ga-key">{names.r2}</b>
      </div>
      <Focusable className="ga-chips" flow-children="row" navEntryPreferPosition={PREFERRED_CHILD}>
        {CHIPS.map(([id, name]) => (
          <Press key={id} className={id === chip ? 'ga-chip ga-picked' : 'ga-chip'} label="Show" preferred={id === chip}
            grab={id === chip && !games.length && grabs > 0} onPress={() => pick(id)}>{name}</Press>
        ))}
      </Focusable>
      <Grid key={`${now.id} ${chip} ${grabs}`} games={games} shape={SIX} start={start} grab={grabs > 0} isAway={isAway}
        label={(g) => (canStart(g) ? 'Play' : 'Game page')} onFocusGame={focused} onA={press} onX={openGamePage}
        empty={chip === 'all' ? 'No games here.' : `No games here under “${CHIPS.find(([id]) => id === chip)![1]}”.`} />
    </Focusable>
    </Root>
  );
}

export const status = { seen: false, waiting: '' };

function read(removed: ReadonlySet<number>): Loaded | null {
  try {
    const missing = missingParts();
    const library = missing.length ? null : loadLibrary(removed);
    const any = !!library?.categories[0].games.length;
    status.waiting = missing.length ? `This version of Steam doesn't offer ${missing.join(', ')}.` : any ? '' : 'Steam lists no games yet.';
    return any ? library : null;
  } catch (e) {
    console.error('[Game Atlas] library', e);
    status.waiting = "Steam's game list couldn't be read.";
    return null;
  }
}

/** Stands where Steam's Library was, the way Home does: Steam's own while ours is off, broken or has nothing to show. */
function Gate({ steamScreen, health }: { steamScreen: ReactNode; health: Health }) {
  const active = useSyncExternalStore(health.subscribe, () => health.active);
  const removed = useLive(removedGames);
  const [again, look] = useState(0);
  const library = useMemo(() => (active ? read(removed) : null), [active, removed, again]);
  status.seen = true;
  useEffect(() => (active ? onGameClosed(() => look((n) => n + 1)) : undefined), [active]);
  if (!active || !library || !onLibraryPage()) return <>{steamScreen}</>;
  return <Guard steamScreen={steamScreen} health={health}><Page library={library} removed={removed} health={health} /></Guard>;
}
const Screen = memo(Gate);

export function Library(props: ScreenProps) {
  props.watch.called();
  return <Own self={Library} watch={props.watch}><Screen steamScreen={props.steamScreen} health={props.health} /></Own>;
}
