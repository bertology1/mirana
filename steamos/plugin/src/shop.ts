import { artPath, dropArt, keepArt, readArt } from './art';
import { Kept } from './kept';
import { qualifying, MIN_QUALIFYING, taste, type Played } from './recommend';
import { artOfSale, askCalendar, askSaleArt, bigSale, calendarIsOld, comingUp, saleArtIsOld } from './sales';
import { canPlay, country, gameRunning, Live, loadPlayed, network, steamID } from './steam';
import type { SteamGame } from './games';
import { settings } from './settings';
import { askSteam } from './web';

/**
 * #433, #434, #437: what For You shows of Steam's store. Asked from Steam's own open web API, without a key: the player's public wishlist by
 * the number of their account, prices for their country, what's played most and what's popular. Taste is worked out here and never sent.
 * Kept on the device (#432): asked again only when it's old, in the background, and never while a game runs.
 */
export interface Price { off: number; price: string; was: string; /** Seconds; null when Steam doesn't tell. */ ends: number | null }
export interface Sale extends Price { appid: number; name: string; art: string }
export interface Trend { appid: number; name: string; art: string; tags: number[]; /** Its place among the most played of the last day; 0 for one that isn't out yet. */ rank: number; /** When it comes out, in words, and in seconds where that's known. */ out: string; at: number | null; /** The same, short enough for a badge. */ short?: string }

/** One of the popular games to choose suggestions from; `good`: how many in a hundred reviews are good. */
export interface Like { appid: number; name: string; art: string; tags: number[]; good: number }

const HOUR = 3_600_000;
const SALES_OLD = 6 * HOUR;
const TRENDS_OLD = 24 * HOUR;
const POPULAR_OLD = 7 * 24 * HOUR;
/** A discount without a known end isn't shown for longer. */
const UNSURE = 24 * HOUR;
const AGAIN = 0.5 * HOUR; // after a failure
const AGAIN_UNSHARED = 5 * 60_000; // the player may be changing it right now
const FIRST = 20_000;
const LOOK = 10 * 60_000;
const BATCH = 50;
const MOST_WISHES = 1000;
export const MOST_SALES = 50;
export const MOST_TRENDS = 12;
export const MOST_LIKES = 12;
const POPULAR_PAGE = 200;
const POPULAR_PAGES = 4;

const list = (fits: (x: any) => boolean) => (v: any) => Array.isArray(v) && v.every((x) => Number.isInteger(x?.appid) && typeof x.name === 'string' && typeof x.art === 'string' && fits(x));
const isPrice = (s: any) => s?.off > 0 && typeof s.price === 'string' && typeof s.was === 'string' && (s.ends === null || typeof s.ends === 'number');
const salesOf = new Map<string, Kept<Sale[]>>();
/** Each account has its own. */
function sales(id = steamID()): Kept<Sale[]> | null {
  if (!id) return null;
  if (!salesOf.has(id)) salesOf.set(id, new Kept(`game-atlas.sales.${id}`, list(isPrice)));
  return salesOf.get(id)!;
}
const isTrend = list((t) => Array.isArray(t.tags) && typeof t.rank === 'number' && typeof t.out === 'string');
const trends = new Kept<{ playing: Trend[]; coming: Trend[] }>('game-atlas.trends', (v) => isTrend(v?.playing) && isTrend(v?.coming));

const popular = new Kept<Like[]>('game-atlas.popular', list((l) => Array.isArray(l.tags) && typeof l.good === 'number'));

/** What the popular games that are on sale cost, by number. */
const prices = new Kept<Record<string, Price>>('game-atlas.prices', (v) => !!v && typeof v === 'object' && !Array.isArray(v) && Object.values(v).every(isPrice));

/** Changes when Steam has been asked something. */
export const arrived = new Live(0);
/** False: Steam shares no wishlist of this account: it's private, or there's nothing on it. Null: not asked yet. */
export const wishlistShared = new Live<boolean | null>(null);
const last = { sales: 'not asked', trends: 'not asked', popular: 'not asked', prices: 'not asked', calendar: 'not asked', art: 'not asked' };
/** For a bug report. */
export const shopReport = (): string => `wishlist ${last.sales}; trending ${last.trends}; popular ${last.popular}; prices ${last.prices}; sale art ${last.art}; calendar ${last.calendar}`;

