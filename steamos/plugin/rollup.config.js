import deckyPlugin from '@decky/rollup';
import { parse, shown } from './notes.mjs';

/** The release notes, as the panel wants them. */
const notes = { name: 'notes', transform: (text, id) => (id.endsWith('WHATS-NEW.md') ? { code: `export default ${JSON.stringify(shown(parse(text)))};`, map: null } : null) };

export default deckyPlugin({ plugins: [notes] });
