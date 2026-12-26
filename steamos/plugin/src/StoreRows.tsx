import { Focusable } from '@decky/ui';
import { useState, type ReactNode } from 'react';
import { artOf } from './art';
import { genreOf } from './games';
import { Picture, PREFERRED_CHILD, Veil } from './parts';
import type { Like, Sale, Trend } from './shop';
import type { Spots } from './spots';
import { menu, openStorePage, tagName } from './steam';

export type Offered = { appid: number; name: string; art: string; tags?: number[] };

/** A game of Steam's store: its poster, and what makes it worth a look below it. */
function Offer({ game, tag, now, grab, say, onFocused, onHide, children }: {
  game: Offered; tag?: string; /** The one the row comes back to. */ now: boolean; grab: boolean; say: string; onFocused(): void; onHide?(): void; children: ReactNode;
}) {
  const [on, setOn] = useState(false);
  const [urls] = useState(() => artOf(game.art));
  const focus = (e?: any) => {
    setOn(true);
    (e?.currentTarget as HTMLElement | undefined)?.scrollIntoView?.({ inline: 'nearest', block: 'nearest', behavior: 'smooth' });
    onFocused();
  };
  const open = () => openStorePage(game.appid);
  const ask = (more: boolean) => (e?: any) => {
    const choices = [...(more ? [{ name: 'Store page', pick: open }] : []), ...(onHide ? [{ name: 'Not for me', pick: onHide }] : [])];
    if (!menu(game.name, choices, e?.currentTarget ?? null) && !more) onHide?.();
  };
  return (
    <Focusable className="ga-offer" noFocusRing preferredFocus={now} aria-label={`${game.name}, ${say}`} {...({ role: 'button', autoFocus: grab } as object)}
      onGamepadFocus={focus} onFocus={focus} onGamepadBlur={() => setOn(false)} onBlur={() => setOn(false)}
      onActivate={open} onOKActionDescription="Store page"
      onOptionsButton={onHide && ask(false)} onOptionsActionDescription={onHide && 'Not for me'} onMenuButton={ask(true)} onMenuActionDescription="Menu">
      <div className={on ? 'ga-tile ga-on' : 'ga-tile'}>
        <Picture urls={urls} otherwise={<div className="ga-made"><div className="ga-title">{game.name}</div></div>} />
        {tag && <div className="ga-tag ga-off">{tag}</div>}
      </div>
      <div className="ga-said" aria-hidden="true">{children}</div>
    </Focusable>
  );
}

function StoreRow<T extends Offered>({ id, name, note, all, spots, about, tag, onHide, otherwise }: {
  id: string; name: string; note?: string; all: T[]; spots: Spots; about(x: T): { say: string; show: ReactNode }; tag?(x: T): string; onHide?(x: T): void;
  /** In place of the games, when there are none. */ otherwise: ReactNode;
}) {
  const at = spots.inRow(id, all.map((x) => String(x.appid)));
  return (
    <div className={`ga-offers ga-${id}`} role="group" aria-label={name}>
      <div className="ga-heading"><h1 className="ga-title">{name}</h1>{note && all.length > 0 && <span>{note}</span>}</div>
      {!all.length ? <div className="ga-note">{otherwise}</div> : (
        <Veil><Focusable className="ga-row" flow-children="row" navEntryPreferPosition={PREFERRED_CHILD}>
          {all.map((x) => {
            const { say, show } = about(x);
            const spot = `${id}:${x.appid}`;
            return <Offer key={x.appid} game={x} tag={tag?.(x)} now={String(x.appid) === at} grab={spots.start === spot} say={say} onFocused={() => spots.seen(spot)} onHide={onHide && (() => onHide(x))}>{show}</Offer>;
          })}
        </Focusable></Veil>
      )}
    </div>
  );
}

/** "₱329.00" as "₱329": both prices fit under a poster. */
const round = (price: string) => price.replace(/[.,]00(?!\d)/, '');
/** #433 */
export const OnSale = ({ all, spots, otherwise }: { all: Sale[]; spots: Spots; otherwise: ReactNode }) => (
  <StoreRow id="sales" name="On sale from your wishlist" all={all} spots={spots} tag={(s) => `-${s.off}%`} otherwise={otherwise}
    about={(s) => ({ say: `${s.off}% off, ${s.price}`, show: <><b>{round(s.price)}</b>{s.was && <s>{round(s.was)}</s>}</> })} />
);

const genreName = (tags: number[]) => { const t = genreOf(tags) ?? tags[0]; return t ? tagName(t) : ''; };
/** #434: with its place among the most played on Steam, or when it comes out. */
export const Trending = ({ all, spots, onHide, otherwise }: { all: Trend[]; spots: Spots; onHide(t: Trend): void; otherwise: ReactNode }) => (
  <StoreRow id="trends" name="Trending now" all={all} spots={spots} onHide={onHide} otherwise={otherwise}
    about={(t) => { const say = [t.rank ? `#${t.rank}` : t.out, genreName(t.tags)].filter(Boolean).join(' · '); return { say, show: <span>{t.rank ? say : t.out}</span> }; }} />
);
export const MightLike = ({ all, note, spots, onHide, otherwise }: { all: Like[]; note: string; spots: Spots; onHide(l: Like): void; otherwise: ReactNode }) => (
  <StoreRow id="likes" name="You might like" note={note} all={all} spots={spots} onHide={onHide} otherwise={otherwise}
    about={(l) => { const say = genreName(l.tags); return { say, show: <span>{say}</span> }; }} />
);
