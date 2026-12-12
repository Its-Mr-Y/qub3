'use strict';
// Execute the unchanged checked-out server Match.mine method with original shared rules
// on disposable in-memory fixtures. No actual player saves or native outcome grant.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const path = require('node:path');
const root = path.join(__dirname, '../..');
const T = require(path.join(root, 'node_modules/three/build/three.cjs'));
const S = require(path.join(root, 'shared.js'))(T);
const source = fs.readFileSync(path.join(root, 'server.js'), 'utf8');
const start = source.indexOf('  mine(s, dir) {');
const end = source.indexOf('\n  }', start);
assert(start > 0 && end > start);
const code = source.slice(start, end + 4);
let saves = 0,
  receipts = 0,
  milestones = 0,
  checks = 0;
const DB = { players: {} };
const cargoUsed = p => Object.values(p.cargo).reduce((a, b) => a + b, 0);
const m = vm.runInNewContext('({ ' + code + '\n})', {
  S,
  DB,
  MILESTONES: { mine: () => milestones++, collect: () => milestones++ },
  cargoUsed,
  save: () => saves++,
  Date,
  // Deterministic fixture input: exercise ordinary yield; the unmodified source
  // still owns its rare cosmetic/prism bonus branch and real sockets use real RNG.
  Math: Object.assign(Object.create(Math), { random: () => 0.99 }),
  process: { env: {} },
}).mine;
function yes(ok, name) {
  assert.ok(ok, name);
  checks++;
}
const cfg = { ...S.SECTORS.haven, n: 3, hulks: 1 };
const field = S.genField(cfg.seed, cfg);
let origin,
  direction = new T.Vector3(0, 0, -1),
  selected;
for (const a of field) {
  for (let vi = 0; vi < a.n && !selected; vi++) {
    const xyz = a.vox.slice(vi * 4, vi * 4 + 3);
    const at = new T.Vector3(...xyz).multiplyScalar(S.AST_V).add(a.c);
    for (const range of [12, 20, 30, 45, 60]) {
      const sample = at.clone().addScaledVector(direction, -range);
      const hit = S.rayVoxel(field, new Map(), sample, direction, S.MINE_RANGE);
      if (hit && hit.ore === 0) {
        origin = sample;
        selected = hit;
        break;
      }
    }
  }
  if (selected) break;
}
yes(!!selected, 'original source generated reachable ferrite target');
function scenario(xp, used = 0, previous = null) {
  const cargo = { ferrite: used, lumen: 0, pyrene: 0, qubite: 0, prism: 0, mineralCase: 0, mineralPigment: 0 };
  const p = { fit: {}, lo: { hull: 'interceptor' }, cargo, skills: { mining: xp, hauling: 0 } };
  DB.players.test = p;
  const s = { tok: 'test', id: 8, pos: origin.clone(), lo: p.lo, fb: { mine: 0.25 } };
  const match = {
    sector: 'haven',
    field,
    mined: previous || new Map(),
    cfg: { pvp: false, station: false },
    ev: [],
    note: (ship, message) => {
      ship.note = message;
    },
    cargo: () => receipts++,
  };
  m.call(match, s, direction);
  return { match, s, p };
}
const before = { saves, receipts, milestones };
let result = scenario(0);
yes(
  result.match.ev.some(e => e[0] === 'vx' && e[1] === selected.a.id),
  'Node emits authoritative vx',
);
yes(result.p.cargo.ferrite === 1 && result.p.skills.mining === S.ORE_XP[0], 'Node alone grants ore and XP');
yes(
  saves === before.saves + 1 && receipts === before.receipts + 1 && milestones === before.milestones + 1,
  'Node alone persists and emits cg after success',
);
const stale = scenario(0, 0, result.match.mined);
yes(
  !stale.match.ev.some(e => e[0] === 'vx' && e[1] === selected.a.id && e[2] === selected.vi),
  'mined same voxel cannot yield duplicate vx',
);
// A low level cannot mine a source ore with a higher requirement: choose a concrete
// current source ray hit rather than inventing another method or outcome.
let high;
for (const a of field)
  for (let i = 0; i < a.n && !high; i++) {
    if (a.vox[i * 4 + 3] === 0) continue;
    const point = new T.Vector3(a.vox[i * 4], a.vox[i * 4 + 1], a.vox[i * 4 + 2]).multiplyScalar(S.AST_V).add(a.c);
    const sample = point.clone().addScaledVector(direction, -20);
    const ray = S.rayVoxel(field, new Map(), sample, direction, S.MINE_RANGE);
    if (ray && ray.ore > 0) high = { sample, ray };
  }
yes(!!high, 'original source generated higher-level ore hit');
origin = high.sample;
const denied = scenario(0);
yes(
  denied.match.ev.length === 0 && denied.p.cargo[S.ORES[high.ray.ore]] === 0 && !!denied.s.note,
  'source level gate denies mining grant',
);
console.log('Original Node mine method checks=' + checks + '; no client authority');
