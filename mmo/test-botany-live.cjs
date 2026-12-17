'use strict';
// Real catalog & command handlers; fake clock, pilot, transport and deterministic streams.
const assert = require('node:assert/strict');
const test = require('node:test');
const S = require('../shared.js')(require('three'));
const BIO = require('./bio.js');
const garden = require('./garden.js');
const { tradingPost } = require('../trading.js');
const species = Object.values(S.BIO_SEEDS);
const empty = () => Object.fromEntries(S.VAULT_KEYS.map(k => [k, 0]));
function session(level = 1) {
  const p = {
    skills: { botany: S.XP_AT[level] || 0, hauling: 0, cooking: 0 },
    lo: { hull: 'fighter' },
    fit: {},
    mounts: {},
    vault: empty(),
    cargo: empty(),
    credits: 20000,
  };
  const c = { tok: 'owner', prof: p, match: { id: 23 }, ship: { lo: p.lo, alive: true } };
  let state;
  const ctx = {
    S,
    now: 10000,
    cargoUsed: p => Object.values(p.cargo).reduce((n, b) => n + b, 0),
    dockedAtHub: () => c.at === 'hub',
    dockedInGarden: () => c.at === 'garden',
    send: (_, m) => {
      if (m.t === 'bio_state') state = m;
    },
    save: who => assert.equal(who, c.tok),
    cgMsg: () => ({}),
    random: S.rng(321),
  };
  function act(action, fields = {}) {
    const msg = { action, mid: c.match.id, revision: p.bio?.revision, ...fields };
    state = null;
    BIO.handleBioAction(c, msg, ctx);
    assert.ok(state);
    return state;
  }
  return { p, c, ctx, act };
}

test('migration and old or remote commands never grant or duplicate seeds, supplies or harvests', () => {
  const { p, c, act } = session();
  p.bio = { seeded: false };
  c.at = 'hub';
  for (let n = 0; n < 3; n++) {
    const state = act('snapshot');
    assert.equal(state.species.length, 36);
    assert.ok(Object.values(state.stock).every(n => n === 0));
    assert.deepEqual(state.reservoir, {});
    for (const action of ['buySeed', 'plant', 'plantAll', 'harvest', 'harvestAll', 'refill', 'fertilize'])
      assert.equal(act(action, { seedId: 'seed_glowkelp', idx: 0, itemId: 'gas_h2o', qty: 1 }).ok, false);
  }
  assert.equal(p.credits, 20000);
  p.vault.seed_glowkelp = 11;
  const template = { seedId: 'seed_glowkelp', plantedAt: 0, readyAt: 5000, fertilized: true };
  p.bio.plots = [null, null, null, null, { ...template }, { ...template }];
  for (let n = 0; n < 2; n++) {
    p.bio = JSON.parse(JSON.stringify(p.bio));
    assert.equal(act('snapshot').plots.filter(x => x.ready).length, 2);
    assert.equal(p.vault.seed_glowkelp, 11);
  }
  c.at = 'garden';
  assert.equal(act('harvest', { idx: 5, mid: 22 }).ok, false);
  assert.equal(act('harvest', { idx: 5, revision: undefined }).ok, false);
  assert.equal(act('harvestAll').ok, true);
  assert.ok(p.cargo.crop_glowkelp >= 6);
  assert.equal(p.vault.crop_glowkelp, 0);
  assert.equal(act('harvestAll').ok, false);
  assert.equal(act('snapshot').plots.length, 4);
});

