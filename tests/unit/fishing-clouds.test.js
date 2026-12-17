'use strict';
const test = require('node:test'),
  assert = require('node:assert/strict'),
  fs = require('fs'),
  vm = require('vm'),
  T = require('three'),
  S = require('./shared')(T);
// Execute the real server fishing methods without opening ports or touching player data.
const source = fs.readFileSync(require.resolve('./server'), 'utf8');
const v = (x = 0, y = 0, z = 0) => new T.Vector3(x, y, z);
function hookRock(c = v(), cells = [[0, 0, 0]]) {
  const vox = cells.flatMap(p => [...p, 0]),
    a = { id: 0, c, n: cells.length, vox, idx: new Map(cells.map((p, i) => [S.vkey(...p), i])) };
  S.astRadius(a);
  return a;
}
test('hook sweep stops on a single voxel even across a fast cast; contact slides and releases', () => {
  const rock = hookRock(),
    edge = S.AST_V / 2 + S.FISH_HOOK_RADIUS;
  const p = S.fishMove(v(-100), v(100), [rock]);
  assert.ok(p.x < -edge && p.x > -edge - 0.01);
  const slide = S.fishMove(v(-5, -1), v(5, 1), [rock]);
  assert.ok(slide.x < -edge);
  assert.ok(Math.abs(slide.y - 1) < 0.001);
  const away = S.fishMove(p, v(-20), [rock]);
  assert.deepEqual(away, v(-20));
  const stopped = S.fishMove(p, p, [rock]);
  assert.deepEqual(stopped, p);
});
test('hook respects mined gaps and actual hollow voxel space, including derelict solids', () => {
  const rock = hookRock(),
    gone = new Map([[0, new Set([0])]]);
  assert.deepEqual(S.fishMove(v(-10), v(10), [rock], gone), v(10));
  rock.hulk = true;
  assert.ok(S.fishMove(v(-10), v(10), [rock], gone).x < 0);
  const tunnel = hookRock(v(), [
    [0, 4, 0],
    [0, -4, 0],
  ]);
  assert.deepEqual(S.fishMove(v(-10), v(10), [tunnel]), v(10));
});
test('hook blocks on ships, ignores caster/dead ships/decoys, and does not change their physics', () => {
  const ship = { pos: v(), r: 4, alive: true, vel: v(8) },
    before = ship.pos.clone(),
    velocity = ship.vel.clone();
  assert.ok(S.fishMove(v(-50), v(50), [], null, [ship]).x < -(4 + S.FISH_HOOK_RADIUS));
  assert.deepEqual(S.fishMove(v(-50), v(50), [], null, [ship], ship), v(50));
  for (const ignored of [
    { ...ship, alive: false },
    { ...ship, decoy: true },
  ])
    assert.deepEqual(S.fishMove(v(-50), v(50), [], null, [ignored]), v(50));
  assert.deepEqual(ship.pos, before);
  assert.deepEqual(ship.vel, velocity);
});
test('a fast moving ship pushes a stationary hook even if it crosses the entire hook in one tick', () => {
  const ship = { pp: v(-20), pos: v(20), r: 4, alive: true };
  const p = S.fishMove(v(), v(), [], null, [ship], null, true);
  assert.ok(p.x > 25.6 && p.x < 25.61);
  assert.ok(Number.isFinite(p.x));
  // An overlapping spawn gets a finite separation even at the sphere centre.
  const q = S.fishMove(ship.pos, ship.pos, [], null, [ship]);
  assert.ok(q.distanceTo(ship.pos) >= 5.6);
});
test('the closest obstruction wins regardless of array order and corners remain finite', () => {
  const a = hookRock(v(10)),
    b = hookRock(v(-10));
  a.id = 1;
  const p = S.fishMove(v(-100), v(100), [a, b]),
    q = S.fishMove(v(-100), v(100), [b, a]);
  assert.deepEqual(p, q);
  assert.ok(p.x < -12);
  const corner = S.fishMove(v(-5, -5), v(5, 5), [hookRock()]);
  assert.ok(corner.toArray().every(Number.isFinite));
  assert.ok(corner.x < 0 || corner.y < 0);
});
test('Hub hook sweeps respect cube edges and moving disc surfaces, leaving the hollow centre clear', () => {
  const hub = S.hubBodies();
  for (const time of [0, 120, 350, 1200]) {
    S.syncHubDiscs(hub, time);
    const d = S.hubDiscPos(0, time);
    for (const [a, b] of [
      [v(-200, 0, 0), v(200, 0, 0)],
      [v(0, 0, -600), v(0, 0, 600)],
      [v(d.x + 220, d.y + 50, d.z), v(d.x + 220, d.y - 50, d.z)],
    ]) {
      assert.deepEqual(S.fishMove(a, b, hub), b);
      assert.equal(S.fishLineBlocked(a, b, hub), false);
    }
    for (const [a, b] of [
      [v(200, 425, 425), v(600, 425, 425)],
      [v(d.x + 100, d.y + 70, d.z), v(d.x + 100, d.y - 60, d.z)],
      [v(d.x - 60, d.y + 42, d.z), v(d.x + 60, d.y + 42, d.z)],
    ]) {
      assert.ok(S.fishMove(a, b, hub).distanceTo(b) > 1);
      assert.equal(S.fishLineBlocked(a, b, hub), true);
    }
  }
});
function world(sec = 'haven', full = false) {
  const messages = [],
    p = {
      skills: { fishing: S.XP_AT[60] },
      fit: { tool: 'rig1' },
      cargo: Object.fromEntries(S.VAULT_KEYS.map(k => [k, 0])),
      flog: {},
    };
  if (full) p.cargo.ferrite = 10000;
  const rig = S.CRAFT.rig1.fx.fish,
    s = {
      id: 1,
      tok: 'test',
      human: {},
      alive: true,
      lo: { hull: 'fighter' },
      fb: { fish: rig },
      pos: new T.Vector3(),
      fHeld: false,
    };
  const Math0 = Object.create(Math);
  Math0.random = S.rng(431);
  // The Match methods from fishIn up to the hacking section; markers ignore whitespace so formatting can't move them.
  const start = source.search(/^\s*fishIn\(\s*s,\s*c,/m),
    end = source.search(/^\s*\/\/ -+ hacking wrecks/m);
  assert.ok(start >= 0 && end > start, 'fishing methods not found in server.js');
  const C = vm.runInNewContext('class Fishing{' + source.slice(start, end) + '};Fishing', {
    S,
    T,
    Math: Math0,
    pidOf: tok => tok,
    questEngine: { activeModifiers: () => ({}), resolvePilot: () => ({ rareBaitCharges: 0 }) },
    worldEventDirector: { getSectorModifiers: () => ({}) },
    computeGearModifiers: () => ({}),
    getPilotGuildBuffs: () => ({}),
    mmoRecordActivity() {},
    awardPilotXp() {},
    discoverSeed(_ship, source) {
      assert.equal(source, 'fish');
    },
    tryAwardLootDrop() {},
    MILESTONES: require('./milestones.js'),
    DB: { players: { test: p } },
    send: (_, m) => messages.push(m),
    v3: v => v.toArray(),
    cargoUsed: p => Object.values(p.cargo).reduce((a, b) => a + b, 0),
    ledger() {},
    save() {},
    log() {},
    _aim: new T.Vector3(),
  });
  const m = new C();
  Object.assign(m, {
    sector: sec,
    cfg: S.SECTORS[sec],
    clouds: [],
    ships: [s],
    ev: [],
    t: 0,
    note: (_, msg) => messages.push({ msg }),
    fleetAuraFor: () => ({}),
    cargo() {},
  });
  const step = (seconds, move = 0) => {
    for (let i = 0; i < Math.round(seconds * 30); i++) {
      m.t += 1 / 30;
      s.pos.z += move / 30;
      m.fishStep(1 / 30);
    }
  };
  const cast = () => m.fishCast(s, new T.Vector3(0, 0, -1), rig);
  return { m, s, p, rig, messages, step, cast };
}
test('cloud volumes repeat exactly across client/server, fit sector bounds, and exclude Hub', () => {
  for (const sec of ['haven', 'drift', 'rim']) {
    const a = S.genGasClouds(sec);
    assert.equal(a.length, 16);
    assert.deepEqual(a, S.genGasClouds(sec));
    for (const c of a) {
      assert.ok(c.c.length() + c.r < S.SECTORS[sec].size);
      assert.ok(S.gasAt(a, c.c));
    }
  }
  assert.deepEqual(S.genGasClouds('hub'), []);
  assert.deepEqual(S.genGasClouds('tdm'), []);
});
test('Haven dust sites lead under distinct intact overhangs and can be targeted from their open side', () => {
  const cfg = S.SECTORS.haven,
    field = S.genField(cfg.seed, cfg),
    gate = new T.Vector3(...cfg.gates[0].p),
    sites = S.peachHabitats(field, gate);
  assert.ok(sites.length >= 2);
  assert.deepEqual(S.peachHabitats(field, gate), sites);
  for (const site of sites) {
    const rock = field[site.rock],
      aim = new T.Vector3(...site.aim),
      pocket = new T.Vector3(...site.pocket);
    assert.ok(rock.vox[site.support * 4 + 3] > 0, 'pocket exposes a mineable seam');
    const outward = aim.clone().sub(pocket).normalize(),
      approach = aim.clone().addScaledVector(outward, 14),
      dir = outward.clone().negate();
    assert.equal(S.fishLineBlocked(aim, pocket, [rock], null, [], null, S.FISH_HOOK_RADIUS), false);
    assert.equal(S.peachCastSite(sites, approach, dir, 84, field, null, [], null)?.site, site);
    assert.equal(
      S.peachCastSite(sites, approach, dir, 84, field, new Map([[site.rock, new Set([site.support])]]), [], null),
      null,
    );
    assert.equal(S.peachCastSite(sites, approach, outward, 84, field, null, [], null), null);
  }
});
test('tracked bait obeys fishing level, capture, keep/release accounting and discovery before sharing', () => {
  for (const full of [false, true]) {
    const w = world('haven', full),
      { m, s, p, messages, rig } = w;
    const site = { rock: 7, support: 21, aim: [0, 0, -35], puff: [-6, 0, -35], pocket: [0, 0, -47] };
    Object.assign(m, { peachSites: [site], peachSeq: 0, peachMarks: new Map(), bcast: msg => messages.push(msg) });
    p.skills.fishing = 0;
    w.cast();
    w.step(4);
    assert.equal(s.fish.site, null);
    assert.equal(s.fish.ph, 'wait');
    m.fishEnd(s, null);
    p.skills.fishing = S.XP_AT[S.FISH.haven_peachskip.l];
    const startXP = p.skills.fishing;
    w.cast();
    w.step(2.4);
    assert.equal(s.fish.ph, 'bite');
    m.fishHook(s, rig);
    assert.equal(s.fish.id, 'haven_peachskip');
    m.fishDone(s, 1);
    const tag = messages.at(-1).tag;
    assert.ok(tag > 0);
    assert.equal(p.cargo.haven_peachskip, full ? 0 : 1);
    assert.equal(p.flog.haven_peachskip, 1);
    assert.equal(p.fieldCargo?.haven_peachskip?.['haven/fish'] || 0, full ? 0 : 1);
    m.peachMark(s, tag);
    assert.equal(m.peachMarks.size, 0);
    m.peachDecision(s, tag + 1, true);
    assert.equal(s.peachOffer.tag, tag);
    m.peachDecision(s, tag, true);
    assert.equal(messages.at(-1).t, 'peachTrail');
    assert.equal(p.cargo.haven_peachskip, 0);
    assert.equal(p.fieldCargo?.haven_peachskip, undefined);
    m.peachDecision(s, tag, true);
    assert.equal(messages.filter(x => x.t === 'peachTrail').length, 1);
    assert.equal(p.skills.fishing, startXP + S.fishXP('haven_peachskip'));
    assert.equal(p.flog.haven_peachskip, 1);
    m.t += 20;
    m.peachFollows();
    assert.ok(!s.peachDiscovery);
    s.pos.set(...site.pocket);
    m.peachFollows();
    assert.equal(messages.at(-1).t, 'peachPocket');
    m.peachMark(s, tag);
    m.peachMark(s, tag);
    assert.equal(m.peachMarks.size, 1);
    assert.equal(messages.filter(x => x.t === 'peachMark').length, 1);
    s.pos.set(0, 0, 0);
    w.cast();
    w.step(2.4);
    m.fishHook(s, rig);
    m.fishDone(s, 1);
    const next = messages.at(-1).tag;
    m.peachDecision(s, next, false);
    m.peachDecision(s, next, true);
    assert.equal(p.cargo.haven_peachskip, full ? 0 : 1);
    assert.equal(p.flog.haven_peachskip, 2);
  }
});
test('all rigs cast into empty space in every fitted sector, even with a full hold; Hub refuses', () => {
  for (const sec of ['haven', 'drift', 'rim'])
    for (let tier = 1; tier <= 5; tier++) {
      const w = world(sec, true),
        r = S.CRAFT['rig' + tier].fx.fish;
      w.m.fishCast(w.s, new T.Vector3(1, 0, 0), r);
      assert.equal(w.s.fish.ph, 'wait');
      assert.equal(w.s.fish.b.x, r.range * 0.6);
    }
  const w = world('hub');
  w.cast();
  assert.ok(!w.s.fish);
  assert.match(w.messages[0].msg, /Hub/);
});
test('stationary hook in gas and moving hook in clear space never get a bite', () => {
  for (const stationary of [true, false]) {
    const w = world();
    w.cast();
    if (stationary) w.m.clouds = [{ c: w.s.fish.b.clone(), r: 10000 }];
    const wait = w.s.fish.wait;
    w.step(120, stationary ? 0 : 20);
    assert.equal(w.s.fish.ph, 'wait');
    assert.equal(w.s.fish.wait, wait);
    assert.ok(w.s.pos.distanceTo(w.s.fish.b) <= w.rig.range * 0.6 + 0.001);
  }
});
test('ship or chain in gas alone is insufficient; the moving hook must be inside', () => {
  const w = world();
  w.cast();
  const wait = w.s.fish.wait;
  w.m.clouds = [{ c: w.s.pos.clone(), r: 5 }];
  w.step(2, 2);
  assert.equal(w.s.fish.wait, wait);
  assert.equal(w.s.fish.gas, false);
});
test('towing earns bite time only after cast animation and pauses immediately on exit or stop', () => {
  const w = world();
  w.cast();
  w.m.clouds = [{ c: w.s.fish.b.clone(), r: 1000 }];
  let wait = w.s.fish.wait;
  w.step(1, 5);
  assert.equal(w.s.fish.wait, wait);
  w.step(2, 5);
  assert.ok(w.s.fish.wait < wait);
  wait = w.s.fish.wait;
  w.step(30);
  assert.equal(w.s.fish.wait, wait);
  w.m.clouds = [];
  w.step(30, 5);
  assert.equal(w.s.fish.wait, wait);
  w.m.clouds = [{ c: w.s.fish.b.clone(), r: 1000 }];
  for (let i = 0; i < 600 && w.s.fish.ph !== 'bite'; i++) w.step(1 / 30, 5);
  assert.equal(w.s.fish.ph, 'bite');
});
test('a cloud bite can be hooked and landed outside gas; inventory, XP and collection update once', () => {
  const w = world();
  w.cast();
  w.m.clouds = [{ c: w.s.fish.b.clone(), r: 1000 }];
  for (let i = 0; i < 900 && w.s.fish.ph !== 'bite'; i++) w.step(1 / 30, 5);
  assert.equal(w.s.fish.ph, 'bite');
  w.m.clouds = [];
  w.m.fishHook(w.s, w.rig);
  assert.equal(w.s.fish.ph, 'reel');
  const xp = w.p.skills.fishing;
  for (let i = 0; i < 1800 && w.s.fish; i++) {
    w.s.fHeld = w.s.fish.tn < 0.6;
    w.s.fInputT = w.m.t;
    w.step(1 / 30);
  }
  assert.ok(!w.s.fish);
  assert.equal(w.messages.filter(m => m.t === 'fcatch').length, 1);
  assert.ok(w.p.skills.fishing > xp);
  assert.equal(
    Object.values(w.p.flog).reduce((a, b) => a + b, 0),
    1,
  );
});
test('missed bite needs more cloud towing and a stale held input cannot reel forever', () => {
  const w = world();
  w.cast();
  w.m.clouds = [{ c: w.s.fish.b.clone(), r: 1000 }];
  for (let i = 0; i < 900 && w.s.fish.ph !== 'bite'; i++) w.step(1 / 30, 5);
  w.step(2);
  assert.equal(w.s.fish.ph, 'wait');
  const wait = w.s.fish.wait;
  w.step(30);
  assert.equal(w.s.fish.wait, wait);
  for (let i = 0; i < 900 && w.s.fish.ph !== 'bite'; i++) w.step(1 / 30, 5);
  w.m.fishHook(w.s, w.rig);
  w.s.fHeld = true;
  w.s.fInputT = w.m.t;
  w.step(0.5);
  const pg = w.s.fish.pg;
  w.step(2);
  assert.ok(w.s.fish.pg < pg);
});
test('server casts collide and broadcast the blocked hook position to owner and observers', () => {
  for (const kind of ['rock', 'ship']) {
    const w = world();
    if (kind === 'rock') w.m.rocks = [hookRock(v(0, 0, -30))];
    else w.m.ships.push({ id: 2, pos: v(0, 0, -30), r: 4, alive: true });
    w.cast();
    const b = w.s.fish.b;
    assert.ok(b.z > -30);
    assert.ok(b.z < -20);
    assert.deepEqual(Array.from(w.m.ev.find(e => e[0] === 'fl').slice(2, 5)), b.toArray());
    assert.deepEqual(Array.from(w.messages.find(m => m.t === 'fs').b), b.toArray());
  }
});
test('blocked towing cannot earn bite time; mining the obstruction restores motion and bites', () => {
  const w = world();
  w.cast();
  w.s.fish.b.set(-10, 0, 0);
  w.s.pos.set(100, 0, 0);
  w.m.rocks = [hookRock()];
  w.m.clouds = [{ c: v(), r: 1000 }];
  w.step(2);
  assert.ok(w.s.fish.b.x < -2.35);
  const wait = w.s.fish.wait,
    pos = w.s.fish.b.clone();
  w.step(5);
  assert.equal(w.s.fish.wait, wait);
  assert.ok(w.s.fish.b.distanceTo(pos) < 1e-8);
  assert.equal(w.s.fish.drag, false);
  w.m.mined = new Map([[0, new Set([0])]]);
  w.step(1 / 30);
  assert.ok(w.s.fish.b.x > 0);
  assert.ok(w.s.fish.wait < wait);
});
function clearRope(F, rocks = [], mined = null, ships = [], owner = null) {
  assert.ok(F.rope?.length >= 2);
  assert.ok(F.rope.length <= S.FISH_ROPE_MAX);
  for (let i = 1; i < F.rope.length; i++)
    assert.equal(
      S.fishLineBlocked(F.rope[i - 1], F.rope[i], rocks, mined, ships, owner),
      false,
      'span ' + i + ' must clear every solid',
    );
  assert.ok(Number.isFinite(F.ropeLength));
}
test('whole line routes around a voxel wall with both endpoints clear, and mining unwinds it', () => {
  const cells = [];
  for (let y = -3; y <= 3; y++) for (let z = -3; z <= 3; z++) cells.push([0, y, z]);
  const a = hookRock(v(), cells),
    F = {};
  assert.ok(S.fishRope(F, v(-12), v(12), [a], null, [], null, 80));
  clearRope(F, [a]);
  assert.ok(F.rope.length > 2);
  assert.ok(F.ropeLength > 24);
  const mined = new Map([[0, new Set(cells.map((_, i) => i))]]);
  for (let i = 0; i < 5; i++) S.fishRope(F, v(-12), v(12), [a], mined);
  clearRope(F, [a], mined);
  assert.equal(F.rope.length, 2);
  assert.equal(F.ropeLength, 24);
});
test('hollow passages and mined channels stay open to the chain', () => {
  const cells = [];
  for (let y = -2; y <= 2; y++) for (let z = -2; z <= 2; z++) if (y || z) cells.push([0, y, z]);
  const a = hookRock(v(), cells),
    F = {};
  assert.ok(S.fishRope(F, v(-8), v(8), [a]));
  assert.equal(F.rope.length, 2);
  clearRope(F, [a]);
});
test('moving both endpoints across an asteroid retains contact then unwinds on reversal', () => {
  const a = hookRock(),
    F = {};
  S.fishRope(F, v(-8, 4), v(8, 4), [a]);
  assert.ok(S.fishRope(F, v(-8, -4), v(8, -4), [a]));
  clearRope(F, [a]);
  assert.ok(F.rope.length > 2, 'swept line must retain the original side of the rock');
  for (let i = 0; i < 6; i++) S.fishRope(F, v(-8, 4), v(8, 4), [a]);
  clearRope(F, [a]);
  assert.equal(F.rope.length, 2);
});
test('line wraps a ship midspan, follows a fast crossing, and releases when it departs', () => {
  const ship = { id: 2, pos: v(), pp: v(), r: 4, alive: true },
    F = {};
  assert.ok(S.fishRope(F, v(-14), v(14), [], null, [ship]));
  clearRope(F, [], null, [ship]);
  assert.ok(F.rope.length > 2);
  const G = {};
  ship.pos.set(0, -12, 0);
  ship.pp.copy(ship.pos);
  S.fishRope(G, v(-14), v(14), [], null, [ship]);
  ship.pos.y = 12;
  assert.ok(S.fishRope(G, v(-14), v(14), [], null, [ship], null, 100, true));
  clearRope(G, [], null, [ship]);
  assert.ok(
    G.rope.some(p => p.y > 16),
    'crossing ship must push the chain ahead of it',
  );
  ship.pp.copy(ship.pos);
  ship.pos.x = 40;
  for (let i = 0; i < 6; i++) S.fishRope(G, v(-14), v(14), [], null, [ship]);
  clearRope(G, [], null, [ship]);
  assert.equal(G.rope.length, 2);
});
test('wrapped distance determines towing and impossible length fails closed', () => {
  const a = hookRock(),
    F = { b: v(10), ph: 'wait' };
  S.fishTow(F, v(-10), 30, 1 / 30, [], [a]);
  clearRope(F, [a]);
  assert.ok(F.ropeLength >= 18);
  assert.ok(F.b.x < 10);
  const short = {};
  assert.equal(S.fishRope(short, v(-10), v(10), [a], null, [], null, 20), null);
  assert.equal(short.ropeBlocked, true);
});
test('server sends the whole route, retrieves an empty line physically, and clears it once', () => {
  const w = world();
  w.cast();
  const message = w.messages.find(m => m.t === 'fs');
  assert.ok(message.line.length >= 2);
  assert.equal(w.m.ev[0][5].length, message.line.length);
  w.step(2);
  w.s.fHeld = false;
  const before = w.s.fish.b.clone();
  w.m.fishIn(w.s, [], w.rig, true);
  assert.equal(w.s.fish.ph, 'retrieve');
  w.step(0.2);
  assert.ok(w.s.fish.b.distanceTo(before) > 1);
  assert.ok(w.s.fish.ropeLength < 84);
  w.step(2);
  assert.equal(w.s.fish, null);
  assert.equal(w.messages.filter(m => m.why === 'reel').length, 1);
});
test('a snagged fight cannot complete through an obstacle, and tension still breaks the line', () => {
  const w = world();
  w.cast();
  w.s.fish.ph = 'bite';
  w.s.fish.at = w.m.t + 10;
  w.m.fishHook(w.s, w.rig);
  const F = w.s.fish;
  w.s.pos.set(10, 0, 0);
  F.b.set(-10, 0, 0);
  F.rope = null;
  w.m.rocks = [hookRock()];
  F.pg = 0.99;
  F.reelLength = 20;
  F.tn = 0.5;
  for (let i = 0; i < 300 && w.s.fish; i++) {
    w.s.fHeld = true;
    w.s.fInputT = w.m.t;
    w.step(1 / 30);
  }
  assert.equal(w.messages.filter(m => m.t === 'fcatch').length, 0);
  assert.equal(w.s.fish, null);
  assert.ok(w.messages.some(m => m.why === 'snap' || m.why === 'snag'));
});
