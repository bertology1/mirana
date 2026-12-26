import built from '../../sales.json';
import { Kept } from './kept';
import { ask } from './web';

/**
 * #437: when Steam's big sales are. Steam has no feed for it, so it's a small list of ours, steamos/sales.json: one comes with the plugin,
 * and the newest is a file next to the beta on GitHub, so dates change without a new version. Asked once a day (shop.ts).
 */
export interface BigSale { name: string; look: string; starts: string; ends: string }
export const CALENDAR = 'https://github.com/bertology1/mirana/releases/download/steamos-beta/sales.json';
const DAY = 86_400_000;

const fits = (v: any): v is BigSale[] => Array.isArray(v) && v.every((s) => typeof s?.name === 'string' && !!s.name && typeof s.look === 'string' && Date.parse(s.starts) < Date.parse(s.ends));
const kept = new Kept<BigSale[]>('game-atlas.calendar', fits);
export const calendarIsOld = (): boolean => kept.isOld(DAY);
export async function askCalendar(): Promise<string> {
  const { sales } = await ask(CALENDAR, async (r) => { if (!r.ok) throw new Error(`GitHub answered ${r.status}`); return r.json(); });
  if (!fits(sales)) throw new Error('not a calendar');
  kept.set(sales);
  return `${sales.length} sales`;
}

/** The sale that's on, or else the next one; null when none has been announced. */
export function bigSale(now = Date.now(), all: BigSale[] = kept.get()?.value ?? built.sales): { sale: BigSale; live: boolean } | null {
  const sale = all.filter((s) => Date.parse(s.ends) > now).sort((a, b) => Date.parse(a.starts) - Date.parse(b.starts))[0];
  return sale ? { sale, live: Date.parse(sale.starts) <= now } : null;
}

const day = (at: string) => new Date(Date.parse(at)).toLocaleDateString(undefined, { month: 'long', day: 'numeric' });
/** Days on the player's calendar, not hours. */
const daysTo = (at: string, now: number) => { const [a, b] = [new Date(now), new Date(Date.parse(at))].map((d) => Date.UTC(d.getFullYear(), d.getMonth(), d.getDate())); return Math.round((b - a) / DAY); };
const soon = (n: number, many: string) => (n <= 0 ? 'today' : n === 1 ? 'tomorrow' : many);
/** The banner's words. */
export function saleWords(now = Date.now()): { look: string; over: string; name: string; when: string; button: string; url: string } {
  const next = bigSale(now);
  const deals = { button: 'Browse today’s deals', url: 'https://store.steampowered.com/specials' };
  if (!next) return { look: '', over: 'No big sale announced yet', name: 'Steam deals', when: '', ...deals };
  const { sale: s, live } = next;
  if (live) {
    const n = daysTo(s.ends, now);
    return { look: s.look, over: `Live now · ${n > 1 ? `${n} days left` : `ends ${soon(n, '')}`}`, name: s.name, when: `Until ${day(s.ends)}`, button: 'Browse the sale', url: 'https://store.steampowered.com/' };
  }
  const n = daysTo(s.starts, now);
  return { look: s.look, over: `Next sale · ${soon(n, `in ${n} days`)}`, name: s.name, when: `${day(s.starts)} to ${day(s.ends)}`, ...deals };
}
