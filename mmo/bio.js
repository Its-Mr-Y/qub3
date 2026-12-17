'use strict';

// ============================================================================
// QUB3 Bio-Industry & Consumables Engine
// Server-authoritative Botany (Greenhouse), Nebula Skimming (Gas Scooping),
// Fish Bio-Composting, Cooking (Galley Rations), and Frontline Tactical Consumables.
// ============================================================================

const { RARITY_RANK, RARITY_SCOOP_MULT, RARITY_SCOOP_CD_MULT } = require('./loot.js');

const { createHash } = require('node:crypto');
const garden = require('./garden.js');
const { BIO_SEEDS, NAMES2, SECTORS } = require('../shared.js')(require('three'));
const PLOT_COUNT = garden.PODS;
const SPECIES = Object.values(BIO_SEEDS);
const supplies = Object.fromEntries(SPECIES.flatMap(seed => Object.keys(seed.care).map(k => [k, NAMES2[k]])));
const BIO_GASES = {
  gas_h2o: { id: 'gas_h2o', name: 'H2O', tier: 1, reqLv: 1, xp: 10, sectors: ['quarry', 'haven'] },
  gas_nitrogen: { id: 'gas_nitrogen', name: 'Nitrogen', tier: 1, reqLv: 1, xp: 10, sectors: ['quarry', 'haven'] },
  gas_ion: {
    id: 'gas_ion',
    name: 'Ion Vapor',
    tier: 1,
    reqLv: 1,
    xp: 10,
    sectors: ['quarry', 'haven'],
  },
  gas_velvet: {
    id: 'gas_velvet',
    name: 'Velvet Mist',
    tier: 2,
    reqLv: 8,
    xp: 20,
    sectors: ['abyss'],
  },
  gas_amber: {
    id: 'gas_amber',
    name: 'Amber Plasma',
    tier: 3,
    reqLv: 18,
    xp: 36,
    sectors: ['drift'],
  },
  gas_slag: {
    id: 'gas_slag',
    name: 'Solar Gas',
    tier: 4,
    reqLv: 28,
    xp: 62,
    sectors: ['foundry'],
  },
  gas_aether: {
    id: 'gas_aether',
    name: 'Aether Fume',
    tier: 5,
    reqLv: 40,
    xp: 105,
    sectors: ['reach'],
  },
  gas_void: {
    id: 'gas_void',
    name: 'Void Condensate',
    tier: 6,
    reqLv: 50,
    xp: 165,
    sectors: ['rim', 'crucible'],
  },
};

const SECTOR_GAS = {
  quarry: 'gas_ion',
  haven: 'gas_ion',
  abyss: 'gas_velvet',
  drift: 'gas_amber',
  foundry: 'gas_slag',
  reach: 'gas_aether',
  rim: 'gas_void',
  crucible: 'gas_void',
};

// Starter cloud interface shared with the scooping project. Only server field IDs select a material.
const STARTER_CLOUDS = {
  quarry: { gas_h2o: [1, 5, 7, 9], gas_nitrogen: [2, 3, 10, 14] },
  haven: { gas_h2o: [1, 5, 9, 13], gas_nitrogen: [2, 6, 10, 14] },
};
function gasForCloud(sector, cloudId) {
  if (!Object.hasOwn(SECTOR_GAS, sector)) return null;
  const mix = STARTER_CLOUDS[sector];
  if (mix?.gas_h2o.includes(cloudId)) return BIO_GASES.gas_h2o;
  if (mix?.gas_nitrogen.includes(cloudId)) return BIO_GASES.gas_nitrogen;
  return BIO_GASES[SECTOR_GAS[sector]];
}

// Percentages, not probabilities. One eligible event (not one item) gets one roll.
const BASE_ODDS = { wreck: 42, core: 30, fish: 0.5, scoop: 0.1 };
const pools = Object.fromEntries(
  Object.keys(SECTOR_GAS).map(sector => {
    const seeds = SPECIES.filter(seed => seed.sectors.includes(sector));
    return [sector, { seeds, total: seeds.reduce((sum, seed) => sum + seed.weight, 0) }];
  }),
);
function benefits(lv) {
  const steps = Math.floor(lv / 10);
  return {
    speedPct: 4 * steps,
    savePct: 6 * steps,
    yieldPct: 5 * steps,
    findPct: 10 * steps,
    next: steps >= 6 ? 'All milestones reached' : `Lv ${(steps + 1) * 10}: −4% time, −6% inputs, +5% yield, +10% finds`,
  };
}
function odds(lv, source) {
  return (BASE_ODDS[source] * (100 + benefits(lv).findPct)) / 100;
}
function drawSeed(sector, source, lv, random = Math.random) {
  if (!Object.hasOwn(pools, sector) || !Object.hasOwn(BASE_ODDS, source) || random() >= odds(lv, source) / 100)
    return null;
  const { seeds, total } = pools[sector];
  let n = random() * total;
  for (const seed of seeds) if ((n -= seed.weight) < 0) return seed.id;
  return null;
}
// Call only after successful gameplay and a real hold-capacity check.
function findSeed(p, S, sector, source, random) {
  const id = drawSeed(sector, source, S.levelOf(p.skills.botany || 0), random);
  if (id) {
    p.cargo[id] = (p.cargo[id] || 0) + 1;
    ensureBio(p).found[id] = true;
  }
  return id;
}

