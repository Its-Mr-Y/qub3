'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const T = require('three');
const S = require('./shared.js')(T);
const M = require('./milestones.js');

test('four ore totals count actual cuts, exclude rare byproducts and survive the loss of cargo', () => {
  const p = { cargo: { ferrite: 999 }, vault: { qubite: 250 }, skills: { mining: 9999 } };
  for (const ore of S.ORES) for (let i = 0; i < 100; i++) M.mine(p, 'drift', ore);
  M.collect(p, 'drift', 'mine', 'mineralCase', 1);
  M.mine(p, 'rim', 'prism');
  delete p.fieldCargo;
  M.unload(p, p.vault);
  assert.deepEqual(p.cosmeticProgress, { cubes: 400, ore: { ferrite: 100, lumen: 100, pyrene: 100, qubite: 100 } });
});

test('a mixed stack credits the actual source and method once, including across a reconnect', () => {
  const pilot = { cargo: { qubite: 800, scrap: 270, haven_peachskip: 21 } };
  M.collect(pilot, 'rim', 'mine', 'qubite', 250);
  M.collect(pilot, 'drift', 'mine', 'qubite', 5);
  M.collect(pilot, 'rim', 'salvage', 'qubite', 10);
  M.collect(pilot, 'drift', 'salvage', 'scrap', 5);
  M.collect(pilot, 'rim', 'salvage', 'scrap', 245);
  M.collect(pilot, 'haven', 'fish', 'haven_peachskip', 11);
  M.releaseFish(pilot, 'haven', 'haven_peachskip');
  M.collect(pilot, 'hub', 'trade', 'scrap', 200);
  const p = JSON.parse(JSON.stringify(pilot));
  M.unload(p, p.cargo);
  assert.deepEqual(p.cosmeticProgress, {
    qubiteDelivered: 250,
    driftDelivered: 10,
    salvageDelivered: 250,
    havenDelivered: 10,
  });
  M.unload(p, p.cargo);
  assert.equal(p.fieldCargo, undefined);
  assert.equal(p.cosmeticProgress.qubiteDelivered, 250);
  assert.equal(p.cosmeticProgress.salvageDelivered, 250);
});

test('cargo already on an old save and quantities exceeding an actual unload earn no excess credit', () => {
  const legacy = { cargo: { qubite: 250 } };
  M.unload(legacy, legacy.cargo);
  assert.equal(legacy.cosmeticProgress, undefined);
  M.collect(legacy, 'haven', 'fish', 'scrap', 7);
  M.collect(legacy, 'drift', 'salvage', 'scrap', 20);
  M.unload(legacy, { scrap: 10 });
  assert.deepEqual(legacy.cosmeticProgress, { havenDelivered: 7, driftDelivered: 3, salvageDelivered: 3 });
});

test('partial looting and burned stacks retain the correct quantity of field salvage', () => {
  const wreck = { items: { core: 10 }, fieldItems: { core: 6 } };
  assert.equal(M.takeWreckField(wreck, 'core', 5), 3);
  wreck.items.core -= 5;
  assert.equal(M.takeWreckField(wreck, 'core', 2), 1);
  wreck.items.core -= 2;
  assert.equal(M.takeWreckField(wreck, 'core', 3), 2);
  assert.equal(M.takeWreckField({ items: { core: 250 }, fieldItems: {} }, 'core', 250), 0);
  assert.equal(M.takeWreckField({ items: { core: 250 } }, 'core', 250), 250);
});

test('only the module tiers and successful puzzles advance the workshop and hack counters', () => {
  const p = {};
  for (const item of Object.values(S.CRAFT)) {
    if (item.slot === 'gun' && item.tier === 1) {
      M.craft(p, item);
      break;
    }
  }
  M.craft(p, S.CRAFT.rig4);
  M.craft(p, S.CRAFT.rig2);
  M.craft(p, { slot: 'part', tier: 1 });
  M.craft(p, { tier: 4 });
  for (let i = 0; i < 25; i++) M.hack(p);
  assert.deepEqual(p.cosmeticProgress, { tier1Craft: 1, tier4Craft: 1, hacks: 25 });
});

