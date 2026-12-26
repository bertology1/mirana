import { Focusable } from '@decky/ui';
import { useState, type ReactNode } from 'react';
import { artOf } from './art';
import { short } from './games';
import { Picture, PREFERRED_CHILD, Veil } from './parts';
import type { Sale, Trend } from './shop';
import { openStorePage } from './steam';

/** A game of Steam's store: its poster, and what makes it worth a look below it. */
function Offer({ appid, name, art, tag, now, say, onFocused, children }: {
  appid: number; name: string; art: string; tag?: string; /** The one the row comes back to. */ now: boolean; say: string; onFocused(): void; children: ReactNode;
}) {
  const [on, setOn] = useState(false);
  const [urls] = useState(() => artOf(art));
  const focus = (e?: any) => {
    setOn(true);
    (e?.currentTarget as HTMLElement | undefined)?.scrollIntoView?.({ inline: 'nearest', block: 'nearest', behavior: 'smooth' });
    onFocused(); // the page's own scrolling goes last
  };
  return (
    <Focusable className="ga-offer" noFocusRing preferredFocus={now} aria-label={`${name}, ${say}`} {...({ role: 'button' } as object)}
      onGamepadFocus={focus} onFocus={focus} onGamepadBlur={() => setOn(false)} onBlur={() => setOn(false)}
      onActivate={() => openStorePage(appid)} onOKActionDescription="Store page">
      <div className={on ? 'ga-tile ga-on' : 'ga-tile'}>
        <Picture urls={urls} otherwise={<div className="ga-made"><div className="ga-title">{name}</div></div>} />
        {tag && <div className="ga-tag">{tag}</div>}
      </div>
      <div className="ga-said" aria-hidden="true"><span>{name}</span><span>{children}</span></div>
    </Focusable>
  );
}

function StoreRow<T extends { appid: number }>({ name, all, draw }: { name: string; all: T[]; draw(x: T, now: boolean, focused: () => void): ReactNode }) {
  const [at, setAt] = useState(all[0].appid);
  return (
    <div className="ga-offers" role="group" aria-label={name}>
      <h1 className="ga-title">{name}</h1>
      <Veil><Focusable className="ga-row" flow-children="row" navEntryPreferPosition={PREFERRED_CHILD}>{all.map((x) => draw(x, x.appid === at, () => setAt(x.appid)))}</Focusable></Veil>
    </div>
  );
}

/** #433 */
export const OnSale = ({ all, onFocused }: { all: Sale[]; onFocused(): void }) => (
  <StoreRow name="On sale from your wishlist" all={all} draw={(s, now, focused) => (
    <Offer key={s.appid} {...s} tag={`-${s.off}%`} now={now} say={`${s.off}% off, ${s.price}`} onFocused={() => { focused(); onFocused(); }}>{s.price} {s.was && <s>{s.was}</s>}</Offer>
  )} />
);

/** #434 */
export const Trending = ({ all, onFocused }: { all: Trend[]; onFocused(): void }) => (
  <StoreRow name="Trending for you" all={all} draw={(t, now, focused) => {
    const about = t.players ? `Peak ${short(t.players)}` : t.out;
    return <Offer key={t.appid} appid={t.appid} name={t.name} art={t.art} now={now} say={about} onFocused={() => { focused(); onFocused(); }}>{about}</Offer>;
  }} />
);
