import { net, protocol } from 'electron';
import fs from 'node:fs';
import path from 'node:path';
import { pathToFileURL } from 'node:url';

export const IMG_SCHEME = 'mirana-img';

export function registerImageSchemePrivileges(): void {
  protocol.registerSchemesAsPrivileged([
    { scheme: IMG_SCHEME, privileges: { standard: true, secure: true, supportFetchAPI: true } },
  ]);
}

const IMAGE_EXT = new Set(['.png', '.jpg', '.jpeg', '.webp', '.gif', '.bmp', '.ico']);

/**
 * Serves local artwork as mirana-img://local/<encoded absolute path>.
 * Only image files are served, so the renderer can't read arbitrary files.
 */
export function registerImageProtocol(): void {
  protocol.handle(IMG_SCHEME, async (req) => {
    const encoded = new URL(req.url).pathname.slice(1);
    const requested = decodeURIComponent(encoded);
    if (!IMAGE_EXT.has(path.extname(requested).toLowerCase())) return new Response(null, { status: 403 });
    const file = resolveQualifiedAsset(requested);
    if (!file) return new Response(null, { status: 404 });
    return net.fetch(pathToFileURL(file).toString());
  });
}

/**
 * MSIX manifests reference "Assets\\Logo.png" while the files on disk are
 * "Logo.scale-200.png", "Logo.targetsize-256.png", etc. Pick the largest variant.
 */
export function resolveQualifiedAsset(p: string): string | undefined {
  if (fs.existsSync(p)) return p;
  const dir = path.dirname(p);
  const ext = path.extname(p);
  const base = path.basename(p, ext).toLowerCase();
  let best: { file: string; score: number } | undefined;
  try {
    for (const f of fs.readdirSync(dir)) {
      const lower = f.toLowerCase();
      if (!lower.startsWith(base + '.') || !lower.endsWith(ext.toLowerCase())) continue;
      const score = Number(/(?:scale|targetsize)-(\d+)/.exec(lower)?.[1] ?? 1);
      if (!best || score > best.score) best = { file: path.join(dir, f), score };
    }
  } catch {
    return undefined;
  }
  return best?.file;
}
