import { logosSize } from './details';
import { ask } from './web';

/**
 * #432: posters from Steam's store, for games Steam has no picture of on this device. Kept so they show at once and offline. A picture that
 * changes gets another address, so what's kept never is an old one. Together with the logos at most about 100 MB, the oldest go first.
 */
const STORE = 'game-atlas-art';
const INDEX = 'game-atlas.art';
export const MOST_BYTES = 100e6;
const UNUSED = 14 * 86_400_000;
const HOSTS = ['https://shared.akamai.steamstatic.com/store_item_assets/', 'https://shared.fastly.steamstatic.com/store_item_assets/'];
/** #437: the pictures of Steam's own announcements: `images/…`. */
const CLAN_HOSTS = ['https://clan.akamai.steamstatic.com/', 'https://clan.fastly.steamstatic.com/'];
const hostsOf = (path: string) => (path.startsWith('images/') ? CLAN_HOSTS : HOSTS);

type Index = Record<string, { size: number; at: number }>;
const here = new Map<string, string>();
let index: Index | null = null;
function all(): Index {
  if (!index) {
    index = {};
    try {
      for (const [url, k] of Object.entries<any>(JSON.parse(localStorage.getItem(INDEX) ?? '{}') ?? {})) if (k?.size > 0 && typeof k.at === 'number') index[url] = { size: k.size, at: k.at };
    } catch { /* damaged: fetched again */ }
  }
  return index;
}
const save = () => { try { localStorage.setItem(INDEX, JSON.stringify(all())); } catch { /* right for this session */ } };

/** Where a picture is, as Steam's store tells it: `steam/apps/620/${FILENAME}?t=1`. The first of these kinds it has; a poster, unless told otherwise. */
export const artPath = (assets: any, ...kinds: string[]): string => {
  const file = (kinds.length ? kinds : ['library_capsule']).map((k) => assets?.[k]).find(Boolean);
  return typeof assets?.asset_url_format === 'string' && file ? assets.asset_url_format.replace('${FILENAME}', file) : '';
};
/** Addresses to try: the kept one, then Steam's. */
export const artOf = (path: string): string[] => (path ? [...(here.has(path) ? [here.get(path)!] : []), ...hostsOf(path).map((h) => h + path)] : []);

const hold = (path: string, blob: Blob) => { if (!here.has(path)) here.set(path, URL.createObjectURL(blob)); };
const key = (path: string) => `https://steamloopback.host/game-atlas/art/${encodeURIComponent(path)}`;

/** What these lists need, from what's kept, so it's in memory before a page asks. */
export async function readArt(paths: string[]): Promise<void> {
  if (typeof caches === 'undefined') return;
  try {
    const cache = await caches.open(STORE);
    for (const p of paths) {
      if (here.has(p) || !all()[p]) continue;
      const blob = await (await cache.match(new Request(key(p))))?.blob();
      if (blob?.size) hold(p, blob); else delete all()[p];
    }
  } catch { /* from Steam, then */ }
}

/** Fetches what isn't kept yet, and drops what's no longer needed. */
export async function keepArt(paths: string[], over: () => boolean): Promise<void> {
  await readArt(paths);
  if (typeof caches === 'undefined') return;
  const cache = await caches.open(STORE);
  for (const p of paths) {
    if (over()) return;
    if (all()[p]) { all()[p].at = Date.now(); continue; }
    for (const host of hostsOf(p)) {
      try {
        const blob = await ask(host + p, async (r) => (r.ok && !/^(text|application)\//.test(r.headers.get('content-type') ?? '') ? r.blob() : null));
        if (!blob?.size) continue;
        await cache.put(new Request(key(p)), new Response(blob));
        all()[p] = { size: blob.size, at: Date.now() };
        hold(p, blob);
        break;
      } catch { /* the next address */ }
    }
  }
  let size = logosSize() + Object.values(all()).reduce((n, k) => n + k.size, 0);
  for (const [p, k] of Object.entries(all()).sort(([, a], [, b]) => a.at - b.at)) {
    if (size <= MOST_BYTES && Date.now() - k.at < UNUSED) continue;
    size -= k.size;
    delete all()[p];
    const url = here.get(p);
    here.delete(p);
    if (url) URL.revokeObjectURL(url);
    try { await cache.delete(new Request(key(p))); } catch { /* next time */ }
  }
  save();
}
export const artReport = (): string => `${Object.keys(all()).length} pictures, ${((logosSize() + Object.values(all()).reduce((n, k) => n + k.size, 0)) / 1e6).toFixed(1)} MB`;
/** The plugin is being removed: what's kept stays, what's in memory goes. */
export function dropArt(): void { here.forEach((u) => URL.revokeObjectURL(u)); here.clear(); }