const BIO_RECIPES = {
  // ── 30–45 Minute Cooked Pilot Rations (PvE + Black Rim + Warfront; disabled in Ranked Arena) ──
  food_solara_skewer: {
    id: 'food_solara_skewer',
    name: 'Solara Fish Skewer',
    kind: 'buff',
    reqLv: 1,
    xp: 115,
    yieldQty: 2,
    cost: { crop_glowkelp: 2, bio_compost: 1 },
    anyFish: 1,
    buff: { stat: 'dmg', mult: 1.08, durSec: 1800, label: '+8% Weapon Damage' },
    blurb: '+8% damage against NPCs and in Warfront. 30 min.',
  },
  food_miners_feast: {
    id: 'food_miners_feast',
    name: "Prospector's Chowder",
    kind: 'buff',
    reqLv: 1,
    xp: 140,
    yieldQty: 2,
    cost: { crop_glowkelp: 2, gas_ion: 2 },
    anyFish: 1,
    buff: { stat: 'gather', mult: 1.25, durSec: 1800, label: '+25% mining factor · 25% extra skim roll' },
    blurb: '+25% mining factor; 25% chance of +1 per successful skim. 30 min.',
  },
  food_pepper_seared: {
    id: 'food_pepper_seared',
    name: 'Starpepper Seared Fillet',
    kind: 'buff',
    reqLv: 8,
    xp: 375,
    yieldQty: 2,
    cost: { crop_starpepper: 2, gas_velvet: 2 },
    anyFish: 1,
    buff: { stat: 'rof', mult: 1.1, durSec: 1800, label: '+10% Fire Rate & Heat Vent' },
    blurb: '+10% attack speed & faster heat vent for 30 min.',
  },
  food_cryo_broth: {
    id: 'food_cryo_broth',
    name: 'Cryomoss Bastion Broth',
    kind: 'buff',
    reqLv: 18,
    xp: 680,
    yieldQty: 2,
    cost: { crop_cryomoss: 2, gas_amber: 2 },
    anyFish: 2,
    buff: { stat: 'def', mult: 1.12, durSec: 1800, label: '+12% Max Hull & Shield' },
    blurb: '+12% hull & shield capacity for 30 min.',
  },
  food_solar_elixir: {
    id: 'food_solar_elixir',
    name: 'Solbloom Velocity Elixir',
    kind: 'buff',
    reqLv: 28,
    xp: 1030,
    yieldQty: 2,
    cost: { crop_solbloom: 2, gas_slag: 2 },
    anyFish: 1,
    buff: { stat: 'agi', mult: 1.1, durSec: 1800, label: '+10% Speed & Boost Regen' },
    blurb: '+10% speed & boost recovery for 30 min.',
  },
  food_orchid_tea: {
    id: 'food_orchid_tea',
    name: 'Nebula Orchid Infusion',
    kind: 'buff',
    reqLv: 38,
    xp: 1650,
    yieldQty: 2,
    cost: { crop_nebula_orchid: 2, gas_aether: 2 },
    anyFish: 1,
    buff: { stat: 'heal', mult: 1.18, durSec: 1800, label: '+18% Med-Beam & Shield Regen' },
    blurb: '+18% healing beam power & shield regen for 30 min.',
  },
  food_void_banquet: {
    id: 'food_void_banquet',
    name: 'Apex Void Banquet',
    kind: 'buff',
    reqLv: 50,
    xp: 3650,
    yieldQty: 2,
    cost: { crop_voidspore: 2, gas_void: 3, crop_nebula_orchid: 1 },
    anyFish: 2,
    buff: { stat: 'all', mult: 1.1, durSec: 2700, label: '+10% combat pack' },
    blurb: '+10% damage, fire rate, hull/shield, speed & healing for 45 min.',
  },

  // ── Frontline PvP & PvE Quick-Use Tactical Consumables (Hotkeys [7]-[0]) ──
  cons_hull_patch: {
    id: 'cons_hull_patch',
    name: 'Nanite Hull Patch',
    kind: 'tactical',
    slot: 0,
    hotkey: '7',
    cdSec: 30,
    reqLv: 1,
    xp: 85,
    yieldQty: 3,
    cost: { bio_compost: 2, crop_glowkelp: 1 },
    anyFish: 0,
    blurb: 'Restores 25% max hull instantly (30s CD · PvE & Open PvP).',
  },
  cons_shield_cell: {
    id: 'cons_shield_cell',
    name: 'Capacitor Shield Cell',
    kind: 'tactical',
    slot: 1,
    hotkey: '8',
    cdSec: 25,
    reqLv: 5,
    xp: 105,
    yieldQty: 3,
    cost: { gas_ion: 2, crop_glowkelp: 1 },
    anyFish: 0,
    blurb: 'Restores 35% max shield instantly (25s CD · PvE & Open PvP).',
  },
  cons_thermal_purge: {
    id: 'cons_thermal_purge',
    name: 'Thermal Purge Cell',
    kind: 'tactical',
    slot: 2,
    hotkey: '9',
    cdSec: 20,
    reqLv: 12,
    xp: 205,
    yieldQty: 3,
    cost: { crop_starpepper: 1, gas_velvet: 2 },
    anyFish: 0,
    blurb: 'Vent heat; 2.6× cooling for 5s (20s cooldown).',
  },
  cons_overdrive_cell: {
    id: 'cons_overdrive_cell',
    name: 'Overdrive Surge Cell',
    kind: 'tactical',
    slot: 3,
    hotkey: '0',
    cdSec: 30,
    reqLv: 20,
    xp: 345,
    yieldQty: 3,
    cost: { crop_cryomoss: 1, gas_amber: 2 },
    anyFish: 0,
    blurb: 'Instant full boost energy + 25% speed surge for 6s (30s CD).',
  },
};

