import built from '../../sales.json';
import { Kept } from './kept';
import { ask } from './web';

/**
 * #437, #439: when Steam's big sales and themed fests are. Steam has no feed for it, so it's a small list of ours, steamos/sales.json: one comes
 * with the plugin, and the newest is a file next to the beta on GitHub, so dates change without a new version. Asked once a day (shop.ts).
 * `fests` apart from `sales`: 0.3.35 reads only the latter, and takes all it finds there for big sales.
 */
export interface BigSale { name: string; look: string; starts: string; ends: string }
interface Calendar { sales: BigSale[]; fests: BigSale[] }
export const CALENDAR = 'https://github.com/bertology1/mirana/releases/download/steamos-beta/sales.json';
const DAY = 86_400_000;

const all = (v: any): v is BigSale[] => Array.isArray(v) && v.every((s) => typeof s?.name === 'string' && !!s.name && typeof s.look === 'string' && Date.parse(s.starts) < Date.parse(s.ends));
const fits = (v: any): v is Calendar => all(v?.sales) && all(v.fests);
const kept = new Kept<Calendar>('game-atlas.events', fits);
export const calendarIsOld = (): boolean => kept.isOld(DAY);
export async function askCalendar(): Promise<string> {
  const told = await ask(CALENDAR, async (r) => { if (!r.ok) throw new Error(`GitHub answered ${r.status}`); return r.json(); });
  const now = { sales: told?.sales, fests: told?.fests ?? [] };
  if (!fits(now)) throw new Error('not a calendar');
  kept.set(now);
  return `${now.sales.length} sales, ${now.fests.length} fests`;
}

/**
 * #437: Steam's own art, from its announcement of the sale. `wide` has the title drawn in, for the banner; `plain` hasn't, for a card with the
 * name on it. The feed isn't documented: when it changes, there's our own art. It's only there once Steam has announced the sale.
 */
interface SaleArt { wide: string; plain: string }
const FEED = 'https://store.steampowered.com/events/ajaxgetadjacentpartnerevents/?appid=593110&count_before=0&count_after=25&l=english';
const art = new Kept<Record<string, SaleArt>>('game-atlas.sale-art', (v) => !!v && typeof v === 'object' && !Array.isArray(v) && Object.values<any>(v).every((a) => typeof a?.wide === 'string' && typeof a.plain === 'string'));
const keyOf = (s: BigSale) => `${s.name} ${s.starts}`;
export const artOfSale = (s: BigSale | null): SaleArt | undefined => (s ? art.get()?.value[keyOf(s)] : undefined);
const onNow = (now: number) => [...calendar().sales, ...calendar().fests].filter((s) => start(s) <= now && Date.parse(s.ends) > now);
/** Only asked while something's on: once an hour until its art is there, then once a day, as Steam can change it. */
export const saleArtIsOld = (now = Date.now()): boolean => { const on = onNow(now); return on.length > 0 && art.isOld(on.every(artOfSale) ? DAY : DAY / 24); };
const letters = (s: string) => s.toLowerCase().replace(/[^a-z0-9]/g, '');
export async function askSaleArt(): Promise<string> {
  const told = await ask(FEED, async (r) => { if (!r.ok) throw new Error(`Steam answered ${r.status}`); return r.json(); });
  if (!Array.isArray(told?.events)) throw new Error('not a list of events');
  const found: Record<string, SaleArt> = {};
  for (const s of onNow(Date.now())) {
    const old = artOfSale(s);
    if (old) found[keyOf(s)] = old;
    // The first announcement with its name, made while it's on or the day before; last year's has the same name.
    const e = told.events.filter((x: any) => typeof x?.event_name === 'string' && letters(x.event_name).includes(letters(s.name))
      && x.rtime32_start_time * 1000 > start(s) - DAY && x.rtime32_start_time * 1000 < Date.parse(s.ends)).sort((a: any, b: any) => a.rtime32_start_time - b.rtime32_start_time)[0];
    if (!e) continue;
    try {
      const data = JSON.parse(e.jsondata);
      const group = BigInt.asUintN(32, BigInt(e.clan_steamid));
      const path = (file: any) => (/^[0-9a-f]{40}\.(jpg|png|webp|gif)$/.test(file?.[0]) ? `images/${group}/${file[0]}` : '');
      const [wide, plain] = [path(data.localized_capsule_image), path(data.localized_title_image)];
      if (wide || plain) found[keyOf(s)] = { wide, plain };
    } catch { /* our own art */ }
  }
  art.set(found);
  return `for ${Object.keys(found).length} of ${onNow(Date.now()).length} on now`;
}

