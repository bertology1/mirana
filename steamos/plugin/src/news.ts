import { plain } from './games';
import { KeptByGame } from './kept';
import { gameRunning, network } from './steam';
import { ask } from './web';

/**
 * #419: a game's latest update, from Steam's own public news. Only the game's number is sent, nothing about the player. Kept on the
 * device (#432): what's kept shows at once, and is asked again in the background when it's old, for the next time.
 */
export interface News { title: string; at: number }
const OLD = 6 * 3_600_000;
const TIMEOUT = 10_000;
const kept = new KeptByGame<News | null>('game-atlas.news', (v) => v === null || (typeof v?.title === 'string' && typeof v.at === 'number'));
let last = 'not asked';
/** For a bug report. */
export const newsReport = (): string => last;

const address = (appid: number) =>
  `https://api.steampowered.com/ISteamNews/GetNewsForApp/v2/?appid=${appid}&count=50&maxlength=1&feeds=steam_community_announcements&format=json`;

// Makers mark their patch notes; those who don't mostly say it in the title. Sales, events and contests are no updates.
const UPDATE = /\b(updates?|updated|patch(es|ed)?|patch ?notes|hot ?fix(es)?|bug ?fix(es)?|change ?log|release notes|version|build)\b|\bv?\d+\.\d+(\.\d+)*\b/i;
const TALK = /\b(dev\w*|status|community|merch\w*|production|progress) updates?\b|\bdev (dive|diary|log)|\broad ?map\b/i;
const isUpdate = (n: any): boolean => (Array.isArray(n?.tags) && n.tags.includes('patchnotes')) || (UPDATE.test(n?.title ?? '') && !TALK.test(n.title));

/** The newest that's about an update. Null when there's none. */
export function latestUpdate(answer: any): News | null {
  const items = answer?.appnews?.newsitems;
  if (!Array.isArray(items)) throw new Error('not a list of news');
  const n = items.filter((i) => typeof i?.title === 'string' && i.date > 0 && isUpdate(i)).sort((a, b) => b.date - a.date)[0];
  return n ? { title: plain(n.title), at: n.date * 1000 } : null;
}

export const keptNews = (appid: number): News | null => kept.get(appid)?.value ?? null;

async function askNews(appid: number): Promise<News | null> {
  try {
    const answer = await ask(address(appid), async (r) => {
      if (r.status === 403) return { appnews: { newsitems: [] } }; // Steam has no news of this game
      if (!r.ok) throw new Error(`Steam answered ${r.status}`);
      return r.json();
    }, TIMEOUT);
    const news = latestUpdate(answer);
    kept.set(appid, news);
    last = `${appid} ${answer.appnews.newsitems.length} told, ${news ? 'one shown' : 'none an update'}`;
    return news;
  } catch (e: any) {
    last = `${appid} failed: ${e?.message ?? e}`;
    return keptNews(appid);
  }
}

export async function gameNews(appid: number): Promise<News | null> {
  const before = kept.get(appid);
  const old = !before || Date.now() - before.at >= OLD;
  if (!old || !network.get().online || gameRunning.get()) return before?.value ?? null;
  const asked = askNews(appid);
  return before ? before.value : asked;
}
