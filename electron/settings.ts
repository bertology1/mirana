import fs from 'node:fs/promises';
import path from 'node:path';
import { DEFAULT_SETTINGS, type Settings } from '../shared/types';

export class SettingsStore {
  private value: Settings | null = null;
  constructor(private readonly file: string) {}

  async get(): Promise<Settings> {
    if (!this.value) {
      try {
        const saved = JSON.parse(await fs.readFile(this.file, 'utf8')) as Partial<Settings>;
        this.value = {
          ...DEFAULT_SETTINGS,
          ...saved,
          enabledStores: { ...DEFAULT_SETTINGS.enabledStores, ...saved.enabledStores },
        };
      } catch {
        this.value = structuredClone(DEFAULT_SETTINGS);
      }
    }
    return this.value;
  }

  async set(s: Settings): Promise<Settings> {
    this.value = s;
    await fs.mkdir(path.dirname(this.file), { recursive: true });
    await fs.writeFile(this.file, JSON.stringify(s, null, 2));
    return s;
  }
}
