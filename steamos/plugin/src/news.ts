import { fetchNoCors } from '@decky/api';
import { plain } from './games';
import { network } from './steam';

/**
 * #419: a game's latest update, from Steam's own public news. Only the game's number is sent, nothing about the player. Kept for an hour while
 * Steam runs; what couldn't be asked is asked again the next time.
 */
export interface News { title: string; text: string; at: number }
const OLD = 3_600_000;
const TIMEOUT = 10_000;
const kept = new Map<number, { news: News | null; at: number }>();
let last = 'not asked';
/** For a bug report. */
export const newsReport = (): string => last;

const address = (appid: number) =>
  `https://api.steampowered.com/ISteamNews/GetNewsForApp/v2/?appid=${appid}&count=50&maxlength=400&feeds=steam_community_announcements&format=json`;

// Makers mark their patch notes; those who don't mostly say it in the title. Sales, events and contests are no updates.
const UPDATE = /\b(updates?|updated|patch(es|ed)?|patch ?notes|hot ?fix(es)?|bug ?fix(es)?|change ?log|release notes|version|build)\b|\bv?\d+\.\d+(\.\d+)*\b/i;
const TALK = /\b(dev\w*|status|community|merch\w*|production|progress) updates?\b|\bdev (dive|diary|log)|\broad ?map\b/i;
const isUpdate = (n: any): boolean => (Array.isArray(n?.tags) && n.tags.includes('patchnotes')) || (UPDATE.test(n?.title ?? '') && !TALK.test(n.title));

/** The start of a post as Steam cuts it: pictures come as a place in Steam's storage, links in full, and lines run into each other. */
const tidy = (text: unknown): string => plain(String(text ?? '').replace(/\{STEAM_CLAN[^}]*\}\S*|https?:\/\/\S+|\\/g, ' '))
  .replace(/([a-z)][.!?:])(?=[A-Z-])/g, '$1 ').replace(/^[\s·•*–-]+/, '');

/** The newest that's about an update. Null when there's none. */
export function latestUpdate(answer: any): News | null {
  const items = answer?.appnews?.newsitems;
  if (!Array.isArray(items)) throw new Error('not a list of news');
  const n = items.filter((i) => typeof i?.title === 'string' && i.date > 0 && isUpdate(i)).sort((a, b) => b.date - a.date)[0];
  return n ? { title: plain(n.title), text: tidy(n.contents), at: n.date * 1000 } : null;
}

export const keptNews = (appid: number): News | null => kept.get(appid)?.news ?? null;

export async function gameNews(appid: number): Promise<News | null> {
  const before = kept.get(appid);
  if ((before && Date.now() - before.at < OLD) || !network.get().online) return before?.news ?? null;
  let timer: ReturnType<typeof setTimeout> | undefined;
  try {
    const answer = await Promise.race([
      (async () => { const r = await fetchNoCors(address(appid)); if (r.status === 403) return { appnews: { newsitems: [] } }; // Steam has no news of this game
        if (!r.ok) throw new Error(`Steam answered ${r.status}`); return r.json(); })(),
      new Promise<never>((_, no) => { timer = setTimeout(() => no(new Error('no answer in time')), TIMEOUT); }),
    ]);
    const news = latestUpdate(answer);
    kept.set(appid, { news, at: Date.now() });
    last = `${appid} ${answer.appnews.newsitems.length} told, ${news ? 'one shown' : 'none an update'}`;
    return news;
  } catch (e: any) {
    last = `${appid} failed: ${e?.message ?? e}`;
    return before?.news ?? null;
  } finally { clearTimeout(timer); }
}
