'use strict';
// Offline oracle: executes original generators/collide/hitsWorld, never copied collision math.
// --verify is read-only. --record is deliberate and still refuses unreviewed source drift.
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const { execFileSync } = require('node:child_process');
const T = require('three');
const root = path.resolve(__dirname, '../..');
const sha = bytes => crypto.createHash('sha256').update(bytes).digest('hex');
const pins = Object.freeze({
  shared: '5226c7ee24f0055999e4fc8ecaf188d3974025b475e134e772d730df615c05aa',
  worldSerializer: 'cab7f7b32df40cab40e4acfcfe82472cb667f84b02d2acf7e1c3b27d5859c2bf',
});
function pinned(bytes, expected, label) {
  assert.equal(sha(bytes), expected, label + ' source drift: review, do not blindly regenerate');
}
const sharedBytes = fs.readFileSync(path.join(root, 'shared.js'));
pinned(sharedBytes, pins.shared, 'shared.js');
// Execute the real accepted baseline serializer, not a copied model and not the
// proposed transport under test. This keeps collision references independent of
// legitimate additive 1.3 serializer changes. A checkout without the accepted git
// object fails explicitly rather than silently substituting current source.
const acceptedBase = '9ac3bf9ea9b8f40c06e4a13d020502f6c9a4bb1a';
const protocol = execFileSync('git', ['show', acceptedBase + ':native-protocol.cjs'], { cwd: root, encoding: 'utf8' });
const start = protocol.indexOf('function* world(S, M) {');
const end = protocol.indexOf('\nmodule.exports', start);
assert(start >= 0 && end > start, 'world serializer extraction layout');
const serializerSource = protocol.slice(start, end);
pinned(serializerSource, pins.worldSerializer, 'world serializer');
const serialize = vm.runInNewContext('(' + serializerSource + ')', {}, { timeout: 1000 });
const S = require('../../shared.js')(T);
const V = a => new T.Vector3(...a);
const cell = (a, i) => Array.from(a.vox.slice(i * 4, i * 4 + 3));
const worldPoint = (a, local) => a.c.clone().add(V(local).multiplyScalar(S.AST_V));
const state = s => ({ p: s.pos.toArray(), v: s.vel.toArray(), radius: s.r });
const bytesOf = a => Buffer.from(a.vox.buffer, a.vox.byteOffset, a.vox.byteLength);
let mid = 8100;

