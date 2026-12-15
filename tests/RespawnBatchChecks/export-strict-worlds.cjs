'use strict';
// Use the ORIGINAL browser world exporter, not a handmade strict metadata shim.
// Output is disposable; original browser, Node, protocol and oracle inputs are read only.
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../..');
const T = require('three');
const S = require(path.join(root, 'shared.js'))(T);
const N = require(path.join(root, 'native-protocol.cjs'));
const oracle = JSON.parse(fs.readFileSync(path.join(root, 'native/fixtures/sector-movement.json')));
const worlds = {};
for (const section of oracle.sections) {
  const cfg = S.SECTORS[section.mode];
  const field = S.genField(cfg.seed, cfg);
  const hulks = S.genHulks(cfg.seed, cfg, field);
  const rocks = [field.find(a => a.idx && a.vox.length), hulks.find(a => a.idx && a.vox.length)];
  const frames = [
    ...N.world(
      S,
      {
        id: section.world[0].mid,
        mode: section.mode,
        sector: section.mode,
        bound: cfg.size,
        rocks,
        clouds: [],
        gates: cfg.gates.map(g => ({ ...g, p: new T.Vector3(...g.p) })),
      },
      { minor: 3, features: ['sector-travel'] },
    ),
  ];
  assert.deepEqual(
    frames.filter(x => x.vox).map(x => x.vox),
    section.world.filter(x => x.vox).map(x => x.vox),
  );
  assert.deepEqual(
    frames.filter(x => x.body).map(x => [x.body.p, x.body.r]),
    section.world.filter(x => x.body).map(x => [x.body.p, x.body.r]),
  );
  worlds[section.mode] = frames;
}
const out = process.argv[2];
if (!out) throw new Error('output JSON path required; do not modify source fixtures');
fs.writeFileSync(
  out,
  JSON.stringify({
    synthetic: true,
    source: 'current original JS generator, exact original packed/pose oracle checks',
    worlds,
  }),
);
console.log('PASS three original-exporter strict worlds; packed cells and body poses equal original movement oracle');
