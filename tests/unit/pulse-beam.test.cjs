const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs'),
  vm = require('node:vm'),
  T = require('three'),
  S = require(require('node:path').resolve('shared.js'))(T);
const context = { S, T, Math, Date, process: { env: {} }, v3: v => v.toArray(), r4: n => +n.toFixed(4), _bt: {} };
for (const n of ['_aim', '_mo', '_mv', '_tp', '_bd', '_be', '_tA', '_x1', '_x2', '_x3', '_x4'])
  context[n] = new T.Vector3();
const source = fs.readFileSync('server.js', 'utf8');
vm.runInNewContext(
  source.slice(source.indexOf('const MAXREW ='), source.indexOf('const _flightStart')) +
    source.slice(source.indexOf('function posAt('), source.indexOf('const _tH')),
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
  const tick = (origin = new T.Vector3(), ray = dir, off = 0) => {
    context._mo.copy(origin);
    m.beamTick(s, ray, 0, S.WEAPONS.laser, off, 1);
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

// These fixtures execute unchanged production OBB, rewind and Match methods;
// expected surface distances come from the hull boxes, not a second beam picker.
function capital(id = 2, z = 470) {
  const c = S.newShip({ id, team: 1, npcKind: 'dreadnought', lo: { ...S.DEFLO, hull: 'frigate' } });
  S.spawnAt(c, () => 0.5);
  S.worldStats(c);
  c.pos.set(0, 0, -z);
  c.q.identity();
  c.prot = 0;
  return c;
}
function fighter(id, z) {
  return { id, team: 1, alive: true, pos: new T.Vector3(0, 0, -z), r: 4 };
}
test('capital centerline hits its hull beyond sphere entry, from both unchanged wing muzzle rays', () => {
  for (const slot of [0, 1]) {
    const { s, m } = setup(),
      c = capital();
    m.ships.push(c);
    m.fire(s, dir, slot, () => 0.5, 0, 1);
    const e = m.ev.find(e => e[0] === 'bz');
    assert.equal(e[7], c.id);
    // Main keel extends 162m along Z, with the existing 2m hit padding.
    const muzzle = new T.Vector3(),
      velocity = new T.Vector3();
    const local = S.newShip({ id: 10, lo: s.lo });
    S.spawnAt(local, () => 0.5);
    local.pos.copy(s.pos);
    local.q.copy(s.q);
    S.gunFire(local, dir, slot, () => 0.5, muzzle, velocity);
    assert.equal(e[6], Math.round((470 + muzzle.z - 164) * 10) / 10);
    assert.deepEqual(Array.from(e.slice(3, 6)), dir.toArray(), 'beam direction is not converged');
    assert.equal(m.hit.t, c);
    assert.equal(m.hit.p.l, 17);
    assert.equal(m.projs.length, 0);
  }
});
test('a small ship inside a capital sphere but in front of its hull is the nearest hit', () => {
  for (const reverse of [false, true]) {
    const { m, tick } = setup(),
      c = capital(),
      small = fighter(3, 295);
    m.ships.push(...(reverse ? [small, c] : [c, small]));
    const e = tick();
    assert.equal(e[7], small.id);
    assert.equal(e[6], 291);
    assert.equal(m.hit.t, small);
  }
});
test('multiple capitals are ordered by compound hull entry, not sphere entry or array order', () => {
  for (const reverse of [false, true]) {
    const { m, tick } = setup(),
      a = capital(2, 470),
      b = capital(3, 500);
    a.q.setFromAxisAngle(new T.Vector3(0, 1, 0), Math.PI / 2);
    m.ships.push(...(reverse ? [b, a] : [a, b]));
    const e = tick();
    assert.equal(e[7], b.id, 'farther sphere has the closer real hull');
    assert.equal(e[6], 336);
    assert.equal(m.hit.t, b);
  }
});
test('a capital broadphase gap stays empty or exposes a farther ship or capital', () => {
  const origin = new T.Vector3(120, 60, 0); // Within r=190, outside all padded hull boxes.
  for (const behind of ['empty', 'fighter', 'capital']) {
    for (const reverse of [false, true]) {
      const { m, tick } = setup(),
        gap = capital(),
        targets = [gap];
      if (behind !== 'empty') {
        const b = behind === 'fighter' ? fighter(3, 700) : capital(3, 700);
        b.pos.x = 120;
        b.pos.y = 60;
        targets.push(b);
      }
      m.ships.push(...(reverse ? targets.reverse() : targets));
      const e = tick(origin);
      assert.equal(e[7], behind === 'empty' ? 0 : 3);
      assert.equal(e[6], behind === 'empty' ? 850 : behind === 'fighter' ? 696 : 536);
      assert.notEqual(m.hit?.t, gap);
    }
  }
});
test('world, walls, mines and turrets keep their limit through capital refinement and hull gaps', () => {
  for (const gap of [false, true]) {
    for (const type of ['world', 'wall', 'mine', 'turret']) {
      const { m, tick } = setup(),
        origin = new T.Vector3(gap ? 120 : 0, gap ? 60 : 0, 0);
      const c = capital(),
        behind = fighter(3, 700);
      behind.pos.x = origin.x;
      behind.pos.y = origin.y;
      m.ships.push(c, behind);
      const p = origin.clone().add(new T.Vector3(0, 0, -290));
      let obstacle;
      if (type === 'world') m.rocks = [{ c: p, r: 5 }];
      else if (type === 'wall') {
        obstacle = wall(290);
        obstacle.p.copy(p);
        m.objs.push(obstacle);
      } else if (type === 'mine') {
        obstacle = { k: 'm', team: 1, hp: 1, p };
        m.objs.push(obstacle);
      } else {
        obstacle = { team: 1, hp: 100, p };
        m.tur.push(obstacle);
      }
      const e = tick(origin);
      assert.equal(e[7], 0, type + ' before actual hull or gap target');
      assert.ok(e[6] <= 290);
      assert.equal(m.hit, undefined);
      if (type === 'wall') assert.equal(obstacle.hp, 100 - 17 * 0.67);
      if (type === 'mine') assert.equal(m.objs.includes(obstacle), false);
      if (type === 'turret') assert.equal(obstacle.hp, 83);
    }
  }
});
test('a nearer capital hull prevents damage to a farther obstacle', () => {
  const { m, tick } = setup(),
    c = capital(),
    back = wall(350);
  m.ships.push(c);
  m.objs.push(back);
  assert.equal(tick()[7], c.id);
  assert.equal(back.hp, 100);
});
test('capital range, team, alive, engine-off and protection behavior is preserved', () => {
  for (const mode of ['out-of-range', 'friendly', 'dead', 'engine-off', 'protected']) {
    const { s, m, tick } = setup(),
      c = capital();
    if (mode === 'out-of-range') c.pos.z = -1020; // Sphere at 830, hull at 856: outside 850m.
    if (mode === 'friendly') c.team = s.team;
    if (mode === 'dead') c.alive = false;
    if (mode === 'engine-off') c.engineOff = true;
    if (mode === 'protected') c.prot = 1;
    m.ships.push(c);
    if (mode === 'protected') {
      m.damage = Match.prototype.damage;
      m.cd = 0;
      const before = c.hp + c.sh;
      assert.equal(tick()[7], c.id, 'protected hull still intercepts the beam');
      assert.equal(c.hp + c.sh, before, 'real damage method preserves protection');
    } else {
      const hit = mode === 'engine-off';
      assert.equal(tick()[7], hit ? c.id : 0, mode);
      assert.equal(!!m.hit, hit, mode);
    }
  }
});
test('capital intersection uses rewound position and rejects history before respawn', () => {
  for (const respawn of [false, true]) {
    const { m, tick } = setup(),
      c = capital(),
      now = Date.now();
    c.pos.x = 500;
    c.spawnMs = now - (respawn ? 10 : 1000);
    c.hist = [250, 50].map(age => ({ t: now - age, p: new T.Vector3(0, 0, -470), v: new T.Vector3() }));
    m.ships.push(c);
    const e = tick(new T.Vector3(), dir, 150);
    assert.equal(e[7], respawn ? 0 : c.id);
    assert.equal(e[6], respawn ? 850 : 306);
  }
});

test('non-beam projectiles retain per-wing convergence at selected and locked ranges', () => {
  for (const slot of [0, 1])
    for (const distance of [30, 250, 800])
      for (const key of ['tgt', 'lk']) {
        const { s, m } = setup();
        s.lo.wep = s.lo.wep2 = 'kinetic';
        s[key] = fighter(2, distance);
        s.vel.set(3, 1, -4);
        const ray = new T.Vector3(0.02, 0.01, -1).normalize();
        const local = S.newShip({ id: 10, lo: s.lo });
        S.spawnAt(local, () => 0.5);
        local.pos.copy(s.pos);
        local.q.copy(s.q);
        const muzzle = new T.Vector3(),
          velocity = new T.Vector3();
        const w = S.gunFire(local, ray, slot, () => 0.5, muzzle, velocity);
        const expected = s.pos
          .clone()
          .addScaledVector(ray, distance)
          .sub(muzzle)
          .normalize()
          .multiplyScalar(w.spd)
          .add(s.vel);
        m.fire(s, ray, slot, () => 0.5, 0, 1);
        assert.equal(m.projs.length, 1);
        assert.ok(m.projs[0].p.distanceTo(muzzle) < 1e-12);
        assert.ok(m.projs[0].v.distanceTo(expected) < 1e-10, 'projectile still converges from its own wing');
        assert.equal(
          m.ev.some(e => e[0] === 'bz'),
          false,
        );
      }
});