// A route is a manufacturing choice, not a new inventory ID. It always yields the existing
// tradeable item. Never substitute a valuable crop just because the preferred one ran out.
const GALLEY_VARIANTS = {};
function route(key, output, reqLv, cost, anyFish, yieldQty, xp) {
  const base = BIO_RECIPES[output];
  GALLEY_VARIANTS[key] = { ...base, reqLv, cost, anyFish, yieldQty, xp };
}
// Before a first seed: a catch and one water sample make a single ration, not a free crop.
route('dock_stock', 'food_miners_feast', 1, { gas_h2o: 1 }, 3, 1, 40);
// Botanical alternatives: hydrating infusions need no fish, fillets do. The higher value
// harvests make expedition packs; the ordinary ration is still the same strength.
function harvestRoutes(output, crops, extras, fish, servings, firstLevel = 1) {
  for (const name of crops) {
    const seed = BIO_SEEDS['seed_' + name];
    const level = Math.max(firstLevel, seed.reqLv);
    route(
      'harvest_' + name,
      output,
      level,
      { [seed.crop]: 1, ...extras },
      fish,
      servings,
      5 * Math.round((40 + seed.price * 0.7) / 5),
    );
  }
}
harvestRoutes('food_solara_skewer', ['tinwhistle', 'sunsail'], {}, 2, 2);
harvestRoutes('food_miners_feast', ['dewglass_reed', 'pocket_mint', 'breadcap'], { gas_h2o: 1 }, 0, 2);
harvestRoutes('food_pepper_seared', ['kitevine', 'velvet_ear'], { gas_velvet: 1 }, 1, 2, 8);
harvestRoutes('cons_thermal_purge', ['bellows_fern', 'docklight', 'boltwort'], { gas_nitrogen: 2 }, 0, 3, 12);
harvestRoutes('food_cryo_broth', ['geode_rose', 'lullaby_cane'], { gas_amber: 1 }, 2, 3, 18);
harvestRoutes('cons_overdrive_cell', ['copperwake', 'signal_palm', 'sunspool'], { gas_amber: 1 }, 0, 4, 20);
harvestRoutes('food_solar_elixir', ['blackbox_fig', 'rivetcap', 'comet_rush'], { gas_slag: 2 }, 0, 3, 28);
harvestRoutes('food_cryo_broth', ['lantern_lace', 'wakeveil', 'keelbone'], { gas_h2o: 2 }, 2, 4);
harvestRoutes('food_pepper_seared', ['furnace_morel', 'siren_wheel'], { gas_slag: 1 }, 2, 4);
harvestRoutes('food_orchid_tea', ['pulsewood', 'lost_choir', 'afterimage'], { gas_aether: 2 }, 0, 4);
harvestRoutes(
  'food_void_banquet',
  ['cinder_crown', 'redshift_briar', 'stillpoint', 'last_beacon'],
  { gas_void: 2, crop_nebula_orchid: 1 },
  2,
  2,
  50,
);
const GALLEY = { ...BIO_RECIPES, ...GALLEY_VARIANTS };
const GALLEY_BOOK = Object.entries(GALLEY).map(([key, r]) => {
  const crop = SPECIES.find(s => r.cost[s.crop]);
  return {
    key,
    id: r.id,
    name: r.name,
    kind: r.kind,
    reqLv: r.reqLv,
    xp: r.xp,
    yieldQty: r.yieldQty,
    cost: r.cost,
    fish: r.anyFish,
    blurb: r.blurb,
    route: key === 'dock_stock' ? 'Dock stock' : key === r.id ? 'Original' : NAMES2[crop.crop],
    cropValue: SPECIES.reduce((n, s) => n + (r.cost[s.crop] || 0) * s.price, 0),
  };
});

