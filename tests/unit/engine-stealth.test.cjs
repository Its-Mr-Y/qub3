const { test } = require('node:test'),
  assert = require('node:assert/strict'),
  fs = require('node:fs'),
  vm = require('node:vm'),
  T = require('three'),
  S = require('./shared')(T);
function ship(id = 1, team = 0, hull = 'fighter') {
  const s = S.newShip({ id, team, skill: 0.7, lo: { ...S.DEFLO, hull, wep: 'rocket' } });
  S.spawnAt(s, () => 0.5);
  s.pos.set(0, 1400, -100 * (id - 1));
  s.vel.set(0, 0, 0);
  s.q.identity();
  s.thr = 0;
  s.prot = 0;
  return s;
}
test('engine shutdown drops locks and bot targets immediately; restart allows reacquisition', () => {
  const a = ship(),
    b = ship(2, 1);
  a.tgt = b;
  S.lockStep(a, 1);
  assert.equal(a.lk, b);
  a.ai.t = 999;
  b.engineOff = true;
  S.lockStep(a, 0.01);
  assert.equal(a.tgt, null);
  assert.equal(a.lk, null);
  assert.equal(a.lkTo, null);
  assert.equal(a.lkT, 0);
  a.tgt = b;
  const c = S.botThink(a, S.STEP, { ships: [a, b], rocks: [], t: 0 });
  assert.equal(a.tgt, null);
  assert.ok(!c.fire && !c.fire2);
  assert.equal(S.chooseTgt(a, [a, b]), null);
  b.engineOff = false;
  assert.equal(S.chooseTgt(a, [a, b]), b);
  a.tgt = b;
  S.lockStep(a, 1);
  assert.equal(a.lk, b);
  b.ckT = 1;
  assert.equal(S.targetable(b), false);
  b.ckT = 0;
  b.alive = false;
  assert.equal(S.targetable(b), false);
});
// Exercise the actual server methods without starting sockets or opening saves.
const source = fs.readFileSync('server.js', 'utf8'),
  context = {
    S,
    T,
    Math,
    Date,
    STEP: S.STEP,
    ZERO: { yaw: 0, pitch: 0, roll: 0, strafe: 0, lift: 0, boost: false },
    TZERO: new T.Vector3(),
    TUR_LO: { wep: 'laser', wep2: 'laser' },
    TUR_W: S.WEAPONS.laser,
    TUR_DMUL: 16.8 / S.WEAPONS.laser.dmg,
    v3: v => v.toArray(),
    MAXREW: 450,
    HITLOG: false,
  };
for (const name of [
  '_aim',
  '_mo',
  '_mv',
  '_tp',
  '_tH',
  '_tA',
  '_tB',
  '_u',
  '_w',
  '_O',
  '_a',
  '_x1',
  '_x2',
  '_x3',
  '_x4',
])
  context[name] = new T.Vector3();
const Match = vm.runInNewContext(
  source.slice(source.search(/class Match\s*\{/), source.indexOf('\nfunction applySolo')) + ';Match',
  context,
);
function match(ships) {
  return Object.assign(Object.create(Match.prototype), {
    ships,
    projs: [],
    ev: [],
    t: 0,
    cd: 0,
    rocks: [],
    tur: [],
    note() {},
    cfg: { pve: true },
  });
}
test('stale locks cannot launch guided rockets; manual fire still works', () => {
  const a = ship(),
    b = ship(2, 1),
    m = match([a, b]);
  a.lk = b;
  b.engineOff = true;
  m.fire(a, new T.Vector3(0, 0, -1), 0, () => 0.5);
  assert.equal(m.projs.length, 1);
  assert.equal(m.projs[0].hm, null);
  assert.equal(m.ev[0][5], 0);
  a.fireT = 0;
  b.engineOff = false;
  m.fire(a, new T.Vector3(0, 0, -1), 0, () => 0.5);
  assert.equal(m.projs[1].hm, b);
});
test('turrets and dreadnought targeting ignore powered-down ships', () => {
  const a = ship(),
    b = ship(2, 1),
    m = match([a, b]);
  m.tur = [{ id: 1, t: 10, hp: 100, own: a, p: a.pos.clone(), team: 0, fireT: 0 }];
  b.engineOff = true;
  m.turretStep(0.1);
  assert.equal(m.projs.length, 0);
  b.engineOff = false;
  m.turretStep(0.1);
  assert.equal(m.projs.length, 1);
  a.npcKind = 'dreadnought';
  b.human = {};
  m.worldPosition = () => {};
  m.fire = () => assert.fail('dreadnought fired at an engine-off ship');
  b.engineOff = true;
  m.worldStep(a, 0.1);
  assert.equal(a.tgt, null);
  let fired = 0;
  m.fire = () => fired++;
  b.engineOff = false;
  m.worldStep(a, 0.1);
  assert.equal(a.tgt, b);
  assert.ok(fired > 0);
});
test('tether acquisition refuses engine-off ships even with a stale lock', () => {
  const a = ship(1, 0, 'harpoon'),
    b = ship(2, 1),
    m = match([a, b]);
  a.lk = b;
  b.engineOff = true;
  m.skill2(a, 'tether');
  assert.ok(!a.thTo);
  assert.equal(b.thT, 0);
  b.engineOff = false;
  m.skill2(a, 'tether');
  assert.equal(a.thTo, b);
});
test('shutdown breaks in-flight missile guidance and existing tethers; physical hits remain possible', () => {
  const a = ship(),
    b = ship(2, 1),
    m = match([a, b]);
  a.lk = b;
  m.fire(a, new T.Vector3(0, 0, -1), 0, () => 0.5);
  const rocket = m.projs[0];
  b.engineOff = true;
  Object.assign(m, {
    M: {},
    tut: true,
    time: 100,
    score: [0, 0],
    def: { score: 999 },
    tick: 0,
    beacons: [],
    heal() {},
    turretStep() {},
    objStep() {},
    hitTurret() {
      return false;
    },
    hitObj() {
      return false;
    },
    bcast() {},
    damage() {
      this.hits = (this.hits || 0) + 1;
    },
  });
  a.passive = b.passive = true;
  m.step(S.STEP);
  assert.equal(rocket.hm, null);
  assert.equal(b.missileIn, false);
  rocket.p.copy(b.pos);
  rocket.q.copy(b.pos);
  rocket.v.set(0, 0, 0);
  m.tick = 0;
  m.step(S.STEP);
  assert.ok(m.hits >= 1);
  const c = ship(3, 0, 'harpoon');
  c.thTo = b;
  c.actT = 2;
  b.thBy = c;
  b.thT = 2;
  m.ships = [c, b];
  m.objs = [];
  m.objStep = Match.prototype.objStep;
  m.objStep(S.STEP);
  assert.equal(c.thTo, null);
  assert.equal(b.thBy, null);
});
