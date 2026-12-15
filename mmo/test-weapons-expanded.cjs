'use strict';

const assert = require('node:assert');
const crypto = require('node:crypto');
const fs = require('node:fs');
const path = require('node:path');

const root = path.resolve(__dirname, '..');
const THREE = require('three');
const S = require(path.join(root, 'shared.js'))(THREE);
const loot = require(path.join(root, 'mmo', 'loot.js'));

const EXPECTED_WEAPONS = ['laser', 'kinetic', 'rocket', 'mag', 'flak', 'plasma', 'arc', 'gatling'];

let passed = 0;
function test(name, fn) {
  fn();
  passed += 1;
  console.log(`  PASS: ${name}`);
}

console.log('Running expanded weapons & tiered variants tests...');

test('shared.js exposes all 8 weapon archetypes with expected stats', () => {
  const keys = Object.keys(S.WEAPONS);
  for (const k of EXPECTED_WEAPONS) {
    assert.ok(keys.includes(k), `Missing weapon ${k}`);
    assert.strictEqual(S.PRICES.wep[k], 0, `Expected ${k} to be unlocked/free in Hangar`);
  }
  assert.ok(keys.length >= 8, `Expected at least 8 weapons, got ${keys.length}`);

  assert.strictEqual(S.WEAPONS.flak.name, 'Scatter Flak');
  assert.strictEqual(S.WEAPONS.flak.pellets, 6);
  assert.strictEqual(S.WEAPONS.flak.dmg, 28);

  assert.strictEqual(S.WEAPONS.plasma.name, 'Plasma Mortar');
  assert.ok(S.WEAPONS.plasma.splash >= 15, 'Plasma Mortar splash should be >= 15');
  assert.strictEqual(S.WEAPONS.plasma.splash, 18);
  assert.strictEqual(S.WEAPONS.plasma.dmg, 195);

  assert.strictEqual(S.WEAPONS.arc.name, 'Arc Emitter');
  assert.ok(S.WEAPONS.arc.chain, 'Arc Emitter should have chain config');
  assert.strictEqual(S.WEAPONS.arc.chain.jumps, 2);
  assert.strictEqual(S.WEAPONS.arc.chain.range, 180);
  assert.strictEqual(S.WEAPONS.arc.chain.falloff, 0.65);

  assert.strictEqual(S.WEAPONS.gatling.name, 'Rotary Gatling');
  assert.ok(S.WEAPONS.gatling.rof < 0.08, 'Rotary Gatling rof should be < 0.08');
  assert.strictEqual(S.WEAPONS.gatling.dmg, 24);
});

test('shared.js has 5 tiered craftable weapon variants for all 8 weapon families', () => {
  const byWep = {};
  for (const [id, rec] of Object.entries(S.CRAFT)) {
    if (rec.slot !== 'gun') continue;
    if (!byWep[rec.wep]) byWep[rec.wep] = [];
    byWep[rec.wep].push({ id, ...rec });
  }
  for (const wep of EXPECTED_WEAPONS) {
    const list = (byWep[wep] || []).sort((a, b) => a.tier - b.tier);
    assert.strictEqual(list.length, 5, `Expected 5 craft tiers for ${wep}, got ${list.length}`);
    for (let i = 0; i < 5; i += 1) {
      assert.strictEqual(list[i].tier, i + 1, `Tier mismatch for ${wep}`);
      assert.ok(list[i].fx && list[i].fx.wdmg >= 1, `Missing wdmg for ${list[i].id}`);
      if (i > 0) {
        assert.ok(list[i].fx.wdmg > list[i - 1].fx.wdmg, `wdmg should scale up for ${list[i].id}`);
      }
      assert.ok(S.VAULT_KEYS.includes(list[i].id), `${list[i].id} missing from VAULT_KEYS`);
    }
  }
  // Verify fitLo & fitBonus work with new crafted guns
  const fitted = S.fitLo(
    { hull: 'fighter', wep: 'laser', wep2: 'laser', shd: 'adaptive' },
    { gun1: 'sflak3', gun2: 'aemit5' },
  );
  assert.strictEqual(fitted.wep, 'flak');
  assert.strictEqual(fitted.wep2, 'arc');
  const bonus = S.fitBonus({ gun1: 'sflak3', gun2: 'aemit5' });
  assert.strictEqual(bonus.g1, 1.16);
  assert.strictEqual(bonus.g2, 1.35);
});

