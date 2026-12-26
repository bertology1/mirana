declare module '*/WHATS-NEW.md' {
  /** The newest first; the version is empty for what isn't out yet. */
  const notes: { version: string; date: string; lines: [kind: 'New' | 'Better' | 'Fixed', what: string][] }[];
  export default notes;
}
