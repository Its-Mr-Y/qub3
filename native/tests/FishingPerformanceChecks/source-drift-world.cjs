'use strict';
// Executes the ORIGINAL shared.js generator and native-protocol world encoder; deterministic
// real Drift settings (110 asteroid fields, 3 hulks), not a synthetic zero-body scene.
const fs = require('fs');
const path = require('path');
const crypto = require('crypto');
const root = path.resolve(__dirname, '../../..');
const three = require('/home/freehand/qub3-native-actors/node_modules/three/build/three.cjs');
const S = require(path.join(root, 'shared.js'))(three);
const wire = require(path.join(root, 'native-protocol.cjs'));
const cfg = S.SECTORS.drift;
const field = S.genField(cfg.seed, cfg);
const hulks = S.genHulks(cfg.seed, cfg, field);
if (field.length !== 110 || hulks.length !== 3) throw Error('Drift generator count changed');
const match = {
  id: 77,
  mode: 'drift',
  sector: 'drift',
  bound: cfg.size,
  rocks: [...field, ...hulks],
  clouds: [],
  gates: cfg.gates.map(g => ({ p: new three.Vector3(...g.p), to: g.to })),
};
const protocol = { name: wire.NAME, major: 1, minor: 5, features: ['sector-travel'] };
const frames = [...wire.world(S, match, protocol)];
const data = {
  source: 'actual original shared.js genField/genHulks and native-protocol.cjs world()',
  sha: Object.fromEntries(
    ['shared.js', 'native-protocol.cjs'].map(f => [
      f,
      crypto
        .createHash('sha256')
        .update(fs.readFileSync(path.join(root, f)))
        .digest('hex'),
    ]),
  ),
  counts: {
    bodies: match.rocks.length,
    fields: field.length,
    hulks: hulks.length,
    voxels: frames[0].voxelIntegers / 4,
    frames: frames.length,
  },
  frames,
};
fs.writeFileSync(process.argv[2], JSON.stringify(data));
console.log(JSON.stringify({ sha: data.sha, counts: data.counts }));
