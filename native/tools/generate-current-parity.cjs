'use strict';
const assert = require('node:assert/strict');
const { create, save } = require('./current-world-source.cjs');
const { S, T, N, receipts, setClock, apply } = create();
const verify = process.argv.includes('--verify');
const docking = process.argv.includes('--docking');
const reverse = process.argv.includes('--reverse-limit');
const cfg = S.SECTORS.hub;
const field = S.genField(cfg.seed, cfg);
const rocks = field.concat(S.genHulks(cfg.seed, cfg, field), S.hubBodies());
const prediction = apply(rocks);
const world = [
  ...N.world(S, {
    id: 1,
    mode: 'hub',
    sector: 'hub',
    bound: cfg.size,
    rocks,
    gates: cfg.gates.map(g => ({ ...g, p: new T.Vector3(...g.p) })),
  }),
];
const profiles = {
  straight: i => [0, 0, 0, 0, 0, 0.7, false, 0],
  turns: i => [Math.sin(i * 0.03) * 0.8, Math.cos(i * 0.02) * 0.6, Math.sin(i * 0.01) * 0.4, 0.2, -0.3, 0.5, false, 0],
  boost: i => [0.12, -0.05, 0, 0, 0, 0.8, i < 350, 0],
  brake: i => [0, 0, 0, 0, 0, i < 120 ? 1 : 0, false, i >= 120 ? 64 : 0],
  reverse: i => [0, 0, 0, 0.3, 0.2, -0.35, false, 0],
  engineoff: i => [0.1, 0.2, -0.1, 0, 0, 0.8, false, i > 180 && i < 420 ? 128 : 0],
  neutral: i => [0, 0, 0, i < 140 ? 0.2 : 0, 0, i < 120 ? 0.15 : 0, false, 512],
  'cube-beam-collision': i => [0, 0, 0, 0, 0, 1, false, 0],
  'disc-spire-collision': i => [0, 0, 0, 0, 0, 1, false, 0],
  'disc-deck-collision': i => [0, 0, 0, 0, 0, 1, false, 0],
  voxelcollision: i => [0, 0, 0, 0, 0, 0.5, false, 0],
  boundary: i => [0, 0, 0, 0, 0, -0.35, false, 0],
  'disc-pylon-collision': i => [0, 0, 0, 0, 0, 1, false, 0],
  'disc-corner-gap': i => [0, 0, 0, 0, 0, 0, false, 128],
  'pylon-corner-gap': i => [0, 0, 0, 0, 0, 0, false, 128],
  loaded: i => [0.5, -0.3, 0.2, -0.7, 0.6, 0.65, i < 240, i > 420 ? 64 : 0],
};
const specs = [];
if (docking) {
  for (const hull of Object.keys(S.HULLS))
    for (const skin of ['', 'frog', 'bee', 'strawberry', 'carrot', 'eggplant', 'pea-pod'])
      specs.push({ name: `settle/${hull}/${skin}`, hull, skin, kind: 'settle', disc: specs.length % 6 });
  for (const kind of ['tilted', 'fast', 'inner', 'outer', 'ceiling', 'below', 'takeoff', 'engineoff', 'coast-release'])
    specs.push({ name: kind, hull: 'fighter', kind, disc: 0 });
  for (let disc = 0; disc < 6; disc++)
    for (const kind of ['orbit-follow', 'edge-clamp', 'under-speed'])
      specs.push({ name: `${kind}/${disc}`, hull: 'fighter', kind, disc });
} else for (const name of reverse ? ['reverse-limit'] : Object.keys(profiles)) specs.push({ name, hull: 'fighter' });
const cases = [];
for (const spec of specs) {
  const startMs = docking ? 12345000 : 0;
  const frozen =
    ['tilted', 'fast', 'outer', 'ceiling', 'below'].includes(spec.kind) || spec.name.endsWith('corner-gap');
  setClock(startMs);
  S.syncHubDiscs(rocks);
  const s = S.newShip({ id: 99, lo: S.cleanLo(spec), human: {}, hub: true, alive: true });
  s.pos.set(900, 400, 900);
  s.q.identity();
  s.vel.set(0, 0, -30);
  s.thr = 0.8;
  if (spec.name === 'cube-beam-collision') s.pos.set(0, 425, 425);
  if (spec.name === 'disc-spire-collision') s.pos.set(0, 42, 1080);
  if (spec.name === 'disc-deck-collision') s.pos.set(80, -13, 1080);
  if (spec.name === 'disc-pylon-collision') s.pos.set(0, -58, 1080);
  if (spec.name === 'voxelcollision') {
    const a = rocks.find(a => a.idx);
    assert(a, 'real source voxel body required');
    s.pos.copy(a.c).add(new T.Vector3(a.vox[0], a.vox[1], a.vox[2]).multiplyScalar(S.AST_V));
  }
  if (spec.name === 'disc-corner-gap') {
    s.pos.set(180, -13, 1260);
    s.vel.set(0, 0, 0);
  }
  if (spec.name === 'pylon-corner-gap') {
    s.pos.set(55, -58, 1135);
    s.vel.set(0, 0, 0);
  }
  if (spec.name === 'boundary') s.pos.set(0, 200, cfg.size + 149);
  if (spec.name === 'loaded') {
    s.mount = { hold: 'racks', winch: 'center' };
    s.cargoUnits = 230;
  }
  if (docking) {
    const d = S.hubDiscPos(spec.disc),
      v = S.hubDiscVel(spec.disc);
    const offset = spec.kind === 'edge-clamp' ? 188 : spec.kind === 'inner' ? 40 : 80;
    s.pos.set(d.x + offset, d.y + 24, d.z);
    s.vel.set(v.x, v.y, v.z);
    s.q.setFromEuler(new T.Euler(0.08, 1.3, -0.07));
    if (spec.kind === 'tilted') s.q.setFromEuler(new T.Euler(0, 0, Math.PI / 3));
    if (frozen) {
      s.vel.set(0, 0, 0);
      s.engineOff = true;
    }
    if (spec.kind === 'fast') s.vel.set(v.x + 45.01, v.y, v.z);
    if (spec.kind === 'under-speed') s.vel.set(v.x + 44.99, v.y, v.z);
    if (spec.kind === 'outer') s.pos.x = d.x + 230;
    if (spec.kind === 'ceiling') s.pos.y = d.y + 48;
    if (spec.kind === 'below') s.pos.y = d.y - 40;
  }
  const state = () => ({
    p: s.pos.toArray(),
    q: s.q.toArray(),
    v: s.vel.toArray(),
    av: s.av.toArray(),
    be: s.boostE,
    bcd: s.boostCooldown,
    thr: s.thr,
    eo: !!s.engineOff,
    gd: !!s.gearDown,
    park: s.park || 0,
    nativeFlight: N.flight(S, s),
  });
  const initial = state(),
    commands = [],
    expected = [],
    clocks = [],
    collisions = [];
  let dockedSteps = 0,
    noGearDiverged = false,
    noWorldDiverged = false;
  const noGear = S.newShip({ id: 99, lo: s.lo, human: {}, hub: true, alive: true });
  for (const k of ['pos', 'q', 'vel', 'av']) noGear[k].copy(s[k]);
  for (let i = 0; i < 600; i++) {
    clocks.push(setClock(startMs + (frozen ? 0 : (i * 1000) / 60)));
    S.syncHubDiscs(rocks);
    let controls;
    if (docking) {
      const release = ['takeoff', 'coast-release'].includes(spec.kind) && i >= 180;
      controls = [
        0,
        0,
        0,
        0,
        0,
        0,
        false,
        (release ? 0 : 256) | (frozen || ['engineoff', 'coast-release'].includes(spec.kind) ? 128 : 0),
      ];
    } else controls = reverse ? [0, 0, 0, 0, 0, -0.45, false, 0] : profiles[spec.name](i);
    const cmd = [i + 1, ...controls];
    commands.push(cmd);
    // Same live fly, but omit only collide: detects actual physical corrections.
    const free = S.newShip({ id: 99, lo: s.lo, human: {}, hub: true, alive: true });
    for (const k of ['pos', 'q', 'vel', 'av']) free[k].copy(s[k]);
    Object.assign(free, {
      thr: cmd[6],
      boostE: s.boostE,
      boostCooldown: s.boostCooldown,
      boosting: s.boosting,
      mount: s.mount,
      cargoUnits: s.cargoUnits,
      gearDown: s.gearDown,
      park: s.park,
      dockDiscIdx: s.dockDiscIdx,
      dockOffX: s.dockOffX,
      dockOffZ: s.dockOffZ,
    });
    S.fly(free, S.STEP, {
      yaw: cmd[1],
      pitch: cmd[2],
      roll: cmd[3],
      strafe: cmd[4],
      lift: cmd[5],
      boost: cmd[7],
      brake: !!(cmd[8] & 64),
      engineOff: !!(cmd[8] & 128),
      gearDown: !!(cmd[8] & 256),
      throttleStop: !!(cmd[8] & 512),
    });
    prediction.run(s, cmd, true);
    const corrected = free.pos.distanceTo(s.pos) > 1e-8 || free.vel.distanceTo(s.vel) > 1e-8;
    if (corrected) {
      collisions.push(i + 1);
      noWorldDiverged = true;
    }
    if (s.park) dockedSteps++;
    if (docking) {
      const withoutGear = cmd.slice();
      withoutGear[8] &= ~256;
      prediction.run(noGear, withoutGear, true);
      if (noGear.park !== s.park) noGearDiverged = true;
    }
    if (i % 30 === 29 || i === 0 || i === 179 || i === 180) expected.push({ step: i + 1, ...state() });
  }
  if (spec.name.includes('collision'))
    assert(collisions.length > 0 && noWorldDiverged, spec.name + ' must hit real current terrain');
  if (spec.name.endsWith('corner-gap'))
    assert.equal(collisions.length, 0, spec.name + ' circular cylinder is not a square solid');
  if (docking) {
    if (frozen) assert.equal(dockedSteps, 0, spec.name + ' rejected docking');
    else {
      assert(dockedSteps > 0 && noGearDiverged, spec.name + ' must dock, unlike no-gear control');
    }
    if (['takeoff', 'coast-release'].includes(spec.kind)) assert(!s.park, spec.kind + ' releases');
    if (spec.kind === 'orbit-follow')
      assert(Math.abs(s.pos.x - initial.p[0]) + Math.abs(s.pos.z - initial.p[2]) > 1, 'parked ship follows orbit');
  }
  cases.push({
    name: spec.name,
    initial,
    commands,
    clocks,
    expected,
    collisionCorrections: collisions.length,
    collisionSteps: collisions,
    dockedSteps,
    noGearDiverged,
    ...(docking ? { disc: spec.disc, rejectDock: frozen } : {}),
  });
}
const kind = docking ? 'docking' : reverse ? 'reverse-limit' : 'movement';
save(
  `${kind}-v325.json`,
  {
    schema: 'current-world-v325',
    sourceHashes: receipts,
    sharedSha256: receipts['shared.js'],
    browserApplySha256: receipts['browser applyCmd'],
    step: S.STEP,
    world,
    cases,
  },
  verify,
);
console.log(
  `PASS source-executed current ${kind}: ${cases.length} cases / ${cases.length * 600} steps; collision and no-gear controls`,
);
