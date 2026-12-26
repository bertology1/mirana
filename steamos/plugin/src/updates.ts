import { fetchNoCors } from '@decky/api';
import type { Store } from './health';

/** #392: finds newer builds on GitHub and hands the chosen one to Decky, which asks, downloads, checks and installs it. */
const REPO = 'bertology1/mirana';
const ZIP = 'GameAtlas-SteamOS.zip';
const DAY = 86_400_000;
const HOUR = 3_600_000;

export interface Release { tag_name?: string; name?: string; draft?: boolean; assets?: { name?: string; browser_download_url?: string; digest?: string }[] }
export interface Update { version: string; url: string; sha256: string }

export function newer(a: string, b: string): boolean {
  const [x, y] = [a, b].map((v) => v.split('.').map(Number));
  for (let i = 0; i < 3; i++) if ((x[i] || 0) !== (y[i] || 0)) return (x[i] || 0) > (y[i] || 0);
  return false;
}

function toUpdate(r: Release | null | undefined): Update | null {
  // A release has its version in the tag, steamos-v1.2.3. Anything else there, such as a test build, is left alone.
  const version = r?.tag_name?.match(/^steamos-v(\d+\.\d+\.\d+)$/)?.[1];
  const zip = r?.assets?.find((a) => a.name === ZIP);
  if (!version || r?.draft || !zip?.browser_download_url?.startsWith(`https://github.com/${REPO}/releases/download/`)) return null;
  return { version, url: zip.browser_download_url, sha256: zip.digest?.match(/^sha256:([0-9a-f]{64})$/)?.[1] ?? '' };
}

/** The newest release that's higher than the installed one. */
export function newest(installed: string, all: Release[]): Update | null {
  return all.map(toUpdate)
    .filter((u): u is Update => !!u && newer(u.version, installed))
    .reduce<Update | null>((best, u) => (!best || newer(u.version, best.version) ? u : best), null);
}

/** What the builds are, written next to the beta by the workflow: a file, without the API's limit of 60 requests an hour per connection. */
export const LIST = `https://github.com/${REPO}/releases/download/steamos-beta/updates.json`;
const TIMEOUT = 15_000;

class Refused extends Error { constructor(readonly status: number) { super(`GitHub answered ${status}`); } }

function inTime<T>(work: Promise<T>): Promise<T> {
  let timer: ReturnType<typeof setTimeout>;
  return Promise.race([work, new Promise<never>((_, no) => { timer = setTimeout(() => no(new Error('no answer in time')), TIMEOUT); })])
    .finally(() => clearTimeout(timer));
}
async function read(answer: Promise<Response>): Promise<any> {
  const r = await answer;
  if (!r.ok) throw new Refused(r.status);
  return r.json();
}
const list = (r: any): Release[] => { if (!Array.isArray(r)) throw new Error('not a list'); return r; };

/** Through Decky, the way it downloads plugins: github.com doesn't answer web pages directly. */
const fromFile = async () => list(await inTime(read((async () => fetchNoCors(LIST))())));

async function fromApi(): Promise<Release[]> {
  const url = `https://api.github.com/repos/${REPO}/releases?per_page=100`;
  return list(await inTime(read(fetch(url).catch(() => fetchNoCors(url)))));
}

export type State = { step: 'idle' | 'checking' | 'current' | 'found' | 'failed' | 'asked'; update?: Update; note?: string };

export class Updates {
  private now: State = { step: 'idle' };
  private listeners = new Set<() => void>();
  private tried = 0;
  /** For a bug report: how the last check went. */
  report = 'not yet';
  constructor(private installed: string, private lastCheck: Store, private busy: () => boolean) {}

  get = (): State => this.now;
  subscribe = (l: () => void): (() => void) => { this.listeners.add(l); return () => { this.listeners.delete(l); }; };
  private set(s: State): void { this.now = s; this.listeners.forEach((l) => l()); }

  /** By itself: at most once a day, an hour after one that failed, and never while a game runs. */
  async daily(): Promise<void> {
    const last = Number(this.lastCheck.read()) || 0;
    if (this.busy() || Math.abs(Date.now() - last) < DAY || Date.now() - this.tried < HOUR) return;
    await this.check();
  }

  async check(): Promise<void> {
    if (this.now.step === 'checking') return;
    this.set({ step: 'checking' });
    try {
      this.tried = Date.now();
      const all = await this.releases();
      try { this.lastCheck.write(String(Date.now())); } catch { /* it checks again sooner */ }
      const update = newest(this.installed, all);
      this.set(update ? { step: 'found', update } : { step: 'current' });
    } catch (e) {
      console.error('[Game Atlas] update check', e);
      const status = e instanceof Refused ? e.status : 0;
      const why = status === 403 || status === 429 ? 'GitHub had too many requests from your network. Try again in an hour'
        : status ? `GitHub answered with an error (${status}). Try again later` : "Couldn't reach GitHub. Check the connection";
      this.set({ step: 'failed', note: `${why}.` });
    }
  }

  private async releases(): Promise<Release[]> {
    const said = (e: any) => String(e?.message ?? e).slice(0, 80);
    let file = '';
    try { const all = await fromFile(); this.report = 'file ok'; return all; } catch (e) { file = said(e); }
    try { const all = await fromApi(); this.report = `file: ${file}; API ok`; return all; } catch (e) {
      this.report = `file: ${file}; API: ${said(e)}`;
      throw e;
    }
  }

  /** The player chose it. Decky shows its own question, and keeps this version if the download or its check fails. */
  async install(): Promise<void> {
    const { update } = this.now;
    if (!update) return;
    this.set({ step: 'asked', update, note: 'Decky asks you to confirm.' });
    try {
      const decky = (window as any).DeckyBackend;
      if (!decky?.call) throw new Error('no DeckyBackend');
      await decky.call('utilities/install_plugin', update.url, 'Game Atlas', update.version, update.sha256, 2); // 2: an update
    } catch (e) {
      console.error('[Game Atlas] update', e);
      this.set({ step: 'found', update, note: `This version of Decky can't be asked from here. In Decky's settings, under Developer, choose Install Plugin from URL: ${update.url}` });
    }
  }
}
