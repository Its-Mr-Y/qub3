const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs'),
  vm = require('node:vm'),
  T = require('three'),
  S = require('./shared')(T);
const context = { S, T, Math, Date, MAXREW: 450, HITLOG: false, v3: v => v.toArray(), r4: n => +n.toFixed(4), _bt: {} };
for (const n of ['_aim', '_mo', '_mv', '_tp', '_bd', '_be', '_tA', '_x1', '_x2', '_x3', '_x4'])
  context[n] = new T.Vector3();
const source = fs.readFileSync('server.js', 'utf8');
context.posAt = vm.runInNewContext(
  source.slice(source.indexOf('function posAt('), source.indexOf('const _tH')) + ';posAt',
  context,
);
const Match = vm.runInNewContext(
  source.slice(source.search(/class Match\s*\{/), source.indexOf('\nfunction applySolo')) + ';Match',
  context,
);
const dir = new T.Vector3(0, 0, -1);
function setup() {
  const s = S.newShip({ id: 1, team: 0, skill: 1, lo: { ...S.DEFLO, wep: 'laser' } });
  S.spawnAt(s, () => 0.5);
  s.pos.set(0, 0, 0);
  s.q.identity();
  s.prot = 0;
  s.heat = 0;
  s.fireT = 0;
  const m = Object.assign(Object.create(Match.prototype), {
    ships: [s],
    rocks: [],
    objs: [],
    tur: [],
    projs: [],
    ev: [],
    cfg: { pve: true },
    damage(t, p) {
      this.hit = { t, p };
    },
    dropObj(o) {
      this.objs.splice(this.objs.indexOf(o), 1);
    },
  });
  const tick = () => {
    context._mo.set(0, 0, 0);
    m.beamTick(s, dir, 0, S.WEAPONS.laser, 0, 1);
    return m.ev.find(e => e[0] === 'bz');
  };
  return { s, m, tick };
}
const wall = z => ({
  k: 'w',
  team: 1,
  hp: 100,
  p: new T.Vector3(0, 0, -z),
  n: new T.Vector3(0, 0, 1),
  r: new T.Vector3(1, 0, 0),
  u: new T.Vector3(0, 1, 0),
});
test('beam damages the nearest obstacle, regardless of insertion order or object type', () => {
  const { m, tick } = setup(),
    far = wall(100),
    near = wall(40);
  m.objs = [far, near];
  assert.equal(tick()[6], 40);
  assert.equal(far.hp, 100);
  assert.ok(near.hp < 100);
  const second = setup(),
    mine = { k: 'm', team: 1, hp: 1, p: new T.Vector3(0, 0, -20) },
    back = wall(100);
  second.m.objs = [back, mine];
  const e = second.tick();
  assert.ok(e[6] < 20);
  assert.equal(back.hp, 100);
  assert.equal(second.m.objs.includes(mine), false);
});
test('beam stops at a turret surface and does not damage a ship behind it', () => {
  const { s, m, tick } = setup();
  const enemy = { id: 2, team: 1, alive: true, pos: new T.Vector3(0, 0, -80), r: 5 };
  const turret = { team: 1, hp: 100, p: new T.Vector3(0, 0, -30) };
  m.ships.push(enemy);
  m.tur.push(turret);
  const e = tick();
  assert.ok(e[6] < 30);
  assert.equal(e[7], 0);
  assert.equal(m.hit, undefined);
  assert.equal(turret.hp, 83);
});
test('manual beam damage still reaches an engine-off ship without acquiring a lock', () => {
  const { s, m, tick } = setup();
  const enemy = { id: 2, team: 1, alive: true, engineOff: true, pos: new T.Vector3(0, 0, -80), r: 5 };
  m.ships.push(enemy);
  assert.equal(S.targetable(enemy), false);
  assert.equal(tick()[7], 2);
  assert.equal(m.hit.t, enemy);
  assert.equal(m.hit.p.l, 17);
});
test('world occlusion, range and friendly ships bound beam hits', () => {
  const { m, tick } = setup();
  m.rocks = [{ c: new T.Vector3(0, 0, -30), r: 5 }];
  m.ships.push({ id: 2, team: 1, alive: true, pos: new T.Vector3(0, 0, -80), r: 5 });
  assert.equal(tick()[6], 25);
  assert.equal(m.hit, undefined);
  const empty = setup();
  empty.m.ships.push(
    { id: 2, team: 0, alive: true, pos: new T.Vector3(0, 0, -20), r: 5 },
    { id: 3, team: 1, alive: true, pos: new T.Vector3(0, 0, -860), r: 5 },
  );
  assert.equal(empty.tick()[6], 850);
  assert.equal(empty.m.hit, undefined);
});
test('laser uses server rate/heat gates and never creates a projectile', () => {
  const { s, m } = setup();
  m.fire(s, dir, 0, () => 0.5, 0, 1);
  m.fire(s, dir, 0, () => 0.5, 0, 2);
  assert.equal(m.ev.filter(e => e[0] === 'bz').length, 1);
  assert.equal(m.projs.length, 0);
  assert.ok(s.heat > 0);
  s.fireT = 0;
  s.heat = 1;
  s.oh = true;
  m.fire(s, dir, 0, () => 0.5, 0, 3);
  assert.equal(m.ev.filter(e => e[0] === 'bz').length, 1);
});
test('beam uses rewound positions and preserves crafted damage multipliers', () => {
  const { s, m } = setup(),
    now = Date.now();
  const enemy = {
    id: 2,
    team: 1,
    alive: true,
    pos: new T.Vector3(90, 0, -80),
    r: 5,
    spawnMs: now - 1000,
    hist: [
      { t: now - 250, p: new T.Vector3(0, 0, -80), v: new T.Vector3() },
      { t: now - 50, p: new T.Vector3(0, 0, -80), v: new T.Vector3() },
    ],
  };
  m.ships.push(enemy);
  s.fb = { dmg: 1, g1: 1.35, g2: 1 };
  context._mo.set(0, 0, 0);
  m.beamTick(s, dir, 0, S.WEAPONS.laser, 150, 1);
  assert.equal(m.hit.t, enemy);
  assert.equal(m.hit.p.l, 17 * 1.35);
  const c = Array(16).fill(0);
  c[10] = 1;
  const aim = S.cmdAim(s, c, 10, new T.Vector3());
  assert.ok(aim.angleTo(dir) <= 0.201, 'forged sideways aim remains inside server cone');
});
