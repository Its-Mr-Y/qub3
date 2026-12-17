'use strict';

const assert = require('node:assert/strict');
const test = require('node:test');
const G = require('./garden.js');

const HOUR = 3600000;
const DAY = 24 * HOUR;
const water = 'gas_h2o';
const nitrogen = 'gas_nitrogen';
const basic = { speedPct: 0, savePct: 0, yieldPct: 0 };
const sprout = {
  id: 'sprout',
  name: 'Sprout Seed',
  crop: 'leaves',
  cropName: 'Sprout',
  reqLv: 1,
  growSec: 3600,
  care: { [water]: 1 },
  yieldMin: 2,
  yieldMax: 3,
  xp: 10,
};
const reed = { ...sprout, id: 'reed', crop: 'stalk', cropName: 'Reed', growSec: (7 * DAY) / 1000 };
const bloom = {
  ...sprout,
  id: 'bloom',
  crop: 'petal',
  cropName: 'Bloom',
  reqLv: 2,
  growSec: (2 * DAY) / 1000,
  care: { [water]: 3, [nitrogen]: 1, ore: 2 },
};
const S = {
  BIO_SEEDS: { sprout, reed, bloom },
  NAMES2: { [water]: 'H2O', [nitrogen]: 'Nitrogen', ore: 'Ore' },
  levelOf: xp => (xp < 10 ? 1 : 2),
};

function pilot(vault = {}) {
  const p = { bio: {}, skills: { botany: 10 }, vault, cargo: {} };
  G.ensure(p.bio);
  return p;
}

function restart(p) {
  const saved = JSON.parse(JSON.stringify(p));
  G.ensure(saved.bio);
  return saved;
}

function run(p, now, m, options = {}) {
  G.ensure(p.bio);
  G.advance(p.bio, now);
  const draws = options.draws || [];
  const random = () => {
    assert.ok(draws.length, 'unexpected roll');
    return draws.shift();
  };
  const result = G.act(p, m, { S, now, free: 100, benefits: basic, ...options, random });
  assert.equal(draws.length, 0, 'unused rolls');
  return result;
}

function fill(p, itemId, qty, now = 0) {
  assert.ok(run(p, now, { action: 'refill', itemId, qty }).ok);
}

function plant(p, seedId, idx, now = 0, benefits = basic) {
  const action = idx == null ? 'plantAll' : 'plant';
  assert.ok(run(p, now, { action, idx, seedId }, { benefits }).ok);
}

function view(p, now) {
  G.advance(p.bio, now);
  return G.plots(p.bio, now, S);
}

test('four empty pods, no grants; invalid actions and incomplete care spend nothing', () => {
  const p = pilot();
  assert.deepEqual(p.vault, {});
  assert.equal(view(p, 0).filter(pl => pl.empty).length, 4);
  p.vault = { bloom: 1, [water]: 4, [nitrogen]: 1, ore: 2 };
  p.cargo = { [water]: 5 };
  fill(p, water, 4);
  const before = restart(p);
  for (const qty of [0, -1, 0.2, '1', 1, Number.MAX_SAFE_INTEGER]) {
    assert.equal(run(p, 0, { action: 'refill', itemId: water, qty }).ok, false);
  }
  for (const itemId of ['bloom', '__proto__', 'constructor', [nitrogen]]) {
    assert.equal(run(p, 0, { action: 'refill', itemId, qty: 1 }).ok, false);
  }
  const m = { action: 'plant', seedId: 'bloom', idx: 0 };
  assert.match(run(p, 0, m).note, /Nitrogen, Ore/);
  assert.deepEqual(p, before);
  fill(p, nitrogen, 1);
  fill(p, 'ore', 2);
  p.skills.botany = 0;
  assert.match(run(p, 0, m).note, /Botany Lv 2/);
  p.skills.botany = 10;
  for (const idx of [null, 0.5, '0', -1, 4, 5]) assert.equal(run(p, 0, { ...m, idx }).ok, false);
  assert.equal(run(p, 0, { ...m, seedId: 'constructor' }).ok, false);
  plant(p, 'bloom');
  assert.deepEqual(G.reservoir(p.bio), { [water]: 1, [nitrogen]: 0, ore: 0 });
  assert.equal(p.vault.bloom, 0);
});