// Share source hints between both Galley screens. A unit in the hold is not a vault input.
const GALLEY_INPUTS = {};
for (const r of GALLEY_BOOK)
  for (const k of Object.keys(r.cost)) {
    const seed = SPECIES.find(s => s.crop === k);
    const gas = BIO_GASES[k];
    const source = seed
      ? `Greenhouse • Botany ${seed.reqLv} • ${seed.zone}`
      : gas
        ? 'Skim • ' + gas.sectors.map(id => SECTORS[id].name).join(' / ')
        : 'Compost common or uncommon fish at the Hub';
    GALLEY_INPUTS[k] = { name: NAMES2[k], source };
  }

const TACTICAL_ORDER = ['cons_hull_patch', 'cons_shield_cell', 'cons_thermal_purge', 'cons_overdrive_cell'];

const ALL_BIO_ITEMS = [
  ...Object.keys(BIO_SEEDS),
  ...Object.values(BIO_SEEDS).map(s => s.crop),
  'bio_compost',
  ...Object.keys(BIO_GASES),
  ...Object.keys(BIO_RECIPES),
  ...Object.keys(supplies).filter(k => !BIO_GASES[k]),
];

function ensureBio(p) {
  if (!p.bio || typeof p.bio !== 'object') p.bio = {};
  const bio = p.bio;
  garden.ensure(bio);
  bio.cds ||= {};
  bio.found ||= {};
  bio.revision ||= 0;
  // No onboarding gifts. Import collection history only from actual items or occupied plots.
  for (const pl of bio.plots) if (pl && Object.hasOwn(BIO_SEEDS, pl.seedId)) bio.found[pl.seedId] = true;
  for (const { id, crop } of SPECIES) {
    if (p.vault?.[id] || p.cargo?.[id] || p.vault?.[crop] || p.cargo?.[crop]) bio.found[id] = true;
  }
  return bio;
}

// Stat reads are pure: only clear an expired persisted buff on a marked save path.
function getActiveBuff(p, nowMs = Date.now()) {
  const b = p?.bio?.buff;
  return Number.isSafeInteger(b?.expiresAt) && b.expiresAt > nowMs ? b : null;
}
function expireRation(p, nowMs, mark) {
  if (!p?.bio?.buff || getActiveBuff(p, nowMs)) return false;
  p.bio.buff = null;
  mark?.();
  return true;
}
function canUseRations(match) {
  return !!match?.sector && !match.tut && match.sector !== 'gravlab' && !match.cfg?.gravityLab;
}
function buffMultiplier(p, stat, suppressed = false) {
  if (suppressed) return 1;
  const b = getActiveBuff(p);
  if (!b) return 1;
  if (b.stat === 'all' && ['dmg', 'rof', 'def', 'agi', 'heal'].includes(stat)) return b.mult;
  return b.stat === stat ? b.mult : 1;
}

// Select only expendable catches, cheapest first. Ties are stable in the authored order.
function pantry(p, S) {
  return S.FISH_KEYS.filter(k => ['common', 'uncommon'].includes(S.FISH[k].r) && p.vault?.[k] > 0).sort(
    (a, b) => S.fishPrice(a) - S.fishPrice(b),
  );
}
function galleyStockId(p, S) {
  const keys = [...Object.keys(GALLEY_INPUTS), ...pantry(p, S)];
  return createHash('sha256')
    .update(JSON.stringify(keys.map(k => [k, p.vault?.[k] || 0])))
    .digest('hex')
    .slice(0, 24);
}
function planGalley(p, S, m) {
  const delta = {},
    compost = m.action === 'compostFish';
  const batches = m.qty;
  if (compost && typeof m.bulk !== 'boolean') return { error: 'Choose single or bulk compost.' };
  if (!compost && (!Number.isSafeInteger(batches) || batches < 1 || batches > 10))
    return { error: 'Choose 1–10 whole batches.' };
  const rec =
    !compost && typeof m.recipeId === 'string' && Object.hasOwn(GALLEY, m.recipeId) ? GALLEY[m.recipeId] : null;
  if (!compost && !rec) return { error: 'Unknown recipe.' };
  const skill = compost ? 'botany' : 'cooking';
  if (rec && S.levelOf(p.skills?.cooking || 0) < rec.reqLv) return { error: `Requires Cooking Lv ${rec.reqLv}.` };
  if (rec) for (const [k, n] of Object.entries(rec.cost)) delta[k] = -n * batches;
  let needed = compost ? (m.bulk ? Infinity : 1) : rec.anyFish * batches;
  let converted = 0,
    servings = 0;
  for (const k of pantry(p, S)) {
    if (!needed) break;
    const n = Math.min(needed, p.vault[k]);
    delta[k] = -n;
    converted += n;
    needed -= n;
    if (compost) servings += n * (S.FISH[k].r === 'uncommon' ? 2 : 1);
  }
  if (compost && !converted) return { error: 'No common or uncommon fish in the vault.' };
  if (!compost && needed) return { error: `Missing ${needed} common or uncommon fish in the vault.` };
  if (rec) servings = rec.yieldQty * batches;
  const xp = compost ? converted * 6 : rec.xp * batches;
  delta[compost ? 'bio_compost' : rec.id] = servings;
  for (const [k, n] of Object.entries(delta)) {
    const start = p.vault[k] ?? 0;
    if (!Number.isSafeInteger(n) || !Number.isSafeInteger(start) || start < 0 || !Number.isSafeInteger(start + n))
      return { error: 'Check vault limits.' };
    if (start + n < 0) return { error: `Need ${-n} × ${S.NAMES2[k] || k} in vault (have ${start}).` };
  }
  if (!Number.isSafeInteger((p.skills[skill] || 0) + xp)) return { error: 'Check skill limits.' };
  const note = compost
    ? `Composted ${converted} fish → +${servings} Bio-Compost (+${xp} Botany XP).`
    : `Cooked ${servings} × ${rec.name} (+${xp} Cooking XP).`;
  return { delta, skill, xp, note };
}

