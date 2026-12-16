// Runs the immutable browser/server shared.js directly; no physics recoding here.
const { create, save } = require('../../../native/tools/current-world-source.cjs');
const { S, T, N, receipts, setClock, apply } = create();
const assert = require('node:assert/strict');
const cfg = S.SECTORS.hub;
const field = S.genField(cfg.seed, cfg);
const rocks = field.concat(S.genHulks(cfg.seed, cfg, field), S.hubBodies());
const hubPrediction = apply(rocks);
const emptyPrediction = apply([], null, S.ARENA);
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
const hulls = Object.keys(S.SHIPSKILL);
let rows = [];
function run(hull, scenario, options = {}) {
  setClock(12345000);
  S.syncHubDiscs(rocks);
  let s = S.newShip({
    lo: { ...S.DEFLO, hull },
    up: {},
    human: {},
    alive: true,
    hub: !!options.hub,
    free: options.free || 0,
  });
  const prediction = options.hub ? hubPrediction : emptyPrediction;
  // Do not use any random state or server-authoritative effects in fixtures.
  s.pos.set(...(options.pos || [0, 50, 0]));
  s.vel.set(...(options.vel || [6, -2, 3]));
  s.av.set(0.08, -0.05, 0.02);
  s.boostE = options.energy ?? 0.8;
  s.boostCooldown = options.cooldown ?? 0;
  s.thr = 0.2;
  s.gearDown = false;
  s.engineOff = false;
  S.skillReset(s);
  if (options.sk) S.setSkillState(s, options.sk);
  if (options.owner) {
    s.thBy = { id: 27, pos: new T.Vector3(...options.owner) };
    s.thById = 27;
  }
  if (options.dock) {
    const d = S.hubDiscPos(options.disc || 0),
      v = S.hubDiscVel(options.disc || 0);
    s.pos.set(d.x + 80, d.y + 24, d.z);
    s.vel.set(v.x, v.y, v.z);
  }
  const initial = {
    hull,
    hub: s.hub,
    free: s.free,
    p: s.pos.toArray(),
    v: s.vel.toArray(),
    av: s.av.toArray(),
    q: s.q.toArray(),
    speed: s.st.spd,
    turn: s.st.turn,
    radius: s.r,
    landing: S.landingHeight(s.lo),
    thr: s.thr,
    be: s.boostE,
    bcd: s.boostCooldown,
    sk: options.sk || S.skillState(s),
    owner: options.owner || null,
    park: 0,
  };
  let commands = [],
    clocks = [],
    collisionCorrections = 0,
    dockedSteps = 0;
  for (let n = 0; n < (options.steps || 5); n++) {
    clocks.push(setClock(12345000 + (n * 1000) / 60));
    S.syncHubDiscs(rocks);
    let c = {
      mask: n === 0 ? (options.mask ?? 16) : 0,
      throttle: options.throttle ?? 0.6,
      yaw: n % 2 ? -0.65 : 0.7,
      pitch: 0.25,
      roll: -0.45,
      strafe: 0.37,
      lift: -0.28,
      boost: options.boost ?? n % 2 === 1,
      brake: options.brake ?? false,
      engineOff: options.engineOff ?? false,
      gearDown: options.gearDown ?? false,
      stop: options.stop ?? false,
    };
    let before = { ...c };
    const flags = c.mask | (c.brake ? 64 : 0) | (c.engineOff ? 128 : 0) | (c.gearDown ? 256 : 0) | (c.stop ? 512 : 0);
    // Independent no-world control uses the exact same source fly/skills, excluding only collide.
    const free = S.newShip({ lo: s.lo, human: {}, alive: true, hub: s.hub, free: s.free });
    for (const k of ['pos', 'vel', 'av', 'q']) free[k].copy(s[k]);
    Object.assign(free, {
      thr: s.thr,
      boostE: s.boostE,
      boostCooldown: s.boostCooldown,
      boosting: s.boosting,
      park: s.park,
      gearDown: s.gearDown,
      dockDiscIdx: s.dockDiscIdx,
      dockOffX: s.dockOffX,
      dockOffZ: s.dockOffZ,
    });
    S.setSkillState(free, S.skillState(s));
    if (s.thBy) free.thBy = s.thBy;
    for (let i = 0; i < 3; i++) if (flags & (4 << i)) S.useSkill(free, i);
    free.thr = c.throttle;
    S.fly(free, S.STEP, { ...c, throttleStop: c.stop });
    prediction.run(s, [n + 1, c.yaw, c.pitch, c.roll, c.strafe, c.lift, c.throttle, c.boost, flags], true);
    if (free.pos.distanceTo(s.pos) > 1e-8 || free.vel.distanceTo(s.vel) > 1e-8) collisionCorrections++;
    if (s.park) dockedSteps++;
    commands.push({
      in: before,
      out: {
        p: s.pos.toArray(),
        v: s.vel.toArray(),
        av: s.av.toArray(),
        q: s.q.toArray(),
        thr: s.thr,
        be: s.boostE,
        bcd: s.boostCooldown,
        boosting: !!s.boosting,
        eo: !!s.engineOff,
        gd: !!s.gearDown,
        park: !!s.park,
        sk: S.skillState(s),
      },
    });
  }
  if (scenario === 'current-cube-collision') assert(collisionCorrections > 0, hull + ' must hit real beam');
  if (options.dock) assert(dockedSteps > 0, hull + ' must dock on current disc');
  rows.push({
    id: hull + '-' + scenario,
    initial,
    commands,
    clocks,
    collisionCorrections,
    dockedSteps,
    useWorld: !!options.hub,
  });
}
for (const h of hulls) {
  run(h, 'activation');
  run(h, 'brake', { brake: true, boost: true });
}
for (const h of ['interceptor', 'lancer', 'harpoon', 'breacher', 'anchor']) {
  run(h, 'active-replay', {
    sk: [
      0,
      0,
      4,
      0,
      0,
      h === 'interceptor' ? 0.7 : 0,
      0,
      0,
      0,
      h === 'lancer' ? 4 : 0,
      0,
      h === 'harpoon' ? 2 : 0,
      h === 'harpoon' ? 2 : 0,
      h === 'breacher' ? 1 : 0,
      h === 'anchor' ? 2 : 0,
      0,
    ],
    mask: 0,
    steps: 12,
    stop: true,
    throttle: 0,
  });
}
run('interceptor', 'expiring-dash', { sk: [0, 0, 3, 0, 0, 0.005, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0], mask: 0, steps: 2 });
run('breacher', 'expiring-ram', { sk: [0, 0, 3, 0, 0, 0, 0, 0, 0, 0, 0, 0.005, 0, 0.005, 0, 0], mask: 0, steps: 2 });
run('lancer', 'expiring-siege', { sk: [0, 0, 3, 0, 0, 0, 0, 0, 0, 0.005, 0, 0, 0, 0, 0, 0], mask: 0, steps: 2 });
run('interceptor', 'dash-brake', { brake: true, steps: 30, energy: 0.01 });
run('breacher', 'ram-brake', { brake: true, steps: 100 });
run('lancer', 'siege-coast', { boost: true, steps: 45 });
run('harpoon', 'owner-pull', {
  sk: [0, 0, 4, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2, 0, 0, 27],
  owner: [48, 60, -100],
  mask: 0,
  steps: 6,
});
run('harpoon', 'missing-owner', { sk: [0, 0, 4, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2, 0, 0, 27], mask: 0, steps: 6 }); // explicitly only compare timers, not approximate pull
run('anchor', 'recall-repeat', { sk: [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 5, 0, 0, 5, 0], mask: 16, steps: 3 });
run('fighter', 'no-skill-reverse', { mask: 0, throttle: -0.8, stop: true, steps: 7 });
run('fighter', 'no-skill-free', { mask: 0, free: 4, boost: true, steps: 7 });
run('fighter', 'no-skill-engine', { mask: 0, engineOff: true, steps: 7 });
run('fighter', 'no-skill-dock', { mask: 0, hub: true, gearDown: true, dock: true, disc: 2, steps: 7 });
// Explicit ignored cooldown & multiple slot ordering
run('interceptor', 'all-slots', { mask: 28, steps: 4 });
for (const [i, hull] of hulls.entries()) {
  run(hull, 'current-cube-collision', { hub: true, pos: [0, 425, 425], steps: 12 });
  run(hull, 'current-disc-dock', { hub: true, dock: true, disc: i % 6, mask: 0, gearDown: true, steps: 60 });
}
save(
  'skill-flight-v325.json',
  { schema: 'current-skill-flight-v325', sourceHashes: receipts, world, cases: rows },
  process.argv.includes('--verify'),
);
console.log(
  `${rows.length} current source skill scenarios; ${rows.reduce((a, r) => a + r.commands.length, 0)} frames; actual collision/dock coverage`,
);
