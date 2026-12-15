'use strict';
// Pure actual shared.js data/original market source contract; never opens a service.
const fs = require('node:fs');
const crypto = require('node:crypto');
const path = require('node:path');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../../..');
const sha = crypto
  .createHash('sha256')
  .update(fs.readFileSync(root + '/shared.js'))
  .digest('hex');
assert.equal(sha, '5226c7ee24f0055999e4fc8ecaf188d3974025b475e134e772d730df615c05aa');
const S = require(root + '/shared.js')({ Vector3: class {}, Quaternion: class {}, Euler: class {}, Matrix4: class {} });
const catalog = JSON.parse(fs.readFileSync(root + '/native/Unity/Assets/Resources/service-catalog.json'));
for (const key of ['FINISHES', 'PAINTS', 'PAINT_TIERS', 'PAINT_CASES']) assert.deepEqual(catalog[key], S[key], key);
assert.equal(catalog.hash, sha);
const art = JSON.parse(fs.readFileSync(root + '/native/Unity/Assets/Resources/OriginalArt/catalog.json'));
assert.deepEqual(art.paints, S.PAINTS, 'original voxel paint palette must match station inventory');
assert.deepEqual(art.finishes, S.FINISHES, 'voxel finish patterns must match original source');
assert.deepEqual(Object.keys(art.hulls).sort(), Object.keys(S.HULLS).sort());
const market = fs.readFileSync(root + '/public/_market.js', 'utf8');
for (const contract of [
  'finish?.tier ?? 3',
  'possible Mk I–V',
  'if (!available.includes(G.previewFinish))',
  "skin: ''",
  '[slot]: info.index',
  'data-preview-finish',
  'me.wreckTrip',
  'me.finishes?.includes(k)',
])
  assert.ok(market.includes(contract), 'original browser fragment changed: ' + contract);
const finishes = Object.keys(S.FINISHES),
  cases = Object.keys(S.PAINT_CASES);
assert.equal(finishes.length, 56);
assert.equal(cases.length, 3);
const vault = Object.fromEntries([...finishes, ...cases, 'hunterGlow', 'wreckLead'].map((id, i) => [id, i + 1]));
const lo = { ...S.DEFLO, hull: 'fighter', skin: 'frog', paint: 0, trim: 6 };
const profile = { vault, finishes: finishes.filter((_, i) => i % 2 === 0).concat(['hunterGlow']), wreckTrip: true, lo };
const items = [...finishes, ...cases, 'hunterGlow', 'wreckLead'].map(id => {
  const it = S.FINISHES[id],
    collected = profile.finishes.includes(id);
  const [mk, rarity] = S.PAINT_TIERS[it?.tier ?? 3];
  return {
    id,
    name: S.NAMES2[id],
    count: vault[id],
    kind: it ? 'finish' : S.PAINT_CASES[id] ? 'sealed' : id === 'hunterGlow' ? 'engine glow' : 'salvage lead',
    tier: it || id === 'hunterGlow' ? mk : null,
    rarity: it || id === 'hunterGlow' ? rarity : null,
    swatch: it ? S.PAINTS[it.index][1] : id === 'hunterGlow' ? '#ffa347' : null,
    detail: it
      ? `${it.finishName} · Hull, trim and landing gear`
      : S.PAINT_CASES[id]
        ? `Unidentified ${S.PAINT_CASES[id][0]} paint · possible Mk I–V; contents unknown`
        : id === 'hunterGlow'
          ? 'Engine glow'
          : 'Drift wreck coordinates',
    action: S.PAINT_CASES[id] ? 'identify' : id === 'wreckLead' ? 'plot' : 'unlock',
    state: S.PAINT_CASES[id]
      ? 'Identify'
      : id === 'wreckLead'
        ? 'Route plotted'
        : collected
          ? 'Already collected'
          : 'Unlock',
    collected: it || id === 'hunterGlow' ? collected : false,
    request: !S.PAINT_CASES[id] && id !== 'wreckLead' ? !collected : S.PAINT_CASES[id] ? true : false,
    preview: !!it,
  };
});
const payload = {
  sha,
  profile,
  items,
  previews: finishes.map(id => ({
    id,
    hull: { ...lo, skin: '', paint: S.FINISHES[id].index },
    trim: { ...lo, skin: '', trim: S.FINISHES[id].index },
  })),
};
fs.writeFileSync(__dirname + '/expected.json', JSON.stringify(payload));
console.log(
  `finish source oracle PASS ${finishes.length} finish keys + ${cases.length} sealed families, Hunter glow and wreck lead`,
);
