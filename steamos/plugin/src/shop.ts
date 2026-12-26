import { artPath, dropArt, keepArt, readArt } from './art';
import { Kept } from './kept';
import { qualifying, MIN_QUALIFYING, taste, type Played } from './recommend';
import { canPlay, country, gameRunning, Live, loadPlayed, network, steamID } from './steam';
import { settings } from './settings';
import { askSteam } from './web';

/**
 * #433, #434: what For You shows of Steam's store. Asked from Steam's own open web API, without a key: the player's public wishlist by the
 * number of their account, prices for their country, and what's played most. Taste is worked out here and never sent.
 * Kept on the device (#432): asked again only when it's old, in the background, and never while a game runs.
 */
export interface Sale { appid: number; name: string; art: string; off: number; price: string; was: string; /** Seconds; null when Steam doesn't tell. */ ends: number | null }
export interface Trend { appid: number; name: string; art: string; tags: number[]; /** The most at once in the last day; 0 for one that isn't out yet. */ players: number; /** When it comes out, in words, and in seconds where that's known. */ out: string; at: number | null }

const HOUR = 3_600_000;
const SALES_OLD = 6 * HOUR;
const TRENDS_OLD = 24 * HOUR;
/** A discount without a known end isn't shown for longer. */
const UNSURE = 24 * HOUR;
const AGAIN = 0.5 * HOUR; // after a failure
const FIRST = 20_000;
const LOOK = 10 * 60_000;
const BATCH = 50;
const MOST_WISHES = 1000;
export const MOST_SALES = 20;
export const MOST_TRENDS = 12;

const list = (fits: (x: any) => boolean) => (v: any) => Array.isArray(v) && v.every((x) => Number.isInteger(x?.appid) && typeof x.name === 'string' && typeof x.art === 'string' && fits(x));
const salesOf = new Map<string, Kept<Sale[]>>();
/** Each account has its own. */
function sales(id = steamID()): Kept<Sale[]> | null {
  if (!id) return null;
  if (!salesOf.has(id)) salesOf.set(id, new Kept(`game-atlas.sales.${id}`, list((s) => s.off > 0 && typeof s.price === 'string' && typeof s.was === 'string' && (s.ends === null || typeof s.ends === 'number'))));
  return salesOf.get(id)!;
}
const isTrend = list((t) => Array.isArray(t.tags) && typeof t.players === 'number' && typeof t.out === 'string');
const trends = new Kept<{ playing: Trend[]; coming: Trend[] }>('game-atlas.trends', (v) => isTrend(v?.playing) && isTrend(v?.coming));

/** Changes when something new has been kept. */
export const arrived = new Live(0);
/** Steam shares no wishlist of this account: it's private, or there's nothing on it. Null: not asked yet. */
export const wishlistShared = new Live<boolean | null>(null);
const last = { sales: 'not asked', trends: 'not asked' };
/** For a bug report. */
export const shopReport = (): string => `wishlist ${last.sales}; trending ${last.trends}`;

const hour = () => Date.now() / 1000;
/** Those still on sale; one that ended is gone, also offline. */
export function salesNow(): Sale[] {
  const kept = sales()?.get();
  if (!kept) return [];
  return kept.value.filter((s) => (s.ends !== null ? s.ends > hour() : Date.now() - kept.at < UNSURE));
}

