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
 * the number of their account, prices for their country, Steam's charts and what's popular. Taste is worked out here and never sent.
 * Kept on the device (#432): asked again only when it's old, in the background, and never while a game runs.
 */
export interface Price { off: number; price: string; was: string; /** Seconds; null when Steam doesn't tell. */ ends: number | null }
export interface Sale extends Price { appid: number; name: string; art: string }
/** #434, #441: a game on one of Steam's charts. */
export interface Ranked {
  appid: number; name: string; /** Landscape. */ art: string; tags: number[];
  /** How many places it went up since a week ago, or down; null for one that wasn't on it. */ moved: number | null;
  /** The most at once in the last day; only for what's played. */ players?: number;
  /** What it costs, "Free", or empty when Steam doesn't tell. */ price: string; /** While it's on sale. */ sale: Price | null;
}
export const CHARTS = ['trending', 'playing', 'sellers'] as const;
export type Chart = (typeof CHARTS)[number];
export type Charts = Record<Chart, Ranked[]>;

/** One of the popular games to choose suggestions from; `good`: how many in a hundred reviews are good. */
export interface Like { appid: number; name: string; art: string; tags: number[]; good: number; /** The game of the player it's most like. */ like?: string }

const HOUR = 3_600_000;
const SALES_OLD = 6 * HOUR;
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
export const MOST_RANKED = 7;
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
const isChart = (v: any) => list((r) => Array.isArray(r.tags) && (r.moved === null || typeof r.moved === 'number') && typeof r.price === 'string' && (r.sale === null || isPrice(r.sale)))(v) && v.length > 0;
/** What's played most, and what of that climbs fastest: from the same answer. */
const played = new Kept<Pick<Charts, 'trending' | 'playing'>>('game-atlas.played', (v) => isChart(v?.playing) && Array.isArray(v?.trending) && (!v.trending.length || isChart(v.trending)));
const sellers = new Kept<Ranked[]>('game-atlas.sellers', isChart);

const popular = new Kept<Like[]>('game-atlas.popular', list((l) => Array.isArray(l.tags) && typeof l.good === 'number'));

/** What the popular games that are on sale cost, by number. */
const prices = new Kept<Record<string, Price>>('game-atlas.prices', (v) => !!v && typeof v === 'object' && !Array.isArray(v) && Object.values(v).every(isPrice));

/** Changes when Steam has been asked something. */
export const arrived = new Live(0);
/** False: Steam shares no wishlist of this account: it's private, or there's nothing on it. Null: not asked yet. */
export const wishlistShared = new Live<boolean | null>(null);
const last = { sales: 'not asked', played: 'not asked', sellers: 'not asked', popular: 'not asked', prices: 'not asked', calendar: 'not asked', art: 'not asked' };
/** For a bug report. */
export const shopReport = (): string => `wishlist ${last.sales}; most played ${last.played}; top sellers ${last.sellers}; popular ${last.popular}; prices ${last.prices}; sale art ${last.art}; calendar ${last.calendar}`;

const hour = () => Date.now() / 1000;
/** Those still on sale; one that ended is gone, also offline. */
export function salesNow(): Sale[] {
  const kept = sales()?.get();
  if (!kept) return [];
  return kept.value.filter((s) => stillOn(s, kept.at));
}
const stillOn = (s: Price, asked: number) => (s.ends !== null ? s.ends > hour() : Date.now() - asked < UNSURE);
/** #434: Steam's charts as they were asked last; each can be empty on its own. */
export function chartsNow(): Charts {
  const of = (all: Ranked[] | undefined, at = 0) => (all ?? []).map((r) => (r.sale && !stillOn(r.sale, at) ? { ...r, price: r.sale.was || r.price, sale: null } : r));
  const p = played.get();
  const s = sellers.get();
  return { trending: of(p?.value.trending, p?.at), playing: of(p?.value.playing, p?.at), sellers: of(s?.value, s?.at) };
}
/** #438: what one of the popular games costs, while it's on sale. */
export function priceNow(appid: number): Price | undefined {
  const kept = prices.get();
  const p = kept?.value[appid];
  return p && stillOn(p, kept!.at) ? p : undefined;
}

const notThese = (p: Played) => new Set([...p.games.map((g) => g.appid), ...p.hidden.map((h) => h.appid)]);
/** #438: well reviewed games like the one played most lately and the one played most of all, which are named. */
export function likesFor(p: Played): Like[] {
  const kept = popular.get()?.value;
  const basis = qualifying(p);
  if (!kept || basis.length < MIN_QUALIFYING) return [];
  const top = (of: (g: SteamGame) => number | undefined, not?: SteamGame) => basis.filter((g) => g !== not && g.store_tag?.length).sort((a, b) => (of(b) ?? 0) - (of(a) ?? 0))[0];
  const lately = top((g) => (g.minutes_playtime_last_two_weeks ?? 0) * 1e10 + (g.rt_last_time_played ?? 0));
  const because = [lately, top((g) => g.minutes_playtime_forever, lately)].filter(Boolean);
  const likes = taste({ ...p, games: because }, Date.now());
  const not = notThese(p);
  const both = (l: Like, g: SteamGame) => l.tags.filter((t) => g.store_tag!.includes(t)).length;
  const shared = (l: Like) => l.tags.filter((t) => because.some((g) => g.store_tag!.includes(t))).length;
  return kept.filter((l) => !not.has(l.appid) && shared(l) >= 3).map((l) => ({ l, score: likes(l.tags) + (l.good - 80) / 50 }))
    .filter((x) => x.score > 1).sort((a, b) => b.score - a.score).slice(0, MOST_LIKES)
    .map(({ l }) => ({ ...l, like: because.reduce((best, g) => (both(l, g) > both(l, best) ? g : best)).display_name }));
}

/** Why there's nothing from the wishlist: a title, and what to do about it. */
export function wishlistSays(): [string, string] {
  if (wishlistShared.get() === false) return ['Steam shares no wishlist for your account', "It's private, for friends only, or empty. To share it: your Steam profile › Edit Profile › Privacy Settings › Game details to Public."];
  if (sales() && !sales()!.isOld(SALES_OLD)) return ['Nothing on your wishlist is on sale right now', 'Game Atlas looks again every 6 hours.'];
  if (!network.get().online) return ['Your device is offline', 'What’s on sale from your wishlist shows here once it’s online.'];
  if (last.sales.startsWith('failed')) return ["Steam didn't answer", 'Game Atlas tries again in half an hour.'];
  return ['Looking at your wishlist…', 'This can take up to a minute.'];
}
/** Why there's nothing from the store in one of these places. */
export const storeSays = (what: Chart | 'likes'): string => {
  const [asked, told] = what === 'likes' ? [last.popular, popular.get()] : what === 'sellers' ? [last.sellers, sellers.get()] : [last.played, played.get()];
  if (told) return what === 'likes' ? 'Nothing popular is like the games you play right now.' : 'Nothing climbs right now.';
  if (!network.get().online) return 'Your device is offline. This shows once it’s online.';
  return asked.startsWith('failed') ? "Steam didn't answer. Game Atlas tries again in half an hour." : 'Asking Steam… This can take up to a minute.';
};
const mine = (): Played => ({ ...loadPlayed(), canPlay, hidden: settings.get().hidden });
const pictures = (): string[] => {
  let picked: { art: string }[] = [];
  try { picked = likesFor(mine()); } catch { /* Steam is still loading its list */ }
  const banner = artOfSale(bigSale()?.sale ?? null);
  const events = [banner?.wide, banner?.plain, ...comingUp().map((s) => artOfSale(s)?.plain)];
  return [...events, ...[...salesNow(), ...CHARTS.flatMap((c) => chartsNow()[c]), ...picked].map((x) => x.art)].filter((p): p is string => !!p);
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

/** The first on a chart has a wide card, for art without a title in it. */
const ranked = (r: any, first: boolean): Ranked => {
  const sale = priceOf(r.item);
  return { appid: r.item.appid, name: r.item.name.trim(), art: artPath(r.item.assets, ...(first ? ['library_hero', 'header'] : ['header', 'main_capsule'])), tags: r.item.tagids ?? [],
    moved: r.last_week_rank > 0 ? r.last_week_rank - r.rank : null, ...(r.peak_in_game > 0 && { players: r.peak_in_game }),
    price: r.item.is_free ? 'Free' : r.item.best_purchase_option?.formatted_final_price ?? '', sale };
};
/** Only games: Steam's charts have its own hardware and tools too. */
async function askChart(method: string, more: object = {}): Promise<any[]> {
  const { ranks } = await askSteam(method, { context: place(await home()), data_request: { include_assets: true, include_tag_count: 12 }, ...more });
  const all = (Array.isArray(ranks) ? ranks : []).filter((r: any) => r?.rank > 0 && fit(r.item)).sort((a: any, b: any) => a.rank - b.rank);
  if (!all.length) throw new Error('nothing told');
  return all;
}
const top = (all: any[]) => all.slice(0, MOST_RANKED).map((r, i) => ranked(r, !i));
/** #441: Steam has no list of what's rising. It's what climbed most since a week ago among the 100 played most; from 40 to 20 counts as much as from 4 to 2. */
async function askPlayed(): Promise<string> {
  const all = await askChart('ISteamChartsService/GetMostPlayedGames');
  const before = (r: any) => (r.last_week_rank > 0 ? r.last_week_rank : 101);
  const rising = all.filter((r) => before(r) > r.rank).sort((a, b) => before(b) / b.rank - before(a) / a.rank);
  played.set({ trending: top(rising), playing: top(all) });
  return `${all.length} games, ${rising.length} rising`;
}
async function askSellers(): Promise<string> {
  const all = await askChart('IStoreTopSellersService/GetWeeklyTopSellers', { page_count: 30 });
  sellers.set(top(all));
  return `${all.length} games`;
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
const waits = { sales: 0, played: 0, sellers: 0, popular: 0, prices: 0, calendar: 0, art: 0 };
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
      ['played', () => played.isOld(SALES_OLD), askPlayed],
      ['sellers', () => sellers.isOld(SALES_OLD), askSellers],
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
  try { localStorage.removeItem('game-atlas.trends'); } catch { /* it's only what 1.0.38 kept */ }
  void readArt(pictures());
  const first = setTimeout(() => void look(), FIRST);
  const often = setInterval(() => void look(), LOOK);
  const soon = () => { if (!gameRunning.get() && network.get().online) setTimeout(() => void look(), 5000); };
  const unfollow = [gameRunning.subscribe(soon), network.subscribe(soon)];
  return () => { stopped = true; clearTimeout(first); clearInterval(often); unfollow.forEach((f) => f()); dropArt(); };
}
