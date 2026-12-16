'use strict';
// Actual shared simulation, browser applyCmd, and native world stream. No copied integrator.
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const T = require('three');
const S = require('../shared.js')(T);
const N = require('../native-protocol.cjs');
const root = path.resolve(__dirname, '..');
const V = (x = 0, y = 0, z = 0) => new T.Vector3(x, y, z);
const dt = 1 / 60;
const near = (a, b, eps = 1e-9) => assert(Math.abs(a - b) <= eps, `${a} != ${b}`);
const vec = (a, b, eps = 1e-9) => a.toArray().forEach((v, i) => near(v, b.toArray()[i], eps));
const finite = a => assert(a.toArray().every(Number.isFinite), 'non-finite vector');
function body(list, id = 0, c = V(400, 300, 0)) {
  const a = { ...S.packVox(list), id, c, n: list.length / 4 };
  a.n = a.vox.length / 4;
  S.astRadius(a, null);
  a.r0 = a.r;
  return a;
}
const world = (rocks, sector = 'gravlab', mined = new Map()) => ({
  sector,
  rocks,
  mined,
  cfg: S.SECTORS[sector],
  gravityScale: S.SECTORS[sector]?.gravityScale,
});
const command = (extra = {}) => ({
  yaw: 0,
  pitch: 0,
  roll: 0,
  strafe: 0,
  lift: 0,
  boost: false,
  brake: false,
  engineOff: true,
  gearDown: false,
  throttleStop: false,
  ...extra,
});
function ship(p, v = V()) {
  const s = S.newShip({ id: 99, lo: S.cleanLo({ hull: 'fighter' }), human: {}, hub: false, alive: true });
  s.pos.copy(p);
  s.vel.copy(v);
  s.thr = 0;
  s.q.identity();
  return s;
}
function edit(a, vi, removed, w) {
  let gone = w.mined.get(a.id);
  if (!gone) w.mined.set(a.id, (gone = new Set()));
  if (removed) gone.add(vi);
  else gone.delete(vi);
  S.gravityEdit(a, vi, removed, w.sector);
  S.astRadius(a, gone);
}
function brute(a, gone, sector) {
  let mass = 0;
  const moment = V();
  for (let vi = 0; vi < a.n; vi++) {
    if (gone?.has(vi)) continue;
    const k = vi * 4,
      w = S.VOXEL_DENSITY[S.voxelMaterial(sector, a.id, vi, a.vox[k + 3], a.hulk)];
    mass += w;
    moment.x += a.vox[k] * w;
    moment.y += a.vox[k + 1] * w;
    moment.z += a.vox[k + 2] * w;
  }
  return { mass, moment, center: mass ? a.c.clone().addScaledVector(moment, 1.5 / mass) : a.c.clone() };
}
let lab;
const field = () => (lab ||= S.genField(S.SECTORS.gravlab.seed, S.SECTORS.gravlab));

test('exact material weights, ore identity, mass and voxel-weighted center', () => {
  assert.deepEqual(S.VOXEL_DENSITY, {
    rock: 1,
    ferrite: 3,
    lumen: 4,
    pyrene: 6,
    aetherium: 8,
    solarium: 10,
    qubite: 12,
    voidstone: 16,
  });
  const a = body([-2, 0, 0, 0, 0, 2, 0, 1, 4, 0, 0, 3]);
  const m = S.gravityMass(a, null, 'haven');
  assert.equal(m.mass, 19);
  vec(m.moment, V(42, 8, 0));
  vec(m.center, a.c.clone().add(V(63 / 19, 12 / 19, 0)));
  // Preserve the exact existing zone ore rules, now shared by mining and gravity.
  for (const sector of ['hub', 'haven', 'abyss', 'drift', 'foundry', 'reach', 'rim'])
    for (let id = 0; id < 5; id++)
      for (let vi = 0; vi < 256; vi++)
        for (let ore = 0; ore < 4; ore++) {
          const h = ((id * 73 + vi * 137) & 255) / 256;
          let want = S.ORES[ore];
          if (ore >= 2 && ['abyss', 'drift'].includes(sector) && (ore >= 3 || h < 0.58)) want = 'aetherium';
          else if (ore >= 2 && ['foundry', 'reach'].includes(sector) && (ore >= 3 || h < 0.65)) want = 'solarium';
          else if (ore >= 3 && sector === 'rim' && h < 0.58) want = 'voidstone';
          assert.equal(S.voxelMaterial(sector, id, vi, ore), want);
        }
  const materials = new Set(Array.from({ length: 4 }, (_, vi) => S.voxelMaterial('gravlab', 0, vi, 2)));
  assert.deepEqual([...materials].sort(), ['aetherium', 'qubite', 'solarium', 'voidstone']);
  const hulk = body([0, 0, 0, 0, 1, 0, 0, 1, 2, 0, 0, 2, 3, 0, 0, 3, 4, 0, 0, 4]);
  hulk.hulk = true;
  assert.equal(S.gravityMass(hulk, null, 'gravlab').mass, 23);
});

