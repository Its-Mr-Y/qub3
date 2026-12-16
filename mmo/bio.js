'use strict';

// ============================================================================
// QUB3 v32.0 Bio-Industry & Consumables Engine
// Server-authoritative Botany (Hydroponics Bay), Nebula Skimming (Gas Scooping),
// Fish Bio-Composting, Cooking (Galley Rations), and Frontline Tactical Consumables.
// ============================================================================

const { RARITY_RANK, RARITY_SCOOP_MULT, RARITY_SCOOP_CD_MULT } = require('./loot.js');

const PLOT_COUNT = 6;

const BIO_SEEDS = {
  seed_glowkelp: {
    id: 'seed_glowkelp',
    name: 'Glowkelp Spores',
    crop: 'crop_glowkelp',
    cropName: 'Glowkelp',
    tier: 1,
    reqLv: 1,
    growSec: 90,
    yieldMin: 2,
    yieldMax: 3,
    xp: 24,
    buyPrice: 35,
    zone: 'Haven / Solara Belt',
  },
  seed_starpepper: {
    id: 'seed_starpepper',
    name: 'Starpepper Seeds',
    crop: 'crop_starpepper',
    cropName: 'Starpepper',
    tier: 2,
    reqLv: 5,
    growSec: 180,
    yieldMin: 2,
    yieldMax: 3,
    xp: 48,
    buyPrice: 110,
    zone: 'Solara Belt / Velvet Abyss',
  },
  seed_cryomoss: {
    id: 'seed_cryomoss',
    name: 'Cryomoss Spores',
    crop: 'crop_cryomoss',
    cropName: 'Cryomoss',
    tier: 3,
    reqLv: 15,
    growSec: 300,
    yieldMin: 2,
    yieldMax: 4,
    xp: 90,
    buyPrice: 0,
    zone: 'The Drift',
  },
  seed_solbloom: {
    id: 'seed_solbloom',
    name: 'Solbloom Bulbs',
    crop: 'crop_solbloom',
    cropName: 'Solbloom',
    tier: 4,
    reqLv: 25,
    growSec: 480,
    yieldMin: 2,
    yieldMax: 4,
    xp: 165,
    buyPrice: 0,
    zone: 'The Foundry',
  },
  seed_nebula_orchid: {
    id: 'seed_nebula_orchid',
    name: 'Nebula Orchid Pod',
    crop: 'crop_nebula_orchid',
    cropName: 'Nebula Orchid',
    tier: 5,
    reqLv: 38,
    growSec: 720,
    yieldMin: 2,
    yieldMax: 4,
    xp: 280,
    buyPrice: 0,
    zone: 'Shattered Reach',
  },
  seed_voidspore: {
    id: 'seed_voidspore',
    name: 'Voidspore Nucleus',
    crop: 'crop_voidspore',
    cropName: 'Voidspore',
    tier: 6,
    reqLv: 50,
    growSec: 900,
    yieldMin: 2,
    yieldMax: 4,
    xp: 440,
    buyPrice: 0,
    zone: 'Black Rim',
  },
};

