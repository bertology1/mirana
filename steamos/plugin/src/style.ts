import { bitcount, inter } from './fonts';

// Sizes are those of the 1920 × 1200 mockup times --u: a Steam Deck is that mockup at two thirds. --t is the text size.
export const css = `
@font-face { font-family: 'GA Bitcount'; src: url(data:font/woff2;base64,${bitcount}) format('woff2'); }
@font-face { font-family: 'GA Inter'; src: url(data:font/woff2;base64,${inter}) format('woff2'); }
.ga-root { --u: min(100vw / 1920, 100vh / 1200); --foot: var(--gamepadui-current-footer-height, 40px); position: absolute; top: 0; left: 0; width: 100%; height: 100vh; box-sizing: border-box;
  overflow: hidden; overflow: clip; background: #10131c; color: #f4f7fa; font: 400 calc(var(--u) * 30 * var(--t)) / 1.4 'GA Inter', 'Motiva Sans', sans-serif; }
.ga-bitcount, .ga-panel.ga-bitcount * { font-family: 'GA Bitcount', 'GA Inter', 'Motiva Sans', sans-serif; }
/* Steam has fonts of its own for some elements, such as <b>. */
.ga-root *, .ga-notes * { font-family: inherit; font-weight: inherit; }
.ga-title { font: inherit; line-height: 1; margin: 0; }
.ga-frame { position: absolute; inset: 0; }
.ga-content { position: absolute; inset: 0; }
.ga-moves, .ga-leaving { position: absolute; inset: 0; }
.ga-leaving, .ga-leaving * { pointer-events: none; }

.ga-status { position: absolute; right: calc(var(--u) * 64); top: calc(var(--u) * 36); height: calc(var(--u) * 44); display: flex; align-items: center; gap: calc(var(--u) * 36); z-index: 2;
  pointer-events: none; white-space: nowrap; color: #f4f7fa; font-size: calc(var(--u) * 32 * (.8 + .2 * var(--t))); line-height: 1; text-shadow: 0 0 calc(var(--u) * 8) rgba(0,0,0,.7); }
.ga-status span { display: flex; align-items: center; gap: calc(var(--u) * 12); }
.ga-status svg { width: calc(var(--u) * 40); height: calc(var(--u) * 40); flex: none; }
.ga-status .ga-battery { width: calc(var(--u) * 52); height: calc(var(--u) * 28); }
.ga-low { color: #ff8a7a; }

.ga-rail { position: absolute; z-index: 3; left: calc(var(--u) * 56); top: calc(var(--u) * 56); bottom: calc(var(--foot) + var(--u) * 56);
  width: calc(var(--u) * 128); box-sizing: border-box; border-radius: calc(var(--u) * 22); background: #0e1119; display: flex; flex-direction: column; align-items: center;
  gap: calc(var(--u) * 12); padding: calc(var(--u) * 18) calc(var(--u) * 16); }
.ga-item { flex: none; display: flex; align-items: center; justify-content: center; gap: calc(var(--u) * 24); width: 100%; height: calc(var(--u) * 96); box-sizing: border-box;
  border-radius: calc(var(--u) * 18); outline: none; color: #aeb8c4; font-size: calc(var(--u) * 32 * var(--t)); }
.ga-item svg { flex: none; width: calc(var(--u) * 40); height: calc(var(--u) * 40); }
.ga-item img { flex: none; width: calc(var(--u) * 72); height: calc(var(--u) * 72); margin: 0 calc(var(--u) * -16); border-radius: calc(var(--u) * 16); object-fit: cover; }
.ga-item.ga-now { background: #7a5cff; color: #fff; }
.ga-item.ga-on { box-shadow: 0 0 0 max(2px, var(--u) * 3) #fff; }
.ga-space { flex: 1; }
.ga-divider { flex: none; width: calc(var(--u) * 72); height: max(1px, var(--u) * 2); margin: calc(var(--u) * 6) 0; background: #3a4354; }
.ga-item { position: relative; }
.ga-count { position: absolute; right: calc(var(--u) * 6); top: calc(var(--u) * 6); min-width: calc(var(--u) * 42); height: calc(var(--u) * 42); padding: 0 calc(var(--u) * 8); box-sizing: border-box;
  border-radius: calc(var(--u) * 21); background: #7a5cff; color: #fff; font-size: calc(var(--u) * 28); line-height: 1; display: flex; align-items: center; justify-content: center; box-shadow: 0 0 0 calc(var(--u) * 3) #0e1119; }
/* Both fonts sit high on their line, and Bitcount's digits have their space on the right. */
.ga-count { padding-top: .18em; }
.ga-bitcount .ga-count { padding-top: .27em; padding-left: calc(var(--u) * 8 + .16em); }
.ga-key { flex: none; padding: 0 calc(var(--u) * 10); min-width: calc(var(--u) * 36); box-sizing: border-box; border-radius: calc(var(--u) * 8); background: #e3e8ee; color: #0b0e13;
  font-size: max(12px, var(--u) * 22 * (.5 + .5 * var(--t))); line-height: 1.6; text-align: center; }

.ga-tile { flex: none; border-radius: calc(var(--u) * 14); background: #1c2330; position: relative; outline: none; transition: transform .16s ease-out;
  box-shadow: 0 calc(var(--u) * 8) calc(var(--u) * 24) rgba(0,0,0,.5); }
.ga-tile img { width: 100%; height: 100%; object-fit: cover; border-radius: inherit; display: block; }
.ga-tile.ga-odd img { object-fit: contain; }
.ga-tile.ga-on { transform: scale(1.04); z-index: 1; box-shadow: 0 0 0 max(2px, var(--u) * 3) #fff, 0 0 calc(var(--u) * 28) calc(var(--u) * 5) rgba(127,190,230,.75); }
.ga-tile.ga-away img, .ga-tile.ga-away .ga-made { opacity: .35; }
.ga-home .ga-tile::after { content: ''; position: absolute; inset: 0; border-radius: inherit; background: #000; opacity: .45; transition: opacity .15s; pointer-events: none; }
.ga-home .ga-tile.ga-on::after { opacity: 0; }
.ga-made { position: absolute; inset: 0; border-radius: inherit; display: flex; align-items: flex-end; overflow: hidden; padding: calc(var(--u) * 16);
  background: linear-gradient(165deg, #4a3a9c, #141a2c 75%); }
.ga-made .ga-title { font-size: calc(var(--u) * 32); max-height: 100%; overflow: hidden; overflow-wrap: anywhere; }
.ga-away-note { position: absolute; left: 0; right: 0; bottom: 0; padding: calc(var(--u) * 12) calc(var(--u) * 6); font-size: calc(var(--u) * 28); line-height: 1.15; text-align: center;
  background: rgba(8,11,16,.85); border-radius: 0 0 calc(var(--u) * 14) calc(var(--u) * 14); }
.ga-button { box-sizing: border-box; display: flex; align-items: center; justify-content: center; border-radius: calc(var(--u) * 14); outline: none; white-space: nowrap;
  min-height: calc(var(--u) * 76); padding: calc(var(--u) * 10) calc(var(--u) * 36); background: rgba(20,26,34,.9); color: #f4f7fa; }
.ga-button.ga-main { background: #f4f7fa; color: #0b0f14; padding: calc(var(--u) * 10) calc(var(--u) * 44); }
.ga-button.ga-on, .ga-chip.ga-on { box-shadow: 0 0 0 2px #10131c, 0 0 0 max(4px, var(--u) * 7) #fff; }

.ga-back { position: absolute; inset: 0; overflow: hidden; }
.ga-art, .ga-picture, .ga-grain, .ga-shade { position: absolute; inset: 0; }
.ga-art { transform: scale(1.02); will-change: transform; animation: ga-drift 36s ease-in-out infinite alternate paused; }
.ga-picture { --blur: calc(var(--u) * 3.3); animation: ga-in .45s ease-out; }
.ga-picture.ga-soft { --blur: calc(var(--u) * 46); }
.ga-picture svg { position: absolute; }
.ga-picture img { width: 100%; height: 100%; object-fit: cover; object-position: 60% 20%; display: block; }
.ga-grain { background-size: calc(var(--u) * 570); image-rendering: pixelated; }
.ga-shade { background: radial-gradient(62% 80% at 70% 46%, transparent 40%, rgba(0,0,0,.6)),
  linear-gradient(180deg, rgba(4,5,7,.6), rgba(4,5,7,.55) 12%, rgba(4,5,7,.47) 27%, rgba(4,5,7,.36) 37%, rgba(4,5,7,.22) 45%, rgba(4,5,7,.09) 53%, rgba(4,5,7,0) 60%),
  linear-gradient(90deg, rgba(11,15,20,.98), rgba(11,15,20,.96) 33%, rgba(11,15,20,.7) 44%, rgba(11,15,20,.2) 58%, rgba(11,15,20,0) 70%); }
.ga-moving .ga-art { animation-play-state: running; }
.ga-back::after { content: ''; position: absolute; inset: 0; background: rgba(8,11,16,.55); opacity: 0; transition: opacity .22s; }
.ga-back.ga-still::after { opacity: 1; }
.ga-picture.ga-there { animation: none; }
/* #429: tiles fade out where they are cut off; only while there's more on that side. */
.ga-grid { --cut: 0px; --end: calc(var(--u) * 96); -webkit-mask-image: linear-gradient(180deg, transparent, #000 var(--cut), #000 calc(100% - var(--end)), transparent); mask-image: linear-gradient(180deg, transparent, #000 var(--cut), #000 calc(100% - var(--end)), transparent); }
[data-ga-clear], [data-ga-clear]::before, [data-ga-clear]::after { background: transparent !important; box-shadow: none !important; border-color: transparent !important; outline-color: transparent !important;
  -webkit-backdrop-filter: none !important; backdrop-filter: none !important; }
@keyframes ga-in { from { opacity: 0; } }
@keyframes ga-drift { from { transform: scale(1.02); } to { transform: scale(1.09) translate(-1.2%, -1%); } }

.ga-home, .ga-foryou { position: absolute; inset: 0; }
.ga-root:has(.ga-wall) .ga-shade { opacity: .75; }
.ga-wall { background: rgba(8,11,16,.3); }
.ga-stage { background: rgba(8,11,16,.15); }
.ga-row { position: absolute; left: 0; right: 0; display: flex; gap: calc(var(--u) * 24); padding: calc(var(--u) * 40) calc(var(--u) * 64) calc(var(--u) * 40) calc(var(--u) * 240);
  overflow-x: auto; overflow-y: hidden; scrollbar-width: none; scroll-padding: 0 calc(var(--u) * 200) 0 calc(var(--u) * 240); }
/* What scrolls sideways is gone before it reaches the sidebar. How gradually follows from the room beside the selected game: that one stays whole. */
@property --veil { syntax: '<length>'; inherits: true; initial-value: 0px; }
@property --cut { syntax: '<length>'; inherits: true; initial-value: 0px; }
.ga-veil { --veil: calc(var(--u) * 228); --cut: calc(var(--u) * 160); transition: --veil .15s, --cut .15s; }
.ga-row { -webkit-mask-image: linear-gradient(90deg, transparent calc(var(--u) * 184), rgba(0,0,0,0.156) calc(var(--u) * 184 * 0.75 + var(--veil) * 0.25), rgba(0,0,0,0.5) calc(var(--u) * 184 * 0.5 + var(--veil) * 0.5), rgba(0,0,0,0.844) calc(var(--u) * 184 * 0.25 + var(--veil) * 0.75), #000 var(--veil), #000 calc(100% - var(--cut)), transparent); mask-image: linear-gradient(90deg, transparent calc(var(--u) * 184), rgba(0,0,0,0.156) calc(var(--u) * 184 * 0.75 + var(--veil) * 0.25), rgba(0,0,0,0.5) calc(var(--u) * 184 * 0.5 + var(--veil) * 0.5), rgba(0,0,0,0.844) calc(var(--u) * 184 * 0.25 + var(--veil) * 0.75), #000 var(--veil), #000 calc(100% - var(--cut)), transparent); }
.ga-chips { -webkit-mask-image: linear-gradient(90deg, transparent calc(var(--u) * 184), rgba(0,0,0,0.156) calc(var(--u) * 184 * 0.75 + (var(--u) * 230) * 0.25), rgba(0,0,0,0.5) calc(var(--u) * 184 * 0.5 + (var(--u) * 230) * 0.5), rgba(0,0,0,0.844) calc(var(--u) * 184 * 0.25 + (var(--u) * 230) * 0.75), #000 (var(--u) * 230)); mask-image: linear-gradient(90deg, transparent calc(var(--u) * 184), rgba(0,0,0,0.156) calc(var(--u) * 184 * 0.75 + (var(--u) * 230) * 0.25), rgba(0,0,0,0.5) calc(var(--u) * 184 * 0.5 + (var(--u) * 230) * 0.5), rgba(0,0,0,0.844) calc(var(--u) * 184 * 0.25 + (var(--u) * 230) * 0.75), #000 (var(--u) * 230)); }
.ga-row::-webkit-scrollbar { display: none; }
.ga-row .ga-tile { width: calc(var(--u) * 224); height: calc(var(--u) * 336); }
.ga-row .ga-tile.ga-square { width: calc(var(--u) * 336); }
.ga-shelf .ga-row { top: calc(var(--u) * 124); }
.ga-footlights .ga-row { bottom: calc(var(--foot) + var(--u) * 52); }
.ga-about { position: absolute; left: calc(var(--u) * 240); width: calc(var(--u) * 900 * (.6 + .4 * var(--t))); display: flex; flex-direction: column; gap: calc(var(--u) * 24 * (1.6 - .6 * var(--t))); }
.ga-shelf .ga-about { top: calc(var(--u) * 564); }
.ga-footlights .ga-about { top: calc(var(--u) * 170); }
.ga-stage .ga-about { top: calc(var(--u) * 164); bottom: calc(var(--foot) + var(--u) * 56); width: calc(var(--u) * 531); }
.ga-stage .ga-about > * { flex: none; }
/* Lines, then the week down to the sidebar's lower edge (#427): the bars take the height that's left. */
.ga-stage .ga-about > .ga-infos { --gap: calc(1.6 - .6 * var(--t)); flex: 1 1 0; min-height: 0; display: flex; flex-direction: column; gap: calc(var(--u) * 16 * var(--gap)); margin-top: calc(var(--u) * 14 * var(--gap)); }
.ga-info { flex: none; display: flex; align-items: center; gap: calc(var(--u) * 16); min-height: calc(var(--u) * 48); line-height: 1.4; color: #e3e8ee; white-space: nowrap; }
.ga-info > * { flex: none; }
.ga-info svg { width: 1.1em; height: 1.1em; color: #aeb9c6; }
.ga-info .ga-cut { flex: 1 1 0; min-width: 0; overflow: hidden; text-overflow: ellipsis; }
.ga-soft-text { color: #aeb9c6; }
.ga-progress { flex: 1 1 0 !important; height: calc(var(--u) * 10); border-radius: calc(var(--u) * 5); background: #2a3242; overflow: hidden; }
.ga-progress i { display: block; height: 100%; border-radius: inherit; background: #7fc0ea; }
.ga-week { flex: 1 1 0; min-height: 0; display: flex; flex-direction: column; margin-top: calc(var(--u) * 20 * var(--gap)); }
.ga-week .ga-info { justify-content: space-between; min-height: 0; line-height: 1.3; }
.ga-days { flex: 3 1 0; min-height: 0; display: flex; }
/* #428: outlines in place of bars, so they can't be taken for play. */
.ga-blank::before { content: ''; order: 1; flex: 1 1 0; }
.ga-blank .ga-hint { order: 2; flex: none; text-align: center; text-wrap: balance; line-height: 1.25; font-size: calc(var(--u) * 32 * (.5 + .5 * var(--t))); margin-bottom: calc(var(--u) * 14); }
.ga-blank .ga-days { order: 3; }
.ga-blank .ga-column { padding-top: 0; }
.ga-blank .ga-column i { box-sizing: border-box; background: none; border: max(2px, var(--u) * 3) dashed #6b7a90; border-bottom: none; }
.ga-blank .ga-day { color: #7d8999; }
.ga-day { flex: 1 1 0; min-width: 0; display: flex; flex-direction: column; align-items: center; font-size: calc(var(--u) * 28 * var(--t)); line-height: 1.3; color: #aeb9c6; }
.ga-column { flex: 1 1 0; min-height: 0; padding-top: 1.4em; box-sizing: border-box; display: flex; flex-direction: column; justify-content: flex-end; align-items: center; white-space: nowrap; }
.ga-column span { color: #e3e8ee; height: 0; display: flex; align-items: flex-end; width: 0; justify-content: center; padding-bottom: calc(var(--u) * 4); }
.ga-column i { flex: none; width: calc(var(--u) * 42); border-radius: calc(var(--u) * 6) calc(var(--u) * 6) 0 0; background: #4f86ad; }
.ga-column .ga-nought { height: max(1px, var(--u) * 3); border-radius: 1px; background: #3a4354; }
/* The letters themselves end level with the sidebar, not the empty part of their line. */
.ga-day b { flex: none; font: inherit; margin: calc(var(--u) * 8) 0 -.42em; }
.ga-today i:not(.ga-nought) { background: #7fc0ea; }
.ga-today b { color: #f4f7fa; }
.ga-tag { position: absolute; z-index: 1; left: calc(var(--u) * 12); top: calc(var(--u) * 12); display: flex; align-items: center; gap: calc(var(--u) * 8); height: calc(var(--u) * 48 * (.6 + .4 * var(--t))); padding: 0 calc(var(--u) * 14);
  border-radius: 99px; background: #f4f7fa; color: #0b0f14; font-size: calc(var(--u) * 28 * (.6 + .4 * var(--t))); line-height: 1; white-space: nowrap; box-shadow: 0 calc(var(--u) * 4) calc(var(--u) * 12) rgba(0,0,0,.45); }
.ga-tag.ga-round { width: calc(var(--u) * 52 * (.6 + .4 * var(--t))); height: calc(var(--u) * 52 * (.6 + .4 * var(--t))); padding: 0; justify-content: center; }
.ga-tag.ga-round svg { width: 58%; height: 58%; }
.ga-tag:not(.ga-round) svg { width: .86em; height: .86em; flex: none; }
.ga-about .ga-title { font-size: calc(var(--u) * 88 * (.7 + .3 * var(--t))); line-height: 1.16; display: -webkit-box; -webkit-box-orient: vertical; -webkit-line-clamp: 1; overflow: hidden; }
.ga-footlights .ga-about .ga-title { font-size: calc(var(--u) * 104 * (.7 + .3 * var(--t))); }
.ga-stage .ga-name .ga-title { -webkit-line-clamp: 2; overflow-wrap: break-word; font-size: calc(var(--u) * 80 * (.8 + .2 * var(--t))); }
.ga-name { --h: calc(var(--u) * 150 * (.7 + .3 * var(--t))); margin: 0; font: inherit; min-height: var(--h); display: flex; align-items: flex-end; max-width: 100%; }
.ga-name img { display: block; width: auto; height: auto; max-width: min(100%, var(--u) * 640); max-height: var(--h); object-fit: contain; object-position: 0 100%;
  filter: drop-shadow(0 0 calc(var(--u) * 10) rgba(0,0,0,.6)); }
.ga-stage .ga-name { --h: calc(var(--u) * 190 * (.8 + .2 * var(--t))); height: var(--h); align-items: flex-start; }
.ga-stage .ga-name img { object-position: 0 0; object-view-box: var(--ink, none); }
/* The letters, not their line, start level with the tiles. */
.ga-stage .ga-name .ga-title { margin-top: -.2em; }
.ga-strip .ga-name { --h: calc(var(--u) * 92); margin-bottom: calc(var(--u) * 10); }
.ga-facts { display: flex; min-width: 0; gap: 0 calc(var(--u) * 32); color: #e3e8ee; }
.ga-facts span { display: flex; align-items: center; gap: .4em; flex: none; }
.ga-facts span:last-child { flex: 0 1 auto; min-width: 0; }
.ga-facts b { font: inherit; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.ga-facts svg { width: 1.1em; height: 1.1em; flex: none; color: #aeb9c6; }
.ga-text { margin: 0; color: #e3e8ee; display: -webkit-box; -webkit-box-orient: vertical; -webkit-line-clamp: 3; overflow: hidden; min-height: 2.8em; }
.ga-stage .ga-text { min-height: 4.2em; }
.ga-large .ga-stage .ga-text { -webkit-line-clamp: 2; min-height: 2.8em; }
/* #442: in a window of Steam's own. */
.ga-notes { --u: min(100vw / 1920, 100vh / 1200); color: #f4f7fa; font: 400 calc(var(--u) * 28 * var(--t)) / 1.35 'GA Inter', 'Motiva Sans', sans-serif; width: calc(var(--u) * 1120); max-width: 100%; box-sizing: border-box; padding: 0 calc(var(--u) * 8); }
.ga-notes.ga-bitcount { font-family: 'GA Bitcount', 'GA Inter', 'Motiva Sans', sans-serif; }
.ga-notes h1, .ga-notes h2 { margin: 0; font-size: calc(var(--u) * 48); line-height: 1.2; } .ga-notes h2 { font-size: calc(var(--u) * 36 * (.5 + .5 * var(--t))); }
.ga-note-cards { display: flex; flex-direction: column; gap: calc(var(--u) * 24); margin: calc(var(--u) * 20) calc(var(--u) * -8) 0; padding: calc(var(--u) * 8); overflow-x: hidden; max-height: calc(100vh - var(--u) * 390); overflow-y: auto; scroll-padding: calc(var(--u) * 8); scrollbar-width: none; }
.ga-note-cards::-webkit-scrollbar { display: none; }
.ga-note-card { flex: none; border-radius: calc(var(--u) * 14); padding: calc(var(--u) * 28) calc(var(--u) * 32); display: flex; flex-direction: column; gap: calc(var(--u) * 14); background: #151a26; outline: none; }
.ga-note-card.ga-on { background: #1b2130; box-shadow: 0 0 0 max(2px, var(--u) * 3) #fff; }
.ga-note-where { color: #aeb9c6; }
.ga-note-head { display: flex; align-items: center; gap: calc(var(--u) * 20); } .ga-note-head span { color: #aeb9c6; }
.ga-note-head .ga-note-here { font-size: calc(var(--u) * 24 * var(--t)); padding: calc(var(--u) * 4) calc(var(--u) * 14); border-radius: calc(var(--u) * 8); background: #b8f25c; color: #0b0e13; line-height: 1.2; }
.ga-note-line { display: flex; gap: calc(var(--u) * 16); } .ga-note-line span:first-child { flex: none; width: calc(var(--u) * 104 * var(--t)); color: #7fc0ea; } .ga-note-line .ga-up:first-child { color: #b8f25c; }
.ga-panel [role=status], .ga-panel .ga-words { overflow-wrap: anywhere; }
.ga-strip { position: absolute; left: calc(var(--u) * 240); right: calc(var(--u) * 504); top: calc(var(--u) * 70); color: #c9d2dc; line-height: 1.25; }
.ga-strip > * { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.ga-strip .ga-title { font-size: calc(var(--u) * 56 * (.7 + .3 * var(--t))); line-height: 1.2; color: #f4f7fa; }
.ga-wall .ga-grid { position: absolute; left: 0; right: 0; bottom: 0; top: calc(var(--u) * 240); }
.ga-stage .ga-grid { position: absolute; inset: calc(var(--u) * 100) 0 0; clip-path: inset(0 0 0 calc(var(--u) * 790)); }
.ga-side { position: absolute; inset: 0; pointer-events: none; }
.ga-side .ga-tile { pointer-events: auto; }
.ga-stage .ga-about { z-index: 1; }
.ga-none { position: absolute; inset: 0 0 0 calc(var(--u) * 184); display: flex; flex-direction: column; align-items: center; justify-content: center; gap: calc(var(--u) * 28); text-align: center; }
.ga-none .ga-title { font-size: calc(var(--u) * 72 * var(--t)); }

.ga-lib { position: absolute; inset: 0; display: flex; flex-direction: column; padding-top: max(calc(var(--u) * 36), var(--basicui-header-height, 0px)); box-sizing: border-box; }
.ga-head { display: flex; align-items: center; gap: calc(var(--u) * 20); padding: 0 calc(var(--u) * 504) 0 calc(var(--u) * 240); color: #c9d2dc; white-space: nowrap; }
.ga-head .ga-title { font-size: calc(var(--u) * 56 * (.6 + .4 * var(--t))); line-height: 1.2; color: #f4f7fa; min-width: 0; overflow: hidden; text-overflow: ellipsis; }
.ga-chips { display: flex; gap: calc(var(--u) * 14); padding: calc(var(--u) * 22) calc(var(--u) * 64) calc(var(--u) * 6) calc(var(--u) * 240); overflow-x: auto; scrollbar-width: none; flex: none; }
.ga-chip { flex: none; padding: calc(var(--u) * 8) calc(var(--u) * 26); border-radius: 999px; background: #1c2330; color: #e3e8ee; outline: none; font-size: calc(var(--u) * 28 * var(--t)); }
.ga-chip.ga-picked { background: #f4f7fa; color: #0b0f14; }
.ga-grid { position: relative; flex: 1; min-height: 0; overflow-y: auto; overflow-x: hidden; scrollbar-width: none; margin-bottom: var(--foot); }
.ga-grid::-webkit-scrollbar { display: none; }
.ga-line { position: absolute; left: 0; right: 0; }
.ga-line .ga-tile { position: absolute; top: 0; }
.ga-empty { padding: calc(var(--u) * 80) calc(var(--u) * 64) 0 calc(var(--u) * 240); color: #c9d2dc; }

/* #436: three tabs, each on one screen. */
.ga-foryou { --s: calc(.7 + .3 * var(--t)); --m: calc(.5 + .5 * var(--t)); }
.ga-tabs { position: absolute; z-index: 2; left: calc(var(--u) * 240); top: calc(var(--u) * 40); height: calc(var(--u) * 64); display: flex; align-items: center; gap: calc(var(--u) * 16); font-size: calc(var(--u) * 36 * var(--s)); line-height: 1; white-space: nowrap; }
.ga-tab { height: 100%; box-sizing: border-box; display: flex; align-items: center; padding: 0 calc(var(--u) * 30); border-radius: calc(var(--u) * 12); color: #c4cad6; }
.ga-tab.ga-picked { background: #f4f7fa; color: #0b0e13; }
.ga-deals, .ga-buzz, .ga-you { position: absolute; inset: 0; }
.ga-heading { position: relative; display: flex; align-items: baseline; gap: 0 calc(var(--u) * 24); padding: 0 calc(var(--u) * 64) 0 calc(var(--u) * 240); white-space: nowrap; font-size: calc(var(--u) * 28 * var(--s)); line-height: calc(var(--u) * 48); color: #c4cad6; }
.ga-heading .ga-title { font-size: calc(var(--u) * 36 * var(--s)); line-height: inherit; color: #f4f7fa; flex: none; }
.ga-heading span { min-width: 0; overflow: hidden; text-overflow: ellipsis; }
.ga-foryou .ga-row { top: calc(var(--y) + var(--u) * 22); padding-bottom: 0; }
.ga-foryou .ga-veil { position: absolute; left: 0; right: 0; top: calc(-1 * var(--y)); }
.ga-offers, .ga-gallery { --y: 0px; }
.ga-offers { position: absolute; left: 0; right: 0; }
.ga-offer { flex: none; outline: none; width: calc(var(--u) * 224); }
.ga-sales { right: calc(var(--u) * 584); top: calc(var(--u) * 664 - var(--less)); }
.ga-deals { --less: calc(var(--u) * 24); } .ga-large .ga-deals { --less: calc(var(--u) * 56); }
.ga-foryou .ga-offers .ga-row { padding-bottom: calc(var(--u) * 36); }
.ga-sales .ga-row { padding-right: calc(var(--u) * 16); }
.ga-sales .ga-note { margin-right: calc(var(--u) * 16); }
.ga-dark { border-radius: calc(var(--u) * 10); background: rgba(8,11,16,.88); color: #f4f7fa; padding: 0 calc(var(--u) * 12); }
.ga-genre { left: auto; right: calc(var(--u) * 12); padding: 0 calc(var(--u) * 8); }
.ga-tag.ga-genre svg { width: calc(var(--u) * 32 * (.6 + .4 * var(--t))); height: calc(var(--u) * 32 * (.6 + .4 * var(--t))); }
.ga-off { border-radius: calc(var(--u) * 8); background: #b8f25c; color: #0b0e13; }
.ga-said { margin-top: calc(var(--u) * 14); font-size: calc(var(--u) * 28 * var(--m)); line-height: 1.2; color: #e3e8ee; display: flex; flex-wrap: wrap; align-items: baseline; gap: 0 .4em; white-space: nowrap; height: 1.2em; overflow: hidden; }
.ga-said { flex-direction: column; flex-wrap: nowrap; height: 2.4em; }
.ga-said span { min-width: 0; max-width: 100%; overflow: hidden; text-overflow: ellipsis; }
.ga-said b { color: #f4f7fa; } .ga-said s { font-size: .86em; color: #c4cad6; }
.ga-note { margin: calc(var(--u) * 24) calc(var(--u) * 64) 0 calc(var(--u) * 240); padding: calc(var(--u) * 32) calc(var(--u) * 40); border-radius: calc(var(--u) * 14); background: rgba(20,26,34,.9); color: #e3e8ee; line-height: 1.35; max-width: calc(var(--u) * 1200); }
.ga-note b { color: #f4f7fa; } .ga-note p { margin: 0; } .ga-note b + p { margin-top: calc(var(--u) * 12); }
.ga-sale { position: absolute; left: calc(var(--u) * 240); right: calc(var(--u) * 600); top: calc(var(--u) * 136); height: calc(var(--u) * 504 - var(--less)); box-sizing: border-box; border-radius: calc(var(--u) * 14); outline: none; color: #fff; }
.ga-sale.ga-on { box-shadow: 0 0 0 max(2px, var(--u) * 4) #fff, 0 0 calc(var(--u) * 28) calc(var(--u) * 6) rgba(127,190,230,.75); }
.ga-sale .ga-title { position: absolute; left: 0; right: 0; top: calc(var(--u) * 116 - var(--less) * .5); text-align: center; font-size: calc(var(--u) * 116); text-shadow: 0 calc(var(--u) * 3) calc(var(--u) * 14) rgba(0,0,0,.45); }
.ga-scene { position: absolute; inset: 0; border-radius: inherit; overflow: hidden; }
.ga-scene svg, .ga-scene img { position: absolute; inset: 0; width: 100%; height: 100%; } .ga-scene img { object-fit: cover; opacity: 0; } .ga-scene img.ga-loaded { opacity: 1; } .ga-hidden { opacity: 0; }
/* Steam's art is 16:9 with the title drawn in: never larger than on a 16:10 screen, or the title is cut off; its last 70 are the dates, which the strip has. A wider screen has the same art, blurred, beside it. */
.ga-sale img.ga-loaded { --fade: clamp(0px, 100vw - var(--u) * 1920, var(--u) * 120); left: calc(50% - var(--u) * 540); width: calc(var(--u) * 1080); object-position: 50% calc(100% + var(--u) * 70);
  -webkit-mask-image: linear-gradient(90deg, transparent, #000 var(--fade), #000 calc(100% - var(--fade)), transparent); }
.ga-scene img.ga-sides { inset: -5%; width: 110%; height: 110%; opacity: 1; filter: blur(calc(var(--u) * 28)); }
/* #437: in a strip along the bottom, as Steam's art has its own title. */
.ga-foot { position: absolute; left: 0; right: 0; bottom: 0; box-sizing: border-box; padding: calc(var(--u) * 64) calc(var(--u) * 32) calc(var(--u) * 26) calc(var(--u) * 40); border-radius: 0 0 calc(var(--u) * 14) calc(var(--u) * 14); display: flex; align-items: flex-end; justify-content: space-between; gap: calc(var(--u) * 32);
  background: linear-gradient(180deg, rgba(6,9,14,0), rgba(6,9,14,.9) 42%, rgba(6,9,14,.96)); font-size: calc(var(--u) * 32 * var(--s)); line-height: 1.3; white-space: nowrap; }
.ga-foot > div { min-width: 0; } .ga-foot > div > span { display: block; overflow: hidden; text-overflow: ellipsis; }
.ga-browse { flex: none; padding: calc(var(--u) * 16) calc(var(--u) * 32); border-radius: calc(var(--u) * 12); background: #f4f7fa; color: #0b0e13; line-height: 1; }
/* #439 */
.ga-coming { position: absolute; right: calc(var(--u) * 64); width: calc(var(--u) * 480); top: calc(var(--u) * 132); bottom: calc(var(--foot) + var(--u) * 36); display: flex; flex-direction: column; gap: calc(var(--u) * 16); }
.ga-coming > .ga-title { flex: none; font-size: calc(var(--u) * 36 * var(--s)); line-height: calc(var(--u) * 48); }
.ga-event { --in: calc(var(--u) * 24); flex: 9 1 0; min-height: 0; max-height: calc(var(--u) * 190); display: flex; flex-direction: column; border-radius: calc(var(--u) * 14); overflow: hidden; background: #10141c; box-shadow: 0 calc(var(--u) * 8) calc(var(--u) * 24) rgba(0,0,0,.5); }
.ga-event.ga-first { flex-grow: 16; max-height: calc(var(--u) * 312); }
.ga-event > div { position: relative; flex: 1 1 0; min-height: 0; }
.ga-event > div > .ga-scene::after { content: ''; position: absolute; inset: 30% 0 0; background: linear-gradient(180deg, rgba(8,11,16,0), rgba(8,11,16,.6)); }
.ga-event > div > .ga-scene:has(.ga-loaded)::after { inset: 0; background: linear-gradient(180deg, rgba(8,11,16,.1), rgba(8,11,16,.85)); }
.ga-event:not(.ga-first) .ga-scene g { display: none; }
.ga-event .ga-title { z-index: 1; position: absolute; left: var(--in); right: var(--in); bottom: calc(var(--u) * 14); font-size: calc(var(--u) * 32 * (.9 + .1 * var(--t))); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; line-height: 1.15; text-shadow: 0 calc(var(--u) * 2) calc(var(--u) * 8) rgba(0,0,0,.75); }
.ga-event.ga-first .ga-title { font-size: calc(var(--u) * 56); }
.ga-event p { flex: none; margin: 0; padding: calc(var(--u) * 10) var(--in); display: flex; justify-content: space-between; gap: calc(var(--u) * 12); font-size: calc(var(--u) * 28 * (.8 + .2 * var(--t))); line-height: 1.3; white-space: nowrap; }
.ga-event p span + span { color: #c4cad6; }
/* #434 */
.ga-buzz { left: calc(var(--u) * 240); right: calc(var(--u) * 64); top: calc(var(--u) * 130); bottom: calc(var(--foot) + var(--u) * 40); display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: calc(var(--u) * 56); }
.ga-chart { min-height: 0; display: flex; flex-direction: column; gap: calc(var(--u) * 12); }
.ga-chart .ga-heading, .ga-gallery .ga-heading { padding: 0; } .ga-chart .ga-heading { flex: none; justify-content: space-between; margin-bottom: calc(var(--u) * 6); }
.ga-chart .ga-note, .ga-gallery .ga-note { margin: 0; padding: calc(var(--u) * 24) calc(var(--u) * 28); }
.ga-entry { flex: 0 1 calc(var(--u) * 96); min-height: 0; box-sizing: border-box; display: flex; align-items: center; gap: calc(var(--u) * 16); padding: 0 calc(var(--u) * 16); border-radius: calc(var(--u) * 12); outline: none;
  background: rgba(16,20,28,.92); color: #f4f7fa; font-size: calc(var(--u) * 28 * var(--m)); line-height: 1.2; white-space: nowrap; }
.ga-entry.ga-on { box-shadow: 0 0 0 max(2px, var(--u) * 3) #fff, 0 0 calc(var(--u) * 28) calc(var(--u) * 5) rgba(127,190,230,.75); }
.ga-rank { flex: none; min-width: calc(var(--u) * 32); text-align: center; font-size: calc(var(--u) * 32 * var(--m)); }
.ga-shot { flex: none; position: relative; width: calc(var(--u) * 96); height: calc(var(--u) * 64); border-radius: calc(var(--u) * 8); overflow: hidden; background: #1c2430; }
.ga-shot img { position: absolute; inset: 0; width: 100%; height: 100%; object-fit: cover; }
.ga-says { flex: 1 1 0; min-width: 0; } .ga-says span { display: block; overflow: hidden; text-overflow: ellipsis; } .ga-says span + span { color: #c4cad6; } .ga-says .ga-long { font-size: .82em; line-height: 1.46; } .ga-top1 .ga-says .ga-long { font-size: inherit; line-height: inherit; }
.ga-large .ga-entry { gap: calc(var(--u) * 12); } .ga-large .ga-entry:not(.ga-top1) .ga-shot { width: calc(var(--u) * 72); }
.ga-mark { flex: none; display: flex; color: #c4cad6; } .ga-mark svg { width: calc(var(--u) * 32 * var(--m)); height: calc(var(--u) * 32 * var(--m)); } .ga-mark .ga-up { color: #b8f25c; }
.ga-entry.ga-top1 { position: relative; flex-basis: calc(var(--u) * 200); border-radius: calc(var(--u) * 14); transition: transform .15s; }
.ga-entry.ga-top1.ga-on { z-index: 1; transform: scale(1.03); }
.ga-top1 .ga-shot { position: absolute; inset: 0; width: auto; height: auto; border-radius: inherit; } .ga-top1 .ga-shot::after { content: ''; position: absolute; inset: 0; background: linear-gradient(180deg, rgba(8,11,16,.1), rgba(8,11,16,.9)); }
.ga-top1 .ga-rank, .ga-top1 .ga-mark { position: absolute; z-index: 1; top: calc(var(--u) * 12); height: calc(var(--u) * 48 * var(--m)); box-sizing: border-box; padding: 0 calc(var(--u) * 12); display: flex; align-items: center; border-radius: calc(var(--u) * 10); background: rgba(8,11,16,.88); font-size: inherit; }
.ga-top1 .ga-rank { left: calc(var(--u) * 12); } .ga-top1 .ga-mark { right: calc(var(--u) * 12); } .ga-top1 .ga-mark:empty { display: none; }
.ga-top1 .ga-says { position: absolute; left: calc(var(--u) * 20); right: calc(var(--u) * 20); bottom: calc(var(--u) * 14); text-shadow: 0 calc(var(--u) * 2) calc(var(--u) * 8) rgba(0,0,0,.75); } .ga-top1 .ga-says span + span { color: #e3e8ee; }
.ga-top1 .ga-says span:first-child { font-size: calc(var(--u) * 40 * (.8 + .2 * var(--t))); line-height: 1.15; }
/* #438: two rows side by side, each with its own edges. */
.ga-gallery { position: absolute; top: calc(var(--u) * 128); left: calc(var(--u) * 240); width: calc(50% - var(--u) * 164); } .ga-gallery.ga-likes { left: calc(50% + var(--u) * 100); }
.ga-gallery .ga-heading span { flex: 1 1 0; }
.ga-foryou .ga-gallery .ga-veil { top: calc(var(--u) * 22); left: calc(var(--u) * -16); right: 0; }
.ga-gallery .ga-row { gap: calc(var(--u) * 16); padding-left: calc(var(--u) * 16); padding-right: calc(var(--u) * 16); padding-bottom: calc(var(--u) * 36); scroll-padding: 0 calc(var(--u) * 132) 0 calc(var(--u) * 76);
  --shown: linear-gradient(90deg, transparent, #000 var(--lead, 0px), #000 calc(100% - min(var(--cut), var(--u) * 120)), transparent); -webkit-mask-image: var(--shown); mask-image: var(--shown); }
.ga-gallery .ga-offer { width: auto; }
.ga-you .ga-row .ga-tile { width: calc(var(--u) * 184); height: calc(var(--u) * 276); } .ga-you .ga-row .ga-tile.ga-square { width: calc(var(--u) * 276); }
.ga-few { position: absolute; left: calc(var(--u) * 240); top: calc(var(--u) * 164); width: calc(var(--u) * 1300); }
.ga-few .ga-title { font-size: calc(var(--u) * 64); }
.ga-cards { position: absolute; left: calc(var(--u) * 240); right: calc(var(--u) * 64); top: calc(var(--u) * 524); height: calc(var(--u) * 232); display: grid; grid-auto-flow: column;
  grid-template-columns: repeat(3, minmax(0, 1fr)); gap: calc(var(--u) * 24); }
.ga-cards > .ga-button { align-self: end; }
.ga-card { background: rgba(20,26,34,.9); border-radius: calc(var(--u) * 14); padding: calc(var(--u) * 24) calc(var(--u) * 32); box-sizing: border-box; outline: none; display: flex; flex-direction: column;
  gap: calc(var(--u) * 12); font-size: calc(var(--u) * 28 * (.5 + .5 * var(--t))); line-height: 1.3; color: #e3e8ee; overflow: hidden; }
.ga-card.ga-on { box-shadow: 0 0 0 max(2px, var(--u) * 3) #fff, 0 0 calc(var(--u) * 28) calc(var(--u) * 5) rgba(127,190,230,.75); }
.ga-card h2 { font: inherit; margin: 0; color: #c9d2dc; }
/* #438: with its cover. */
.ga-again { flex-direction: row; align-items: center; gap: calc(var(--u) * 24); padding: calc(var(--u) * 16); }
.ga-again > div + div { flex: 1 1 0; min-width: 0; display: flex; flex-direction: column; gap: calc(var(--u) * 6); } .ga-again .ga-title { font-size: calc(var(--u) * 40); }
.ga-cover { position: relative; flex: none; width: calc(var(--u) * 134); height: calc(var(--u) * 200); border-radius: calc(var(--u) * 8); overflow: hidden; background: #1c2430; } .ga-cover img { position: absolute; inset: 0; width: 100%; height: 100%; object-fit: cover; }
.ga-card p { margin: 0; display: -webkit-box; -webkit-box-orient: vertical; -webkit-line-clamp: 1; overflow: hidden; }
.ga-card .ga-title { font-size: calc(var(--u) * 44); line-height: 1.15; color: #f4f7fa; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; flex: none; }
.ga-bar { display: grid; grid-template-columns: minmax(0, 1fr) auto; gap: calc(var(--u) * 4) calc(var(--u) * 16); }
.ga-bar span { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.ga-bar > i { grid-column: 1 / 3; }
.ga-bar i { display: block; height: calc(var(--u) * 8); border-radius: 99px; background: #2a3342; }
.ga-bar i i { background: #7fbee6; }
.ga-device { position: absolute; left: calc(var(--u) * 240); right: calc(var(--u) * 64); top: calc(var(--u) * 776); bottom: calc(var(--foot) + var(--u) * 56); display: flex; gap: calc(var(--u) * 24); }
.ga-sheet, .ga-health { min-width: 0; background: rgba(20,26,34,.9); border-radius: calc(var(--u) * 14); padding: calc(var(--u) * 14) calc(var(--u) * 28); box-sizing: border-box; white-space: nowrap; color: #e3e8ee; line-height: 1.2; }
.ga-sheet { flex: 5 1 0; display: flex; flex-direction: column; font-size: calc(var(--u) * 26 * var(--m)); }
.ga-sheet p { margin: auto 0; white-space: normal; text-wrap: balance; }
.ga-top { display: flex; align-items: baseline; gap: calc(var(--u) * 20); color: #aeb9c6; font-size: calc(var(--u) * 24 * (.9 + .1 * var(--t))); margin-bottom: calc(var(--u) * 4); }
.ga-top .ga-title { flex: none; font-size: calc(var(--u) * 32 * var(--s)); line-height: 1.2; color: #f4f7fa; }
.ga-top span { min-width: 0; overflow: hidden; text-overflow: ellipsis; }
.ga-foryou .ga-progress { flex: none !important; height: calc(var(--u) * 8); }
.ga-watts { flex: 1 1 0; min-height: 0; max-height: calc(var(--u) * 80); margin: 0 calc(var(--u) * -14); padding: 0 calc(var(--u) * 14); border-radius: calc(var(--u) * 10); outline: none; display: flex; flex-direction: column; justify-content: center; gap: calc(var(--u) * 4); }
.ga-watts.ga-on { background: rgba(244,247,250,.08); box-shadow: 0 0 0 max(2px, var(--u) * 3) #fff; }
.ga-watts > div:first-child { display: flex; gap: calc(var(--u) * 24); }
.ga-watts span { flex: none; min-width: 3em; text-align: right; }
.ga-watts span:first-child { flex: 1 1 0; min-width: 0; text-align: left; overflow: hidden; text-overflow: ellipsis; }
.ga-watts span:nth-child(3) { min-width: 6.5em; }
.ga-health { flex: 5 1 0; display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); align-content: space-evenly; gap: calc(var(--u) * 8) calc(var(--u) * 32); font-size: calc(var(--u) * 28 * var(--s)); }
.ga-figure { min-width: 0; }
.ga-figure > span { color: #aeb9c6; display: block; }
.ga-figure > div:not(.ga-progress) { display: flex; align-items: baseline; justify-content: space-between; gap: calc(var(--u) * 12); }
.ga-figure .ga-title { font-size: calc(var(--u) * 40 * var(--s)); line-height: 1.2; color: #f4f7fa; }
.ga-figure div > span { font-size: calc(var(--u) * 22 * (.9 + .1 * var(--t))); min-width: 0; overflow: hidden; text-overflow: ellipsis; }
.ga-foryou .ga-figure .ga-progress { margin-top: calc(var(--u) * 6); height: calc(var(--u) * 10); }
@media (prefers-reduced-motion: reduce) { .ga-tile, .ga-back::after { transition: none; } .ga-art, .ga-picture { animation: none; } }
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
export interface Bar { colour: string; /** How much of our page it covers; null: not known. */ height: number | null; /** See-through, with our page under it. */ clear?: boolean }

const CLEAR = 'data-ga-clear';
/** Steam's bar gets its own look back. */
export function restoreBar(page: Document): void {
  try { page.querySelectorAll(`[${CLEAR}]`).forEach((el) => el.removeAttribute(CLEAR)); } catch { /* the window is gone */ }
}
/** Whether what we made see-through is still there: Steam can draw its bar anew. */
export const barIsClear = (page: Document): boolean => !!page.querySelector(`[${CLEAR}]`);

/** Steam's own header, with the time, is drawn over our page: then ours would be there twice. */
export function steamShowsTime(root: HTMLElement): boolean {
  try {
    const page = root.ownerDocument;
    const { innerWidth: width, innerHeight: height } = page.defaultView!;
    const time = /^\D{0,4}\d{1,2}\s?[:.]\s?\d{2}\D{0,5}$/;
    /** On top of ours. A header that lets touches through is left out by the browser, unless it's asked about for a moment. */
    const over = (el: HTMLElement): boolean => {
      const at = el.getBoundingClientRect();
      if (!at.width || at.bottom <= 0 || at.top > height * 0.12 || at.left < width / 2 || at.left >= width) return false;
      if ((el as any).checkVisibility?.({ opacityProperty: true, visibilityProperty: true }) === false) return false;
      const find = () => page.elementsFromPoint(Math.min(width - 1, at.left + at.width / 2), Math.max(1, at.top + at.height / 2));
      let there = find();
      if (!there.includes(el)) {
        const [was, how] = [el.style.getPropertyValue('pointer-events'), el.style.getPropertyPriority('pointer-events')];
        el.style.setProperty('pointer-events', 'auto', 'important');
        there = find();
        if (was) el.style.setProperty('pointer-events', was, how); else el.style.removeProperty('pointer-events');
      }
      const [his, ours] = [there.indexOf(el), there.findIndex((e) => root.contains(e))];
      return his >= 0 && (ours < 0 || his < ours);
    };
    const texts = page.createTreeWalker(page.body, 4 /* SHOW_TEXT */);
    for (let t = texts.nextNode(); t; t = texts.nextNode()) {
      if (!/\d/.test(t.nodeValue ?? '') || root.contains(t)) continue;
      // The time can be in pieces: hours and minutes, or a separate AM.
      const [el, around] = [t.parentElement, t.parentElement?.parentElement];
      const clock = [el, around].find((e) => e && e !== page.body && time.test(e.textContent?.trim() ?? ''));
      if (clock && over(clock)) return true;
    }
    return false;
  } catch { return false; }
}

const LOOK_MS = 60;
const GLIDE_MS = 700;
/** #416: Steam's header comes and goes while our page is up, such as after unlocking. Looked for as Steam changes something, before that's
 * painted, and until it's gone. */
export function watchSteamTime(root: HTMLElement, tell: (shown: boolean) => void): () => void {
  const page = root.ownerDocument;
  const win = page.defaultView!;
  let shown = false;
  let last = -1e9;
  let busyTo = 0;
  const look = () => {
    if (page.visibilityState === 'hidden') return;
    last = performance.now();
    const now = steamShowsTime(root);
    changes?.takeRecords(); // what looking changed
    if (now !== shown) tell(shown = now);
  };
  // It can glide or fade in and out, which changes nothing in the page: keep looking for a moment.
  const soon = () => {
    busyTo = performance.now() + GLIDE_MS;
    if (performance.now() - last >= LOOK_MS) look();
  };
  const changes = (win as any).MutationObserver
    ? new (win as any).MutationObserver((all: MutationRecord[]) => { if (all.some((m) => !root.contains(m.target))) soon(); }) as MutationObserver : null;
  changes?.observe(page.body, { subtree: true, childList: true, characterData: true, attributes: true, attributeFilter: ['class', 'style', 'hidden'] });
  page.addEventListener('visibilitychange', soon);
  const until = setInterval(() => { if (shown || performance.now() < busyTo) look(); }, LOOK_MS);
  const slow = setInterval(look, 2000);
  soon();
  return () => { changes?.disconnect(); page.removeEventListener('visibilitychange', soon); clearInterval(until); clearInterval(slow); };
}

/** Looks again when Steam adds or removes something, or its window comes back: at once when that can't wait, else a moment later. */
export function watchSteamPage(root: HTMLElement, look: () => void, now: () => boolean): () => void {
  const page = root.ownerDocument;
  const win = page.defaultView as any;
  let timer: ReturnType<typeof setTimeout> | undefined;
  let last = -1e9;
  const soon = () => {
    if (now() && performance.now() - last > 200) { last = performance.now(); look(); } // before it's painted
    timer ??= setTimeout(() => { timer = undefined; look(); }, 300);
  };
  const changes: MutationObserver | null = win.MutationObserver
    ? new win.MutationObserver((all: MutationRecord[]) => { if (all.some((m) => !root.contains(m.target))) soon(); }) : null;
  changes?.observe(page.body, { subtree: true, childList: true });
  page.addEventListener('visibilitychange', soon);
  win.addEventListener('resize', soon);
  return () => { changes?.disconnect(); clearTimeout(timer); page.removeEventListener('visibilitychange', soon); win.removeEventListener('resize', soon); };
}

/** Steam's bottom bar as it's drawn: something wide and low at the bottom of the window with a colour of its own. Null when there's none.
 * It's made see-through where our page lies under all of it; only its background, so the button names stay. */
export function findBar(root: HTMLElement): Bar | null {
  try {
    const page = root.ownerDocument;
    const win = page.defaultView!;
    const { innerWidth: width, innerHeight: height } = win;
    const colourOf = (el: Element, part?: string): string | null => {
      const s = win.getComputedStyle(el, part);
      if (s.visibility === 'hidden' || (part && s.content === 'none')) return null;
      // A see-through bar lies over our page, so in its own colour, solid, ours looks the same. Of a gradient the lowest colour counts.
      const seen = [...`${s.backgroundImage} ${s.backgroundColor}`.matchAll(/rgba?\(([^)]*)\)/g)].map((m) => m[1].split(/[\s,/]+/).map(Number))
        .filter(([, , , alpha = 1]) => alpha > 0.05);
      const c = seen[seen.length - 1];
      return c ? `rgb(${c.slice(0, 3).join(', ')})` : null;
    };
    /** Draws an edge although it has no colour of its own: a border, a shadow, or a blur of what's behind it. */
    const hasEdge = (el: Element): boolean => [undefined, '::before', '::after'].some((part) => {
      const s = win.getComputedStyle(el, part);
      if (part && (s.content === 'none' || !s.content)) return false;
      const set = (v?: string) => !!v && v !== 'none';
      return parseFloat(s.borderTopWidth) > 0 || parseFloat(s.borderBottomWidth) > 0 || set(s.boxShadow) || set(s.backdropFilter) || set((s as any).webkitBackdropFilter);
    });
    // What reaches below the window isn't the bar: a list's row, or a page of Steam's that's on its way out.
    const edges: Element[] = [];
    let bar: Bar | null = null; // the last one found is on top
    const parts: Element[] = [];
    let under = true;
    const ours = root.getBoundingClientRect();
    for (const el of page.body.getElementsByTagName('*')) {
      if (root.contains(el)) continue;
      const at = el.getBoundingClientRect();
      if (at.top < height * 0.85 || at.bottom > height + 2 || at.width < width * 0.85) continue;
      const colour = colourOf(el, '::after') ?? colourOf(el, '::before') ?? colourOf(el);
      // #402: thin lines and edges at the top of the bar, which stay to be seen when only its colour goes.
      if (at.height < 8 || at.bottom < height - 2 || !colour) { if (colour ? at.height > 0 : hasEdge(el)) edges.push(el); continue; }
      bar = { colour, height: Math.max(0, ours.bottom - at.top) };
      parts.push(el);
      under &&= ours.bottom >= at.bottom - 2;
    }
    if (bar && under) {
      [...parts, ...edges].forEach((el) => el.setAttribute(CLEAR, ''));
      return { ...(bar as Bar), clear: true };
    }
    return bar;
  } catch { return null; }
}
export function removeStyle(): void {
  pages.forEach((p) => p.getElementById(ID)?.remove());
  pages.clear();
}