test('mining reduces pull, moves CoM, and incremental additions restore exact mass', () => {
  const a = body([-4, 0, 0, 0, 0, 0, 0, 0, 4, 0, 0, 3]),
    w = world([a]);
  const p = a.c.clone().add(V(100, 50, 0));
  const before = S.gravityAt(p, w).length(),
    center = S.gravityMass(a, null, 'gravlab').center.clone();
  const original = brute(a, null, 'gravlab');
  edit(a, 2, true, w);
  const after = S.gravityAt(p, w).length(),
    m = S.gravityMass(a, w.mined.get(a.id), 'gravlab');
  assert(after < before * 0.6, 'ore removal must measurably weaken the well');
  assert(m.center.x < center.x - 2, 'asymmetric removal must move CoM');
  for (let n = 0; n < 1000; n++) {
    const vi = n % a.n,
      removed = (n & 7) < 4;
    edit(a, vi, removed, w);
    edit(a, vi, removed, w); // duplicate vx/vr is idempotent
    const got = S.gravityMass(a, w.mined.get(a.id), 'gravlab'),
      want = brute(a, w.mined.get(a.id), 'gravlab');
    assert.equal(got.mass, want.mass);
    vec(got.moment, want.moment, 0);
    vec(got.center, want.center, 0);
  }
  for (let vi = 0; vi < a.n; vi++) edit(a, vi, false, w);
  const restored = S.gravityMass(a, w.mined.get(a.id), 'gravlab');
  assert.equal(restored.mass, original.mass);
  vec(restored.moment, original.moment, 0);
  near(S.gravityAt(p, w).length(), before, 0);
  // A newly authored grid invalidates the cached stream; live additions use vr.
  a.vox = S.packVox([...a.vox, 7, 1, 0, 2]).vox;
  a.n++;
  assert(S.gravityMass(a, null, 'gravlab').mass > original.mass);
});

test('gravity range keeps its original wells, adds a varied belt and leaves the Hub approach clear', () => {
  const cfg = S.SECTORS.gravlab,
    rocks = field(),
    hulks = S.genHulks(cfg.seed, cfg, rocks),
    f = rocks.concat(hulks);
  assert.equal(rocks.length, cfg.n);
  assert.equal(rocks.length, 40);
  assert.equal(hulks.length, cfg.hulks);
  assert.deepEqual(
    rocks.slice(0, 6).map(a => a.c.toArray()),
    [
      [-400, 0, -150],
      [-180, 0, -150],
      [250, 40, -500],
      [500, -40, -100],
      [0, 0, 600],
      [420, 80, 220],
    ],
  );
  assert.equal(f[4].n, 462781);
  assert.equal(S.gravityMass(f[4], null, 'gravlab').mass, 5321978);
  assert(new Set(rocks.map(a => Math.round(a.r))).size >= 15);
  assert(rocks.some(a => a.r < 6) && rocks.some(a => a.r > 40 && a.r < 60));
  const gate = V(...cfg.gates.find(g => g.to === 'hub').p);
  vec(gate, V(0, 80, -1800));
  assert(f.every(a => a.c.z - a.r > -780 && a.c.distanceTo(gate) > a.r + 800));
  assert(S.gravityAt(gate, world(f)).length() < 12, 'return gate remains easy to approach');
  assert(f.every(a => a.r > 0 && a.n * 4 <= 2000000));
  assert(f.reduce((n, a) => n + a.n * 4, 0) < 8000000);
  for (let i = 0; i < f.length; i++)
    for (let j = 0; j < i; j++)
      assert(f[i].c.distanceTo(f[j].c) > f[i].r + f[j].r + 30, 'anchored bodies must not overlap');
  const masses = f.map(a => S.gravityMass(a, null, 'gravlab').mass);
  const pulls = f.map(a => S.gravityAt(a.c.clone().add(V(2000, 0, 0)), world([a])).length());
  assert(pulls[4] > pulls[0] * 100);
  const distances = f.map(a =>
    a.c
      .clone()
      .add(V(2000, 0, 0))
      .distanceTo(S.gravityMass(a, null, 'gravlab').center),
  );
  const ratio = ((masses[4] / masses[0]) * (distances[0] ** 2 + 12 ** 2)) / (distances[4] ** 2 + (f[4].r * 0.5) ** 2);
  near(pulls[4] / pulls[0], ratio, 1e-9);
  assert(cfg.gravity && cfg.gravityLab && cfg.pve && !cfg.pvp);
  assert(S.SECTORS.hub.gates.some(g => g.to === 'gravlab'));
  assert(cfg.gates.some(g => g.to === 'hub'));
});