test('all species reachable, registered and fully provisionable, exact cycle debits and no mature waste', () => {
  assert.equal(species.length, 36);
  assert.equal(new Set(species.map(x => x.form)).size, 36);
  assert.equal(new Set(species.map(x => x.trait)).size, 36);
  const reached = new Set();
  for (const sector of Object.keys(BIO.SECTOR_GAS)) {
    const choices = species.filter(x => x.sectors.includes(sector));
    const sum = choices.reduce((n, x) => n + x.weight, 0);
    let cursor = 0;
    for (const x of choices) {
      const draws = [0, (cursor + x.weight / 2) / sum];
      cursor += x.weight;
      assert.equal(
        BIO.drawSeed(sector, 'wreck', 1, () => draws.shift()),
        x.id,
      );
      reached.add(x.id);
    }
  }
  assert.equal(reached.size, 36);
  for (const seed of species) {
    for (const id of [seed.id, seed.crop, ...Object.keys(seed.care)]) {
      assert.ok(S.VAULT_KEYS.includes(id));
      assert.ok(S.NAMES2[id] && S.VALUE[id] > 0);
    }
    assert.equal(S.marketCategory(seed.crop), 'Bio & Cooking');
    assert.ok(seed.care.gas_h2o > 0 && (seed.tier === 1 || seed.care.gas_nitrogen > 0));
    assert.ok(seed.price >= 125 && seed.growSec >= 3600 && seed.growSec <= 604800);
    const { p, c, act, ctx } = session(60);
    c.at = 'garden';
    p.vault[seed.id] = 1;
    const def = act('snapshot').species.find(x => x.id === seed.id);
    const times = Math.ceil(def.durationSec / 86400);
    for (const [itemId, units] of Object.entries(def.cost)) {
      assert.ok(units > 0 && units < seed.care[itemId]);
      p.vault[itemId] = Math.ceil(units * times);
      assert.equal(act('refill', { itemId, qty: p.vault[itemId] }).ok, true);
    }
    assert.equal(act('plant', { seedId: seed.id, idx: 0 }).ok, true);
    ctx.now += def.durationSec * 1000 - 1;
    assert.ok(!act('snapshot').plots[0].ready);
    ctx.now++;
    const state = act('snapshot');
    assert.ok(state.plots[0].ready);
    for (const [id, n] of Object.entries(def.cost))
      assert.equal(state.reservoir[id], Math.round((Math.ceil(n * times) - n * times) * 100) / 100);
    ctx.now += 365 * 86400000;
    assert.deepEqual(act('snapshot').reservoir, state.reservoir);
    assert.ok(act('harvestAll').ok);
    assert.ok(p.cargo[seed.crop] >= 2);
  }
});

test('starter scoop IDs, stock, training exclusions, no seed in last space, failed catch or replay', () => {
  const { p, c, act, ctx } = session();
  assert.equal(S.NAMES2.gas_h2o, 'H2O');
  assert.equal(S.NAMES2.gas_nitrogen, 'Nitrogen');
  assert.equal(BIO.gasForCloud('haven', 6).id, 'gas_nitrogen');
  assert.equal(BIO.gasForCloud('quarry', 7).id, 'gas_h2o');
  assert.equal(BIO.gasForCloud('haven', 7).id, 'gas_ion');
  c.ship.pos = { distanceToSquared: () => 0 };
  c.match.clouds = [{ id: 1, c: c.ship.pos, r: 250 }];
  p.fit.tool = 'scoop1';
  let rolls = 0;
  ctx.random = () => {
    rolls++;
    return 0;
  };
  for (const sector of ['hub', 'greenhouse', 'gravlab', 'strike', 'tut', 'invalid']) {
    c.match.sector = sector;
    assert.ok(!act('skim').ok);
    for (const source of ['wreck', 'fish', 'core', 'scoop'])
      assert.equal(BIO.drawSeed(sector, source, 60, ctx.random), null);
  }
  c.match.sector = 'quarry';
  const full = act('snapshot').cap;
  p.cargo.ferrite = full - 1;
  const first = act('skim');
  assert.ok(first.ok);
  assert.equal(first.skimmed.used, full);
  assert.equal(rolls, 0);
  ctx.now += 2000;
  assert.ok(!act('skim').ok);
  assert.equal(rolls, 0);
  ctx.now += 2000;
  p.cargo.ferrite = 0;
  c.match.clouds[0].id = 3;
  const skim = act('skim');
  assert.equal(skim.skimmed.gasName, 'Nitrogen');
  assert.equal(skim.skimmed.seedId, 'seed_glowkelp');
  assert.equal(rolls, 2);
  assert.equal(skim.holdStock.gas_nitrogen, 1);
  assert.equal(skim.vaultStock.gas_nitrogen, 0);
  c.at = 'garden';
  assert.equal(act('refill', { itemId: 'gas_nitrogen', qty: 1 }).ok, false);
});