/** Among what's popular, what's like the games played: never one the player has, and nothing without enough to go by. */
export function trendsFor(p: Played): Trend[] {
  const kept = trends.get()?.value;
  const basis = qualifying(p);
  if (!kept || basis.length < MIN_QUALIFYING) return [];
  const likes = taste(p, Date.now());
  const not = new Set([...salesNow().map((s) => s.appid), ...p.games.map((g) => g.appid), ...p.hidden.map((h) => h.appid)]);
  const best = (from: Trend[]) => from.filter((t) => !not.has(t.appid) && (t.players > 0 || t.at === null || t.at > hour()))
    .map((t) => ({ t, score: likes(t.tags) })).filter((x) => x.score > 0.5).sort((a, b) => b.score - a.score).map((x) => x.t);
  const [now, soon] = [best(kept.playing), best(kept.coming)];
  // Two that can be played now for each that's still to come, as far as there are.
  const all: Trend[] = [];
  while (all.length < MOST_TRENDS && (now.length || soon.length)) all.push(...now.splice(0, 2), ...soon.splice(0, 1));
  return all.slice(0, MOST_TRENDS);
}
const played = (): Played => ({ ...loadPlayed(), canPlay, hidden: settings.get().hidden });
const pictures = (): string[] => {
  let picked: Trend[] = [];
  try { picked = trendsFor(played()); } catch { /* Steam is still loading its list */ }
  return [...salesNow(), ...picked].map((x) => x.art).filter(Boolean);
};

const GAME = 0;
const ADULT = new Set([3, 4]); // content descriptors: adults only, and frequent sexual content
const fit = (i: any) => i?.success === 1 && i.visible && i.type === GAME && !!i.name && !(i.content_descriptorids ?? []).some((d: number) => ADULT.has(d));
const place = (where: string) => ({ language: 'english', country_code: where });

async function askSales(id: string, where: string, over: () => boolean): Promise<string> {
  const { items } = await askSteam('IWishlistService/GetWishlist', { steamid: id });
  const wishes: { appid: number; priority?: number }[] = Array.isArray(items) ? items.filter((i) => Number.isInteger(i?.appid)) : [];
  wishlistShared.set(wishes.length > 0);
  if (!wishes.length) return 'not shared, or empty'; // what's kept stays until those sales end
  const ids = wishes.sort((a, b) => (a.priority || Infinity) - (b.priority || Infinity)).slice(0, MOST_WISHES).map((i) => i.appid);
  const found: Sale[] = [];
  let told = 0;
  for (let i = 0; i < ids.length; i += BATCH) {
    if (over()) throw new Error('stopped: a game runs');
    const answer = await askSteam('IStoreBrowseService/GetItems', { ids: ids.slice(i, i + BATCH).map((appid) => ({ appid })), context: place(where), data_request: {} });
    for (const s of answer.store_items ?? []) {
      told++;
      const b = s?.best_purchase_option;
      if (s?.success !== 1 || !s.visible || !s.name || !(b?.discount_pct > 0) || b.hide_discount_pct_for_compliance || !b.formatted_final_price) continue;
      const ends = (b.active_discounts ?? []).map((d: any) => Number(d?.discount_end_date)).filter((n: number) => n > 0);
      found.push({ appid: s.appid, name: s.name, art: '', off: b.discount_pct, price: b.formatted_final_price, was: b.formatted_original_price ?? '', ends: ends.length ? Math.min(...ends) : null });
    }
  }
  if (!told) throw new Error('no prices told');
  const best = found.sort((a, b) => b.off - a.off).slice(0, MOST_SALES); // the order of the wishlist among equals
  if (best.length) { // pictures only for those that show
    const answer = await askSteam('IStoreBrowseService/GetItems', { ids: best.map(({ appid }) => ({ appid })), context: place(where), data_request: { include_assets: true } });
    for (const s of answer.store_items ?? []) { const b = best.find((x) => x.appid === s?.appid); if (b) b.art = artPath(s.assets); }
  }
  sales(id)!.set(best);
  return `${wishes.length} wishes, ${found.length} on sale (${where})`;
}