test('Meridian and the bored moon have real gravity and traversable voxel passages', () => {
  const cfg = S.SECTORS.gravlab,
    rocks = field(),
    [h] = S.genHulks(cfg.seed, cfg, rocks);
  const moon = rocks.find(a => a.shape === 'tunnel');
  assert(h.hulk && h.id === 1000 && h.n > 40000 && h.r > 170);
  assert.deepEqual(h.spots, [], 'carrier must not spawn cargo');
  const palette = new Set();
  for (let i = 3; i < h.vox.length; i += 4) palette.add(h.vox[i]);
  assert.deepEqual(palette, new Set([0, 1, 2, 3, 4]));
  const mass = S.gravityMass(h, null, 'gravlab'),
    expected = brute(h, null, 'gravlab');
  assert.equal(mass.mass, expected.mass);
  vec(mass.center, expected.center);
  assert(mass.center.distanceTo(h.c) > 10, 'asymmetric engine banks shift the center of mass');
  const w = world([...rocks, h]);
  for (const a of [h, moon]) {
    const entry = a.c.clone().add(V(0, 0, -75)),
      exit = a.c.clone().add(V(0, 0, 75));
    assert(S.gravityAt(entry, world([a])).z > 10, 'well pulls toward the passage');
    assert(!S.hitsWorld(exit, w.rocks, w.mined, entry), 'opening is clear along its full depth');
    assert(
      S.hitsWorld(exit.clone().add(V(0, 20, 0)), w.rocks, w.mined, entry.clone().add(V(0, 20, 0))),
      'wall stops a shot',
    );
    const s = ship(entry, V(0, 0, 140));
    for (let i = 0; i < 90 && s.pos.z < exit.z; i++) {
      S.fly(s, dt, command(), w);
      const before = s.pos.clone();
      S.collide(s, w.rocks, () => assert.fail('interior crash'), cfg.size, w.mined);
      vec(s.pos, before, 0);
    }
    assert(s.pos.z >= exit.z, 'coasting fighter must emerge on the far side');
  }
});

