import { Focusable } from '@decky/ui';
import { useState, type ReactNode } from 'react';
import { artOf } from './art';
import { badgeOf } from './games';
import { GenreIcon } from './genres';
import { Picture, PREFERRED_CHILD, Veil } from './parts';
import { priceNow, type Like, type Price, type Sale, type Trend } from './shop';
import type { Spots } from './spots';
import { menu, openStorePage, tagName } from './steam';

export type Offered = { appid: number; name: string; art: string; tags?: number[] };

/** A game of Steam's store: its poster, and what makes it worth a look below it. */
function Offer({ game, off, badge, genre, now, grab, say, onFocused, onLeft, onHide, children }: {
  game: Offered; /** The discount. */ off?: number; /** On the art, where there's no discount. */ badge?: string; /** Its tag. */ genre?: number; /** The one the row comes back to. */ now: boolean; grab: boolean; say: string; onFocused(): void; onLeft(): void; onHide?(): void; children?: ReactNode;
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
  const left = () => { setOn(false); onLeft(); };
  return (
    <Focusable className="ga-offer" noFocusRing preferredFocus={now} aria-label={`${game.name}, ${say}`} {...({ role: 'button', autoFocus: grab } as object)}
      onGamepadFocus={focus} onFocus={focus} onGamepadBlur={left} onBlur={left}
      onActivate={open} onOKActionDescription="Store page"
      onOptionsButton={onHide && ask(false)} onOptionsActionDescription={onHide && 'Not for me'} onMenuButton={ask(true)} onMenuActionDescription="Menu">
      <div className={on ? 'ga-tile ga-on' : 'ga-tile'}>
        <Picture urls={urls} otherwise={<div className="ga-made"><div className="ga-title">{game.name}</div></div>} />
        {off ? <div className="ga-tag ga-off">-{off}%</div> : badge && <div className="ga-tag ga-dark">{badge}</div>}
        {genre !== undefined && <div className="ga-tag ga-dark ga-genre"><GenreIcon tag={genre} /></div>}
      </div>
      {children && <div className="ga-said" aria-hidden="true">{children}</div>}
    </Focusable>
  );
}

function StoreRow<T extends Offered>({ id, name, note, all, spots, about, onHide, otherwise }: {
  id: string; name: string; note?: string; all: T[]; spots: Spots; onHide?(x: T): void;
  /** `say`: with the name, for a screen reader; `beside`: next to the row's title while it's selected. */
  about(x: T): { say: string; beside?: string; off?: number; badge?: string; genre?: number; price?: ReactNode };
  /** In place of the games, when there are none. */ otherwise: ReactNode;
}) {
  const [on, setOn] = useState<number | null>(null);
  const at = spots.inRow(id, all.map((x) => String(x.appid)));
  const now = all.find((x) => x.appid === on);
  const beside = (now && about(now).beside) || (all.length > 0 && note);
  return (
    <div className={`ga-offers ga-${id}`} role="group" aria-label={name}>
      <div className="ga-heading"><h1 className="ga-title">{name}</h1>{beside && <span>{beside}</span>}</div>
      {!all.length ? <div className="ga-note">{otherwise}</div> : (
        <Veil><Focusable className="ga-row" flow-children="row" navEntryPreferPosition={PREFERRED_CHILD}>
          {all.map((x) => {
            const { say, beside: _, price, ...more } = about(x);
            const spot = `${id}:${x.appid}`;
            return <Offer key={x.appid} game={x} {...more} now={String(x.appid) === at} grab={spots.start === spot} say={say} onFocused={() => { setOn(x.appid); spots.seen(spot); }}
              onLeft={() => setOn((was) => (was === x.appid ? null : was))} onHide={onHide && (() => onHide(x))}>{price}</Offer>;
          })}
        </Focusable></Veil>
      )}
    </div>
  );
}

/** "₱329.00" as "₱329": both prices fit under a poster. */
const round = (price: string) => price.replace(/[.,]00(?!\d)/, '');
const Prices = ({ of: p }: { of: Price }) => <><b>{round(p.price)}</b>{p.was && <s>{round(p.was)}</s>}</>;
/** #433 */
export const OnSale = ({ all, spots, otherwise }: { all: Sale[]; spots: Spots; otherwise: ReactNode }) => (
  <StoreRow id="sales" name="On sale from your wishlist" all={all} spots={spots} otherwise={otherwise}
    about={(s) => ({ say: `${s.off}% off, ${s.price}`, off: s.off, price: <Prices of={s} /> })} />
);

const genreName = (tags: number[]) => { const t = badgeOf(tags); return t ? tagName(t) : ''; };
const words = (...all: string[]) => all.filter(Boolean).join(' · ');
/** #434: with its place among the most played on Steam, or when it comes out. */
export const Trending = ({ all, spots, onHide, otherwise }: { all: Trend[]; spots: Spots; onHide(t: Trend): void; otherwise: ReactNode }) => (
  <StoreRow id="trends" name="Trending now" all={all} spots={spots} onHide={onHide} otherwise={otherwise}
    about={(t) => {
      const [badge, genre] = [t.rank ? `#${t.rank}` : t.short ?? t.out, genreName(t.tags)];
      return { say: words(t.rank ? badge : t.out, genre), beside: words(t.name, genre, t.rank ? '' : t.out), badge, genre: badgeOf(t.tags) };
    }} />
);
export const MightLike = ({ all, note, spots, onHide, otherwise }: { all: Like[]; note: string; spots: Spots; onHide(l: Like): void; otherwise: ReactNode }) => (
  <StoreRow id="likes" name="You might like" note={note} all={all} spots={spots} onHide={onHide} otherwise={otherwise}
    about={(l) => {
      const [p, genre] = [priceNow(l.appid), genreName(l.tags)];
      return { say: p ? `${genre}, ${p.off}% off, ${p.price}` : genre, beside: words(l.name, genre), genre: badgeOf(l.tags), off: p?.off, price: p && <Prices of={p} /> };
    }} />
);
