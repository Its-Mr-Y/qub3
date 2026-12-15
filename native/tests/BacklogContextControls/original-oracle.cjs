'use strict';
const fs = require('node:fs'),
  vm = require('node:vm'),
  assert = require('node:assert/strict'),
  path = require('node:path');
const root = path.resolve(__dirname, '../../..');
const b = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
const c = fs.readFileSync(path.join(root, 'public/_partC.js'), 'utf8');
const slice = (src, start, end) => {
  const a = src.indexOf(start),
    z = src.indexOf(end, a + start.length);
  assert(a >= 0 && z > a, start);
  return src.slice(a, z);
};
const els = {};
const element = id =>
  (els[id] ||=
    id === '#controls'
      ? {
          _s: null,
          dataset: {},
          innerHTML: '',
          buttons: [],
          setAttribute() {},
          classList: {
            toggle(n, v) {
              this[n] = v;
            },
          },
          querySelectorAll() {
            return this.buttons;
          },
        }
      : {
          classList: {
            toggle(n, v) {
              this[n] = v;
            },
          },
        });
const state = {
  me: { set: { binds: {}, padSwap: false, showControls: true } },
  P: { alive: true, park: 0 },
  G: { sector: 'hub', released: false, tut: null, engineOff: false },
  K: {},
  overlay: false,
};
const ctx = vm.createContext({
  ...state,
  $: element,
  topOverlay: () => state.overlay || !!(state.G.tut && state.G.tut.i === 4),
  overlayOn: () => state.overlay,
  engineHUD() {},
  esc: x => x,
});
vm.runInContext(
  slice(c, 'const ACTIONS = [', 'const PAD = {') + '\nglobalThis.controlsConfig={BK,BP,refreshBinds,keyName,padName};',
  ctx,
  { timeout: 1000 },
);
vm.runInContext(
  slice(c, 'const PAD = {', 'function pollPad(dt) {') + '\nglobalThis.padConfig={PAD,padActionName,controlHeld};',
  ctx,
  { timeout: 1000 },
);
vm.runInContext(
  slice(b, 'const CTLMAP = [', 'function engineHUD() {') + '\nglobalThis.drawOriginal=controlsHUD;',
  ctx,
  { timeout: 1000 },
);
const scenarios = [
  { id: 'hub-key', sector: 'hub', keys: ['KeyW', 'Mouse0', 'ShiftLeft'] },
  { id: 'arena-key', sector: null, keys: ['KeyX', 'KeyF'] },
  { id: 'haven-pad', sector: 'haven', pad: true, padButtons: [7, 8, 12], lx: -0.4, ly: -0.6, rx: 0.5 },
  { id: 'arena-pad', sector: null, pad: true, padButtons: [4, 10], lx: 0.8, ly: 0.3, ry: -0.5 },
  { id: 'tutorial-0', sector: null, tutorial: 0, keys: ['KeyW'] },
  { id: 'tutorial-3', sector: null, tutorial: 3, keys: ['KeyC'] },
  { id: 'tutorial-4', sector: null, tutorial: 4 },
  { id: 'tutorial-4-pad', sector: null, tutorial: 4, pad: true, rx: 0.6 },
  { id: 'no-controls', sector: 'hub', showControls: false },
  { id: 'dead', sector: 'hub', alive: false },
  { id: 'released', sector: 'hub', released: true },
  { id: 'overlay', sector: 'hub', overlay: true },
  { id: 'swapped-pad', sector: 'hub', pad: true, padSwap: true, ly: -0.2, rx: 0.6 },
  { id: 'remapped', sector: 'hub', keys: ['KeyJ'], binds: { boost: { k: 'KeyJ' }, fire1: { k: 'Mouse4' } } },
];
for (const s of scenarios) {
  const cfg = ctx.controlsConfig,
    pad = ctx.padConfig.PAD,
    el = element('#controls');
  ctx.me.set.binds = JSON.parse(JSON.stringify(s.binds || {}));
  ctx.me.set.padSwap = !!s.padSwap;
  ctx.me.set.showControls = s.showControls !== false;
  cfg.refreshBinds();
  ctx.P.alive = s.alive !== false;
  ctx.G.sector = s.sector;
  ctx.G.released = !!s.released;
  ctx.G.tut = s.tutorial === undefined ? null : { i: s.tutorial };
  state.overlay = !!s.overlay;
  for (const k of Object.keys(ctx.K)) delete ctx.K[k];
  for (const k of s.keys || []) ctx.K[k] = true;
  pad.active = !!s.pad;
  pad.used.clear();
  pad.b = Array(17).fill(false);
  for (const i of s.padButtons || []) pad.b[i] = true;
  pad.lx = s.lx || 0;
  pad.ly = s.ly || 0;
  pad.rx = s.rx || 0;
  pad.ry = s.ry || 0;
  if (s.padButtons?.includes(8) && s.padButtons?.includes(12)) {
    pad.used.add(8);
    pad.used.add(12);
  }
  el._s = null;
  el.buttons = [];
  ctx.drawOriginal();
  s.visible = !!el.classList.on;
  s.rows = (s.visible ? [...el.innerHTML.matchAll(/<div>(.*?)<\/div>/g)] : []).map(x => {
    const buttons = [...x[1].matchAll(/<kbd data-held="([^"]+)" title="([^"]+)">([^<]*)<\/kbd>/g)].map(k => ({
      action: k[1],
      full: k[2],
      short: k[3],
    }));
    return {
      label: x[1]
        .replace(/<kbd[^>]*>[^<]*<\/kbd>/g, '')
        .replace(/^\s*\/\s*/, '')
        .trim(),
      buttons,
    };
  });
  // The original updates held-state in the follow-up querySelectorAll pass.
  el.buttons = s.rows.flatMap(row =>
    row.buttons.map(button => ({
      dataset: { held: button.action },
      classList: {
        toggle(n, v) {
          button.held = v;
        },
      },
    })),
  );
  ctx.drawOriginal();
  if (!s.visible) assert.equal(s.rows.length, 0, s.id);
}
const out = {
  source: 'public/_partB.js CTLMAP/controlsHUD; public/_partC.js ACTIONS/keyName/padActionName/controlHeld/padHeld',
  scenarios,
};
fs.writeFileSync(path.join(__dirname, 'oracle.json'), JSON.stringify(out, null, 2) + '\n');
console.log('source-executed browser context rows', scenarios.map(s => s.id + ':' + s.rows.length).join(' '));