const calendar = (): Calendar => kept.get()?.value ?? built;
const start = (s: BigSale) => Date.parse(s.starts);
/** Those that aren't over, the first one first. */
const ahead = (list: BigSale[], now: number) => list.filter((s) => Date.parse(s.ends) > now).sort((a, b) => start(a) - start(b));

/** The big sale that's on, or else the next one; null when none has been announced. */
export function bigSale(now = Date.now()): { sale: BigSale; live: boolean } | null {
  const sale = ahead(calendar().sales, now)[0];
  return sale ? { sale, live: start(sale) <= now } : null;
}
export const MOST_COMING = 4;
/** #439: the big sale after the banner's, large; the nearest fests; and the big sale after that. More fests where there's no sale to show. */
export function comingUp(now = Date.now()): BigSale[] {
  const [first, second] = ahead(calendar().sales, now).slice(1);
  const fests = ahead(calendar().fests, now);
  return [...(first ? [first] : []), ...fests.slice(0, MOST_COMING - (first ? 1 : 0) - (second ? 1 : 0)), ...(second ? [second] : [])];
}

const day = (at: string) => new Date(Date.parse(at)).toLocaleDateString(undefined, { month: 'long', day: 'numeric' });
/** "Jan 25–Feb 1", "March 18–25", as the player's language has it. */
const span = (s: BigSale, month: 'short' | 'long') =>
  (new Intl.DateTimeFormat(undefined, { month, day: 'numeric' }) as any).formatRange(new Date(start(s)), new Date(Date.parse(s.ends))).replace(/\s*–\s*/, '–') as string;
/** Days on the player's calendar, not hours. */
const daysTo = (at: string, now: number) => { const [a, b] = [new Date(now), new Date(Date.parse(at))].map((d) => Date.UTC(d.getFullYear(), d.getMonth(), d.getDate())); return Math.round((b - a) / DAY); };
const inDays = (n: number) => (n <= 0 ? 'today' : n === 1 ? 'tomorrow' : `in ${n} days`);
const large = (s: string) => s[0].toUpperCase() + s.slice(1);

/** The banner's words. */
export function saleWords(now = Date.now()): { sale: BigSale | null; look: string; name: string; when: string; button: string; url: string } {
  const next = bigSale(now);
  const deals = { button: 'Browse today’s deals', url: 'https://store.steampowered.com/specials' };
  if (!next) return { sale: null, look: '', name: 'Steam deals', when: 'No big sale announced yet', ...deals };
  const { sale: s, live } = next;
  if (live) {
    const n = daysTo(s.ends, now);
    return { sale: s, look: s.look, name: s.name, when: n > 1 ? `Until ${day(s.ends)} · ${n} days left` : `Ends ${inDays(n)}`, button: 'Browse the sale', url: 'https://store.steampowered.com/' };
  }
  return { sale: s, look: s.look, name: s.name, when: `Next sale ${inDays(daysTo(s.starts, now))} · ${span(s, 'long')}`, ...deals };
}
/** A card's words. */
export const comingWords = (s: BigSale, now = Date.now()): { wait: string; dates: string } =>
  ({ wait: start(s) <= now ? 'On now' : large(inDays(daysTo(s.starts, now))), dates: span(s, 'short') });
