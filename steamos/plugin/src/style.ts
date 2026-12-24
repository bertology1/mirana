import { bitcount, inter } from './fonts';

// Sizes are those of the 1920 × 1200 mockup times --u: a Steam Deck is that mockup at two thirds. --t is the text size.
export const css = `
@font-face { font-family: 'GA Bitcount'; src: url(data:font/woff2;base64,${bitcount}) format('woff2'); }
@font-face { font-family: 'GA Inter'; font-weight: 100 900; src: url(data:font/woff2;base64,${inter}) format('woff2'); }
.ga-root { --u: min(100vw / 1920, 100vh / 1200); position: absolute; top: 0; left: 0; width: 100%; height: 100vh; box-sizing: border-box;
  overflow: hidden; background: #10131c; color: #f4f7fa; font: 500 calc(var(--u) * 28 * var(--t)) / 1.4 'GA Inter', 'Motiva Sans', sans-serif; }
.ga-title { font-family: 'GA Inter', 'Motiva Sans', sans-serif; font-weight: 700; line-height: 1; margin: 0; font-synthesis: none; }
.ga-pixel .ga-title { font-family: 'GA Bitcount', 'GA Inter', 'Motiva Sans', sans-serif; font-weight: 400; line-height: .95; }
.ga-tile { flex: none; border-radius: calc(var(--u) * 14); background: #1c2330; position: relative; outline: none; transition: transform .16s ease-out; }
.ga-tile img { width: 100%; height: 100%; object-fit: cover; border-radius: inherit; display: block; }
.ga-tile.ga-on { transform: scale(1.04); z-index: 1; box-shadow: 0 0 0 max(2px, var(--u) * 3) #fff, 0 0 calc(var(--u) * 28) calc(var(--u) * 5) rgba(127,190,230,.75); }
.ga-tile.ga-away img, .ga-tile.ga-away .ga-made { opacity: .35; }
.ga-made { position: absolute; inset: 0; border-radius: inherit; display: flex; align-items: flex-end; overflow: hidden; padding: calc(var(--u) * 18);
  background: linear-gradient(165deg, #4a3a9c, #141a2c 75%); }
.ga-made .ga-title { font-size: calc(var(--u) * 34); line-height: 1.05; max-height: 100%; overflow: hidden; overflow-wrap: anywhere; }
.ga-away-note { position: absolute; left: 0; right: 0; bottom: 0; padding: calc(var(--u) * 12); font-size: max(12px, var(--u) * 22); line-height: 1.2; text-align: center;
  background: rgba(8,11,16,.85); border-radius: 0 0 calc(var(--u) * 14) calc(var(--u) * 14); }
.ga-button { box-sizing: border-box; display: flex; align-items: center; justify-content: center; border-radius: calc(var(--u) * 14); outline: none;
  min-height: calc(var(--u) * 76); padding: calc(var(--u) * 12) calc(var(--u) * 40); background: rgba(20,26,34,.88); color: #f4f7fa; }
.ga-button.ga-main { background: #f4f7fa; color: #0b0f14; font-weight: 700; }
.ga-button.ga-on, .ga-chip.ga-on { box-shadow: 0 0 0 2px #10131c, 0 0 0 max(4px, var(--u) * 7) #fff; }

.ga-back { position: absolute; inset: 0; overflow: hidden; }
.ga-back img { position: absolute; inset: 0; width: 100%; height: 100%; object-fit: cover; object-position: 60% 20%; animation: ga-in .45s ease-out; }
.ga-back.ga-moving img { animation: ga-in .45s ease-out, ga-drift 36s ease-in-out infinite alternate; }
.ga-back::after { content: ''; position: absolute; inset: 0; background: linear-gradient(90deg, rgba(8,11,16,.94), rgba(8,11,16,.55) 48%, rgba(8,11,16,.08) 78%),
  linear-gradient(180deg, rgba(8,11,16,.78), rgba(8,11,16,.1) 52%, rgba(8,11,16,.85)); }
@keyframes ga-in { from { opacity: 0; } }
@keyframes ga-drift { from { transform: scale(1.02); } to { transform: scale(1.09) translate(-1.2%, -1%); } }
.ga-page { position: relative; height: 100%; box-sizing: border-box; padding-top: calc(var(--u) * 124); }
.ga-row { display: flex; gap: calc(var(--u) * 32); padding: calc(var(--u) * 40) calc(var(--u) * 80); overflow-x: auto; overflow-y: hidden; scrollbar-width: none;
  scroll-padding: 0 calc(var(--u) * 80); }
.ga-row::-webkit-scrollbar { display: none; }
.ga-row .ga-tile { width: calc(var(--u) * 224); height: calc(var(--u) * 336); }
.ga-about { padding: calc(var(--u) * 48) calc(var(--u) * 64) 0; width: calc(var(--u) * 940 * (.6 + .4 * var(--t))); max-width: 94%; box-sizing: border-box;
  display: flex; flex-direction: column; gap: calc(var(--u) * 24); }
.ga-about .ga-title { font-size: calc(var(--u) * 88 * (.7 + .3 * var(--t))); padding-bottom: .06em; display: -webkit-box; -webkit-box-orient: vertical; -webkit-line-clamp: 1; overflow: hidden; }
.ga-facts { display: flex; flex-wrap: wrap; gap: 0 calc(var(--u) * 28); color: #e3e8ee; }
.ga-text { margin: 0; color: #e3e8ee; display: -webkit-box; -webkit-box-orient: vertical; -webkit-line-clamp: 3; overflow: hidden; min-height: 2.8em; }
.ga-big .ga-text { -webkit-line-clamp: 2; }
.ga-actions { display: flex; gap: calc(var(--u) * 20); }
.ga-none { height: 100%; display: flex; flex-direction: column; align-items: center; justify-content: center; gap: calc(var(--u) * 28); text-align: center; }
.ga-none .ga-title { font-size: calc(var(--u) * 72 * var(--t)); }

.ga-lib { height: 100%; display: flex; flex-direction: column; padding-top: max(calc(var(--u) * 36), var(--basicui-header-height, 0px)); box-sizing: border-box; }
.ga-head { display: flex; align-items: center; gap: calc(var(--u) * 20); padding: 0 calc(var(--u) * 64); font-size: calc(var(--u) * 30 * var(--t)); color: #c9d2dc; }
.ga-head .ga-title { font-size: calc(var(--u) * 52 * var(--t)); color: #f4f7fa; max-width: 60%; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; padding: .06em 0; }
.ga-key { flex: none; padding: 0 calc(var(--u) * 10); min-width: calc(var(--u) * 36); box-sizing: border-box; border-radius: calc(var(--u) * 8); background: #e3e8ee; color: #0b0e13;
  font-size: calc(var(--u) * 22 * var(--t)); font-weight: 700; line-height: 1.64; text-align: center; }
.ga-chips { display: flex; gap: calc(var(--u) * 14); padding: calc(var(--u) * 26) calc(var(--u) * 64) calc(var(--u) * 14); overflow-x: auto; scrollbar-width: none; flex: none; }
.ga-chip { flex: none; padding: calc(var(--u) * 10) calc(var(--u) * 26); border-radius: 999px; background: #1c2330; color: #e3e8ee; outline: none; font-size: calc(var(--u) * 26 * var(--t)); }
.ga-chip.ga-picked { background: #f4f7fa; color: #0b0f14; }
.ga-grid { position: relative; flex: 1; min-height: 0; overflow-y: auto; overflow-x: hidden; scrollbar-width: none; margin-bottom: var(--gamepadui-current-footer-height, 40px); }
.ga-grid::-webkit-scrollbar { display: none; }
.ga-line { position: absolute; left: 0; right: 0; }
.ga-line .ga-tile { position: absolute; top: 0; border-radius: 14px; }
.ga-empty { padding: calc(var(--u) * 80) calc(var(--u) * 64); color: #c9d2dc; }
@media (prefers-reduced-motion: reduce) { .ga-tile { transition: none; } .ga-back img, .ga-back.ga-moving img { animation: none; } }
`;

const ID = 'game-atlas-style';
const pages = new Set<Document>();

/** Puts the styles in the page our screens are drawn in: Steam's window, not the one plugins run in. */
export function addStyle(page: Document): void {
  if (page.getElementById(ID)) return;
  const el = page.createElement('style');
  el.id = ID;
  el.textContent = css;
  page.head.appendChild(el);
  pages.add(page);
}
export function removeStyle(): void {
  pages.forEach((p) => p.getElementById(ID)?.remove());
  pages.clear();
}
