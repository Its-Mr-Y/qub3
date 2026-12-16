'use strict';

const assert = require('assert');
const path = require('path');
const root = path.resolve(__dirname, '..');
const THREE = require('three');
const S = require(path.join(root, 'shared.js'))(THREE);
const LOOT = require(path.join(root, 'mmo/loot.js'));
const BIO = require(path.join(root, 'mmo/bio.js'));

function makeRng(seed = 1337) {
  let s = seed >>> 0;
  return () => {
    s = (Math.imul(1664525, s) + 1013904223) >>> 0;
    return s / 4294967296;
  };
}

function makeProfile(overrides = {}) {
  const vault = {};
  const cargo = {};
  for (const k of S.VAULT_KEYS) {
    vault[k] = 0;
    cargo[k] = 0;
  }
  return Object.assign(
    {
      callsign: 'ScoopTester',
      credits: 1000,
      lo: { hull: 'fighter', wep: 'laser', wep2: 'laser', shd: 'adaptive' },
      mounts: {},
      fit: { tool: null, util: null, mod: null, gun1: null, gun2: null },
      toolRarities: {},
      vault,
      cargo,
      skills: {
        mining: 0,
        salvage: 0,
        engineering: 0,
        hauling: 0,
        hacking: 0,
        piloting: 0,
        fishing: 0,
        botany: 0,
        skimming: 0,
        cooking: 0,
      },
    },
    overrides,
  );
}

// ── 1. Catalog integrity for Fuel Scoops Mk I–V ──
const tiers = ['scoop1', 'scoop2', 'scoop3', 'scoop4', 'scoop5'];
let prevCd = Infinity;
let prevBonus = -1;
let prevSeed = -1;
let prevEng = 0;

for (let i = 0; i < tiers.length; i++) {
  const id = tiers[i];
  const def = S.CRAFT[id];
  assert(def, `Missing S.CRAFT.${id}`);
  assert.strictEqual(def.slot, 'tool', `${id} must occupy tool slot`);
  assert.strictEqual(def.fam, 'scoop', `${id} must have fam 'scoop'`);
  assert.strictEqual(def.tier, i + 1, `${id} must have tier ${i + 1}`);
  assert(S.fitsSlot(def, 'tool'), `${id} must fit tool slot`);
  assert(!S.fitsSlot(def, 'util'), `${id} must not fit util slot`);
  assert(S.VAULT_KEYS.includes(id), `${id} must be in VAULT_KEYS`);
  assert.strictEqual(S.marketCategory(id), 'Equipment', `${id} must be Equipment category`);
  assert(S.VALUE[id] > 0, `${id} must have VALUE`);
  assert(S.FLAVOR[id] && S.FLAVOR[id].f && S.FLAVOR[id].x, `${id} must have FLAVOR`);
  for (const mat of Object.keys(def.cost)) {
    assert(S.VAULT_KEYS.includes(mat), `${id} material ${mat} must be in VAULT_KEYS`);
    assert(def.cost[mat] > 0, `${id} material ${mat} must be positive`);
  }
  assert(def.eng >= prevEng, `${id} eng level should increase`);
  prevEng = def.eng;

  const fb = S.fitBonus({ tool: id });
  assert(fb.scoop, `fitBonus must expose scoop for ${id}`);
  assert.strictEqual(fb.scoop.t, i + 1);
  assert(fb.scoop.cd < prevCd, `${id} cd should decrease per tier`);
  assert(fb.scoop.bonus > prevBonus, `${id} bonus should increase per tier`);
  assert(fb.scoop.seed > prevSeed, `${id} seed chance should increase per tier`);
  prevCd = fb.scoop.cd;
  prevBonus = fb.scoop.bonus;
  prevSeed = fb.scoop.seed;
}
console.log('✓ 1. Fuel Scoops Mk I–V catalog, costs, flavor, and fitBonus verified');

// ── 2. Engineering-scaled crafting rarity weights ──
for (let lv = 1; lv <= 60; lv++) {
  const w = LOOT.craftRarityWeights(lv);
  const sum = w.reduce((acc, [, v]) => acc + v, 0);
  assert(Math.abs(sum - 100) < 1e-6, `Weights at Eng Lv ${lv} must sum to 100 (got ${sum})`);
  for (const [r, v] of w) {
    assert(v > 0, `Rarity ${r} must be craftable (>0) at Eng Lv ${lv}`);
  }
}
const w1 = Object.fromEntries(LOOT.craftRarityWeights(1));
const w60 = Object.fromEntries(LOOT.craftRarityWeights(60));
assert(w60.common < w1.common, 'Common odds should drop at Eng Lv 60');
assert(w60.rare > w1.rare, 'Rare odds should rise at Eng Lv 60');
assert(w60.exotic > w1.exotic, 'Exotic odds should rise at Eng Lv 60');
assert(w60.legendary > w1.legendary * 4, 'Legendary odds should rise sharply at Eng Lv 60');
console.log('✓ 2. Engineering crafting rarity curve verified across Lv 1..60');

