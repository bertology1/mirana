// #356: IGDB queries and the compact answer the app reads. Pure functions: no network, no secrets.

/** IGDB's platform id for PC (Microsoft Windows). */
export const PC = 6;
/** IGDB's external game source id for Steam. */
export const STEAM_SOURCE = 1;

export const GAME_FIELDS =
  'fields name,summary,genres.name,first_release_date,total_rating,cover.image_id,screenshots.image_id,' +
  'involved_companies.developer,involved_companies.company.name';

/** Apicalypse strings are double-quoted; a quote or backslash in a name must not end the string. */
export function quote(text) {
  return '"' + String(text).replace(/\\/g, '\\\\').replace(/"/g, '\\"') + '"';
}

/** The body for one game by IGDB id. */
export function byIdQuery(id) {
  return `${GAME_FIELDS}; where id = ${Number(id)};`;
}

/** The body (for /external_games) that finds the IGDB game for a Steam app id. */
export function bySteamQuery(appId) {
  return `fields game; where external_game_source = ${STEAM_SOURCE} & uid = ${quote(String(Number(appId)))}; limit 1;`;
}

/** The body that searches PC games by name. */
export function byNameQuery(name) {
  return `search ${quote(name)}; ${GAME_FIELDS}; where platforms = (${PC}); limit 5;`;
}

/** Lower case, letters and digits only, "&" as "and": "Hades II" and "hades ii" match, "Assassin's" and "Assassins" too. */
export function normalise(name) {
  return String(name ?? '')
    .toLowerCase()
    .replace(/&/g, ' and ')
    .replace(/[™®©]/g, '')
    .replace(/[^\p{L}\p{N}]+/gu, '');
}

/** Of IGDB's search results, the one whose name is the same as the one asked for; null when none is. */
export function pickByName(results, name) {
  const want = normalise(name);
  if (!want || !Array.isArray(results)) return null;
  return results.find(r => normalise(r?.name) === want) ?? null;
}

/** The compact answer: what the app needs and nothing else. */
export function compact(game) {
  if (!game || typeof game !== 'object') return null;
  const developer = (game.involved_companies ?? []).find(c => c?.developer)?.company?.name ?? null;
  const released = typeof game.first_release_date === 'number'
    ? new Date(game.first_release_date * 1000).toISOString().slice(0, 10)
    : null;
  return {
    igdbId: game.id ?? null,
    title: game.name ?? null,
    synopsis: typeof game.summary === 'string' && game.summary.trim() ? game.summary.trim() : null,
    genres: (game.genres ?? []).map(g => g?.name).filter(Boolean),
    released,
    developer,
    rating: typeof game.total_rating === 'number' ? Math.round(game.total_rating) : null,
    cover: game.cover?.image_id ?? null,
    screenshots: (game.screenshots ?? []).map(s => s?.image_id).filter(Boolean).slice(0, 6),
    source: 'IGDB',
  };
}

/** What a request asks for, from its query string or one batch item; null when it asks for nothing usable. */
export function parseKey(params) {
  const get = k => (typeof params.get === 'function' ? params.get(k) : params[k]);
  const igdbId = get('igdbId');
  const steamAppId = get('steamAppId');
  const name = get('name');
  if (igdbId != null && /^\d{1,10}$/.test(String(igdbId))) return { kind: 'igdb', value: String(Number(igdbId)) };
  if (steamAppId != null && /^\d{1,10}$/.test(String(steamAppId))) return { kind: 'steam', value: String(Number(steamAppId)) };
  if (typeof name === 'string' && name.trim() && name.length <= 200) {
    const n = normalise(name);
    if (n) return { kind: 'name', value: n, name: name.trim() };
  }
  return null;
}

/** The cache key for a request: "igdb:1942", "steam:620", "name:hadesii". */
export function cacheKey(key) {
  return `${key.kind}:${key.value}`;
}
