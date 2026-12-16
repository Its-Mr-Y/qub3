'use strict';
// Executes the real browser applyCmd and shared fly/collide on source-generated bodies.
// Generation is deliberate; --verify compares rather than rewriting committed references.
const fs = require('node:fs');
const crypto = require('node:crypto');
const path = require('node:path');
const vm = require('node:vm');
const { create } = require('./current-world-source.cjs');
const { T, S, N, receipts } = create();
const root = path.resolve(__dirname, '../..');
const sha = b => crypto.createHash('sha256').update(b).digest('hex');
const browser = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
const start = browser.indexOf('function applyCmd(s, c, replay) {');
const end = browser.indexOf('// authoritative state from the server:', start);
if (start < 0 || end < 0) throw Error('Browser prediction extraction changed');
const source = browser.slice(start, end);
const sections = [];
let sphereSection;
let n = 0;
for (const mode of ['haven', 'drift', 'rim']) {
  const cfg = S.SECTORS[mode];
  const field = S.genField(cfg.seed, cfg);
  const hulks = S.genHulks(cfg.seed, cfg, field);
  if (field.length !== cfg.n || hulks.length !== cfg.hulks) throw Error(mode + ' source generation count changed');
  const asteroid = field.find(a => a.idx && a.vox.length);
  const hulk = hulks.find(a => a.idx && a.vox.length);
  if (!asteroid || !hulk) throw Error(mode + ' missing source voxel bodies');
  // Only the source bodies under test are included in this small, independently executable world.
  // All field and hulk geometry is still generated, and the size/counts and chosen voxel hashes recorded.
  const rocks = [asteroid, hulk];
  const world = [
    ...N.world(S, {
      id: ++n,
      mode,
      bound: cfg.size,
      rocks,
      gates: cfg.gates.map(g => ({ ...g, p: new T.Vector3(...g.p) })),
    }),
  ];
  const context = vm.createContext({
    S,
    STEP: S.STEP,
    rocks,
    G: { sector: mode, bound: cfg.size, mined: new Map() },
    ARENA: S.ARENA,
  });
  vm.runInContext(source + '\nthis.apply = applyCmd;', context, { filename: 'public/_partB.js:applyCmd' });
  const origin = a => a.c.clone().add(new T.Vector3(a.vox[0] * S.AST_V, a.vox[1] * S.AST_V, a.vox[2] * S.AST_V));
  const scenario = [
    {
      name: 'engine-off-drift',
      at: new T.Vector3(700, 400, 400),
      vel: [37, -8, 13],
      flags: 128,
      throttle: 0.8,
      steps: 75,
    },
    {
      name: 'racks-loaded-turn-brake',
      at: new T.Vector3(700, 400, 400),
      vel: [12, -6, -62],
      flags: 0,
      throttle: 0.8,
      steps: 150,
      loaded: true,
    },
    {
      name: 'boundary-bounce',
      at: new T.Vector3(0, 120, cfg.size + 85),
      vel: [0, 0, 90],
      flags: 128,
      throttle: 0,
      steps: 65,
    },
    { name: 'asteroid-cell-normal', at: origin(asteroid), vel: [18, -8, 22], flags: 128, throttle: 0, steps: 25 },
    { name: 'mined-cell-gap', at: origin(asteroid), vel: [0, 0, 0], flags: 128, throttle: 0, steps: 8, mined: true },
    {
      name: 'gear-up-down-no-dock',
      at: new T.Vector3(500, 15, 20),
      vel: [0, 0, 0],
      flags: 256,
      throttle: 0,
      steps: 45,
    },
    { name: 'hulk-cell-normal', at: origin(hulk), vel: [-16, 4, -15], flags: 128, throttle: 0, steps: 25 },
    {
      name: 'brake-stopping-step',
      at: new T.Vector3(700, 400, 400),
      vel: [0, 0, -0.6],
      flags: 64,
      throttle: 0.4,
      steps: 15,
      loaded: true,
    },
    {
      name: 'boost-exhaustion',
      at: new T.Vector3(700, 400, 400),
      vel: [0, 0, -20],
      flags: 0,
      throttle: 1,
      steps: 110,
      energy: 0.03,
      boosting: true,
    },
    {
      name: 'neutral-stop-strafe',
      at: new T.Vector3(700, 400, 400),
      vel: [5, 0, -8],
      flags: 512,
      throttle: 0,
      steps: 35,
    },
    {
      name: 'free-boost-from-empty',
      at: new T.Vector3(700, 400, 400),
      vel: [0, 0, -20],
      flags: 0,
      throttle: 1,
      steps: 35,
      energy: 0,
      cooldown: 0,
      free: 5,
    },
  ];
  const cases = scenario.map(spec => {
    const s = S.newShip({
      id: 99,
      lo: S.cleanLo({ hull: spec.loaded ? 'harpoon' : 'fighter' }),
      human: {},
      hub: false,
      alive: true,
    });
    s.pos.copy(spec.at);
    s.vel.set(...spec.vel);
    s.q.identity();
    s.av.set(0.3, -0.4, 0.1);
    s.thr = spec.throttle;
    s.boostE = spec.energy ?? 0.77;
    s.boostCooldown = spec.cooldown || 0;
    s.boosting = spec.boosting || false;
    s.free = spec.free || 0;
    if (spec.loaded) {
      s.mount = { hold: 'racks', winch: 'port' };
      s.cargoUnits = S.CARGO[s.lo.hull] * 2.2;
    }
    const flight = () => ({ ...N.flight(S, s), free: s.free });
    const state = () => ({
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
      nativeFlight: flight(),
    });
    const mined = spec.mined ? [] : null;
    if (mined) {
      const x = asteroid.vox[0],
        y = asteroid.vox[1],
        z = asteroid.vox[2];
      for (let vi = 0; vi < asteroid.vox.length / 4; vi++) {
        const j = vi * 4;
        if (Math.hypot(asteroid.vox[j] - x, asteroid.vox[j + 1] - y, asteroid.vox[j + 2] - z) * S.AST_V < s.r + 2)
          mined.push(vi);
      }
      if (mined.length < 3) throw Error('Mined near-cell occupancy fixture did not select neighboring cubes');
    }
    context.G.mined = new Map(mined ? [[asteroid.id, new Set(mined)]] : []);
    const initial = state(),
      commands = [],
      expected = [];
    let corrections = 0;
    for (let i = 0; i < spec.steps; i++) {
      const flags = spec.flags === 0 && spec.name === 'racks-loaded-turn-brake' && i >= 60 ? 64 : spec.flags;
      const a = [
        i + 1,
        spec.loaded && i < 60 ? 0.43 : 0,
        spec.loaded && i < 60 ? -0.31 : 0,
        spec.loaded && i < 60 ? 0.12 : 0,
        spec.name === 'neutral-stop-strafe' ? 0.25 : 0,
        0,
        spec.throttle,
        spec.name.includes('boost') || spec.name === 'boost-exhaustion',
        flags,
      ];
      commands.push(a);
      const free = { ...s, pos: s.pos.clone(), vel: s.vel.clone(), av: s.av.clone(), q: s.q.clone(), cd: s.cd.slice() };
      free.thr = a[6];
      S.fly(free, S.STEP, {
        yaw: a[1],
        pitch: a[2],
        roll: a[3],
        strafe: a[4],
        lift: a[5],
        boost: a[7],
        brake: !!(a[8] & 64),
        engineOff: !!(a[8] & 128),
        gearDown: !!(a[8] & 256),
        throttleStop: !!(a[8] & 512),
      });
      context.apply(s, a, true);
      if (free.pos.distanceTo(s.pos) > 1e-8 || free.vel.distanceTo(s.vel) > 1e-8) corrections++;
      expected.push({ step: i + 1, ...state() });
    }
    if (spec.name.endsWith('cell-normal'))
      require('node:assert/strict')(corrections > 0, mode + '/' + spec.name + ' actual voxel collision');
    if (spec.mined) require('node:assert/strict').equal(corrections, 0, mode + ' removed cell is a genuine gap');
    return {
      collisionCorrections: corrections,
      name: mode + '/' + spec.name,
      initial,
      commands,
      expected,
      ...(mined ? { mined: [[asteroid.id, mined]] } : {}),
    };
  });
  const voxHash = a => sha(Buffer.from(a.vox.buffer, a.vox.byteOffset, a.vox.byteLength));
  sections.push({
    mode,
    seed: cfg.seed,
    sourceCounts: { asteroids: field.length, hulks: hulks.length },
    sourceBodies: rocks.map((a, i) => ({
      id: i,
      sourceId: a.id,
      voxels: a.vox.length / 4,
      voxSha256: voxHash(a),
      position: a.c.toArray(),
      radius: a.r,
    })),
    world,
    cases,
  });
}
// Arena mode uses genuine non-voxel spheres; sectors themselves contain voxels/hulks only.
// Exercise the unchanged sphere branch without mislabeling it as Haven/Drift/Rim terrain.
{
  const sphere = S.genRocks(424242).find(a => !a.idx && !a.hubShape && a.r > 0);
  if (!sphere) throw Error('Source arena spheres absent');
  const rocks = [sphere];
  const world = [...N.world(S, { id: ++n, mode: 'tdm', bound: S.ARENA, rocks, gates: [] })];
  const context = vm.createContext({
    S,
    STEP: S.STEP,
    rocks,
    G: { sector: null, bound: S.ARENA, mined: null },
    ARENA: S.ARENA,
  });
  vm.runInContext(source + '\nthis.apply = applyCmd;', context, { filename: 'public/_partB.js:applyCmd' });
  const s = S.newShip({ id: 99, lo: S.cleanLo({ hull: 'fighter' }), human: {}, hub: false, alive: true });
  s.pos.copy(sphere.c).add(new T.Vector3(s.r + sphere.r + 0.15, 0, 0));
  s.vel.set(-35, 0, 0);
  s.thr = 0;
  const state = () => ({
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
    nativeFlight: { ...N.flight(S, s), free: s.free },
  });
  const initial = state(),
    commands = [],
    expected = [];
  for (let i = 0; i < 30; i++) {
    const cmd = [i + 1, 0, 0, 0, 0, 0, 0, false, 128];
    commands.push(cmd);
    context.apply(s, cmd, true);
    expected.push({ step: i + 1, ...state() });
  }
  sphereSection = {
    mode: 'arena-sphere',
    seed: 424242,
    sourceBodies: [{ id: 0, position: sphere.c.toArray(), radius: sphere.r }],
    world,
    cases: [{ name: 'arena/source-sphere-normal', initial, commands, expected }],
  };
}
const fixture = {
  schema: 'current-sector-movement-v325',
  sourceHashes: receipts,
  sharedSha256: sha(fs.readFileSync(path.join(root, 'shared.js'))),
  browserApplySha256: sha(source),
  step: S.STEP,
  sections,
};
const file = path.join(root, 'native/fixtures/sector-movement-v325.json');
const sphereFile = path.join(root, 'native/fixtures/sector-sphere-v325.json');
const bytes = JSON.stringify(fixture);
const sphereBytes = JSON.stringify({
  sharedSha256: fixture.sharedSha256,
  browserApplySha256: fixture.browserApplySha256,
  step: S.STEP,
  comment: 'Source arena sphere collision; NOT a negotiated sector or an allowed native world mode.',
  sections: [sphereSection],
});
if (process.argv.includes('--verify')) {
  if (
    !fs.existsSync(file) ||
    fs.readFileSync(file, 'utf8') !== bytes ||
    !fs.existsSync(sphereFile) ||
    fs.readFileSync(sphereFile, 'utf8') !== sphereBytes
  )
    throw Error('Sector source/executed oracle differs from fixture: inspect before regenerating');
  console.log(
    'PASS executed browser oracle 3 sectors + separate arena sphere / ' +
      sections.reduce((sum, x) => sum + x.cases.length, 1) +
      ' cases',
  );
} else {
  fs.writeFileSync(file, bytes);
  fs.writeFileSync(sphereFile, sphereBytes);
  console.log(
    'Recorded source-executed sector movements and separate arena sphere (' +
      bytes.length +
      ' + ' +
      sphereBytes.length +
      ' bytes)',
  );
}