test('zero gravity in every ordinary sector; explicit scale and total acceleration clamp', () => {
  const a = field()[4],
    p = a.c.clone().add(V(100, 0, 0));
  for (const sector of Object.keys(S.SECTORS).filter(s => s !== 'gravlab')) {
    vec(S.gravityAt(p, world([a], sector)), V(), 0);
    const s = ship(p, V(1, 2, 3)),
      t = ship(p, V(1, 2, 3));
    S.fly(s, dt, command(), world([a], sector));
    S.fly(t, dt, command());
    vec(s.pos, t.pos, 0);
    vec(s.vel, t.vel, 0);
  }
  const w = world([a]);
  assert(S.gravityAt(p, w).length() > 0);
  near(S.gravityAt(p, { ...w, gravityScale: 0 }).length(), 0, 0);
  near(S.gravityAt(p, w).length(), S.GRAVITY.maxAccel, 1e-12);
  assert(S.gravityAt(p, { ...w, rocks: [a, a, a] }).length() <= 65 + 1e-12);
  vec(S.gravityAt(S.gravityMass(a, null, 'gravlab').center, w), V(), 0);
  for (const delta of [1e-12, 1e-6, 0.01, 1, 100, 1e9]) {
    const g = S.gravityAt(a.c.clone().add(V(delta, 0, 0)), w);
    finite(g);
    assert(g.length() <= 65 + 1e-12);
  }
  const empty = body([0, 0, 0, 3]),
    ew = world([empty]);
  S.gravityMass(empty, null, 'gravlab');
  edit(empty, 0, true, ew);
  assert.equal(S.gravityMass(empty, ew.mined.get(0), 'gravlab').mass, 0);
  vec(S.gravityAt(p, ew), V(), 0);
});

test('engine-off ship makes stable bounded orbits; assist can thrust out of a well', () => {
  const a = field()[0],
    w = world([a]),
    radius = 100,
    p = a.c.clone().add(V(radius, 0, 0));
  const speed = Math.sqrt(S.gravityAt(p, w).length() * radius);
  const s = ship(p, V(0, 0, speed));
  let lo = Infinity,
    hi = 0;
  for (let i = 0; i < 7200; i++) {
    S.fly(s, dt, command(), w);
    S.collide(s, [a], () => assert.fail('orbital ship clipped'), 10000, w.mined);
    finite(s.pos);
    finite(s.vel);
    assert(s.gravity.length() <= 65 + 1e-12);
    const r = s.pos.distanceTo(a.c);
    lo = Math.min(lo, r);
    hi = Math.max(hi, r);
  }
  assert(lo > 97 && hi < 103, `orbit drift ${lo}..${hi}`);
  assert(Math.abs(s.pos.z - p.z) > 1, 'orbit must curve, not remain stationary');
  const escape = ship(a.c.clone().add(V(0, 0, -80)));
  escape.thr = 1;
  for (let i = 0; i < 300; i++) S.fly(escape, dt, command({ engineOff: false }), w);
  assert(escape.pos.distanceTo(a.c) > 400, 'full forward thrust must escape');
});

test('ship and projectile flybys curve without fictitious energy gains; grazing shots hit voxels', () => {
  const a = field()[0],
    w = world([a]),
    p = a.c.clone().add(V(-200, 0, -70));
  const s = ship(p, V(120, 0, 0)),
    bolt = { p: p.clone(), v: V(120, 0, 0) };
  for (let i = 0; i < 240; i++) {
    S.fly(s, dt, command(), w);
    S.gravityKick(bolt.p, bolt.v, dt, w);
    bolt.p.addScaledVector(bolt.v, dt);
    vec(s.pos, bolt.p, 1e-10);
    vec(s.vel, bolt.v, 1e-10);
    finite(bolt.p);
    assert(!S.hitsWorld(bolt.p, [a], w.mined));
  }
  assert(bolt.v.z > 15, 'close flyby must bend the trajectory');
  assert(bolt.v.length() < 160, 'static slingshot turns velocity, not an unlimited speed boost');
  // True gravity assists exchange energy with moving wells; lab wells stay anchored.
  const q = a.c.clone().add(V(-100, 0, 0)),
    v = V(850, 0, 0);
  let hit = false;
  for (let i = 0; i < 20 && !hit; i++) {
    const previous = q.clone();
    S.gravityKick(q, v, dt, w);
    q.addScaledVector(v, dt);
    hit = S.hitsWorld(q, [a], w.mined, previous);
    finite(q);
  }
  assert(hit, 'whole-segment collision must stop a projectile entering the body');
});

