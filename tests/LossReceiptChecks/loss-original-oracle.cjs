'use strict';
// Run the unmodified source server loss writer and the unmodified browser menu
// formatter under isolated fixtures. The resulting JSON is compared with C#.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const root = path.resolve(__dirname, '../..');
const S = require(path.join(root, 'shared.js'))(require('three'));
const browser = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
const market = fs.readFileSync(path.join(root, 'public/_market.js'), 'utf8');
const server = fs.readFileSync(path.join(root, 'server.js'), 'utf8');
function take(src, a, b) {
  const start = src.indexOf(a),
    end = src.indexOf(b, start + a.length);
  if (start < 0 || end < 0) throw Error('original source marker missing: ' + a);
  return src.slice(start, end);
}
const writer = take(
  server,
  '    const cargo = {};\n    for (const k of S.VAULT_KEYS)',
  '    if (wreck) {\n      ledger(',
);
if (!writer.includes('p.lastRimLoss = { dropped: { ...cargo }, kept };')) throw Error('original loss writer changed');
const formatter = take(browser, 'function renderRimReceipt() {', '\nfunction renderMenu()');
const postName = take(market, 'const postName =', '\nconst postCatalog');
const rows = [];
for (const cargo of [{ ferrite: 3, [S.FISH_KEYS[0]]: 2 }, {}, { lumen: 7 }]) {
  const p = {
    cargo: { ...cargo },
    fit: { tool: 'mlaser2', gun1: 'cargo1', gun2: 'cargo1' },
    bait: { item: 'worm', n: 4 },
    fieldCargo: {},
  };
  const s = { pos: { x: 1, y: 2, z: 3 } };
  const run = new Function('S', 'p', 's', 'looter', writer);
  run.call(
    {
      wreck() {
        return null;
      },
    },
    S,
    p,
    s,
    null,
  );
  rows.push({ kind: 'server', loss: p.lastRimLoss, cargoAfter: p.cargo });
}
const cases = [
  ...rows.map(row => ({ kind: 'hub', loss: row.loss, sector: 'hub' })),
  {
    kind: 'named',
    loss: { dropped: { ferrite: 2, cargo1: 3, notInCatalog: 1, '2': 7, '1': 4 }, kept: {} },
    sector: 'hub',
  },
  { kind: 'empty', loss: { dropped: {}, kept: {} }, sector: 'hub' },
  { kind: 'rim', loss: rows[0].loss, sector: 'rim' },
  { kind: 'missing', loss: null, sector: 'hub' },
];
for (const c of cases) {
  const dom = { '#rim-loss': {}, '#rim-dropped': {}, '#rim-kept': {} };
  const ctx = { S, me: { lastRimLoss: c.loss }, G: { sector: c.sector }, $: id => dom[id] };
  vm.createContext(ctx);
  vm.runInContext(postName + '\n' + formatter + '\nrenderRimReceipt();', ctx);
  c.expected = {
    hidden: dom['#rim-loss'].hidden,
    dropped: dom['#rim-dropped'].textContent ?? null,
    kept: dom['#rim-kept'].textContent ?? null,
  };
}
fs.writeFileSync(process.argv[2], JSON.stringify({ rows, cases }, null, 2) + '\n');
console.log('PASS original server loss writer and original browser receipt (' + cases.length + ' cases)');