// ── 3. Monte Carlo check on rollCraftedGear across all tiers & rarities ──
function sampleCrafts(engLv, n = 4000, seed = 42) {
  const rng = makeRng(seed);
  const counts = { common: 0, uncommon: 0, rare: 0, exotic: 0, legendary: 0 };
  for (let i = 0; i < n; i++) {
    const id = tiers[i % tiers.length];
    const def = S.CRAFT[id];
    const item = LOOT.rollCraftedGear({
      craftId: id,
      name: def.name,
      slot: 'utility',
      toolFamily: 'scoop',
      tier: def.tier,
      engineeringLevel: engLv,
      rng,
    });
    counts[item.rarity] = (counts[item.rarity] || 0) + 1;
    assert.strictEqual(item.craftId, id);
    assert.strictEqual(item.craftedFrom, id);
    assert.strictEqual(item.toolFamily, 'scoop');
    assert.strictEqual(item.scoopTier, def.tier);
    assert(typeof item.scoopYieldBonus === 'number');
    assert(typeof item.scoopSpeedBonus === 'number');
  }
  return counts;
}
const cLv1 = sampleCrafts(1, 5000, 101);
const cLv60 = sampleCrafts(60, 5000, 202);
for (const r of ['common', 'uncommon', 'rare', 'exotic', 'legendary']) {
  assert(cLv1[r] > 0, `Expected ${r} to be craftable at Eng Lv 1`);
  assert(cLv60[r] > 0, `Expected ${r} to be craftable at Eng Lv 60`);
}
const highLv1 = cLv1.rare + cLv1.exotic + cLv1.legendary;
const highLv60 = cLv60.rare + cLv60.exotic + cLv60.legendary;
assert(highLv60 > highLv1 * 2.1, `Expected Lv 60 Rare+ (${highLv60}) >> Lv 1 Rare+ (${highLv1})`);
assert(
  cLv60.legendary > cLv1.legendary * 4,
  `Expected Lv 60 Legendary (${cLv60.legendary}) >> Lv 1 (${cLv1.legendary})`,
);
console.log(`✓ 3. Monte Carlo crafts verified — Lv1:`, cLv1, 'Lv60:', cLv60);

// ── 4. Live Nebula Skimming requires fitted Fuel Scoop & scales with tier + rarity ──
const cargoUsed = p => Object.values(p.cargo).reduce((a, b) => a + b, 0);
const cloud = { id: 'c1', c: new THREE.Vector3(0, 0, 0), r: 100 };
const makeCtx = () => {
  const sent = [];
  return {
    sent,
    ctx: {
      S,
      send: (_c, msg) => sent.push(msg),
      save: () => {},
      cgMsg: p => ({ t: 'cg', cargo: p.cargo }),
      cargoUsed,
      dockedAtHub: () => false,
    },
  };
};

// 4a. Unfitted, Mining Laser fitted, Fishing Rig fitted => all rejected!
for (const badTool of [null, 'mlaser2', 'rig1']) {
  const p = makeProfile({ fit: { tool: badTool, util: null, mod: null, gun1: null, gun2: null } });
  const c = {
    prof: p,
    match: { sector: 'haven', clouds: [cloud] },
    ship: { alive: true, pos: new THREE.Vector3(0, 0, 0) },
  };
  const { sent, ctx } = makeCtx();
  BIO.handleBioAction(c, { action: 'skim' }, ctx);
  const bioMsg = sent.find(m => m.t === 'bio_state');
  assert(bioMsg && bioMsg.ok === false, `Skim with tool=${badTool} must fail`);
  assert(/Fuel Scoop/i.test(bioMsg.note), `Error should mention Fuel Scoop (got: ${bioMsg.note})`);
  assert.strictEqual(p.cargo.gas_ion, 0, `No gas should be awarded without Fuel Scoop`);
}
console.log('✓ 4a. Skimming rejected cleanly when no Fuel Scoop is fitted (null / mlaser2 / rig1)');

// 4b. All 5 Fuel Scoop tiers skim cleanly and report scoop summary in bio_state
for (const id of tiers) {
  const p = makeProfile({ fit: { tool: id, util: null, mod: null, gun1: null, gun2: null } });
  const c = {
    prof: p,
    match: { sector: 'haven', clouds: [cloud] },
    ship: { alive: true, pos: new THREE.Vector3(0, 0, 0) },
  };
  const { sent, ctx } = makeCtx();
  BIO.handleBioAction(c, { action: 'skim' }, ctx);
  const bioMsg = sent.find(m => m.t === 'bio_state');
  assert(bioMsg && bioMsg.ok === true, `Skim with ${id} must succeed`);
  assert(bioMsg.skimmed && bioMsg.skimmed.scoopId === id, `skimmed payload must include ${id}`);
  assert(bioMsg.scoop && bioMsg.scoop.id === id, `bio_state.scoop must report ${id}`);
  assert(p.cargo.gas_ion >= 1, `${id} must add Ion Vapor to cargo`);
  assert(p.skills.skimming > 0, `${id} must grant Skimming XP`);
}
console.log('✓ 4b. All 5 Fuel Scoop tiers skim gas clouds and populate bio_state.scoop');

