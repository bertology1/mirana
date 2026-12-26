import { Focusable } from '@decky/ui';
import { useState, type ReactNode } from 'react';
import { artOf } from './art';
import { badgeOf } from './games';
import { GenreIcon } from './genres';
import { Picture, PREFERRED_CHILD, Veil } from './parts';
import { priceNow, type Like, type Price, type Sale } from './shop';
import type { Spots } from './spots';
import { menu, openStorePage, tagName } from './steam';

export type Offered = { appid: number; name: string; art: string; tags?: number[] };

/** A game of Steam's store: its poster, and what makes it worth a look below it. */
function Offer({ game, off, genre, now, grab, say, onFocused, onHide, children }: {
  game: Offered; /** The discount. */ off?: number; /** Its tag. */ genre?: number; /** The one the row comes back to. */ now: boolean; grab: boolean; say: string; onFocused(): void; onHide?(): void; children?: ReactNode;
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
  const left = () => setOn(false);
  return (
    <Focusable className="ga-offer" noFocusRing preferredFocus={now} aria-label={`${game.name}, ${say}`} {...({ role: 'button', autoFocus: grab } as object)}
      onGamepadFocus={focus} onFocus={focus} onGamepadBlur={left} onBlur={left}
      onActivate={open} onOKActionDescription="Store page"
      onOptionsButton={onHide && ask(false)} onOptionsActionDescription={onHide && 'Not for me'} onMenuButton={ask(true)} onMenuActionDescription="Menu">
      <div className={on ? 'ga-tile ga-on' : 'ga-tile'}>
        <Picture urls={urls} otherwise={<div className="ga-made"><div className="ga-title">{game.name}</div></div>} />
        {!!off && <div className="ga-tag ga-off">-{off}%</div>}
        {genre !== undefined && <div className="ga-tag ga-dark ga-genre"><GenreIcon tag={genre} /></div>}
      </div>
      {children && <div className="ga-said" aria-hidden="true">{children}</div>}
    </Focusable>
  );
}

function StoreRow<T extends Offered>({ id, className, name, all, spots, about, onHide, otherwise }: {
  id: string; className: string; name: string; all: T[]; spots: Spots; onHide?(x: T): void;
  /** `say`: with the name, for a screen reader; `beside`: next to the row's title, for the one selected last. */
  about(x: T): { say: string; beside?: string; off?: number; genre?: number; price?: ReactNode };
  /** In place of the games, when there are none. */ otherwise: ReactNode;
}) {
  const at = spots.inRow(id, all.map((x) => String(x.appid)));
  const [on, setOn] = useState(Number(at));
  const now = all.find((x) => x.appid === on) ?? all[0];
  const beside = now && about(now).beside;
  return (
    <div className={`${className} ga-${id}`} role="group" aria-label={name}>
      <div className="ga-heading"><h1 className="ga-title">{name}</h1>{beside && <span>{beside}</span>}</div>
      {!all.length ? <div className="ga-note">{otherwise}</div> : (
        <Veil><Focusable className="ga-row" flow-children="row" navEntryPreferPosition={PREFERRED_CHILD}>
          {all.map((x) => {
            const { say, beside: _, price, ...more } = about(x);
            const spot = `${id}:${x.appid}`;
            return <Offer key={x.appid} game={x} {...more} now={x === now} grab={spots.start === spot} say={say} onFocused={() => { setOn(x.appid); spots.seen(spot); }} onHide={onHide && (() => onHide(x))}>{price}</Offer>;
          })}
        </Focusable></Veil>
      )}
    </div>
  );
}

/** "₱329.00" as "₱329": both prices fit under a poster. */
export const round = (price: string) => price.replace(/[.,]00(?!\d)/, '');
const Prices = ({ of: p }: { of: Price }) => <><b>{round(p.price)}</b>{p.was && <s>{round(p.was)}</s>}</>;
/** #433 */
export const OnSale = ({ all, spots, otherwise }: { all: Sale[]; spots: Spots; otherwise: ReactNode }) => (
  <StoreRow id="sales" className="ga-offers" name="On sale from your wishlist" all={all} spots={spots} otherwise={otherwise}
    about={(s) => ({ say: `${s.off}% off, ${s.price}`, off: s.off, price: <Prices of={s} /> })} />
);

/** #438: games to buy, like those played. */
export const MightLike = ({ all, spots, onHide, otherwise }: { all: Like[]; spots: Spots; onHide(l: Like): void; otherwise: ReactNode }) => (
  <StoreRow id="likes" className="ga-gallery" name="You might like" all={all} spots={spots} onHide={onHide} otherwise={otherwise}
    about={(l) => {
      const [p, genre] = [priceNow(l.appid), badgeOf(l.tags)];
      return { say: [genre && tagName(genre), p && `${p.off}% off, ${p.price}`].filter(Boolean).join(', '), beside: l.like && `Like ${l.like}`, genre, off: p?.off };
    }} />
);