const hour = () => Date.now() / 1000;
/** Those still on sale; one that ended is gone, also offline. */
export function salesNow(): Sale[] {
  const kept = sales()?.get();
  if (!kept) return [];
  return kept.value.filter((s) => stillOn(s, kept.at));
}
const stillOn = (s: Price, asked: number) => (s.ends !== null ? s.ends > hour() : Date.now() - asked < UNSURE);
/** #434: what one of the popular games costs, while it's on sale. */
export function priceNow(appid: number): Price | undefined {
  const kept = prices.get();
  const p = kept?.value[appid];
  return p && stillOn(p, kept!.at) ? p : undefined;
}

const notThese = (p: Played) => new Set([...p.games.map((g) => g.appid), ...p.hidden.map((h) => h.appid)]);
/** What's popular, in Steam's order, narrowed to what's like the games played. Never one the player has. */
export function trendsFor(p: Played): Trend[] {
  const kept = trends.get()?.value;
  const basis = qualifying(p);
  if (!kept) return [];
  const not = notThese(p);
  const likes = taste(p, Date.now());
  const best = (from: Trend[]) => {
    const all = from.filter((t) => !not.has(t.appid) && (t.rank > 0 || t.at === null || t.at > hour()));
    const fits = basis.length < MIN_QUALIFYING ? [] : all.filter((t) => likes(t.tags) > 0.5);
    return fits.length ? fits : all; // without enough to go by, simply what's popular
  };
  const [now, soon] = [best(kept.playing), best(kept.coming)];
  // Two that can be played now for each that's still to come, as far as there are.
  const all: Trend[] = [];
  while (all.length < MOST_TRENDS && (now.length || soon.length)) all.push(...now.splice(0, 2), ...soon.splice(0, 1));
  return all.slice(0, MOST_TRENDS);
}
/** #434: well reviewed games like the one played most lately and the one played most of all, which are named. */
export function likesFor(p: Played, trending: Trend[]): { likes: Like[]; because: SteamGame[] } {
  const kept = popular.get()?.value;
  const basis = qualifying(p);
  if (!kept || basis.length < MIN_QUALIFYING) return { likes: [], because: [] };
  const top = (of: (g: SteamGame) => number | undefined, not?: SteamGame) => basis.filter((g) => g !== not && g.store_tag?.length).sort((a, b) => (of(b) ?? 0) - (of(a) ?? 0))[0];
  const lately = top((g) => (g.minutes_playtime_last_two_weeks ?? 0) * 1e10 + (g.rt_last_time_played ?? 0));
  const because = [lately, top((g) => g.minutes_playtime_forever, lately)].filter(Boolean);
  const likes = taste({ ...p, games: because }, Date.now());
  const not = notThese(p);
  trending.forEach((t) => not.add(t.appid));
  const shared = (l: Like) => l.tags.filter((t) => because.some((g) => g.store_tag!.includes(t))).length;
  const best = kept.filter((l) => !not.has(l.appid) && shared(l) >= 3).map((l) => ({ l, score: likes(l.tags) + (l.good - 80) / 50 }))
    .filter((x) => x.score > 1).sort((a, b) => b.score - a.score).slice(0, MOST_LIKES).map((x) => x.l);
  return { likes: best, because: best.length ? because : [] };
}

/** Why there's nothing from the wishlist: a title, and what to do about it. */
export function wishlistSays(): [string, string] {
  if (wishlistShared.get() === false) return ['Steam shares no wishlist for your account', "It's private, for friends only, or empty. To share it: your Steam profile › Edit Profile › Privacy Settings › Game details to Public."];
  if (sales() && !sales()!.isOld(SALES_OLD)) return ['Nothing on your wishlist is on sale right now', 'Game Atlas looks again every 6 hours.'];
  if (!network.get().online) return ['Your device is offline', 'What’s on sale from your wishlist shows here once it’s online.'];
  if (last.sales.startsWith('failed')) return ["Steam didn't answer", 'Game Atlas tries again in half an hour.'];
  return ['Looking at your wishlist…', 'This can take up to a minute.'];
}
/** Why there's nothing on Discover. */
export const storeSays = (): string => (!network.get().online ? 'Your device is offline. Games from Steam’s store show here once it’s online.'
  : [last.trends, last.popular].some((l) => l.startsWith('failed')) ? "Steam didn't answer. Game Atlas tries again in half an hour."
    : popular.get() && trends.get() ? 'Nothing here that’s like the games you play and that you don’t have yet.' : 'Looking at Steam’s store… This can take up to a minute.');