// 4c. Tier + Rarity yield/seed scaling check (Mk V Legendary vs Mk I Common)
function runSkims(toolId, rarity, trials = 800) {
  let totalGas = 0;
  let totalSeeds = 0;
  for (let i = 0; i < trials; i++) {
    const p = makeProfile({
      fit: { tool: toolId, util: null, mod: null, gun1: null, gun2: null },
      toolRarities: { [toolId]: rarity },
    });
    const c = {
      prof: p,
      match: { sector: 'haven', clouds: [cloud] },
      ship: { alive: true, pos: new THREE.Vector3(0, 0, 0) },
    };
    const { ctx } = makeCtx();
    BIO.handleBioAction(c, { action: 'skim' }, ctx);
    totalGas += p.cargo.gas_ion || 0;
    totalSeeds += p.cargo.seed_glowkelp || 0;
  }
  return { avgGas: totalGas / trials, seedRate: totalSeeds / trials };
}
const mk1Common = runSkims('scoop1', 'common', 800);
const mk1Leg = runSkims('scoop1', 'legendary', 800);
const mk5Leg = runSkims('scoop5', 'legendary', 800);
assert(
  mk1Leg.avgGas > mk1Common.avgGas * 1.25,
  `Mk I Legendary yield (${mk1Leg.avgGas}) must beat Common (${mk1Common.avgGas})`,
);
assert(
  mk5Leg.avgGas > mk1Leg.avgGas * 1.35,
  `Mk V Legendary yield (${mk5Leg.avgGas}) must beat Mk I Legendary (${mk1Leg.avgGas})`,
);
assert(
  mk5Leg.seedRate > mk1Common.seedRate * 2.0,
  `Mk V Legendary seed rate (${mk5Leg.seedRate}) must beat Mk I Common (${mk1Common.seedRate})`,
);
console.log('✓ 4c. Skim yield & seed scaling verified:', { mk1Common, mk1Leg, mk5Leg });

// 4d. Equipped Utility Gear Scoop rarity ALSO upgrades skim summary & cooldown
{
  const p = makeProfile({
    fit: { tool: 'scoop2', util: null, mod: null, gun1: null, gun2: null },
    toolRarities: { scoop2: 'common' },
    gear: {
      equipped: {
        utility: { id: 'g1', craftId: 'scoop2', toolFamily: 'scoop', rarity: 'exotic' },
      },
      inventory: [],
    },
  });
  const sum = BIO.buildScoopSummary(p, S);
  assert.strictEqual(sum.rarity, 'exotic', 'Equipped exotic scoop gear must elevate rarity');
  assert.strictEqual(sum.cdMs, Math.round(920 * 0.85), 'Exotic rarity must speed up cycle cooldown');
}
console.log('✓ 4d. Equipped Gear Vault Fuel Scoop rarity integration verified');

// 4e. Cargo cap bug fix verification (Hauling skill + Cargo Pod respected while skimming!)
{
  const p = makeProfile({
    fit: { tool: 'scoop1', util: 'cargo5', mod: null, gun1: null, gun2: null },
    skills: {
      mining: 0,
      salvage: 0,
      engineering: 0,
      hauling: S.XP_AT[45],
      hacking: 0,
      piloting: 0,
      fishing: 0,
      botany: 0,
      skimming: 0,
      cooking: 0,
    },
  });
  const baseCap = S.cargoCap('fighter', 0, {}, {});
  const realCap = S.cargoCap('fighter', p.skills.hauling, p.fit, {});
  assert(realCap > baseCap * 2, 'Cargo Pod V + Hauling 45 should greatly exceed base cap');
  p.cargo.ferrite = baseCap + 10; // above base cap, well below boosted cap
  const c = {
    prof: p,
    match: { sector: 'haven', clouds: [cloud] },
    ship: { alive: true, pos: new THREE.Vector3(0, 0, 0) },
  };
  const { sent, ctx } = makeCtx();
  BIO.handleBioAction(c, { action: 'skim' }, ctx);
  assert(sent.find(m => m.t === 'bio_state')?.ok === true, 'Skimming must respect Cargo Pod + Hauling capacity');
}
console.log('✓ 4e. Cargo Pod & Hauling capacity respected during skimming');

console.log('\nALL FUEL SCOOP & ENGINEERING CRAFT RARITY TESTS PASSED!');
