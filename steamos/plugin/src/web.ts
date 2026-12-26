import { fetchNoCors } from '@decky/api';

const TIMEOUT = 15_000;
/** Asks through Decky, as Steam's own pages may not ask other places. An error when there's no answer in time. */
export async function ask<T>(url: string, read: (r: Response) => Promise<T>, timeout = TIMEOUT): Promise<T> {
  let timer: ReturnType<typeof setTimeout> | undefined;
  try {
    return await Promise.race([
      (async () => read(await fetchNoCors(url)))(),
      new Promise<never>((_, no) => { timer = setTimeout(() => no(new Error('no answer in time')), timeout); }),
    ]);
  } finally { clearTimeout(timer); }
}

/** Steam's own open web API: no key, and nothing that signs the player in. */
export const askSteam = (service: string, input: object): Promise<any> =>
  ask(`https://api.steampowered.com/${service}/v1/?input_json=${encodeURIComponent(JSON.stringify(input))}`, async (r) => {
    if (!r.ok) throw new Error(`Steam answered ${r.status}`);
    const answer = (await r.json())?.response;
    if (!answer || typeof answer !== 'object') throw new Error('not an answer');
    return answer;
  });