const played = (): Played => ({ ...loadPlayed(), canPlay, hidden: settings.get().hidden });
const pictures = (): string[] => {
  let picked: { art: string }[] = [];
  try { const now = trendsFor(played()); picked = [...now, ...likesFor(played(), now).likes]; } catch { /* Steam is still loading its list */ }
  const banner = artOfSale(bigSale()?.sale ?? null);
  const events = [banner?.wide, banner?.plain, ...comingUp().map((s) => artOfSale(s)?.plain)];
  return [...events, ...[...salesNow(), ...picked].map((x) => x.art)].filter((p): p is string => !!p);
};

const GAME = 0;
const ADULT = new Set([3, 4]); // content descriptors: adults only, and frequent sexual content
const fit = (i: any) => i?.success === 1 && i.visible && i.type === GAME && !!i.name && !(i.content_descriptorids ?? []).some((d: number) => ADULT.has(d));
const place = (where: string) => ({ language: 'english', country_code: where });

/** Null when it isn't on sale. */
function priceOf(item: any): Price | null {
  const b = item?.best_purchase_option;
  if (!(b?.discount_pct > 0) || b.hide_discount_pct_for_compliance || !b.formatted_final_price) return null;
  const ends = (b.active_discounts ?? []).map((d: any) => Number(d?.discount_end_date)).filter((n: number) => n > 0);
  return { off: b.discount_pct, price: b.formatted_final_price, was: b.formatted_original_price ?? '', ends: ends.length ? Math.min(...ends) : null };
}

