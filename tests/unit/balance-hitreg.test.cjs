// Deterministic measurements of production collision, interpolation and Pulse Laser code.
// Run from the repository root, or through the staged unit runner. No sockets or saves.
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const { execFileSync } = require('node:child_process');
const T = require('three');
const S = require(path.resolve('shared.js'))(T);
const baseline = process.env.BALANCE_BASELINE === '1';
const source = baseline
  ? execFileSync('git', ['show', '8a27e0c:server.js'], { encoding: 'utf8' })
  : fs.readFileSync('server.js', 'utf8');
const client = fs.readFileSync('public/_partB.js', 'utf8');
const measure = baseline || process.env.BALANCE_MEASURE === '1';
let now = 10000;
const context = {
  S,
  T,
  Math,
  Date: { now: () => now },
  process: { env: { HITLOG: '1', ...(process.env.BALANCE_MAXREW ? { MAXREW: process.env.BALANCE_MAXREW } : {}) } },
  v3: v => v.toArray(),
  r4: n => +n.toFixed(4),
  _bt: {},
};
vm.createContext(context);
vm.runInContext(source.slice(source.indexOf('const MAXREW ='), source.indexOf('const _tH')), context);
for (const n of ['_tA', '_x1', '_x2', '_x3', '_x4']) context[n] = new T.Vector3();
const Match = vm.runInContext(
  source.slice(source.search(/class Match\s*\{/), source.indexOf('\nfunction applySolo')) + ';Match',
  context,
);
const rewind = vm.runInContext(
  '(c) => ' + source.match(/const off = (S\.clamp\(Date\.now\(\) - c\[9\], 0, MAXREW\))/)[1],
  context,
);
const interp = vm.runInNewContext(
  client.slice(client.indexOf('function interp('), client.indexOf('function update(dt)')) + ';interp',
  { clamp: S.clamp, lerp: (a, b, k) => a + (b - a) * k, _qa: new T.Quaternion(), _qb: new T.Quaternion() },
);
function ship(hull, id = 1) {
  const s = S.newShip({ id, team: id - 1, lo: { ...S.DEFLO, hull, wep: 'laser', wep2: 'laser' } });
  S.spawnAt(s, () => 0.5);
  s.pos.set(0, 0, 0);
  s.q.identity();
  s.prot = 0;
  s.spawnMs = 1;
  return s;
}
function match(ships) {
  return Object.assign(Object.create(Match.prototype), {
    ships,
    rocks: [],
    objs: [],
    tur: [],
    projs: [],
    ev: [],
    cfg: { pve: true },
    cd: 0,
    t: 10,
  });
}
function collision(aHull, bHull, boost, configure = () => {}) {
  const a = ship(aHull),
    b = ship(bHull, 2),
    m = match([a, b]);
  b.pos.set(0, 0, -(a.r + b.r - 0.1));
  a.vel.set(0, 0, -a.st.spd * (boost ? 1.65 : 1));
  b.vel.set(0, 0, b.st.spd * (boost ? 1.65 : 1));
  configure(a, b, m);
  const hp = [a.hp, b.hp],
    shields = [a.sh, b.sh];
  m.shipBump();
  assert.deepEqual([a.sh, b.sh], shields, 'ordinary impacts bypass shields');
  assert.ok(a.pos.distanceTo(b.pos) >= a.r + b.r - 1e-8, 'collision separates hulls');
  return {
    damage: [hp[0] - a.hp, hp[1] - b.hp],
    pct: [((hp[0] - a.hp) / hp[0]) * 100, ((hp[1] - b.hp) / hp[1]) * 100],
  };
}
test('measured head-on impact damage, with unrelated hull pairs as controls', () => {
  const rows = [];
  for (const [a, b] of [
    ['interceptor', 'interceptor'],
    ['interceptor', 'fighter'],
    ['interceptor', 'frigate'],
    ['fighter', 'fighter'],
    ['fighter', 'frigate'],
  ]) {
    for (const boost of [false, true]) {
      const result = collision(a, b, boost);
      rows.push({ pair: a + '/' + b, speed: boost ? 'boost' : 'cruise', percent: result.pct.map(x => +x.toFixed(4)) });
      if (!measure) {
        const k = a === 'interceptor' || b === 'interceptor' ? 1.1 : 2.2;
        const closing = (S.HULLS[a].spd + S.HULLS[b].spd) * (boost ? 1.65 : 1);
        const totalMass = S.HULLS[a].hp + S.HULLS[b].hp;
        assert.ok(Math.abs(result.damage[0] - (closing * k * S.HULLS[b].hp) / totalMass) < 1e-8);
        assert.ok(Math.abs(result.damage[1] - (closing * k * S.HULLS[a].hp) / totalMass) < 1e-8);
        const reversed = collision(b, a, boost);
        assert.deepEqual(reversed.damage, [...result.damage].reverse(), 'independent of ship array order');
      }
    }
  }
  console.log('RAM ' + JSON.stringify(rows));
});
test('friendly, safe, protected and slow collisions keep their damage rules', () => {
  for (const configure of [
    (a, b) => {
      b.team = a.team;
    },
    (a, b, m) => {
      m.sector = true;
      m.cfg.pve = false;
    },
    (a, b) => {
      a.prot = b.prot = 1;
    },
    (a, b) => {
      a.vel.set(0, 0, -10);
      b.vel.set(0, 0, 10);
    },
  ])
    assert.deepEqual(collision('interceptor', 'fighter', false, configure).damage, [0, 0]);
  let active = 0;
  collision('interceptor', 'breacher', true, (a, b, m) => {
    b.rmT = 1;
    m.ramHit = r => {
      assert.equal(r, b);
      active++;
    };
  });
  assert.equal(active, 1, 'active Breacher Ram still uses its separate path');
});

// Steady symmetric delay: the snapshot-arrival clock estimate is -latency.
// Sweep client batching (0..33 ms) and server tick phase (0..33 ms), at 15 Hz snapshots.
// Each independent trial fires one ready gun; this measures registration, not cooldown/heat throughput.
function trial(latency, hull, boost, slot, edge, phase, distance, mode) {
  const shotTime = 10000 + phase * 1.37;
  const renderTime = shotTime - latency - 130;
  now = shotTime + latency + (phase % 34) + ((phase * 13) % 34);
  const a = ship('fighter'),
    b = ship(hull, 2),
    seen = ship(hull, 2),
    m = match([a, b]);
  a.human = {};
  const speed = b.st.spd * (boost ? 1.65 : 1);
  const position = t => [30 * Math.sin(((t - renderTime) * speed) / 30000), 0, -distance];
  const velocity = t => [speed * Math.cos(((t - renderTime) * speed) / 30000), 0, 0];
  const round = v => v.map(x => Math.round(x * 100) / 100);
  seen.buf = [];
  for (let i = 110; i <= Math.floor(now / (1000 / 15)); i++) {
    const ts = Math.round((i * 1000) / 15),
      p = round(position(ts)),
      v = round(velocity(ts));
    if (ts > now) continue;
    context.histPush(b, ts, p, v);
    if (ts + latency <= shotTime) seen.buf.push({ ts, p, v, q: [0, 0, 0, 1] });
  }
  b.pos.set(...position(now));
  interp(seen, renderTime);
  const origin = new T.Vector3(),
    vel = new T.Vector3();
  const localShooter = ship('fighter');
  assert.ok(S.gunFire(localShooter, new T.Vector3(0, 0, -1), slot, () => 0.5, origin, vel));
  const aim = seen.pos
    .clone()
    .add(new T.Vector3(edge * seen.r, 0, 0))
    .sub(origin)
    .normalize();
  const c = [phase + 1, 0, 0, 0, 0, 0, 0, false, 1 << slot, Math.round(renderTime)];
  c.push(...aim.toArray().map(x => +x.toFixed(4)), ...aim.toArray().map(x => +x.toFixed(4)));
  const dir = S.cmdAim(a, c, 10 + slot * 3, new T.Vector3());
  if (mode === 'occluded') m.rocks = [{ c: origin.clone().addScaledVector(dir, 50), r: 10 }];
  if (mode === 'dead') b.alive = seen.alive = false;
  if (mode === 'friendly') b.team = seen.team = a.team;
  if (mode === 'protected') b.prot = seen.prot = 1;
  if (mode === 'respawn') b.spawnMs = now - 10;
  const local = S.beamShips(origin, dir, S.beamWorld(origin, dir, S.srange(a, slot), m.rocks), [seen], a.team, a, null);
  const sq = c[0] * 2 + slot;
  const hp = b.hp + b.sh;
  const off = rewind(c),
    requested = now - c[9];
  m.fire(a, dir, slot, () => 0.5, off, sq);
  const registered = m.ev.some(e => e[0] === 'bh' && e[2] === sq);
  return { local: !!local.s && !seen.prot, registered, damaged: b.hp + b.sh < hp, clipped: off < requested };
}
for (const latency of [0, 75, 150]) {
  test(`Pulse Laser hit agreement at ${latency} ms one-way (${latency * 2} ms RTT)`, () => {
    let local = 0,
      registered = 0,
      clippedMisses = 0;
    for (const hull of ['interceptor', 'fighter', 'frigate'])
      for (const boost of [false, true])
        for (const slot of [0, 1])
          for (const edge of [-0.8, 0, 0.8])
            for (let phase = 0; phase < 68; phase++) {
              const r = trial(latency, hull, boost, slot, edge, phase, [200, 500, 750][phase % 3]);
              if (r.local) {
                local++;
                if (r.registered) registered++;
                else if (r.clipped) clippedMisses++;
              }
              assert.equal(r.registered, r.damaged, 'confirmation represents actual damage');
            }
    console.log(
      'HITREG ' +
        JSON.stringify({
          oneWayMs: latency,
          rttMs: latency * 2,
          local,
          registered,
          clippedMisses,
          percent: +((registered / local) * 100).toFixed(4),
        }),
    );
    assert.ok(local > 2000, 'enough eligible locally seen hits');
    if (!measure) assert.ok(registered / local >= 0.99, 'at least 99% of eligible local hits register');
  });
}
test('lag compensation respects occlusion, teams, protection, death and respawn', () => {
  for (const latency of [0, 75, 150])
    for (const mode of ['occluded', 'friendly', 'protected', 'dead', 'respawn']) {
      const r = trial(latency, 'interceptor', true, 0, 0, 51, 500, mode);
      assert.equal(r.registered, false, mode);
      assert.equal(r.damaged, false, mode);
    }
});
test('future and ancient command timestamps remain bounded', () => {
  const c = Array(10).fill(0);
  c[9] = now + 1000;
  assert.equal(rewind(c), 0);
  c[9] = now - 10000;
  assert.equal(rewind(c), vm.runInContext('MAXREW', context));
});

test('off-target aim still misses with lag compensation', () => {
  for (const latency of [0, 75, 150])
    for (const slot of [0, 1])
      for (const edge of [-1.5, 1.5]) {
        const r = trial(latency, 'interceptor', true, slot, edge, 51, 500);
        assert.equal(r.local, false);
        // The baseline cap can rewind to the wrong position; require agreement after the fix.
        if (!measure) assert.equal(r.registered, false);
      }
});

test('beam rays remain client-identical regardless of selected or locked target range', () => {
  for (const slot of [0, 1])
    for (const distance of [30, 250, 800])
      for (const key of ['lk', 'tgt']) {
        const a = ship('fighter'),
          b = ship('interceptor', 2),
          m = match([a, b]);
        b.pos.set(40, 0, -distance);
        a[key] = b;
        const dir = new T.Vector3(0.02, 0.01, -1).normalize();
        let traced = false;
        m.beamTick = (s, ray, sl) => {
          assert.equal(s, a);
          assert.equal(sl, slot);
          assert.ok(ray.distanceTo(dir) < 1e-12, 'a server-only convergence must not bend a predicted beam');
          traced = true;
        };
        m.fire(a, dir, slot, () => 0.5, 0, 1);
        assert.equal(traced, true);
      }
});