function resolveScoopRarity(p, toolId) {
  let best = (p?.toolRarities && p.toolRarities[toolId]) || 'common';
  const eqUtil = p?.gear?.equipped?.utility;
  if (eqUtil && (eqUtil.craftId === toolId || eqUtil.craftedFrom === toolId || eqUtil.toolFamily === 'scoop')) {
    if ((RARITY_RANK[eqUtil.rarity] ?? 0) > (RARITY_RANK[best] ?? 0)) {
      best = eqUtil.rarity;
    }
  }
  return RARITY_SCOOP_MULT[best] ? best : 'common';
}

function buildScoopSummary(p, S) {
  const toolId = p?.fit?.tool || null;
  const toolDef = toolId ? S?.CRAFT?.[toolId] : null;
  const scoopFx = toolDef?.fam === 'scoop' ? toolDef.fx?.scoop : null;
  if (!scoopFx) return null;
  const rarity = resolveScoopRarity(p, toolId);
  const rarMult = RARITY_SCOOP_MULT[rarity] || 1.0;
  const cdMult = RARITY_SCOOP_CD_MULT[rarity] || 1.0;
  return {
    id: toolId,
    name: toolDef.name || toolId,
    tier: toolDef.tier || scoopFx.t || 1,
    rarity,
    cdMs: Math.max(380, Math.round((scoopFx.cd || 1050) * cdMult)),
    bonusPct: Math.round(((scoopFx.bonus || 0) + (rarMult - 1)) * 100),
    seedPct: odds(S.levelOf(p.skills?.botany || 0), 'scoop'),
  };
}

function buildBioSnapshot(p, S, nowMs = Date.now(), options = {}) {
  const bio = ensureBio(p);
  if (garden.advance(bio, nowMs)) options.save?.();
  expireRation(p, nowMs, options.save);
  const buff = getActiveBuff(p, nowMs);
  const plots = garden.plots(bio, nowMs, S);
  const lv = S.levelOf(p.skills?.botany || 0);
  const skill = benefits(lv);
  const cds = {};
  for (const id of TACTICAL_ORDER) {
    const until = bio.cds[id] || 0;
    cds[id] = Math.max(0, Math.ceil((until - nowMs) / 1000));
  }
  const stock = {},
    vaultStock = {},
    holdStock = {};
  for (const k of ALL_BIO_ITEMS) {
    vaultStock[k] = p.vault?.[k] || 0;
    holdStock[k] = p.cargo?.[k] || 0;
    stock[k] = vaultStock[k] + holdStock[k];
  }
  const hull = p.lo?.hull;
  return {
    t: 'bio_state',
    now: nowMs,
    plots,
    revision: bio.revision,
    greenhouseDocked: !!options.docked,
    reservoir: garden.reservoir(bio),
    benefits: skill,
    odds: Object.fromEntries(Object.keys(BASE_ODDS).map(k => [k, odds(lv, k)])),
    supplies,
    vaultStock,
    holdStock,
    used: (S.VAULT_KEYS || []).reduce((n, k) => n + (p.cargo?.[k] || 0), 0),
    cap: hull ? S.cargoCap(hull, p.skills?.hauling || 0, p.fit, p.mounts?.[hull]) : 0,
    ...(options.catalog !== false
      ? {
          species: SPECIES.map(seed => ({
            ...seed,
            found: !!bio.found[seed.id],
            cost: garden.cost(seed, skill),
            durationSec: garden.durationSec(seed, skill),
          })),
        }
      : {}),
    buff: buff
      ? {
          id: buff.id,
          name: buff.name,
          stat: buff.stat,
          mult: buff.mult,
          label: buff.label,
          remSec: Math.max(0, Math.ceil((buff.expiresAt - nowMs) / 1000)),
        }
      : null,
    cds,
    stock,
    fishTotal: pantry(p, S).reduce((n, k) => n + p.vault[k], 0),
    ...(options.catalog !== false ? { galley: GALLEY_BOOK, ingredients: GALLEY_INPUTS } : {}),
    stockId: galleyStockId(p, S),
    pantry: pantry(p, S).map(k => ({ id: k, n: p.vault[k], price: S.fishPrice(k) })),
    scoop: buildScoopSummary(p, S),
    skills: {
      botany: S.levelOf(p.skills?.botany || 0),
      botanyXp: p.skills?.botany || 0,
      skimming: S.levelOf(p.skills?.skimming || 0),
      skimmingXp: p.skills?.skimming || 0,
      cooking: S.levelOf(p.skills?.cooking || 0),
      cookingXp: p.skills?.cooking || 0,
      fishing: S.levelOf(p.skills?.fishing || 0),
    },
  };
}