test('ranked counters belong to the acting humans; Domination, practice, skirmish and bots are distinguished', () => {
  const p = {},
    ship = { human: { prof: p } };
  for (const match of [{ mode: 'tdm', practice: true }, { mode: 'haven' }, { mode: 'dom', end: true }, { mode: 'tut' }])
    assert.equal(M.ranked(match, ship, 'assists'), false);
  assert.equal(M.ranked({ mode: 'tdm' }, ship, 'captures'), false);
  assert.equal(M.ranked({ mode: 'dom' }, {}, 'captures'), false);
  assert.equal(p.cosmeticProgress, undefined);
  for (let i = 1; i <= 11; i++) assert.equal(M.ranked({ mode: 'dom' }, ship, 'captures'), i === 10);
  for (let i = 1; i <= 26; i++) assert.equal(M.ranked({ mode: 'tdm' }, ship, 'assists'), i === 25);
});

test('sector flight tracks boost and coast and rejects docking, corrections and jumps in the server input path', () => {
  const src = fs.readFileSync(require.resolve('./server.js'), 'utf8');
  const tick = src.slice(
    src.indexOf('const flying = this.sector'),
    src.indexOf('S.gunCool(', src.indexOf('const flying = this.sector')),
  );
  const run = vm.runInNewContext('(function(s, c) {' + tick + '})', {
    S: {
      fly(s) {
        s.pos.x += s.advance;
        s.park = s.parking;
      },
      collide(s) {
        s.pos.y += s.correction;
      },
    },
    STEP: 1 / 60,
    _flightStart: new T.Vector3(),
    _flightEnd: new T.Vector3(),
    MILESTONES: M,
    refreshCosmetics(p) {
      p.grants = (p.grants || 0) + 1;
    },
  });
  const p = {},
    ship = {
      alive: true,
      pos: new T.Vector3(),
      human: { prof: p },
      correction: 0,
      advance: 7,
      park: false,
      st: { spd: 100 },
      boostE: 1,
    };
  const input = [],
    match = { sector: 'haven', cfg: {} };
  run.call(match, ship, input);
  ship.pos.x += 10000;
  run.call(match, ship, input);
  ship.parking = true;
  run.call(match, ship, input);
  ship.parking = false;
  run.call(match, ship, input);
  ship.correction = 2;
  run.call(match, ship, input);
  ship.correction = 0;
  run.call({ sector: null }, ship, input);
  assert.equal(p.cosmeticProgress.flightMetres, 14);
  p.cosmeticProgress.flightMetres = 99995;
  run.call(match, ship, input);
  run.call(match, ship, input);
  assert.equal(p.grants, 1);
  assert.equal(p.cosmeticProgress.flightMetres, 100009);
});

