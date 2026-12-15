'use strict';
// Execute untouched browser renderSB/act/padHeld on admitted original Node info(s).
// Graphics and DOM only are stubbed; no player, API, test fixture server or save.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../../..');
const b = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
const input = fs.readFileSync(path.join(root, 'public/_partC.js'), 'utf8');
const catalog = JSON.parse(
  fs.readFileSync(path.join(root, 'native/Unity/Assets/Resources/service-catalog.json'), 'utf8'),
);
const recording = JSON.parse(fs.readFileSync(process.argv[2], 'utf8'));
assert.equal(recording.syntheticDisposable, true);
assert.equal(recording.fullMatch.mode, 'duel');
function extract(text, start, end) {
  const a = text.indexOf(start),
    z = text.indexOf(end, a + start.length);
  assert.ok(a >= 0 && z > a, 'original source extraction anchors');
  return text.slice(a, z);
}
const players = recording.fullMatch.ships.map(p => ({ ...p, kills: p.k, assists: p.a, deaths: p.d, caps: p.c }));
const own = players.find(p => p.id === recording.fullMatch.you);
const G = {
  mode: 'duel',
  sector: null,
  myTeam: own.team,
  score: recording.fullMatch.sc,
  ships: players,
  byId: new Map(players.map(p => [p.id, p])),
};
const board = vm.runInNewContext(
  extract(input, 'const ACTIONS = [', '\nconst PADNAMES = [') + '\nACTIONS.find(a => a[0] === "board")',
);
assert.ok(board && board[1] === 'Scoreboard (hold)' && board[2] === 'Tab' && board[3] === 8);
const PAD = { b: [], used: new Set() },
  K = {},
  BK = { board: board[2] },
  BP = { board: board[3] };
const el = { sbp: { innerHTML: '' } };
const ctx = {
  G,
  P: own,
  PAD,
  K,
  BK,
  BP,
  el,
  S: { SECTORS: {} },
  HULLS: catalog.HULLS,
  WEAPONS: catalog.WEAPONS,
  SHIELDS: catalog.SHIELDS,
  ALLYC: '#3ee8d2',
  ENEMYC: '#ff5a4c',
  esc: s => String(s).replaceAll('&', '&amp;').replaceAll('<', '&lt;'),
};
vm.createContext(ctx);
vm.runInContext(extract(input, 'function padDown(', '\nfunction padBindingEdge('), ctx);
vm.runInContext(extract(input, 'function act(a) {', '\nconst padEdge'), ctx);
vm.runInContext(extract(b, 'function renderSB() {', '\n// ---------- menus'), ctx);
const held = () => !!vm.runInContext("act('board')", ctx);
const pad = new Array(17).fill(false);
assert.equal(held(), false);
K[board[2]] = true;
const keyHeld = held();
K[board[2]] = false;
PAD.b = pad;
pad[8] = true;
const padHeld = held();
PAD.used.add(8);
const consumed = held();
PAD.used.clear();
pad[8] = false;
const released = held();
assert.deepEqual([keyHeld, padHeld, consumed, released], [true, true, false, false]);
vm.runInContext('renderSB()', ctx);
const html = el.sbp.innerHTML;
assert.ok(html.includes('Your wing') && html.includes('Enemy wing') && html.includes('Loadout'));
// Execute additional accepted catalog combinations with real browser renderer.
const loads = [
  { hull: 'frigate', wep: 'rocket', wep2: 'mag', shd: 'adaptive' },
  { hull: 'fighter', wep: 'laser', wep2: 'kinetic', shd: 'refractor' },
];
const layout = loads.map(lo => {
  players[0].lo = lo;
  vm.runInContext('renderSB()', ctx);
  const label =
    catalog.HULLS[lo.hull].name.split(' ').pop() +
    ' · ' +
    catalog.WEAPONS[lo.wep].type +
    '/' +
    catalog.WEAPONS[lo.wep2].type +
    ' · ' +
    catalog.SHIELDS[lo.shd].type +
    ' shield';
  assert.ok(el.sbp.innerHTML.includes(label), 'source-rendered loadout');
  return { lo, label };
});
if (process.argv.length !== 4) throw Error('recording and output paths required');
fs.writeFileSync(
  process.argv[3],
  JSON.stringify({
    sourceExecuted: true,
    syntheticDisposable: true,
    defaultKeyboard: board[2],
    defaultPad: board[3],
    keyHeld,
    padHeld,
    consumed,
    released,
    own: recording.fullMatch.you,
    mid: recording.fullMatch.mid,
    html,
    layout,
  }) + '\n',
);
console.log('PASS original browser held keyboard/unchorded View and catalog-backed scorecard');