function record(mode) {
  const cfg = S.SECTORS[mode];
  const field = S.genField(cfg.seed, cfg);
  const hulks = S.genHulks(cfg.seed, cfg, field);
  assert.equal(field.length, cfg.n, 'seeded asteroid count');
  assert.equal(hulks.length, cfg.hulks, 'seeded hulk count');
  const asteroid = field.find(a => !S.voxSolid(a, null, 0, 0, 0));
  assert(asteroid, 'seeded field must contain a real hollow asteroid');
  const bodies = [asteroid, hulks[0]];
  const cases = [],
    sweeps = [],
    occupancy = [];
  // Keep physical world bodies unmodified; extra metadata is a fixture annotation for
  // proposed World.Mine tests, not an assertion that the 1.2 serializer supplies it.
  const wire = [...serialize(S, { id: ++mid, mode, bound: cfg.size, rocks: bodies, gates: [] })];
  for (const m of wire)
    if (m.body) {
      const a = bodies[m.body.id];
      Object.assign(m.body, { sourceKind: a.hulk ? 'hulk' : 'asteroid', sourceId: a.id });
    }
  function collision(name, bi, local, velocity, radius = 0.22, gone = [], options = {}) {
    const original = bi === null ? null : bodies[bi];
    const shift = V(options.shift || [0, 0, 0]);
    const a = original && { ...original, c: original.c.clone().add(shift) };
    const rocks = a ? [a] : [];
    const s = { pos: a ? worldPoint(a, local) : V(local), vel: V(velocity), r: radius };
    const initial = state(s),
      crashes = [];
    const mined = a ? new Map([[a.id, new Set(gone)]]) : null;
    const bound = options.bound || cfg.size;
    S.collide(s, rocks, amount => crashes.push(amount), bound, mined);
    const test = {
      name,
      body: bi,
      shift: shift.toArray(),
      bound,
      mined: gone,
      restoreIndex: options.restoreIndex ?? null,
      initial,
      expected: state(s),
      crashes,
    };
    cases.push(test);
    return test;
  }
  function sweep(name, bi, qLocal, pLocal, gone = [], shift = [0, 0, 0]) {
    const original = bodies[bi],
      a = { ...original, c: original.c.clone().add(V(shift)) };
    const q = worldPoint(a, qLocal),
      p = worldPoint(a, pLocal);
    const mined = new Map([[a.id, new Set(gone)]]);
    sweeps.push({
      name,
      body: bi,
      q: q.toArray(),
      p: p.toArray(),
      mined: gone,
      hit: S.hitsWorld(p, [a], mined, q),
      endpointHit: S.hitsWorldPt(p, [a], mined),
    });
  }
  for (let bi = 0; bi < bodies.length; bi++) {
    const a = bodies[bi],
      kind = a.hulk ? 'hulk' : 'asteroid';
    const all = Array.from({ length: a.vox.length / 4 }, (_, i) => i);
    const first = cell(a, 0);
    const solid = collision(kind + '/cell-centre-tie-normal', bi, first, [-70, -20, 15]);
    const mined = collision(kind + '/mined-cell-centre', bi, first, [-70, -20, 15], 0.22, [0]);
    assert.notDeepEqual(solid.initial.p, solid.expected.p, kind + ' solid collision must exercise push');
    if (a.hulk) assert.deepEqual(mined.expected, solid.expected, 'source hulks ignore mined entries');
    else assert.deepEqual(mined.initial, mined.expected, 'source mined single cell must open');
    collision(kind + '/restored-cell-centre', bi, first, [-70, -20, 15], 0.22, [], { restoreIndex: 0 });
    const ordinal = Math.floor(a.vox.length / 8),
      middle = cell(a, ordinal);
    collision(kind + '/nonzero-ordinal-solid', bi, middle, [-43, 26, -19]);
    const removedMiddle = collision(kind + '/nonzero-ordinal-mined', bi, middle, [-43, 26, -19], 0.22, [ordinal]);
    if (!a.hulk)
      assert.deepEqual(removedMiddle.initial, removedMiddle.expected, 'nonzero source ordinal opens the selected cell');
    collision(kind + '/nonzero-ordinal-restored', bi, middle, [-43, 26, -19], 0.22, [], { restoreIndex: ordinal });
    collision(kind + '/all-mined', bi, first, [31, 7, -49], 0.22, all);
    // Extremal real source cells expose six outward faces, six inward normals, and
    // exact tangency/outside cases without replacing the asteroid with a made-up cube.
    for (let axis = 0; axis < 3; axis++)
      for (const sign of [-1, 1]) {
        let index = 0;
        for (let i = 1; i < a.vox.length / 4; i++)
          if (a.vox[i * 4 + axis] * sign > a.vox[index * 4 + axis] * sign) index = i;
        const c = cell(a, index),
          velocity = [0, 0, 0];
        velocity[axis] = -sign * 40;
        for (const [suffix, offset] of [
          ['inside-face', 0.48],
          ['overlap', 0.6],
          ['outside', 0.66],
        ]) {
          const local = [...c];
          local[axis] += sign * offset;
          collision(`${kind}/${axis}/${sign}/${suffix}`, bi, local, velocity);
        }
        for (const epsilon of [-1e-8, 0, 1e-8]) {
          const tangent = [...c];
          tangent[axis] += sign * (1 + epsilon);
          collision(`${kind}/${axis}/${sign}/tangent/${epsilon}`, bi, tangent, velocity, 0.75);
        }
        const local = [...c];
        local[axis] += sign * 0.6;
        collision(
          `${kind}/${axis}/${sign}/moving-away`,
          bi,
          local,
          velocity.map(n => -n),
        );
      }
    collision(
      kind + '/corner-diagonal',
      bi,
      first.map(n => n + 0.58),
      [-37, -29, -43],
      0.4,
    );
    collision(kind + '/far-origin-centre', bi, first, [-70, -20, 15], 0.22, [], {
      shift: [1e9, -1e9, 1e9],
      bound: 1e12,
    });
    collision(
      kind + '/far-origin-corner',
      bi,
      first.map(n => n + 0.58),
      [-37, -29, -43],
      0.4,
      [],
      { shift: [1e9, -1e9, 1e9], bound: 1e12 },
    );
    collision(kind + '/far-origin-mined', bi, first, [-70, -20, 15], 0.22, [0], {
      shift: [1e9, -1e9, 1e9],
      bound: 1e12,
    });
    // An actual absent source cell inside each body's broadphase prevents a sphere
    // approximation from passing. Hulks contain flyable interiors.
    let empty = null;
    for (let x = -3; x <= 3 && !empty; x++)
      for (let y = -3; y <= 3 && !empty; y++)
        for (let z = -3; z <= 3 && !empty; z++) if (!S.voxSolid(a, null, x, y, z)) empty = [x, y, z];
    assert(empty, kind + ' selected source body must contain a hollow cell');
    const hollow = collision(kind + '/actual-empty-cell', bi, empty, [10, 0, -10], 0.1);
    assert.deepEqual(hollow.initial, hollow.expected, 'empty cell is not spherical solid');
    for (const [label, coords, gone] of [
      ['solid', first, []],
      ['removed', first, [0]],
      ['empty', empty, []],
    ])
      occupancy.push({
        body: bi,
        cell: coords,
        mined: gone,
        solid: S.voxSolid(a, new Set(a.hulk ? [] : gone), ...coords),
      });
    // Long segment traverses a real body even when both endpoints miss; no native
    // projectile/sweep API exists at this checkpoint, so these remain source-only.
    const q = [...first],
      p = [...first];
    q[0] -= (a.r * 2) / S.AST_V;
    p[0] += (a.r * 2) / S.AST_V;
    sweep(kind + '/through-body', bi, q, p);
    sweep(kind + '/through-all-mined', bi, q, p, all);
    sweep(kind + '/single-cell-point', bi, first, first, [0]);
    sweep(kind + '/far-origin-through', bi, q, p, [], [1e9, -1e9, 1e9]);
  }
  // Bound uses absolute radial length, including y; positions are clamped only
  // beyond bound+150. These tests do not execute Flight or duplicate movement.
  for (const extra of [-0.01, 0, 0.01, 149.99, 150, 150.01, 275]) {
    collision('bound/x/' + extra, null, [cfg.size + extra, 0, 0], [90, 4, -12], 2);
    collision(
      'bound/diagonal/' + extra,
      null,
      V([1, -2, 3])
        .normalize()
        .multiplyScalar(cfg.size + extra)
        .toArray(),
      [-9, 20, 55],
      2,
    );
  }
  // Shared collide always retains the original torus, even outside Hub.
  collision('torus/top', null, [S.RING.R, S.RING.r + 0.2, 0], [0, -40, 0], 0.5);
  const through = sweeps.find(x => x.name === 'asteroid/through-body');
  assert(through.hit && !through.endpointHit, 'source swept/point negative control must differ');
  return {
    schema: 1,
    pins,
    mode,
    seed: cfg.seed,
    sourceCounts: { asteroids: field.length, hulks: hulks.length },
    voxelSize: S.AST_V,
    sourceBodies: bodies.map((a, id) => ({
      id,
      sourceId: a.id,
      sourceKind: a.hulk ? 'hulk' : 'asteroid',
      position: a.c.toArray(),
      radius: a.r,
      voxels: a.vox.length / 4,
      voxSha256: sha(bytesOf(a)),
    })),
    wire,
    cases,
    occupancy,
    sweeps,
    nativeSweepCoverage: false,
  };
}