test('migration preserves deadlines, fertilizer, XP and both claim-only slots across retries', () => {
  let p = pilot({ bio_compost: 3, sprout: 4 });
  const old = { seedId: 'sprout', plantedAt: 0, readyAt: 90000, fertilized: false };
  p.bio = { plots: [old, null, null, null, { ...old, readyAt: 45000, fertilized: true }, { ...old }], seeded: true };
  G.ensure(p.bio);
  assert.deepEqual(restart(restart(p)), p);
  const rows = view(p, 45000);
  assert.equal(rows[0].progress, 0.5);
  assert.equal(rows[4].ready, true);
  assert.equal(rows[5].remSec, 45);
  assert.equal(run(p, 45000, { action: 'fertilize', idx: 5 }).ok, false);
  assert.equal(run(p, 45000, { action: 'harvestAll' }, { free: 3, draws: [0, 0.49] }).changed, true);
  p = restart(p);
  assert.ok(run(p, 45000, { action: 'harvest', idx: 4 }, { free: 4 }).ok);
  assert.deepEqual(
    view(p, 45000).map(pl => pl.idx),
    [0, 1, 2, 3, 5],
  );
  assert.equal(run(p, 45000, { action: 'plant', idx: 4, seedId: 'sprout' }).ok, false);
  assert.ok(run(p, 90000, { action: 'harvestAll' }, { draws: [0, 0.5, 0, 0.5] }).ok);
  assert.deepEqual(p.cargo, { leaves: 7, sprout: 1 });
  assert.deepEqual(p.vault, { bio_compost: 3, sprout: 4 });
  assert.equal(p.skills.botany, 40);
  assert.equal(restart(p).bio.plots.length, 4);
  assert.equal(run(p, DAY, { action: 'harvestAll' }).changed, false);
});

test('seven days cost seven waterings; exact maturity never consumes another', () => {
  const p = pilot({ reed: 1, [water]: 8 });
  fill(p, water, 8);
  plant(p, 'reed', 2);
  assert.equal(view(p, DAY - 1)[2].nextSec, 1);
  assert.equal(G.advance(p.bio, DAY), true);
  assert.equal(G.advance(p.bio, DAY), false);
  assert.equal(G.reservoir(p.bio)[water], 6);
  const offline = restart(p);
  assert.equal(view(p, 7 * DAY - 1)[2].remSec, 1);
  assert.equal(view(p, 7 * DAY)[2].ready, true);
  assert.equal(view(offline, 300 * DAY)[2].nextSec, -1);
  assert.deepEqual(offline, p);
  assert.equal(G.reservoir(p.bio)[water], 1);
});

test('offline contention follows event time, then pod index, not iteration or polling order', () => {
  const p = pilot({ reed: 3, [water]: 8 });
  fill(p, water, 8);
  plant(p, 'reed', 3);
  plant(p, 'reed', 1, HOUR);
  plant(p, 'reed', 0, HOUR);
  const offline = restart(p);
  for (const time of [DAY, DAY + HOUR, 2 * DAY, 2 * DAY + HOUR, 3 * DAY, 3 * DAY + HOUR]) G.advance(p.bio, time);
  const rows = view(offline, 20 * DAY);
  assert.deepEqual(offline, p);
  assert.deepEqual([rows[0].progress, rows[1].progress, rows[3].progress], [3 / 7, 2 / 7, 3 / 7]);
  assert.equal(rows[1].missing, 'H2O');
  assert.equal(G.advance(offline.bio, 30 * DAY), false);
});

test('staggered refills resume at the last required supply, never backfill the dry gap', () => {
  let p = pilot({ bloom: 1, [water]: 8, [nitrogen]: 2, ore: 4 });
  fill(p, water, 8);
  fill(p, nitrogen, 1);
  fill(p, 'ore', 2);
  plant(p, 'bloom', 0);
  const dry = view(p, 10 * DAY)[0];
  assert.equal(dry.paused, true);
  assert.equal(dry.nextSec, 0);
  assert.equal(dry.remSec, 86400);
  assert.equal(dry.missing, 'Nitrogen, Ore');
  fill(p, nitrogen, 1, 11 * DAY);
  assert.deepEqual(G.reservoir(p.bio), { [water]: 5, [nitrogen]: 1, ore: 0 });
  p = restart(p);
  assert.equal(run(p, 12 * DAY, { action: 'harvestAll' }).ok, false);
  fill(p, 'ore', 2, 12 * DAY);
  const resumed = view(p, 12 * DAY)[0];
  assert.equal(resumed.paused, false);
  assert.equal(resumed.progress, dry.progress);
  assert.equal(resumed.nextSec, -1);
  assert.deepEqual(G.reservoir(p.bio), { [water]: 2, [nitrogen]: 0, ore: 0 });
  assert.equal(view(p, 13 * DAY - 1)[0].ready, false);
  assert.equal(view(p, 13 * DAY)[0].ready, true);
});