function handleBioAction(c, m, ctx) {
  const { S, send, save, cgMsg, cargoUsed, dockedAtHub } = ctx;
  const p = c.prof;
  if (!p) return;
  const bio = ensureBio(p);
  const now = ctx.now ?? Date.now();
  const savePilot = () => save(c.tok);
  if (garden.advance(bio, now)) savePilot();
  const action = String(m.action || '');
  const reply = (note, ok = true, extra = null) => {
    const snap = buildBioSnapshot(p, S, now, {
      docked: ctx.dockedInGarden?.(c),
      catalog: action !== 'skim',
      save: savePilot,
    });
    snap.consoleMid = c.match?.id;
    if (note) snap.note = note;
    snap.ok = ok;
    if (extra) Object.assign(snap, extra);
    send(c, snap);
    if (ok && action !== 'snapshot') {
      if (c.match?.cargo && c.ship) c.match.cargo(c.ship);
      else send(c, cgMsg(p));
    }
  };

  if (action === 'snapshot') {
    return reply(null, true);
  }

  const sale = action === 'sellCrop';
  const tend = [
    'plant',
    'plantAll',
    'harvest',
    'harvestAll',
    'fertilize',
    'fertilizeAll',
    'refill',
    'leaveGreenhouse',
  ].includes(action);
  if (sale || tend) {
    if (sale ? !dockedAtHub(c) : !ctx.dockedInGarden?.(c))
      return reply(
        sale
          ? 'Dock on a Hub disc to sell crops from the vault.'
          : 'Enter the Hub Greenhouse and dock to use the console.',
        false,
      );
    // Leaving changes no stock. A crop can ripen between the last snapshot and
    // an undock press, so only match identity matters for this escape action.
    if (m.mid !== c.match.id || (action !== 'leaveGreenhouse' && m.revision !== bio.revision))
      return reply('That console view is out of date. Review the refreshed stock before retrying.', false);
    if (action === 'leaveGreenhouse') return c.match.jump(c.ship, 'hub');
    if (sale) {
      const n = m.qty,
        seed = SPECIES.find(seed => seed.crop === m.itemId);
      if (!seed || !Number.isSafeInteger(n) || n < 1 || n > (p.vault[seed.crop] || 0))
        return reply('Select a crop and an available whole quantity in the vault.', false);
      const cr = seed.price * n;
      if (!Number.isSafeInteger(cr + p.credits)) return reply('Sale exceeds credit limits.', false);
      p.vault[seed.crop] -= n;
      p.credits += cr;
      bio.revision++;
      ctx.ledger?.(c.tok, 'sell', { cr, vault: { [seed.crop]: -n } });
      savePilot();
      return reply(`Sold ${n} × ${seed.cropName} at ${seed.price} cr each · +${cr} cr.`);
    }
    const hull = c.ship.lo.hull;
    const free = S.cargoCap(hull, p.skills.hauling || 0, p.fit, c.ship.mount) - cargoUsed(p);
    const result = garden.act(p, m, {
      S,
      now,
      free,
      benefits: benefits(S.levelOf(p.skills.botany || 0)),
      random: ctx.random,
    });
    if (result.changed) {
      bio.revision++;
      savePilot(); // persists an unclaimed roll even when nothing fits
    }
    return reply(result.note, result.ok);
  }

  // Bio revision is shared with the pods and direct buyer. Reject a stale fish selection
  // after an unrelated sale or escrow change even if the remaining count would suffice.
  if (['cook', 'compostFish', 'eatBuff'].includes(action)) {
    if (!c.match || m.mid !== c.match.id || m.revision !== bio.revision)
      return reply('Review the refreshed Galley before retrying.', false);
    if (action !== 'eatBuff') {
      if (!dockedAtHub(c)) return reply('Dock at the Hub to use the Galley.', false);
      if (m.stockId !== galleyStockId(p, S)) return reply('Vault changed. Check ingredients and try again.', false);
    }
  }
  if (action === 'cook' || action === 'compostFish') {
    const plan = planGalley(p, S, m);
    if (plan.error) return reply(plan.error, false);
    for (const [key, change] of Object.entries(plan.delta)) p.vault[key] = (p.vault[key] || 0) + change;
    p.skills[plan.skill] = (p.skills[plan.skill] || 0) + plan.xp;
    bio.revision++;
    ctx.ledger?.(c.tok, action, { vault: plan.delta });
    savePilot();
    return reply(plan.note);
  }

  // ── 7. Eat Cooked Ration (Timed Stat Buff — Works Docked or In Flight!) ──
  if (action === 'eatBuff') {
    const rec =
      typeof m.recipeId === 'string' && Object.hasOwn(BIO_RECIPES, m.recipeId) ? BIO_RECIPES[m.recipeId] : null;
    if (!rec || rec.kind !== 'buff') return reply('Unknown pilot ration.', false);
    if (!canUseRations(c.match) || !c.ship?.alive)
      return reply('Rations require a live sector pilot outside the range.', false);
    if (getActiveBuff(p, now)?.id === rec.id)
      return reply('This ration is already active. Time does not stack.', false);
    const inCargo = (p.cargo?.[rec.id] || 0) > 0;
    const inVault = (p.vault?.[rec.id] || 0) > 0;
    if (!inCargo && !inVault)
      return reply(`No ${rec.name} in cargo or vault. Cook or buy some on the Exchange!`, false);
    if (inCargo) p.cargo[rec.id] -= 1;
    else p.vault[rec.id] -= 1;
    bio.revision++;
    bio.buff = {
      id: rec.id,
      name: rec.name,
      stat: rec.buff.stat,
      mult: rec.buff.mult,
      label: rec.buff.label,
      expiresAt: now + rec.buff.durSec * 1000,
    };
    ctx.refreshRation?.();
    savePilot();
    return reply(`Active Ration: ${rec.name} (${rec.buff.label} · ${Math.round(rec.buff.durSec / 60)}m).`, true);
  }

  // ── 8. Fire Quick-Use Tactical Consumable (Hotkeys [7]-[0]) ──
  if (action === 'useConsumable') {
    const rec = typeof m.itemId === 'string' && Object.hasOwn(BIO_RECIPES, m.itemId) ? BIO_RECIPES[m.itemId] : null;
    if (!rec || rec.kind !== 'tactical') return reply('Unknown tactical consumable.', false);
    const M = c.match;
    const s = c.ship;
    if (!M || !s || !s.alive) return reply('Must be alive in flight to deploy consumables.', false);
    if (!canUseRations(M)) {
      return reply('Tactical cells require open sector flight outside the range.', false);
    }
    if (M.sector === 'hub' || M.cfg?.privateGarden)
      return reply('Tactical consumables cannot be deployed in the Hub safe zone.', false);
    const cdUntil = bio.cds[rec.id] || 0;
    if (now < cdUntil) {
      return reply(`${rec.name} recharging (${Math.ceil((cdUntil - now) / 1000)}s).`, false);
    }
    const inCargo = (p.cargo?.[rec.id] || 0) > 0;
    const inVault = (p.vault?.[rec.id] || 0) > 0;
    if (!inCargo && !inVault) return reply(`Out of ${rec.name} — cook more in the Galley or buy on Exchange!`, false);
    if (inCargo) p.cargo[rec.id] -= 1;
    else p.vault[rec.id] -= 1;
    bio.cds[rec.id] = now + rec.cdSec * 1000;

    let msgText = rec.name + ' deployed!';
    if (rec.id === 'cons_hull_patch') {
      const maxHp = s.st?.hp || 100;
      const heal = Math.round(maxHp * 0.25);
      s.hp = Math.min(maxHp, s.hp + heal);
      msgText = `Nanite Hull Patch: +${heal} Hull!`;
    } else if (rec.id === 'cons_shield_cell') {
      const maxSh = s.st?.sh || 100;
      const recov = Math.round(maxSh * 0.35);
      s.sh = Math.min(maxSh, s.sh + recov);
      msgText = `Capacitor Shield Cell: +${recov} Shield!`;
    } else if (rec.id === 'cons_thermal_purge') {
      s.heat = 0;
      s.heat2 = 0;
      s.oh = false;
      s.oh2 = false;
      s.over = 0;
      s.coolUntil = (M.t || 0) + 5.0;
      msgText = 'Thermal Purge: Weapon heat vented (5s cool fire)!';
    } else if (rec.id === 'cons_overdrive_cell') {
      s.boostE = 1;
      s.overdriveUntil = (M.t || 0) + 6.0;
      msgText = 'Overdrive Surge: Full boost + 25% speed (6s)!';
    }
    savePilot();
    return reply(msgText, true);
  }

  // ── 9. Nebula Skimming (Active Gas-Cloud Scooping in Flight — Fuel Scoop Tool + [K] or Tool Mode LMB) ──
  if (action === 'skim') {
    const M = c.match;
    const s = c.ship;
    if (!M || !Object.hasOwn(SECTOR_GAS, M.sector) || M.cfg?.gravityLab || M.tut || !s?.alive || s.park) {
      return reply('Fly into a sector gas cloud outside the Hub to skim nebula gas.', false);
    }
    const toolId = p.fit?.tool || null;
    const toolDef = toolId ? S.CRAFT?.[toolId] : null;
    const scoopFx = toolDef?.fam === 'scoop' ? toolDef.fx?.scoop : null;
    if (!scoopFx) {
      if (s._lastNoScoopNoteAt && now - s._lastNoScoopNoteAt < 1500) return;
      s._lastNoScoopNoteAt = now;
      return reply('Equip a Fuel Scoop (Mk I–V) in your Tool slot at the Hub Workshop to skim nebula gas.', false);
    }
    const cloud = S.gasAt(M.clouds || [], s.pos);
    if (!cloud) {
      return reply('Move inside a glowing gas cloud to engage your Fuel Scoop.', false);
    }
    const rarity = resolveScoopRarity(p, toolId);
    const rarMult = RARITY_SCOOP_MULT[rarity] || 1.0;
    const cdMult = RARITY_SCOOP_CD_MULT[rarity] || 1.0;
    const minCdMs = Math.max(380, Math.round((scoopFx.cd || 1050) * cdMult));
    if (s._lastSkimAt && now - s._lastSkimAt < minCdMs - 40) {
      return; // rate-limited silently while holding [K] or LMB
    }
    s._lastSkimAt = now;
    const gas = gasForCloud(M.sector, cloud.id);
    const gasId = gas.id;
    const skimLv = S.levelOf(p.skills?.skimming || 0);
    // Allow skimming any cloud, but scale yield if under-leveled; tier, rarity, & Skimming skill grant bonus canisters!
    const hull = s.lo?.hull || p.lo.hull;
    const cap = S.cargoCap(hull, p.skills?.hauling || 0, p.fit, s.mount || p.mounts?.[hull]);
    const used = cargoUsed(p);
    if (used >= cap) {
      return reply('Cargo hold full! Return to the Hub ring to unload.', false);
    }
    let qty = skimLv >= gas.reqLv ? 1 : Math.random() < 0.65 ? 1 : 0;
    if (qty > 0 && skimLv >= gas.reqLv + 15 && Math.random() < 0.35) qty += 1;
    // Apply Fuel Scoop tier + rolled rarity bonus canister chance
    const scoopBonus = (scoopFx.bonus || 0) + (rarMult - 1);
    if (qty > 0 && scoopBonus > 0) {
      const whole = Math.floor(scoopBonus);
      const frac = scoopBonus - whole;
      qty += whole + (Math.random() < frac ? 1 : 0);
    }
    // Apply Prospector's Chowder gathering buff
    const gatherMult = buffMultiplier(p, 'gather', false);
    if (qty > 0 && gatherMult > 1 && Math.random() < gatherMult - 1) qty += 1;
    qty = Math.min(qty, cap - used);
    if (qty <= 0) {
      return reply(`Skimming ${gas.name} (recommended Skimming Lv ${gas.reqLv}) — keep holding!`, false);
    }
    p.cargo[gasId] = (p.cargo[gasId] || 0) + qty;
    p.skills.skimming = (p.skills.skimming || 0) + gas.xp * qty;
    const seedId = used + qty < cap ? findSeed(p, S, M.sector, 'scoop', ctx.random) : null;
    const filled = used + qty + (seedId ? 1 : 0);
    const seedMsg = seedId ? ` + Found ${BIO_SEEDS[seedId].name}!` : '';
    savePilot();
    const rarTag = rarity !== 'common' ? ` · ${rarity.toUpperCase()}` : '';
    return reply(
      `Skimmed +${qty} ${gas.name} (+${gas.xp * qty} Skimming XP) [${toolDef.name}${rarTag}]${seedMsg} · Hold ${filled}/${cap}`,
      true,
      {
        skimmed: {
          gasId,
          gasName: gas.name,
          qty,
          seedId,
          used: filled,
          cap,
          cloudId: cloud.id,
          scoopId: toolId,
          scoopName: toolDef.name,
          scoopTier: toolDef.tier || scoopFx.t || 1,
          scoopRarity: rarity,
        },
      },
    );
  }
  return reply('Find seeds in wrecks and asteroid cores. Visit the Hub Greenhouse to grow them.', false);
}

module.exports = {
  benefits,
  odds,
  gasForCloud,
  findSeed,
  drawSeed,
  PLOT_COUNT,
  BIO_SEEDS,
  BIO_GASES,
  SECTOR_GAS,
  BIO_RECIPES,
  GALLEY_VARIANTS,
  GALLEY_BOOK,
  GALLEY_INPUTS,
  planGalley,
  TACTICAL_ORDER,
  ALL_BIO_ITEMS,
  ensureBio,
  getActiveBuff,
  canUseRations,
  expireRation,
  buffMultiplier,
  resolveScoopRarity,
  buildScoopSummary,
  buildBioSnapshot,
  handleBioAction,
};