test('settled server cuts and hacks follow a pilot to a single Hub unload or are forfeited by Rim loss', () => {
  const src = fs.readFileSync(require.resolve('./server.js'), 'utf8');
  const stacks = () => Object.fromEntries(S.VAULT_KEYS.map(k => [k, 0]));
  const p = {
    cargo: stacks(),
    vault: stacks(),
    skills: { mining: S.XP_AT[60], hauling: 0, salvage: 0, hacking: 0 },
    fit: {},
    haulAcc: 0,
  };
  const s = { tok: 'pilot', pos: new T.Vector3(), alive: true, human: { prof: p }, lo: { hull: 'fighter' } };
  const direction = new T.Vector3(0, 0, 1);
  let target,
    nodes = [];
  const deterministic = Object.create(Math);
  deterministic.random = () => 0.9;
  const noop = () => {};
  const Match = vm.runInNewContext(
    src.slice(src.search(/class Match\s*\{/), src.indexOf('\nfunction applySolo')) + '; Match',
    {
      _be: new T.Vector3(),
      v3: v => v.toArray(),
      pidOf: tok => tok,
      questEngine: { activeModifiers: () => ({}) },
      worldEventDirector: { getSectorModifiers: () => ({}) },
      computeGearModifiers: () => ({}),
      getPilotGuildBuffs: () => ({}),
      BIO: { buffMultiplier: () => 1, ALL_BIO_ITEMS: [] },
      discoverSeed: noop,
      mmoRecordActivity: noop,
      awardPilotXp: noop,
      S: { ...S, rayVoxel: () => target, hackEval: () => nodes, hackNodeOf: () => 0 },
      T,
      MILESTONES: M,
      Math: deterministic,
      DB: { players: { pilot: p } },
      process: { env: {} },
      PROG: { event: noop },
      log: noop,
      save: noop,
      send: noop,
      ledger: noop,
      cargoUsed: p => Object.values(p.cargo).reduce((a, b) => a + b, 0),
      neg: n => n,
      dockedAtHub: () => s.park,
      itemName: k => k,
      wN: w => Object.values(w.items).reduce((a, b) => a + b, 0),
      wkEv: w => ['wreck', w.id],
    },
  );
  const m = Object.assign(Object.create(Match.prototype), {
    sector: 'rim',
    cfg: { pvp: true },
    wid: 1,
    t: 10,
    ev: [],
    ships: [s],
    wrecks: [],
    mined: new Map(),
    gates: [],
    fleetAuraFor: () => ({}),
    cargo: noop,
    note: noop,
    fishStep: noop,
    regrow: noop,
    flushMined: noop,
  });
  m.mine(s, direction);
  target = { ore: 3, vi: 0, t: 30, a: { id: 3, n: 1, r: 100, vox: [0, 0, 0, 3] } };
  assert.equal(S.voxelMaterial('rim', target.a.id, target.vi, target.ore), 'qubite');
  p.cargo.scrap = 10000;
  m.mine(s, direction);
  assert.equal(p.cosmeticProgress, undefined);
  p.cargo.scrap = 0;
  m.mine(s, direction);
  assert.equal(p.cosmeticProgress.cubes, 1);
  assert.equal(p.fieldCargo.qubite['rim/mine'], 1);
  assert.equal(p.cargo.qubite, 1);
  m.dropCargo(s);
  assert.equal(p.fieldCargo, undefined);
  assert.equal(p.cargo.qubite, 0);
  const lost = m.wrecks[0];
  const hack = (w, clicks) => {
    s.hack = {
      id: w.id,
      start: Date.now(),
      limit: 20000,
      stacks: Object.entries(w.items),
      pz: { w: 1, h: 1, nodes: [0] },
    };
    m.hackEnd(s, clicks, null);
  };
  nodes = [0];
  hack(lost, [0]);
  assert.equal(p.cargo.qubite, 1);
  assert.equal(p.fieldCargo, undefined);
  m.sector = 'drift';
  const fresh = m.wreck(new T.Vector3(), { scrap: 10 }, null, null);
  nodes = [];
  hack(fresh, [0]);
  assert.equal(p.cosmeticProgress.hacks, 1);
  const remaining = fresh.items.scrap;
  assert.ok(remaining > 0 && remaining < 10);
  nodes = [0];
  hack(fresh, [0]);
  assert.equal(p.cosmeticProgress.hacks, 2);
  assert.equal(p.fieldCargo.scrap['drift/salvage'], remaining);
  m.sector = 'rim';
  m.mine(s, direction);
  m.sector = 'hub';
  m.cfg = { station: true };
  m.sectorStep(1 / 30);
  assert.equal(p.vault.qubite, 0);
  s.park = 1;
  m.sectorStep(1 / 30);
  m.sectorStep(1 / 30);
  assert.equal(p.vault.qubite, 2);
  assert.equal(p.cosmeticProgress.qubiteDelivered, 1);
  assert.equal(p.cosmeticProgress.salvageDelivered, remaining);
  assert.equal(p.cosmeticProgress.driftDelivered, remaining);
  assert.equal(p.fieldCargo, undefined);
});
