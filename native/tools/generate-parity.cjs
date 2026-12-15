// Record the actual browser applyCmd replay function, not a second JS physics implementation.
const fs = require('node:fs'),
  path = require('node:path'),
  vm = require('node:vm'),
  crypto = require('node:crypto');
const root = path.resolve(__dirname, '../..'),
  T = require('three'),
  S = require('../../shared.js')(T),
  N = require('../../native-protocol.cjs');
const text = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
const start = text.indexOf('function applyCmd(s, c, replay) {'),
  end = text.indexOf('// authoritative state from the server:', start);
if (start < 0 || end < 0) throw Error('Browser prediction extraction changed');
const source = text.slice(start, end),
  cfg = S.SECTORS.hub;
const field = S.genField(cfg.seed, cfg),
  rocks = field.concat(S.genHulks(cfg.seed, cfg, field), S.hubBodies());
const world = [
  ...N.world(S, {
    id: 1,
    mode: 'hub',
    bound: cfg.size,
    rocks,
    gates: cfg.gates.map(g => ({ ...g, p: new T.Vector3(...g.p) })),
  }),
];
const context = vm.createContext({
  S,
  STEP: S.STEP,
  rocks,
  G: { sector: 'hub', bound: cfg.size, mined: new Map() },
  ARENA: S.ARENA,
});
vm.runInContext(source + ';this.apply=applyCmd;', context);
const docking = process.argv.includes('--docking'),
  reverseLimit = process.argv.includes('--reverse-limit');
const cases = [];
const profiles = {
  straight: i => [0, 0, 0, 0, 0, 0.7, false, 0],
  turns: i => [Math.sin(i * 0.03) * 0.8, Math.cos(i * 0.02) * 0.6, Math.sin(i * 0.01) * 0.4, 0.2, -0.3, 0.5, false, 0],
  boost: i => [0.12, -0.05, 0, 0, 0, 0.8, i < 350, 0],
  brake: i => [0, 0, 0, 0, 0, i < 120 ? 1 : 0, false, i >= 120 ? 64 : 0],
  reverse: i => [0, 0, 0, 0.3, 0.2, -0.35, false, 0],
  engineoff: i => [0.1, 0.2, -0.1, 0, 0, 0.8, false, i > 180 && i < 420 ? 128 : 0],
  neutral: i => [0, 0, 0, i < 140 ? 0.2 : 0, 0, i < 120 ? 0.15 : 0, false, 512],
  corecollision: i => [0, 0, 0, 0, 0, 1, false, 0],
  halocollision: i => [0, 0, 0, 0, 0, 1, false, 0],
  boxcollision: i => [0, 0, 0, 0, 0, 1, false, 0],
  voxelcollision: i => [0, 0, 0, 0, 0, 0.5, false, 0],
  boundary: i => [0, 0, 0, 0, 0, -0.35, false, 0],
  collision: i => [0, 0, 0, 0, 0, 1, false, 0],
  loaded: i => [0.5, -0.3, 0.2, -0.7, 0.6, 0.65, i < 240, i > 420 ? 64 : 0],
};
const dockCases = {};
if (docking) {
  for (const hull of Object.keys(S.HULLS))
    for (const skin of ['', 'frog', 'bee', 'strawberry', 'carrot', 'eggplant', 'pea-pod'])
      dockCases['settle/' + hull + '/' + skin] = { hull, skin };
  for (const kind of ['tilted', 'fast', 'inner', 'outer', 'ceiling', 'below', 'takeoff', 'engineoff', 'coast-release'])
    dockCases[kind] = { hull: 'fighter', skin: '', kind };
}
const active = reverseLimit
  ? { 'reverse-limit': i => [0, 0, 0, 0, 0, -0.45, false, 0] }
  : docking
    ? Object.fromEntries(
        Object.keys(dockCases).map(name => [
          name,
          i => {
            const kind = dockCases[name].kind;
            const release = ['takeoff', 'coast-release'].includes(kind) && i >= 180;
            return [
              0,
              0,
              0,
              0,
              0,
              0,
              false,
              (release ? 0 : 256) | (['engineoff', 'coast-release'].includes(kind) ? 128 : 0),
            ];
          },
        ]),
      )
    : profiles;
