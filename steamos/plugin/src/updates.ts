import { fetchNoCors } from '@decky/api';
import type { Store } from './health';

/** #392: finds newer builds on GitHub and hands the chosen one to Decky, which asks, downloads, checks and installs it. */
const REPO = 'bertology1/mirana';
const ZIP = 'GameAtlas-SteamOS.zip';
export const BETA_LINK = `https://github.com/${REPO}/releases/download/steamos-beta/${ZIP}`;
const DAY = 86_400_000;

export interface Release { tag_name?: string; name?: string; draft?: boolean; assets?: { name?: string; browser_download_url?: string; digest?: string }[] }
export interface Update { version: string; url: string; sha256: string; beta: boolean }

export function newer(a: string, b: string): boolean {
  const [x, y] = [a, b].map((v) => v.split('.').map(Number));
  for (let i = 0; i < 3; i++) if ((x[i] || 0) !== (y[i] || 0)) return (x[i] || 0) > (y[i] || 0);
  return false;
}

function toUpdate(r: Release | null | undefined, beta: boolean): Update | null {
  // The beta's tag never changes, so its version is in the title; a stable release has it in the tag, steamos-v1.2.3.
  const version = (beta ? r?.name : r?.tag_name?.match(/^steamos-v(.*)$/)?.[1])?.match(/\d+\.\d+\.\d+/)?.[0];
  const zip = r?.assets?.find((a) => a.name === ZIP);
  if (!version || r?.draft || !zip?.browser_download_url?.startsWith(`https://github.com/${REPO}/releases/download/`)) return null;
  return { version, url: zip.browser_download_url, sha256: zip.digest?.match(/^sha256:([0-9a-f]{64})$/)?.[1] ?? '', beta };
}

/** The newest build for this player that's higher than the installed one; betas only when they follow them. */
export function newest(installed: string, beta: Release | null, others: Release[]): Update | null {
  return [toUpdate(beta, true), ...others.map((r) => toUpdate(r, false))]
    .filter((u): u is Update => !!u && newer(u.version, installed))
    .reduce<Update | null>((best, u) => (!best || newer(u.version, best.version) ? u : best), null);
}

async function get(path: string): Promise<any> {
  const url = `https://api.github.com/repos/${REPO}/${path}`;
  const r = await fetch(url).catch(() => fetchNoCors(url));
  if (r.status === 404) return null;
  if (!r.ok) throw new Error(`GitHub answered ${r.status}`);
  return r.json();
}

export type State = { step: 'idle' | 'checking' | 'current' | 'found' | 'failed' | 'asked'; update?: Update; note?: string };

export class Updates {
  private now: State = { step: 'idle' };
  private listeners = new Set<() => void>();
  constructor(private installed: string, private lastCheck: Store, private busy: () => boolean) {}

  get = (): State => this.now;
  subscribe = (l: () => void): (() => void) => { this.listeners.add(l); return () => { this.listeners.delete(l); }; };
  private set(s: State): void { this.now = s; this.listeners.forEach((l) => l()); }

  /** By itself: at most once a day, and never while a game runs. */
  async daily(beta: boolean): Promise<void> {
    const last = Number(this.lastCheck.read()) || 0;
    if (this.busy() || Math.abs(Date.now() - last) < DAY) return;
    await this.check(beta);
  }

  async check(beta: boolean): Promise<void> {
    if (this.now.step === 'checking') return;
    this.set({ step: 'checking' });
    try {
      const [b, all] = await Promise.all([beta ? get('releases/tags/steamos-beta') : null, get('releases?per_page=100')]);
      try { this.lastCheck.write(String(Date.now())); } catch { /* it checks again sooner */ }
      const update = newest(this.installed, b, Array.isArray(all) ? all : []);
      this.set(update ? { step: 'found', update } : { step: 'current' });
    } catch (e) {
      console.error('[Game Atlas] update check', e);
      this.set({ step: 'failed', note: "Couldn't reach GitHub. Try again later." });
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