test('planting locks centi-unit cost, partial-day duration and yield; compost adds one once', () => {
  const p = pilot({ bloom: 2, [water]: 5, [nitrogen]: 2, ore: 4, bio_compost: 2 });
  fill(p, water, 5);
  fill(p, nitrogen, 2);
  fill(p, 'ore', 4);
  const benefits = { speedPct: 25, savePct: 17, yieldPct: 25 };
  const expected = { [water]: 2.49, [nitrogen]: 0.83, ore: 1.66 };
  assert.deepEqual(G.cost(bloom, benefits), expected);
  assert.equal(G.durationSec(bloom, benefits), 36 * 3600);
  plant(p, 'bloom', 0, 0, benefits);
  Object.assign(benefits, basic);
  assert.ok(run(p, HOUR, { action: 'fertilizeAll' }).ok);
  assert.equal(run(p, HOUR, { action: 'fertilize', idx: 0 }).ok, false);
  assert.equal(p.vault.bio_compost, 1);
  const row = view(p, DAY)[0];
  assert.deepEqual(row.cost, expected);
  assert.deepEqual(G.reservoir(p.bio), { [water]: 0.02, [nitrogen]: 0.34, ore: 0.68 });
  assert.equal(row.remSec, 12 * 3600);
  assert.equal(row.nextSec, -1);
  assert.ok(run(p, 36 * HOUR, { action: 'harvestAll' }, { draws: [0, 0.499, 0.5] }).ok);
  assert.deepEqual(p.cargo, { petal: 4 });
});

test('blocked bundles persist without XP, rerolls, splitting, overflow or duplicate claims', () => {
  let p = pilot({ sprout: 5, [water]: 4 });
  fill(p, water, 4);
  plant(p, 'sprout');
  assert.equal(p.vault.sprout, 1);
  p.cargo = { rock: 17, sprout: 1 };
  const m = { action: 'harvestAll' };
  const first = run(p, HOUR, m, { free: 1, draws: [0, 0.499, 0, 0.5, 0.99, 0.5, 0.99, 0] });
  assert.equal(first.ok, false);
  assert.equal(first.changed, true);
  assert.equal(p.skills.botany, 10);
  assert.deepEqual(p.cargo, { rock: 17, sprout: 1 });
  assert.match(view(p, HOUR)[0].pending, /2 Sprout \+ seed · need 3 free/);
  p = restart(p);
  const retry = run(p, HOUR, m, { free: 1 });
  assert.equal(retry.changed, false);
  const partial = run(p, HOUR, m, { free: 5 });
  assert.ok(partial.ok && partial.changed);
  assert.match(partial.note, /2 pending/);
  assert.deepEqual(p.cargo, { rock: 17, leaves: 4, sprout: 2 });
  assert.equal(p.skills.botany, 30);
  p = restart(p);
  assert.ok(run(p, DAY, m, { free: 7 }).ok);
  assert.deepEqual(p.cargo, { rock: 17, leaves: 10, sprout: 3 });
  assert.equal(p.skills.botany, 50);
  assert.equal(run(p, DAY, m).changed, false);
});

test('a refill at first contact after a long absence starts a fresh active day', () => {
  const p = pilot({ reed: 1, [water]: 7 });
  fill(p, water, 1);
  plant(p, 'reed', 0);
  fill(p, water, 2, 30 * DAY);
  const first = view(p, 30 * DAY)[0];
  assert.equal(first.progress, 1 / 7);
  assert.equal(first.nextSec, 86400);
  assert.equal(G.reservoir(p.bio)[water], 1);
  fill(p, water, 4, 60 * DAY);
  assert.equal(view(p, 60 * DAY)[0].progress, 3 / 7);
  assert.equal(view(p, 64 * DAY - 1)[0].ready, false);
  assert.equal(view(p, 64 * DAY)[0].ready, true);
  assert.equal(G.reservoir(p.bio)[water], 0);
});

test('fractional yield rounds without bias and seed return uses a separate 50% roll', () => {
  const planted = pilot({ sprout: 1, [water]: 1 });
  fill(planted, water, 1);
  plant(planted, 'sprout', 0, 0, { ...basic, yieldPct: 17 });
  for (const seedDraw of [0.49999, 0.5]) {
    let total = 0;
    for (let i = 0; i < 100; i++) {
      const p = restart(planted);
      const draws = [0.9, i / 100, seedDraw]; // 3 plants × 1.17 = 3.51
      assert.ok(run(p, HOUR, { action: 'harvest', idx: 0 }, { draws }).ok);
      total += p.cargo.leaves;
      assert.equal(p.cargo.sprout || 0, Number(seedDraw < 0.5));
    }
    assert.equal(total, 351);
  }
});