async function askSales(id: string): Promise<string> {
  const where = await home();
  const { items } = await askSteam('IWishlistService/GetWishlist', { steamid: id });
  const wishes: { appid: number; priority?: number }[] = Array.isArray(items) ? items.filter((i) => Number.isInteger(i?.appid)) : [];
  wishlistShared.set(wishes.length > 0);
  if (!wishes.length) { waits.sales = Date.now() + AGAIN_UNSHARED; return 'not shared, or empty'; } // what's kept stays until those sales end
  const ids = wishes.sort((a, b) => (a.priority || Infinity) - (b.priority || Infinity)).slice(0, MOST_WISHES).map((i) => i.appid);
  const found: Sale[] = [];
  let told = 0;
  for (let i = 0; i < ids.length; i += BATCH) {
    if (over()) throw new Error('stopped: a game runs');
    const answer = await askSteam('IStoreBrowseService/GetItems', { ids: ids.slice(i, i + BATCH).map((appid) => ({ appid })), context: place(where), data_request: {} });
    for (const s of answer.store_items ?? []) {
      told++;
      const p = s?.success === 1 && s.visible && s.name ? priceOf(s) : null;
      if (p) found.push({ appid: s.appid, name: s.name, art: '', ...p });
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
export function comesOut(release: any): { out: string; at: number | null; short: string } {
  const at = Number(release?.steam_release_date) || null;
  const how = release?.coming_soon_display;
  if (!at || !/^date_/.test(how ?? '')) return { out: 'Coming soon', at: null, short: 'Soon' };
  const d = new Date(at * 1000);
  const year = d.getFullYear() !== new Date(Date.now()).getFullYear();
  const out = how === 'date_full' ? d.toLocaleDateString(undefined, { day: 'numeric', month: 'short', ...(year && { year: 'numeric' }) })
    : how === 'date_month' ? d.toLocaleDateString(undefined, { month: 'long', year: 'numeric' })
      : how === 'date_quarter' ? `Q${Math.floor(d.getMonth() / 3) + 1} ${d.getFullYear()}` : String(d.getFullYear());
  const short = how === 'date_full' ? d.toLocaleDateString(undefined, { day: 'numeric', month: 'short' }) : how === 'date_month' ? d.toLocaleDateString(undefined, { month: 'short' }) : out;
  return { out, at, short };
}

async function askTrends(): Promise<string> {
  const where = await home();
  const want = { include_assets: true, include_tag_count: 10, include_release: true };
  const [most, next] = await Promise.allSettled([
    askSteam('ISteamChartsService/GetMostPlayedGames', { context: place(where), data_request: want }),
    // Steam's own order of what's popular among the games to come.
    askSteam('IStoreQueryService/Query', { query: { start: 0, count: 50, sort: 12, filters: { coming_soon_only: true, type_filters: { include_games: true } } }, context: place(where), data_request: want }),
  ]);
  const trend = (i: any, rank: number, when: Pick<Trend, 'out' | 'at' | 'short'> = { out: '', at: null }): Trend => ({ appid: i.appid, name: i.name.trim(), art: artPath(i.assets), tags: i.tagids ?? [], rank, ...when });
  const playing = most.status === 'fulfilled' ? (most.value.ranks ?? []).filter((r: any) => fit(r?.item) && r.rank > 0).sort((a: any, b: any) => a.rank - b.rank).map((r: any) => trend(r.item, r.rank)) : [];
  const coming = next.status === 'fulfilled' ? (next.value.store_items ?? []).filter(fit).map((i: any) => trend(i, 0, comesOut(i.release))) : [];
  if (!playing.length && !coming.length) throw new Error(most.status === 'rejected' ? String(most.reason?.message ?? most.reason) : 'nothing told');
  const old = trends.get()?.value;
  trends.set({ playing: playing.length ? playing : old?.playing ?? [], coming: coming.length ? coming : old?.coming ?? [] });
  return `${playing.length} played, ${coming.length} to come`;
}

/** The same popular games for everyone, a page at a time; which of them fit is worked out here, so Steam isn't told what we look for. */
async function eachPopular(data_request: object, see: (item: any) => void): Promise<void> {
  const where = await home();
  for (let page = 0; page < POPULAR_PAGES; page++) {
    if (over()) throw new Error('stopped: a game runs');
    const answer = await askSteam('IStoreQueryService/Query', { query: { start: page * POPULAR_PAGE, count: POPULAR_PAGE, sort: 11, filters: { released_only: true, type_filters: { include_games: true } } },
      context: place(where), data_request });
    (answer.store_items ?? []).forEach(see);
  }
}
async function askPopular(): Promise<string> {
  const found = new Map<number, Like>();
  await eachPopular({ include_assets: true, include_tag_count: 12, include_reviews: true }, (i) => {
    const r = i?.reviews?.summary_filtered;
    if (fit(i) && r?.review_count >= 200 && r.percent_positive >= 75) found.set(i.appid, { appid: i.appid, name: i.name.trim(), art: artPath(i.assets), tags: i.tagids ?? [], good: r.percent_positive });
  });
  if (!found.size) throw new Error('nothing told');
  popular.set([...found.values()]);
  return `${found.size} games`;
}
/** The names and tags hardly change, the prices do. */
async function askPrices(): Promise<string> {
  const found: Record<string, Price> = {};
  let told = 0;
  await eachPopular({}, (i) => { told++; const p = priceOf(i); if (p) found[i.appid] = p; });
  if (!told) throw new Error('no prices told');
  prices.set(found);
  return `${Object.keys(found).length} on sale`;
}

let stopped = true;
let isOn = () => false;
let busy: Promise<void> | null = null;
const waits = { sales: 0, trends: 0, popular: 0, prices: 0, calendar: 0, art: 0 };
/** The player's country: a price in another currency would be wrong. */
async function home(): Promise<string> { const where = await country(); if (!where) throw new Error('no country'); return where; }
const over = () => stopped || gameRunning.get();

/** Asks for what's old, unless it's no time for it. */
export function look(): Promise<void> {
  busy ??= (async () => {
    if (over() || !isOn() || !network.get().online) return;
    const id = steamID();
    const jobs = [
      ['calendar', calendarIsOld, askCalendar],
      ['art', () => saleArtIsOld(), askSaleArt],
      ['sales', () => !!id && sales(id)!.isOld(SALES_OLD), () => askSales(id)],
      ['trends', () => trends.isOld(TRENDS_OLD), askTrends],
      ['popular', () => popular.isOld(POPULAR_OLD), askPopular],
      ['prices', () => prices.isOld(SALES_OLD), askPrices],
    ] as const;
    if (!id) last.sales = 'no account number';
    for (const [name, old, ask] of jobs) {
      if (over() || Date.now() < waits[name] || !old()) continue;
      waits[name] = Date.now() + AGAIN;
      try {
        last[name] = await ask();
      } catch (e: any) { last[name] = `failed: ${e?.message ?? e}`; }
      arrived.set(arrived.get() + 1);
    }
    if (!over()) await keepArt(pictures(), over).catch(() => {});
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
