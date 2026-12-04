/**
 * Minimal parser for Valve's text KeyValues format (.vdf / .acf).
 * Handles quoted/unquoted tokens, nested objects, escapes and // comments.
 */
export type VdfValue = string | VdfObject;
export interface VdfObject {
  [key: string]: VdfValue;
}

export function parseVdf(text: string): VdfObject {
  let i = 0;
  const n = text.length;

  function skipWs(): void {
    while (i < n) {
      const c = text[i];
      if (c === '/' && text[i + 1] === '/') {
        while (i < n && text[i] !== '\n') i++;
      } else if (c === ' ' || c === '\t' || c === '\r' || c === '\n' || c === '\uFEFF') {
        i++;
      } else break;
    }
  }

  function readToken(): string | null {
    skipWs();
    if (i >= n) return null;
    const c = text[i];
    if (c === '{' || c === '}') {
      i++;
      return c;
    }
    if (c === '"') {
      i++;
      let out = '';
      while (i < n && text[i] !== '"') {
        if (text[i] === '\\' && i + 1 < n) {
          const e = text[i + 1];
          out += e === 'n' ? '\n' : e === 't' ? '\t' : e;
          i += 2;
        } else out += text[i++];
      }
      i++; // closing quote
      return out;
    }
    let out = '';
    while (i < n && !/[\s{}"]/.test(text[i])) out += text[i++];
    return out;
  }

  function parseObject(): VdfObject {
    const obj: VdfObject = {};
    for (;;) {
      skipWs();
      if (i >= n) return obj;
      if (text[i] === '}') {
        i++;
        return obj;
      }
      const key = readToken();
      if (key === null) return obj;
      skipWs();
      if (text[i] === '{') {
        i++;
        obj[key] = parseObject();
      } else {
        const v = readToken();
        if (v === null) return obj;
        obj[key] = v;
      }
    }
  }

  return parseObject();
}

/** Case-insensitive lookup; Valve files are inconsistent about key casing. */
export function vget(obj: VdfValue | undefined, ...path: string[]): VdfValue | undefined {
  let cur: VdfValue | undefined = obj;
  for (const p of path) {
    if (!cur || typeof cur === 'string') return undefined;
    const key = Object.keys(cur).find((k) => k.toLowerCase() === p.toLowerCase());
    cur = key === undefined ? undefined : cur[key];
  }
  return cur;
}
