import { defineConfig, type Plugin } from 'vite';
import react from '@vitejs/plugin-react';

const CSP =
  "default-src 'self'; img-src 'self' data: mirana-img: https:; style-src 'self' 'unsafe-inline'";

/** Strict CSP for the shipped build only; dev needs Vite's inline HMR preamble. */
function cspForBuild(): Plugin {
  return {
    name: 'mirana-csp',
    apply: 'build',
    transformIndexHtml: () => [
      { tag: 'meta', attrs: { 'http-equiv': 'Content-Security-Policy', content: CSP }, injectTo: 'head-prepend' },
    ],
  };
}

export default defineConfig({
  base: './',
  plugins: [react(), cspForBuild()],
  server: { port: 5173, strictPort: true },
  build: { outDir: 'dist', emptyOutDir: true },
  test: { include: ['tests/**/*.test.ts'] },
});