test('salvage/loose debris curves, damps, cannot enter surfaces, and stays recoverable', () => {
  const a = field()[0],
    w = world([a]),
    p = a.c.clone().add(V(100, 0, 0)),
    v = V(0, 0, 14);
  let maxZ = 0;
  for (let i = 0; i < 1800; i++) {
    S.gravityDebris(p, v, dt, w);
    finite(p);
    finite(v);
    maxZ = Math.max(maxZ, p.z - a.c.z);
    assert(v.length() <= 30 + 1e-9);
    assert(p.distanceTo(a.c) >= a.r + S.GRAVITY.debrisRadius - 1e-9);
    assert(!S.hitsWorld(p, [a], w.mined));
  }
  assert(maxZ > 1 && p.x < a.c.x + 100, 'debris must curve');
  assert(v.length() < 1, 'surface damping must let a pilot recover salvage');
  const buried = a.c.clone(),
    fast = V(1e6, -1e6, 1e6);
  S.gravityDebris(buried, fast, 0.25, w);
  finite(buried);
  assert(buried.distanceTo(a.c) >= a.r + 6 - 1e-9);
  assert(fast.length() <= 30);
  const still = V(1, 2, 3),
    sv = V(4, 5, 6);
  S.gravityDebris(still, sv, 10, world([a], 'hub'));
  vec(still, V(1, 2, 3), 0);
  vec(sv, V(4, 5, 6), 0);
});

const browser = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
const start = browser.indexOf('function applyCmd(s, c, replay) {');
const end = browser.indexOf('// authoritative state from the server:', start);
const state = s => ({
  p: s.pos.toArray(),
  v: s.vel.toArray(),
  q: s.q.toArray(),
  av: s.av.toArray(),
  be: s.boostE,
  bcd: s.boostCooldown,
  thr: s.thr,
  eo: s.engineOff,
  gd: !!s.gearDown,
  park: s.park || 0,
  sk: S.skillState(s),
  nativeFlight: { ...N.flight(S, s), free: s.free },
  gravity: s.gravity?.toArray() || [0, 0, 0],
});
function makeParityFixture() {
  // Real strict world parser receives native-protocol.cjs's exact chunk stream.
  const cfg = S.SECTORS.gravlab,
    rocks = S.genField(cfg.seed, cfg),
    [carrier] = S.genHulks(cfg.seed, cfg, rocks),
    f = [...rocks, carrier],
    w = world(f);
  const stream = [
    ...N.world(
      S,
      {
        ...w,
        id: 41,
        mode: 'gravlab',
        bound: 2600,
        clouds: [],
        gates: S.SECTORS.gravlab.gates.map(g => ({ ...g, p: V(...g.p) })),
      },
      { minor: 3, features: ['sector-travel'] },
    ),
  ];
  const specs = [
    { name: 'engine-off-binary-orbit-mining', p: f[0].c.clone().add(V(100, 0, 0)), v: V(0, 0, 50), flag: 128 },
    { name: 'flight-assist-thrust', p: f[4].c.clone().add(V(0, 0, -250)), v: V(0, 0, 20), flag: 0 },
    { name: 'brake-gravity', p: f[0].c.clone().add(V(0, 60, 100)), v: V(20, 2, -10), flag: 64 },
    { name: 'neutral-stop-gravity', p: f[2].c.clone().add(V(40, 20, 40)), v: V(1, 2, -3), flag: 512 },
    { name: 'grazing-planetoid-collision', p: f[4].c.clone().add(V(0, 0, -90)), v: V(0, 0, 100), flag: 128 },
    { name: 'meridian-hangar-flythrough', p: carrier.c.clone().add(V(0, 0, -75)), v: V(0, 0, 140), flag: 128 },
  ];
  const cases = specs.map(spec => {
    w.mined = new Map();
    // Previous scenarios can have populated caches; restore canonical occupancy first.
    for (const a of f) S.gravityMass(a, null, 'gravlab');
    const s = ship(spec.p, spec.v),
      initial = state(s),
      frames = [];
    const ctx = vm.createContext({
      S,
      STEP: dt,
      rocks: f,
      G: { sector: 'gravlab', bound: 2600, mined: w.mined },
      ARENA: S.ARENA,
    });
    assert(start >= 0 && end > start);
    vm.runInContext(browser.slice(start, end) + '\nthis.apply = applyCmd;', ctx);
    for (let i = 0; i < 360; i++) {
      const edits = [];
      if (i === 90 || i === 180)
        for (let vi = 0; vi < 120; vi++) {
          edit(f[0], vi, i === 90, w);
          edits.push([0, vi, i === 90]);
        }
      const flags = spec.flag,
        cmd = [i + 1, flags === 0 ? 0.1 : 0, flags === 0 ? -0.05 : 0, 0, 0, 0, flags === 0 ? 0.8 : 0, false, flags];
      ctx.apply(s, cmd, true);
      frames.push({ command: cmd, edits, expected: state(s) });
    }
    return { name: spec.name, initial, frames };
  });
  const materials = [];
  for (const sector of ['hub', 'haven', 'abyss', 'drift', 'foundry', 'reach', 'rim', 'gravlab'])
    for (let vi = 0; vi < 256; vi++)
      for (let ore = 0; ore < 4; ore++) materials.push([sector, 3, vi, ore, S.voxelMaterial(sector, 3, vi, ore)]);
  w.mined = new Map();
  const masses = f.map(a => {
    const m = S.gravityMass(a, null, 'gravlab');
    return { id: a.id, mass: m.mass, moment: m.moment.toArray(), center: m.center.toArray() };
  });
  const p = f[0].c.clone().add(V(-200, 0, -70)),
    v = V(120, 0, 0);
  const projectile = { p: p.toArray(), v: v.toArray(), frames: [] };
  for (let i = 0; i < 120; i++) {
    S.gravityKick(p, v, dt, w);
    p.addScaledVector(v, dt);
    projectile.frames.push({ p: p.toArray(), v: v.toArray() });
  }
  return { stream, cases, materials, masses, projectile, constants: S.GRAVITY, densities: S.VOXEL_DENSITY };
}