for (const [name, profile] of Object.entries(active)) {
  const s = S.newShip({
    id: 99,
    lo: S.cleanLo(docking ? dockCases[name] : { hull: 'fighter' }),
    human: {},
    hub: true,
    alive: true,
  });
  s.pos.set(name === 'collision' ? 500 : 900, name === 'collision' ? 65 : 400, 900);
  s.q.set(0, 0, 0, 1);
  s.vel.set(0, 0, -30);
  s.thr = 0.8;
  if (name === 'collision') s.pos.set(500, 1, 130);
  if (name === 'corecollision') s.pos.set(0, 250, 450);
  if (name === 'halocollision') s.pos.set(330, 550, 50);
  if (name === 'boxcollision') s.pos.set(0, -38, 620);
  if (name === 'boundary') s.pos.set(0, 200, 3299);
  if (name === 'voxelcollision') {
    const a = rocks.find(a => a.idx);
    s.pos.copy(a.c).add(new T.Vector3(a.vox[0], a.vox[1], a.vox[2]).multiplyScalar(S.AST_V));
  }
  if (name === 'loaded') {
    s.mount = { hold: 'racks', winch: 'center' };
    s.cargoUnits = 230;
  }
  if (docking) {
    const kind = dockCases[name].kind;
    s.pos.set(540, 24, 0);
    s.vel.set(0, 0, 0);
    s.q.setFromEuler(new T.Euler(0.08, 1.3, -0.07));
    if (kind === 'tilted') s.q.setFromEuler(new T.Euler(0, 0, Math.PI / 6));
    if (kind === 'fast') {
      s.vel.set(12.01, 0, 0);
      s.engineOff = true;
    }
    if (kind === 'inner') s.pos.x = 450;
    if (kind === 'outer') s.pos.x = 630;
    if (kind === 'ceiling') s.pos.y = 37;
    if (kind === 'below') s.pos.y = -40;
  }
  const state = () => ({
    p: s.pos.toArray(),
    q: s.q.toArray(),
    v: s.vel.toArray(),
    av: s.av.toArray(),
    be: s.boostE,
    bcd: s.boostCooldown,
    thr: s.thr,
    eo: s.engineOff,
    ...(docking ? { gd: !!s.gearDown, park: s.park || 0 } : {}),
    nativeFlight: N.flight(S, s),
  });
  const initial = state(),
    commands = [],
    expected = [];
  let corrections = 0;
  for (let i = 0; i < 600; i++) {
    const a = [i + 1, ...profile(i)];
    commands.push(a);
    const free = S.newShip({ lo: s.lo, human: {}, hub: true, alive: true });
    for (const k of ['pos', 'vel', 'q', 'av']) free[k].copy(s[k]);
    Object.assign(free, {
      thr: a[6],
      boostE: s.boostE,
      boosting: s.boosting,
      boostCooldown: s.boostCooldown,
      mount: s.mount,
      cargoUnits: s.cargoUnits,
      gearDown: s.gearDown,
      park: s.park,
    });
    S.fly(free, S.STEP, {
      yaw: a[1],
      pitch: a[2],
      roll: a[3],
      strafe: a[4],
      lift: a[5],
      boost: a[7],
      brake: !!(a[8] & 64),
      engineOff: !!(a[8] & 128),
      throttleStop: !!(a[8] & 512),
      gearDown: !!(a[8] & 256),
    });
    context.apply(s, a, true);
    if (free.pos.distanceTo(s.pos) > 1e-8 || free.vel.distanceTo(s.vel) > 1e-8) corrections++;
    if (i % 30 === 29) expected.push({ step: i + 1, ...state() });
  }
  if (name.includes('collision') && corrections === 0) throw Error(name + ' did not exercise collision');
  if (docking) {
    const firstDock = expected.findIndex(e => e.park);
    const rejected = ['tilted', 'inner', 'outer', 'ceiling', 'below'].includes(dockCases[name].kind);
    if (rejected && firstDock >= 0) throw Error(name + ' unexpectedly docked');
    if (!rejected && firstDock < 0) throw Error(name + ' never docked');
    if (['takeoff', 'coast-release'].includes(dockCases[name].kind) && expected.at(-1).park)
      throw Error(name + ' failed to release');
  }
  cases.push({ name, initial, commands, expected, collisionCorrections: corrections });
}
const out = {
  sourceCommit: require('node:child_process')
    .execFileSync('git', ['rev-parse', 'HEAD'], { cwd: root, encoding: 'utf8' })
    .trim(),
  browserApplySha256: crypto.createHash('sha256').update(source).digest('hex'),
  sharedSha256: crypto
    .createHash('sha256')
    .update(fs.readFileSync(path.join(root, 'shared.js')))
    .digest('hex'),
  step: S.STEP,
  world,
  cases,
};
const dest =
  process.argv.slice(2).find(a => !a.startsWith('--')) ||
  path.join(
    root,
    reverseLimit
      ? 'native/fixtures/reverse-limit.json'
      : docking
        ? 'native/fixtures/docking.json'
        : 'native/fixtures/movement.json',
  );
fs.mkdirSync(path.dirname(dest), { recursive: true });
fs.writeFileSync(dest, JSON.stringify(out));
console.log('Recorded ' + cases.length + ' browser prediction cases / ' + cases.length * 600 + ' steps: ' + dest);