test('direct crop buyer consumes actual vault units once; escrow cannot also be sold', () => {
  const { p, c, act } = session();
  p.vault.crop_glowkelp = 4;
  p.cargo.crop_glowkelp = 1;
  const b = session().p;
  const market = tradingPost(
    S,
    { players: { a: p, b } },
    () => {},
    () => {},
  );
  const sale = { itemId: 'crop_glowkelp', qty: 2, price: 50000 };
  assert.equal(act('sellCrop', sale).ok, false);
  c.at = 'hub';
  for (const qty of [0, -1, 1.5, 5, '1', Number.MAX_SAFE_INTEGER])
    assert.equal(act('sellCrop', { ...sale, qty }).ok, false);
  for (const itemId of ['seed_glowkelp', 'constructor', 'gas_h2o', '__proto__'])
    assert.equal(act('sellCrop', { ...sale, itemId }).ok, false);
  market.act('a', { action: 'post', side: 'sell', n: 3, item: sale.itemId, price: 100 });
  const order = market.book('b').rows[0];
  assert.equal(p.vault.crop_glowkelp, 1);
  assert.ok(!act('sellCrop', sale).ok);
  market.act('b', { action: 'fill', id: order.id, n: 2 });
  assert.equal(b.vault.crop_glowkelp, 2);
  market.act('a', { action: 'cancel', id: order.id });
  assert.equal(p.vault.crop_glowkelp, 2);
  const old = p.bio.revision;
  assert.ok(act('sellCrop', sale).ok);
  assert.equal(p.credits, 20000 - 15 + 200 + 250);
  assert.equal(p.cargo.crop_glowkelp, 1);
  assert.equal(p.vault.crop_glowkelp, 0);
  assert.equal(b.credits, 19800);
  p.vault.crop_glowkelp = 2;
  assert.equal(act('sellCrop', { ...sale, revision: old }).ok, false);
});

test('seeded frequency checks: one million eligible events per cell, 100k harvests per skill', () => {
  for (const level of [1, 30, 60]) {
    const bonuses = BIO.benefits(level);
    const random = S.rng(261216 + level);
    for (const source of ['wreck', 'core', 'fish', 'scoop']) {
      const n = 1000000,
        prob = BIO.odds(level, source) / 100;
      let hits = 0;
      for (let i = 0; i < n; i++) if (BIO.drawSeed('quarry', source, level, random)) hits++;
      console.log(`Lv${level} ${source} ${hits}/${n} · ${((100 * hits) / n).toFixed(4)}% vs ${prob * 100}%`);
      assert.ok(Math.abs(hits - prob * n) < 5 * Math.sqrt(n * prob * (1 - prob)));
    }
    const p = session(level).p;
    BIO.ensureBio(p);
    const n = 100000;
    for (let i = 0; i < n; i++) {
      p.bio.plots[0] = { seedId: 'seed_glowkelp', readyAt: 1, yieldPct: bonuses.yieldPct, fertilized: i % 2 === 0 };
      garden.act(p, { action: 'harvest', idx: 0 }, { S, now: 2, free: 100, random });
    }
    const mean = p.cargo.crop_glowkelp / n - 0.5;
    console.log(
      `Lv${level} matching seed ${p.cargo.seed_glowkelp}/${n}, base mean ${mean.toFixed(4)} (half composted, compost removed from mean)`,
    );
    assert.ok(Math.abs(p.cargo.seed_glowkelp / n - 0.5) < 0.008);
    assert.ok(Math.abs(mean - 2.5 * (1 + bonuses.yieldPct / 100)) < 0.01);
  }
});

test('Signal Palm and Blackbox Fig consume local Pyrene, never Dockbot Ferrite', () => {
  const fields = new Map();
  for (const [id, price] of [
    ['seed_signal_palm', 890],
    ['seed_blackbox_fig', 1120],
  ]) {
    const plant = S.BIO_SEEDS[id];
    assert.deepEqual(plant.care, { gas_h2o: 3, gas_nitrogen: 1, pyrene: 1 });
    assert.equal(plant.price, price);
    for (const sector of plant.sectors) {
      const cfg = S.SECTORS[sector];
      if (!fields.has(sector)) fields.set(sector, S.genField(cfg.seed, cfg));
      let count = 0;
      for (const rock of fields.get(sector))
        for (let i = 3; i < rock.vox.length; i += 4) {
          if (S.voxelMaterial(sector, rock.id, (i - 3) / 4, rock.vox[i]) === 'pyrene') count++;
        }
      assert.ok(count > 0);
      console.log(`${plant.cropName}: ${count} Pyrene voxels in ${cfg.name}`);
    }
  }
  assert.ok(species.every(x => !Object.hasOwn(x.care, 'ferrite')));
});