/** "14 Jan", "March 2027", "Q2 2027", "2027", or that it's coming. */
export function comesOut(release: any): { out: string; at: number | null } {
  const at = Number(release?.steam_release_date) || null;
  const how = release?.coming_soon_display;
  if (!at || !/^date_/.test(how ?? '')) return { out: 'Coming soon', at: null };
  const d = new Date(at * 1000);
  const year = d.getFullYear() !== new Date(Date.now()).getFullYear();
  const out = how === 'date_full' ? d.toLocaleDateString(undefined, { day: 'numeric', month: 'short', ...(year && { year: 'numeric' }) })
    : how === 'date_month' ? d.toLocaleDateString(undefined, { month: 'long', year: 'numeric' })
      : how === 'date_quarter' ? `Q${Math.floor(d.getMonth() / 3) + 1} ${d.getFullYear()}` : String(d.getFullYear());
  return { out, at };
}

async function askTrends(where: string): Promise<string> {
  const want = { include_assets: true, include_tag_count: 10, include_release: true };
  const [most, next] = await Promise.allSettled([
    askSteam('ISteamChartsService/GetMostPlayedGames', { context: place(where), data_request: want }),
    // Steam's own order of what's popular among the games to come.
    askSteam('IStoreQueryService/Query', { query: { start: 0, count: 50, sort: 12, filters: { coming_soon_only: true, type_filters: { include_games: true } } }, context: place(where), data_request: want }),
  ]);
  const trend = (i: any, players: number, out = '', at: number | null = null): Trend => ({ appid: i.appid, name: i.name.trim(), art: artPath(i.assets), tags: i.tagids ?? [], players, out, at });
  const playing = most.status === 'fulfilled' ? (most.value.ranks ?? []).filter((r: any) => fit(r?.item) && r.peak_in_game > 0).map((r: any) => trend(r.item, r.peak_in_game)) : [];
  const coming = next.status === 'fulfilled' ? (next.value.store_items ?? []).filter(fit).map((i: any) => { const { out, at } = comesOut(i.release); return trend(i, 0, out, at); }) : [];
  if (!playing.length && !coming.length) throw new Error(most.status === 'rejected' ? String(most.reason?.message ?? most.reason) : 'nothing told');
  const old = trends.get()?.value;
  trends.set({ playing: playing.length ? playing : old?.playing ?? [], coming: coming.length ? coming : old?.coming ?? [] });
  return `${playing.length} played, ${coming.length} to come`;
}

let stopped = true;
let isOn = () => false;
let busy: Promise<void> | null = null;
const waits = { sales: 0, trends: 0 };
const over = () => stopped || gameRunning.get();

/** Asks for what's old, unless it's no time for it. */
export function look(): Promise<void> {
  busy ??= (async () => {
    if (over() || !isOn() || !network.get().online) return;
    const id = steamID();
    const jobs = [
      ['sales', () => !!id && sales(id)!.isOld(SALES_OLD), (where: string) => askSales(id, where, over)],
      ['trends', () => trends.isOld(TRENDS_OLD), askTrends],
    ] as const;
    if (!id) last.sales = 'no account number';
    let new_ = false;
    for (const [name, old, ask] of jobs) {
      if (over() || Date.now() < waits[name] || !old()) continue;
      waits[name] = Date.now() + AGAIN;
      try {
        const where = await country();
        if (!where) throw new Error('no country'); // a price in another currency would be wrong
        last[name] = await ask(where);
        new_ = true;
      } catch (e: any) { last[name] = `failed: ${e?.message ?? e}`; }
    }
    if (!over()) await keepArt(pictures(), over).catch(() => {});
    if (new_) arrived.set(arrived.get() + 1);
  })().finally(() => { busy = null; });
  return busy;
}

/** Keeps it all up to date while Steam runs. Returns how to stop. */
export function keepShop(on: () => boolean): () => void {
  stopped = false;
  isOn = on;
  void readArt(pictures());
  const first = setTimeout(() => void look(), FIRST);
  const often = setInterval(() => void look(), LOOK);
  const soon = () => { if (!gameRunning.get() && network.get().online) setTimeout(() => void look(), 5000); };
  const unfollow = [gameRunning.subscribe(soon), network.subscribe(soon)];
  return () => { stopped = true; clearTimeout(first); clearInterval(often); unfollow.forEach((f) => f()); dropArt(); };
}