const BIO_GASES = {
  gas_ion: {
    id: 'gas_ion',
    name: 'Ion Vapor',
    tier: 1,
    reqLv: 1,
    xp: 10,
    sectors: ['quarry', 'haven'],
    seedDrop: 'seed_glowkelp',
  },
  gas_velvet: {
    id: 'gas_velvet',
    name: 'Velvet Mist',
    tier: 2,
    reqLv: 8,
    xp: 20,
    sectors: ['abyss'],
    seedDrop: 'seed_starpepper',
  },
  gas_amber: {
    id: 'gas_amber',
    name: 'Amber Plasma',
    tier: 3,
    reqLv: 18,
    xp: 36,
    sectors: ['drift'],
    seedDrop: 'seed_cryomoss',
  },
  gas_slag: {
    id: 'gas_slag',
    name: 'Solar Gas',
    tier: 4,
    reqLv: 28,
    xp: 62,
    sectors: ['foundry'],
    seedDrop: 'seed_solbloom',
  },
  gas_aether: {
    id: 'gas_aether',
    name: 'Aether Fume',
    tier: 5,
    reqLv: 40,
    xp: 105,
    sectors: ['reach'],
    seedDrop: 'seed_nebula_orchid',
  },
  gas_void: {
    id: 'gas_void',
    name: 'Void Condensate',
    tier: 6,
    reqLv: 50,
    xp: 165,
    sectors: ['rim', 'crucible'],
    seedDrop: 'seed_voidspore',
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

const BIO_RECIPES = {
  // ── 30–45 Minute Cooked Pilot Rations (PvE + Black Rim + Warfront; disabled in Ranked Arena) ──
  food_solara_skewer: {
    id: 'food_solara_skewer',
    name: 'Solara Fish Skewer',
    kind: 'buff',
    reqLv: 1,
    xp: 28,
    yieldQty: 2,
    cost: { crop_glowkelp: 2, bio_compost: 1 },
    anyFish: 1,
    buff: { stat: 'dmg', mult: 1.08, durSec: 1800, label: '+8% Weapon Damage' },
    blurb: '+8% weapon damage for 30 min (PvE & Open PvP).',
  },
  food_miners_feast: {
    id: 'food_miners_feast',
    name: "Prospector's Chowder",
    kind: 'buff',
    reqLv: 1,
    xp: 30,
    yieldQty: 2,
    cost: { crop_glowkelp: 2, gas_ion: 2 },
    anyFish: 1,
    buff: { stat: 'gather', mult: 1.25, durSec: 1800, label: '+25% Mining & Skimming Yield' },
    blurb: '+25% mining & nebula skimming yield for 30 min.',
  },
  food_pepper_seared: {
    id: 'food_pepper_seared',
    name: 'Starpepper Seared Fillet',
    kind: 'buff',
    reqLv: 8,
    xp: 55,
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
    xp: 95,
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
    xp: 160,
    yieldQty: 2,
    cost: { crop_solbloom: 2, gas_slag: 2 },
    anyFish: 1,
    buff: { stat: 'agi', mult: 1.1, durSec: 1800, label: '+10% Speed & Boost Regen' },
    blurb: '+10% thrust speed & boost recovery for 30 min.',
  },
  food_orchid_tea: {
    id: 'food_orchid_tea',
    name: 'Nebula Orchid Infusion',
    kind: 'buff',
    reqLv: 38,
    xp: 250,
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
    xp: 420,
    yieldQty: 2,
    cost: { crop_voidspore: 2, gas_void: 3, crop_nebula_orchid: 1 },
    anyFish: 2,
    buff: { stat: 'all', mult: 1.1, durSec: 2700, label: '+10% All Combat Stats' },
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
    xp: 26,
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
    xp: 40,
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
    xp: 65,
    yieldQty: 3,
    cost: { crop_starpepper: 1, gas_velvet: 2 },
    anyFish: 0,
    blurb: 'Dumps 100% weapon heat & reduces heat buildup for 5s (20s CD).',
  },
  cons_overdrive_cell: {
    id: 'cons_overdrive_cell',
    name: 'Overdrive Surge Cell',
    kind: 'tactical',
    slot: 3,
    hotkey: '0',
    cdSec: 30,
    reqLv: 20,
    xp: 110,
    yieldQty: 3,
    cost: { crop_cryomoss: 1, gas_amber: 2 },
    anyFish: 0,
    blurb: 'Instant full boost energy + 25% speed surge for 6s (30s CD).',
  },
};

const TACTICAL_ORDER = ['cons_hull_patch', 'cons_shield_cell', 'cons_thermal_purge', 'cons_overdrive_cell'];

const ALL_BIO_ITEMS = [
  ...Object.keys(BIO_SEEDS),
  ...Object.values(BIO_SEEDS).map(s => s.crop),
  'bio_compost',
  ...Object.keys(BIO_GASES),
  ...Object.keys(BIO_RECIPES),
];

function ensureBio(p) {
  if (!p.bio || typeof p.bio !== 'object') p.bio = {};
  if (!Array.isArray(p.bio.plots) || p.bio.plots.length !== PLOT_COUNT) {
    const prev = Array.isArray(p.bio.plots) ? p.bio.plots : [];
    p.bio.plots = Array.from({ length: PLOT_COUNT }, (_, i) => prev[i] || null);
  }
  if (!p.bio.cds || typeof p.bio.cds !== 'object') p.bio.cds = {};
  if (p.bio.buff && (!p.bio.buff.expiresAt || Date.now() >= p.bio.buff.expiresAt)) {
    p.bio.buff = null;
  }
  if (!p.bio.seeded) {
    p.bio.seeded = true;
    p.vault = p.vault || {};
    p.vault.seed_glowkelp = (p.vault.seed_glowkelp || 0) + 3;
    p.vault.bio_compost = (p.vault.bio_compost || 0) + 2;
  }
  return p.bio;
}

function getActiveBuff(p, nowMs = Date.now()) {
  if (!p || !p.bio || !p.bio.buff) return null;
  if (nowMs >= p.bio.buff.expiresAt) {
    p.bio.buff = null;
    return null;
  }
  return p.bio.buff;
}

function buffMultiplier(p, stat, isRankedArena = false) {
  if (isRankedArena) return 1;
  const b = getActiveBuff(p);
  if (!b) return 1;
  if (b.stat === 'all' && ['dmg', 'rof', 'def', 'agi', 'heal'].includes(stat)) return b.mult;
  return b.stat === stat ? b.mult : 1;
}

function countFishInVault(p, S) {
  let total = 0;
  for (const fk of S.FISH_KEYS) total += p.vault?.[fk] || 0;
  return total;
}

const FISH_RARITY_ORD = Object.freeze({ junk: 0, common: 1, uncommon: 2, rare: 3, legendary: 4 });
let _cachedFishKeysByRarity = null;
function fishKeysByRarity(S) {
  if (!_cachedFishKeysByRarity) {
    _cachedFishKeysByRarity = [...S.FISH_KEYS].sort((a, b) => {
      const ra = S.FISH[a]?.r || 'common';
      const rb = S.FISH[b]?.r || 'common';
      return (FISH_RARITY_ORD[ra] ?? 5) - (FISH_RARITY_ORD[rb] ?? 5);
    });
  }
  return _cachedFishKeysByRarity;
}

function consumeAnyFish(p, S, count) {
  // Prefer common/uncommon fish first so rare/legendary trophies are preserved!
  const sorted = fishKeysByRarity(S);
  let need = count;
  const used = [];
  for (const fk of sorted) {
    if (need <= 0) break;
    const have = p.vault?.[fk] || 0;
    if (have <= 0) continue;
    const take = Math.min(have, need);
    p.vault[fk] -= take;
    need -= take;
    used.push({ id: fk, n: take });
  }
  return need === 0 ? used : null;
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
    seedPct: Math.round(Math.min(0.6, (scoopFx.seed || 0.14) * rarMult) * 100),
  };
}

function buildBioSnapshot(p, S, nowMs = Date.now()) {
  const bio = ensureBio(p);
  const buff = getActiveBuff(p, nowMs);
  const plots = bio.plots.map((pl, idx) => {
    if (!pl) return { idx, empty: true };
    const seed = BIO_SEEDS[pl.seedId];
    const totalMs = Math.max(1000, pl.readyAt - pl.plantedAt);
    const remSec = Math.max(0, Math.ceil((pl.readyAt - nowMs) / 1000));
    return {
      idx,
      empty: false,
      seedId: pl.seedId,
      cropId: seed ? seed.crop : pl.seedId,
      name: seed ? seed.cropName : pl.seedId,
      fertilized: !!pl.fertilized,
      ready: remSec <= 0,
      remSec,
      progress: Math.max(0, Math.min(1, (nowMs - pl.plantedAt) / totalMs)),
    };
  });
  const cds = {};
  for (const id of TACTICAL_ORDER) {
    const until = bio.cds[id] || 0;
    cds[id] = Math.max(0, Math.ceil((until - nowMs) / 1000));
  }
  const stock = {};
  for (const k of ALL_BIO_ITEMS) {
    stock[k] = (p.vault?.[k] || 0) + (p.cargo?.[k] || 0);
  }
  return {
    t: 'bio_state',
    now: nowMs,
    plots,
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
    fishTotal: countFishInVault(p, S),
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
  const now = Date.now();
  const action = String(m.action || '');
  const reply = (note, ok = true, extra = null) => {
    const snap = buildBioSnapshot(p, S, now);
    if (note) snap.note = note;
    snap.ok = ok;
    if (extra) Object.assign(snap, extra);
    send(c, snap);
    if (ok && action !== 'snapshot') {
      send(c, cgMsg(p));
    }
  };

  if (action === 'snapshot') {
    return reply(null, true);
  }

  // ── 1. Buy Starter Seeds (Hub Docked) ──
  if (action === 'buySeed') {
    if (!dockedAtHub(c)) return reply('Dock at the Hub to purchase hydroponic seeds.', false);
    const seed = BIO_SEEDS[m.seedId];
    const qty = Math.max(1, Math.min(25, Math.floor(Number(m.qty) || 1)));
    if (!seed || !seed.buyPrice) return reply('Higher-tier seeds are harvested from gas clouds & zone drops.', false);
    const totalCost = seed.buyPrice * qty;
    if ((p.credits || 0) < totalCost) return reply(`Need ${totalCost} cr (have ${p.credits || 0} cr).`, false);
    p.credits -= totalCost;
    p.vault[seed.id] = (p.vault[seed.id] || 0) + qty;
    save();
    return reply(`Bought ${qty} × ${seed.name} for ${totalCost} cr.`, true);
  }

  // ── 2. Plant Single Plot or Plant All Empty Plots ──
  if (action === 'plant' || action === 'plantAll') {
    if (!dockedAtHub(c)) return reply('Dock at the Hub to tend your Hydroponics Bay.', false);
    const seed = BIO_SEEDS[m.seedId];
    if (!seed) return reply('Select a valid seed first.', false);
    const botLv = S.levelOf(p.skills?.botany || 0);
    if (botLv < seed.reqLv) return reply(`Requires Botany Lv ${seed.reqLv} (you are Lv ${botLv}).`, false);
    const indices =
      action === 'plantAll' ? bio.plots.map((pl, i) => (pl ? -1 : i)).filter(i => i >= 0) : [Number(m.idx)];
    let planted = 0;
    for (const idx of indices) {
      if (!Number.isInteger(idx) || idx < 0 || idx >= PLOT_COUNT) continue;
      if (bio.plots[idx]) continue;
      if ((p.vault[seed.id] || 0) <= 0) break;
      p.vault[seed.id] -= 1;
      // Higher Botany level trims grow time up to 25%
      const speedMult = Math.max(0.75, 1 - (botLv - 1) * 0.0042);
      const durMs = Math.round(seed.growSec * 1000 * speedMult);
      bio.plots[idx] = {
        seedId: seed.id,
        plantedAt: now,
        readyAt: now + durMs,
        fertilized: false,
      };
      planted++;
    }
    if (!planted) return reply(`No empty plots or no ${seed.name} in vault.`, false);
    save();
    return reply(`Planted ${planted} × ${seed.name}.`, true);
  }

  // ── 3. Fertilize Plot(s) with Fish Bio-Compost ──
  if (action === 'fertilize' || action === 'fertilizeAll') {
    if (!dockedAtHub(c)) return reply('Dock at the Hub to fertilize plots.', false);
    const indices =
      action === 'fertilizeAll'
        ? bio.plots.map((pl, i) => (pl && !pl.fertilized && pl.readyAt > now ? i : -1)).filter(i => i >= 0)
        : [Number(m.idx)];
    let applied = 0;
    for (const idx of indices) {
      if (!Number.isInteger(idx) || idx < 0 || idx >= PLOT_COUNT) continue;
      const pl = bio.plots[idx];
      if (!pl || pl.fertilized || pl.readyAt <= now) continue;
      if ((p.vault.bio_compost || 0) <= 0) break;
      p.vault.bio_compost -= 1;
      const rem = Math.max(1000, pl.readyAt - now);
      pl.readyAt = now + Math.round(rem * 0.5);
      pl.fertilized = true;
      applied++;
    }
    if (!applied) return reply('Need Bio-Compost (compost fish!) and an unfertilized growing plot.', false);
    save();
    return reply(`Fertilized ${applied} plot${applied === 1 ? '' : 's'} — growth time halved & +1 bonus yield!`, true);
  }

  // ── 4. Harvest Single Plot or Harvest All Mature Plots ──
  if (action === 'harvest' || action === 'harvestAll') {
    if (!dockedAtHub(c)) return reply('Dock at the Hub to harvest your Hydroponics Bay.', false);
    const indices =
      action === 'harvestAll'
        ? bio.plots.map((pl, i) => (pl && pl.readyAt <= now ? i : -1)).filter(i => i >= 0)
        : [Number(m.idx)];
    let harvested = 0;
    let totalXp = 0;
    const gained = {};
    for (const idx of indices) {
      if (!Number.isInteger(idx) || idx < 0 || idx >= PLOT_COUNT) continue;
      const pl = bio.plots[idx];
      if (!pl || pl.readyAt > now) continue;
      const seed = BIO_SEEDS[pl.seedId];
      if (!seed) {
        bio.plots[idx] = null;
        continue;
      }
      const base = seed.yieldMin + Math.floor(Math.random() * (seed.yieldMax - seed.yieldMin + 1));
      const qty = base + (pl.fertilized ? 1 : 0);
      p.vault[seed.crop] = (p.vault[seed.crop] || 0) + qty;
      gained[seed.cropName] = (gained[seed.cropName] || 0) + qty;
      // 60% chance (85% when fertilized) to recover a seed so botany sustains nicely!
      if (Math.random() < (pl.fertilized ? 0.85 : 0.6)) {
        p.vault[seed.id] = (p.vault[seed.id] || 0) + 1;
        gained[seed.name] = (gained[seed.name] || 0) + 1;
      }
      totalXp += seed.xp;
      bio.plots[idx] = null;
      harvested++;
    }
    if (!harvested) return reply('No crops are ready to harvest yet.', false);
    p.skills.botany = (p.skills.botany || 0) + totalXp;
    save();
    const summary = Object.entries(gained)
      .map(([k, v]) => `${v} × ${k}`)
      .join(', ');
    return reply(`Harvested ${summary} (+${totalXp} Botany XP).`, true);
  }

  // ── 5. Compost Fish into Bio-Compost (1-Click Bulk or Single) ──
  if (action === 'compostFish') {
    if (!dockedAtHub(c)) return reply('Dock at the Hub to compost fish.', false);
    const bulk = !!m.bulk;
    const rarYield = { junk: 1, common: 1, uncommon: 2, rare: 4, legendary: 8 };
    let converted = 0;
    let compostGained = 0;
    if (bulk) {
      // Bulk compost all junk, common, and uncommon fish (preserves rare/legendary trophies!)
      for (const fk of S.FISH_KEYS) {
        const meta = S.FISH[fk];
        if (!meta || meta.r === 'rare' || meta.r === 'legendary') continue;
        const have = p.vault[fk] || 0;
        if (have <= 0) continue;
        p.vault[fk] = 0;
        converted += have;
        compostGained += have * (rarYield[meta.r] || 1);
      }
    } else {
      const used = consumeAnyFish(p, S, 1);
      if (used && used.length) {
        converted = 1;
        const meta = S.FISH[used[0].id];
        compostGained = rarYield[meta?.r] || 1;
      }
    }
    if (!converted) return reply('No common/uncommon fish in vault to compost.', false);
    p.vault.bio_compost = (p.vault.bio_compost || 0) + compostGained;
    const xp = converted * 6;
    p.skills.botany = (p.skills.botany || 0) + xp;
    save();
    return reply(`Composted ${converted} fish → +${compostGained} Bio-Compost (+${xp} Botany XP).`, true);
  }

  // ── 6. Cook Ration or Tactical Consumable (Galley) ──
  if (action === 'cook') {
    if (!dockedAtHub(c)) return reply('Dock at the Hub to use the Galley.', false);
    const rec = BIO_RECIPES[m.recipeId];
    const batches = Math.max(1, Math.min(10, Math.floor(Number(m.qty) || 1)));
    if (!rec) return reply('Unknown recipe.', false);
    const cookLv = S.levelOf(p.skills?.cooking || 0);
    if (cookLv < rec.reqLv) return reply(`Requires Cooking Lv ${rec.reqLv} (you are Lv ${cookLv}).`, false);
    for (const [k, needPer] of Object.entries(rec.cost || {})) {
      const need = needPer * batches;
      if ((p.vault[k] || 0) < need) {
        return reply(`Need ${need} × ${S.NAMES2[k] || k} in vault (have ${p.vault[k] || 0}).`, false);
      }
    }
    const fishNeed = (rec.anyFish || 0) * batches;
    if (fishNeed > 0 && countFishInVault(p, S) < fishNeed) {
      return reply(`Need ${fishNeed} fish in vault (have ${countFishInVault(p, S)}).`, false);
    }
    for (const [k, needPer] of Object.entries(rec.cost || {})) {
      p.vault[k] -= needPer * batches;
    }
    if (fishNeed > 0) consumeAnyFish(p, S, fishNeed);
    const outQty = rec.yieldQty * batches;
    p.vault[rec.id] = (p.vault[rec.id] || 0) + outQty;
    const xp = rec.xp * batches;
    p.skills.cooking = (p.skills.cooking || 0) + xp;
    save();
    return reply(`Cooked ${outQty} × ${rec.name} (+${xp} Cooking XP).`, true);
  }

  // ── 7. Eat Cooked Ration (Timed Stat Buff — Works Docked or In Flight!) ──
  if (action === 'eatBuff') {
    const rec = BIO_RECIPES[m.recipeId];
    if (!rec || rec.kind !== 'buff') return reply('Unknown pilot ration.', false);
    const inCargo = (p.cargo?.[rec.id] || 0) > 0;
    const inVault = (p.vault?.[rec.id] || 0) > 0;
    if (!inCargo && !inVault)
      return reply(`No ${rec.name} in cargo or vault. Cook or buy some on the Exchange!`, false);
    if (inCargo) p.cargo[rec.id] -= 1;
    else p.vault[rec.id] -= 1;
    bio.buff = {
      id: rec.id,
      name: rec.name,
      stat: rec.buff.stat,
      mult: rec.buff.mult,
      label: rec.buff.label,
      expiresAt: now + rec.buff.durSec * 1000,
    };
    save();
    return reply(`Active Ration: ${rec.name} (${rec.buff.label} · ${Math.round(rec.buff.durSec / 60)}m).`, true);
  }

  // ── 8. Fire Quick-Use Tactical Consumable (Hotkeys [7]-[0]) ──
  if (action === 'useConsumable') {
    const rec = BIO_RECIPES[m.itemId];
    if (!rec || rec.kind !== 'tactical') return reply('Unknown tactical consumable.', false);
    const M = c.match;
    const s = c.ship;
    if (!M || !s || !s.alive) return reply('Must be alive in flight to deploy consumables.', false);
    if (!M.sector && ['tdm', 'dom', 'solo', 'duel'].includes(M.mode)) {
      return reply('Tactical consumables are disabled in normalized Ranked Arena.', false);
    }
    if (M.sector === 'hub') return reply('Tactical consumables cannot be deployed in the Hub safe zone.', false);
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
    save();
    return reply(msgText, true);
  }

  // ── 9. Nebula Skimming (Active Gas-Cloud Scooping in Flight — Fuel Scoop Tool + [K] or Tool Mode LMB) ──
  if (action === 'skim') {
    const M = c.match;
    const s = c.ship;
    if (!M || !M.sector || M.sector === 'hub' || !s || !s.alive) {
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
    const gasId = SECTOR_GAS[M.sector] || 'gas_ion';
    const gas = BIO_GASES[gasId];
    const skimLv = S.levelOf(p.skills?.skimming || 0);
    // Allow skimming any cloud, but scale yield if under-leveled; tier, rarity, & Skimming skill grant bonus canisters!
    const cap = S.cargoCap(p.lo.hull, p.skills?.hauling || 0, p.fit, p.mounts?.[p.lo.hull]);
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
      return reply(`Skimming ${gas.name} (recommended Skimming Lv ${gas.reqLv}) — keep holding!`, true);
    }
    p.cargo[gasId] = (p.cargo[gasId] || 0) + qty;
    p.skills.skimming = (p.skills.skimming || 0) + gas.xp * qty;
    let seedMsg = '';
    const seedChance = Math.min(0.6, (scoopFx.seed || 0.14) * rarMult);
    if (gas.seedDrop && used + qty < cap && Math.random() < seedChance) {
      p.cargo[gas.seedDrop] = (p.cargo[gas.seedDrop] || 0) + 1;
      const sm = BIO_SEEDS[gas.seedDrop];
      seedMsg = ` + Found ${sm ? sm.name : gas.seedDrop}!`;
    }
    save();
    const rarTag = rarity !== 'common' ? ` · ${rarity.toUpperCase()}` : '';
    return reply(
      `Skimmed +${qty} ${gas.name} (+${gas.xp * qty} Skimming XP) [${toolDef.name}${rarTag}]${seedMsg}`,
      true,
      {
        skimmed: {
          gasId,
          gasName: gas.name,
          qty,
          cloudId: cloud.id,
          scoopId: toolId,
          scoopName: toolDef.name,
          scoopTier: toolDef.tier || scoopFx.t || 1,
          scoopRarity: rarity,
        },
      },
    );
  }
}

module.exports = {
  PLOT_COUNT,
  BIO_SEEDS,
  BIO_GASES,
  SECTOR_GAS,
  BIO_RECIPES,
  TACTICAL_ORDER,
  ALL_BIO_ITEMS,
  ensureBio,
  getActiveBuff,
  buffMultiplier,
  resolveScoopRarity,
  buildScoopSummary,
  buildBioSnapshot,
  handleBioAction,
};
