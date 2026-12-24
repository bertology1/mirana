// Other plugins that change Steam's Home and Library, with Decky's own patch helpers. The one for SteamGridDB's square artwork looks for
// Steam's row of games in the page and breaks when it isn't there. An error there is above our own guard: the whole page goes.
import assert from 'node:assert/strict';
import { afterEach, beforeEach, test } from 'node:test';
import './thaw.mjs';
import { afterPatch } from '../node_modules/@decky/ui/dist/utils/patcher.js';
import { $, app, leaveHome, openHome, openLibrary, otherPlugin, resetSteam, start, steam, stop, tiles, wait } from './steam.mjs';

let plugin = null;
let undo = [];
const onError = console.error;
const onDebug = console.debug;
beforeEach(() => { localStorage.clear(); localStorage.setItem('game-atlas.update-check', String(Date.now())); steam.folders = []; undo = []; console.error = console.debug = () => {}; resetSteam([app(1, 1), app(2, 2), app(3, 3)]); });
afterEach(async () => { if (plugin) await stop(plugin); plugin = null; steam.deckyWraps = false; console.error = onError; console.debug = onDebug; });

const wrap = (node) => { if (!node.type.__DECKY_WRAPPED) node.type = { ...node.type, __DECKY_WRAPPED: true }; }; // wrapReactType
const patch = (...a) => { const p = afterPatch(...a); undo.push(p); return p; };
const look = (_, ret) => { wrap([ret].flat().find((n) => n?.props?.showBackground)); return ret; }; // throws in a page that isn't Steam's
const styles = {
  'copies the page, then looks inside': (_, ret) => { wrap(ret); patch(ret.type, 'type', look); return ret; },
  'looks inside without copying': (_, ret) => { patch(ret.type, 'type', look); return ret; },
  'goes two steps in': (_, ret) => { patch(ret, 'type', (__, inner) => { wrap(inner); patch(inner.type, 'type', look); return inner; }); return ret; },
};
for (const deckyWraps of [true, false]) {
  for (const [style, handler] of Object.entries(styles)) {
    for (const [path, open] of [['/library/home', openHome], ['/library', openLibrary]]) {
      test(`${path}: a plugin that ${style}${deckyWraps ? '' : ', given the page itself'}`, async () => {
        steam.deckyWraps = deckyWraps;
        plugin = await start();
        await otherPlugin(path, (route) => { patch(route.children, 'type', handler); return route; });
        await open(); // no wait: it may not even fail for a moment
        assert.equal(tiles().length, 3);
        await wait(1700);
        assert.equal(tiles().length, 3);
        assert.ok($('.ga-tile') === document.activeElement);
        await leaveHome();
        for (const p of undo) p.unpatch(); // neither throws nor hangs
        await open();
        assert.equal(tiles().length, 3);
      });
    }
  }
}