test('real browser prediction carries gravity through engine-off, thrust, brake, collision, and live edits', () => {
  const fixture = makeParityFixture();
  assert.equal(fixture.stream[0].gravity, true);
  assert.equal(fixture.stream[0].gravityScale, 1);
  assert.equal(fixture.stream[0].bodyCount, 41);
  assert(fixture.stream.some(m => m.body?.sourceKind === 'hulk' && m.body.sourceId === 1000));
  assert(fixture.stream.filter(m => m.vox).length < 8192 && fixture.stream.every(m => !m.vox || m.vox.length <= 4096));
  assert.equal(
    fixture.cases.reduce((n, c) => n + c.frames.length, 0),
    2160,
  );
  for (const c of fixture.cases)
    for (const frame of c.frames) {
      assert(frame.expected.p.every(Number.isFinite));
      assert(frame.expected.v.every(Number.isFinite));
      assert(frame.expected.gravity.every(Number.isFinite));
    }
  const at = process.argv.indexOf('--fixture');
  if (at !== -1) {
    const out = path.resolve(process.argv[at + 1]);
    fs.mkdirSync(path.dirname(out), { recursive: true });
    fs.writeFileSync(out, JSON.stringify(fixture));
    console.log('Wrote native parity input: ' + out);
  }
});

test('repeated authoritative wreck updates move the actual browser mesh', () => {
  const source = fs.readFileSync(path.join(root, 'public/_partA.js'), 'utf8');
  const begin = source.indexOf('function wreckAdd('),
    end = source.indexOf('function wreckRem(', begin);
  const ctx = vm.createContext({
    T,
    G: { wrecks: new Map() },
    N: { pid: 'pilot' },
    havenGroup: new T.Group(),
    CRATE_GEO: new T.BoxGeometry(),
    WRECK_GEO: new T.BoxGeometry(),
    MAT_BODY: new T.MeshBasicMaterial(),
    MAT_GLOW: new T.MeshBasicMaterial(),
  });
  vm.runInContext(source.slice(begin, end) + '\nthis.add = wreckAdd;', ctx);
  ctx.add(1, 0, 0, 750, 2, '', 0);
  const wreck = ctx.G.wrecks.get(1),
    mesh = wreck.m;
  ctx.add(1, 10, 0, 700, 2, '', 0);
  assert.equal(ctx.G.wrecks.size, 1);
  assert.equal(wreck.m, mesh);
  vec(mesh.position, V(10, 0, 700), 0);
  vec(wreck.p, mesh.position, 0);
});