function verify(actual, expected, label) {
  assert.equal(actual, expected, label + ' differs: inspect before deliberate recording');
}
const args = process.argv.slice(2);
assert(
  args.every(x => ['--verify', '--record', '--negative-controls'].includes(x)),
  'Unknown option',
);
assert(!(args.includes('--verify') && args.includes('--record')), 'Choose verify or record, not both');
let count = 0,
  sweeps = 0;
for (const mode of ['haven', 'drift', 'rim']) {
  const fixture = record(mode);
  const bytes = JSON.stringify(fixture) + '\n';
  const file = path.join(root, `native/fixtures/sector-collision-${mode}.json`);
  if (args.includes('--record')) fs.writeFileSync(file, bytes);
  else verify(fs.readFileSync(file, 'utf8'), bytes, mode + ' collision fixture');
  count += fixture.cases.length;
  sweeps += fixture.sweeps.length;
  if (args.includes('--negative-controls')) {
    const changed = JSON.parse(bytes);
    changed.cases[0].expected.p[0] += 0.01;
    assert.throws(() => verify(JSON.stringify(changed) + '\n', bytes, 'corrupt expected position'));
    const geometry = JSON.parse(bytes);
    geometry.wire.find(x => x.vox).vox[0] += 1;
    assert.throws(() => verify(JSON.stringify(geometry) + '\n', bytes, 'corrupt seeded voxel'));
  }
}
if (args.includes('--negative-controls')) {
  assert.throws(() => pinned(Buffer.concat([sharedBytes, Buffer.from(' ')]), pins.shared, 'mutated shared'));
  assert.throws(() => pinned(serializerSource.replace('4096', '4092'), pins.worldSerializer, 'mutated serializer'));
  console.log('PASS source-hash, expected-position and source-geometry negative controls');
}
console.log(
  `${args.includes('--record') ? 'RECORDED' : 'PASS'} original shared collision: ${count} ship cases; ${sweeps} SOURCE-ONLY sweep cases (native sweep not implemented)`,
);