test('mmo/loot.js rolls all 8 weapon families, 4 new perks, and 2 new Uniques', () => {
  assert.ok(loot.SLOT_NOUNS.weapon.length >= 8);
  for (const fam of EXPECTED_WEAPONS) {
    assert.ok(loot.WEAPON_FAMILIES.includes(fam), `Missing weapon family ${fam}`);
  }

  const perkIds = new Set(loot.PERK_POOL.map(p => p.id));
  for (const pid of ['tight_choke', 'chain_surge', 'overpressure_core', 'spool_accelerator']) {
    assert.ok(perkIds.has(pid), `Missing perk ${pid} in PERK_POOL`);
  }

  assert.ok(loot.UNIQUES.starbreaker_flak, 'Missing starbreaker_flak unique');
  assert.strictEqual(loot.UNIQUES.starbreaker_flak.slot, 'weapon');
  assert.strictEqual(loot.UNIQUES.starbreaker_flak.weaponFamily, 'flak');
  assert.strictEqual(loot.UNIQUES.starbreaker_flak.sectorId, 'drift');
  assert.deepStrictEqual([...loot.UNIQUES.starbreaker_flak.fixedPerks], ['tight_choke', 'armor_shred']);

  assert.ok(loot.UNIQUES.tempest_arc_coil, 'Missing tempest_arc_coil unique');
  assert.strictEqual(loot.UNIQUES.tempest_arc_coil.slot, 'weapon');
  assert.strictEqual(loot.UNIQUES.tempest_arc_coil.weaponFamily, 'arc');
  assert.strictEqual(loot.UNIQUES.tempest_arc_coil.sectorId, 'foundry');
  assert.deepStrictEqual([...loot.UNIQUES.tempest_arc_coil.fixedPerks], ['chain_surge', 'thermal_vent']);

  // Roll deterministic stream to confirm all 8 weapon families appear on weapon drops
  let seed = 1337;
  const rng = () => {
    seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0;
    return seed / 0x100000000;
  };
  const seenFamilies = new Set();
  const seenNewPerks = new Set();
  const seenUniques = new Set();
  for (let i = 0; i < 4000; i += 1) {
    const sectorId = i % 2 === 0 ? 'drift' : 'foundry';
    const item = loot.rollDrop({ sectorId, source: 'boss', pilotLevel: 50, luckBonus: 1, rng });
    if (item.slot === 'weapon') {
      assert.ok(loot.WEAPON_FAMILIES.includes(item.weaponFamily), `Invalid weaponFamily: ${item.weaponFamily}`);
      seenFamilies.add(item.weaponFamily);
    } else {
      assert.strictEqual(item.weaponFamily, null);
    }
    for (const p of item.perks) {
      if (['tight_choke', 'chain_surge', 'overpressure_core', 'spool_accelerator'].includes(p.id)) {
        seenNewPerks.add(p.id);
      }
    }
    if (item.uniqueId) seenUniques.add(item.uniqueId);
  }
  for (const fam of EXPECTED_WEAPONS) {
    assert.ok(seenFamilies.has(fam), `Weapon family ${fam} never rolled`);
  }
  for (const pid of ['tight_choke', 'chain_surge', 'overpressure_core', 'spool_accelerator']) {
    assert.ok(seenNewPerks.has(pid), `New perk ${pid} never rolled`);
  }
  assert.ok(seenUniques.has('starbreaker_flak'), 'starbreaker_flak never rolled in drift');
  assert.ok(seenUniques.has('tempest_arc_coil'), 'tempest_arc_coil never rolled in foundry');
});

test('service-catalog.json contains all 8 weapons, tiered guns, and matches shared.js SHA-256', () => {
  const sharedSha = crypto
    .createHash('sha256')
    .update(fs.readFileSync(path.join(root, 'shared.js')))
    .digest('hex');
  const svcPath = path.join(root, 'native', 'Unity', 'Assets', 'Resources', 'service-catalog.json');
  const svc = JSON.parse(fs.readFileSync(svcPath, 'utf8'));
  assert.strictEqual(svc.hash, sharedSha, 'service-catalog.json hash mismatch');
  for (const w of EXPECTED_WEAPONS) {
    assert.ok(svc.WEAPONS[w], `service-catalog.json missing weapon ${w}`);
  }
  for (const prefix of ['plaser', 'acan', 'rpod', 'mdrv', 'sflak', 'pmort', 'aemit', 'rgat']) {
    for (let t = 1; t <= 5; t += 1) {
      assert.ok(svc.CRAFT[`${prefix}${t}`], `service-catalog.json missing craft ${prefix}${t}`);
    }
  }
});

test('OriginalSectors/{catalog,references}.json shared.js SHA-256 matches shared.js', () => {
  const sharedSha = crypto
    .createHash('sha256')
    .update(fs.readFileSync(path.join(root, 'shared.js')))
    .digest('hex');
  for (const fname of ['catalog.json', 'references.json']) {
    const p = path.join(root, 'native', 'Unity', 'Assets', 'Resources', 'OriginalSectors', fname);
    const data = JSON.parse(fs.readFileSync(p, 'utf8'));
    assert.strictEqual(data.sourceSha256['shared.js'], sharedSha, `${fname} shared.js SHA-256 mismatch`);
  }
});

test('server.js wires multi-pellet fire and chain lightning hit handling', () => {
  const src = fs.readFileSync(path.join(root, 'server.js'), 'utf8');
  assert.ok(src.includes('w.pellets > 1'), 'server.js missing multi-pellet loop');
  assert.ok(src.includes('chain: w.chain || null'), 'server.js missing bolt.chain propagation');
  assert.ok(src.includes('if (b.chain && b.chain.jumps > 0'), 'server.js missing chain lightning hit logic');
});

console.log(`All ${passed} expanded weapon tests PASSED.`);
