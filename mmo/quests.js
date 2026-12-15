'use strict';

// QUB3 MMO Daily & Weekly Quests, Nova Tokens, Rotating Shop, Timed Boons & Single-Use Consumables.
// Pure CommonJS, zero external npm dependencies, Node.js v20+ compatible.

const DAY_MS = 24 * 60 * 60 * 1000;
const BOON_DURATION_MS = 30 * 60 * 1000; // 30 minutes
const DAILY_QUEST_COUNT = 3;
const WEEKLY_QUEST_COUNT = 2;

const DAILY_QUEST_POOL = Object.freeze([
  Object.freeze({
    id: 'daily_event_responder',
    cadence: 'daily',
    kind: 'event',
    kinds: Object.freeze(['event', 'world_event']),
    title: 'Dynamic Event Responder',
    description: 'Join and contribute to 1 dynamic sector World Event.',
    target: 1,
    rewardTokens: 25,
    rewardCredits: 750,
  }),
  Object.freeze({
    id: 'daily_cloud_angler',
    cadence: 'daily',
    kind: 'fish',
    kinds: Object.freeze(['fish']),
    title: 'Cloud Angler',
    description: 'Reel in 2 creatures from nebula gas clouds.',
    target: 2,
    rewardTokens: 20,
    rewardCredits: 550,
  }),
  Object.freeze({
    id: 'daily_derelict_diver',
    cadence: 'daily',
    kind: 'salvage',
    kinds: Object.freeze(['salvage']),
    title: 'Derelict Diver',
    description: 'Breach and salvage 1 derelict wreck or loot container.',
    target: 1,
    rewardTokens: 20,
    rewardCredits: 600,
  }),
  Object.freeze({
    id: 'daily_pirate_hunter',
    cadence: 'daily',
    kind: 'kill',
    kinds: Object.freeze(['kill', 'pirate_kill', 'hostile_kill']),
    title: 'Pirate Hunter',
    description: 'Destroy 2 pirate raiders or rim hunters.',
    target: 2,
    rewardTokens: 25,
    rewardCredits: 700,
  }),
  Object.freeze({
    id: 'daily_race_contender',
    cadence: 'daily',
    kind: 'race',
    kinds: Object.freeze(['race', 'arena']),
    title: 'Arena / Race Contender',
    description: 'Complete 1 canyon race run or arena match.',
    target: 1,
    rewardTokens: 20,
    rewardCredits: 600,
  }),
  Object.freeze({
    id: 'daily_vein_breaker',
    cadence: 'daily',
    kind: 'mine',
    kinds: Object.freeze(['mine']),
    title: 'Vein Breaker',
    description: 'Break 12 ore voxels in any asteroid field.',
    target: 12,
    rewardTokens: 15,
    rewardCredits: 450,
  }),
]);

const WEEKLY_QUEST_POOL = Object.freeze([
  Object.freeze({
    id: 'weekly_event_responder',
    cadence: 'weekly',
    kind: 'event',
    kinds: Object.freeze(['event', 'world_event']),
    title: 'Dynamic Event Champion',
    description: 'Contribute to 3 dynamic sector World Events.',
    target: 3,
    rewardTokens: 120,
    rewardCredits: 5000,
  }),
  Object.freeze({
    id: 'weekly_cloud_angler',
    cadence: 'weekly',
    kind: 'fish',
    kinds: Object.freeze(['fish']),
    title: 'Master Cloud Angler',
    description: 'Land 10 creatures from nebula gas clouds.',
    target: 10,
    rewardTokens: 95,
    rewardCredits: 3800,
  }),
  Object.freeze({
    id: 'weekly_derelict_diver',
    cadence: 'weekly',
    kind: 'salvage',
    kinds: Object.freeze(['salvage']),
    title: 'Frontier Derelict Diver',
    description: 'Salvage 6 derelicts or containers across the frontier.',
    target: 6,
    rewardTokens: 90,
    rewardCredits: 3400,
  }),
  Object.freeze({
    id: 'weekly_pirate_hunter',
    cadence: 'weekly',
    kind: 'kill',
    kinds: Object.freeze(['kill', 'pirate_kill', 'hostile_kill']),
    title: 'Pirate Hunter',
    description: 'Defeat 10 hostile raiders or hunters in contested space.',
    target: 10,
    rewardTokens: 110,
    rewardCredits: 4500,
  }),
  Object.freeze({
    id: 'weekly_race_contender',
    cadence: 'weekly',
    kind: 'race',
    kinds: Object.freeze(['race', 'arena']),
    title: 'Arena / Race Contender',
    description: 'Complete 4 canyon race runs or arena matches.',
    target: 4,
    rewardTokens: 95,
    rewardCredits: 3600,
  }),
  Object.freeze({
    id: 'weekly_vein_breaker',
    cadence: 'weekly',
    kind: 'mine',
    kinds: Object.freeze(['mine']),
    title: 'Vein Breaker',
    description: 'Mine 60 ore voxels across any asteroid belt.',
    target: 60,
    rewardTokens: 80,
    rewardCredits: 3000,
  }),
]);

const COSMETIC_POOL = Object.freeze([
  Object.freeze({
    id: 'cos_title_synth_drifter',
    category: 'cosmetic',
    slot: 'title',
    name: 'Title: Synthwave Drifter',
    description: 'Exclusive synthwave callsign title for your nameplate.',
    cost: 80,
    limited: true,
  }),
  Object.freeze({
    id: 'cos_title_nova_vanguard',
    category: 'cosmetic',
    slot: 'title',
    name: 'Title: Nova Vanguard',
    description: 'Limited-edition golden-violet callsign title.',
    cost: 120,
    limited: true,
  }),
  Object.freeze({
    id: 'cos_title_nebula_phantom',
    category: 'cosmetic',
    slot: 'title',
    name: 'Title: Nebula Phantom',
    description: 'Holographic synthwave title forged in the Rim.',
    cost: 150,
    limited: true,
  }),
  Object.freeze({
    id: 'cos_trail_hyper_magenta',
    category: 'cosmetic',
    slot: 'trail',
    name: 'Hyper-Magenta Thruster Trail',
    description: 'Glowing neon magenta plasma wake behind your thrusters.',
    cost: 110,
    limited: true,
  }),
  Object.freeze({
    id: 'cos_cockpit_neon_cyan',
    category: 'cosmetic',
    slot: 'cockpit',
    name: 'Neon Cyan Cockpit Trim',
    description: 'Glowing cyan synthwave edge lighting inside the cockpit.',
    cost: 130,
    limited: true,
  }),
  Object.freeze({
    id: 'cos_trail_solar_flare',
    category: 'cosmetic',
    slot: 'trail',
    name: 'Solar Flare Plasma Wake',
    description: 'Radiant amber-gold ion ribbon trailing your hull.',
    cost: 140,
    limited: true,
  }),
  Object.freeze({
    id: 'cos_finish_vapor_prism',
    category: 'cosmetic',
    slot: 'finish',
    name: 'Vaporwave Prism Finish',
    description: 'Limited iridescent hull finish shifting from cyan to rose.',
    cost: 160,
    limited: true,
  }),
  Object.freeze({
    id: 'cos_finish_chrome_outrun',
    category: 'cosmetic',
    slot: 'finish',
    name: 'Outrun Chrome Finish',
    description: 'Mirror-polished retro-futuristic hull lacquer.',
    cost: 180,
    limited: true,
  }),
  Object.freeze({
    id: 'cos_finish_void_iridescent',
    category: 'cosmetic',
    slot: 'finish',
    name: 'Void Iridescent Finish',
    description: 'Ultra-rare deep-space obsidian finish with violet sheen.',
    cost: 200,
    limited: true,
  }),
]);

const BOON_CATALOG = Object.freeze([
  Object.freeze({
    id: 'boon_mining',
    category: 'boon',
    slot: 'boon',
    name: 'Overclocked Extractor',
    description: '+25% mining yield for 30 minutes.',
    cost: 20,
    durationMs: BOON_DURATION_MS,
    durationSeconds: BOON_DURATION_MS / 1000,
    limited: false,
    modifiers: Object.freeze({ miningYield: 1.25 }),
  }),
  Object.freeze({
    id: 'boon_fishing',
    category: 'boon',
    slot: 'boon',
    name: 'Lure Resonance',
    description: '+30% rare fish chance for 30 minutes.',
    cost: 20,
    durationMs: BOON_DURATION_MS,
    durationSeconds: BOON_DURATION_MS / 1000,
    limited: false,
    modifiers: Object.freeze({ fishRarity: 1.3 }),
  }),
  Object.freeze({
    id: 'boon_xp',
    category: 'boon',
    slot: 'boon',
    name: "Starfarer's Insight",
    description: '+20% all skill XP for 30 minutes.',
    cost: 25,
    durationMs: BOON_DURATION_MS,
    durationSeconds: BOON_DURATION_MS / 1000,
    limited: false,
    modifiers: Object.freeze({ xpMult: 1.2 }),
  }),
  Object.freeze({
    id: 'boon_shield',
    category: 'boon',
    slot: 'boon',
    name: 'Harmonic Capacitor',
    description: '+15% shield regen & +10% boost recharge for 30 minutes.',
    cost: 20,
    durationMs: BOON_DURATION_MS,
    durationSeconds: BOON_DURATION_MS / 1000,
    limited: false,
    modifiers: Object.freeze({ shieldRegen: 1.15, boostRecharge: 1.1 }),
  }),
]);

const CONSUMABLE_CATALOG = Object.freeze([
  Object.freeze({
    id: 'item_nanites',
    category: 'consumable',
    slot: 'consumable',
    name: 'Instant Hull Nanites',
    description: 'Restores 50% hull out of combat.',
    cost: 10,
    limited: false,
    effect: Object.freeze({ type: 'hull_repair', hullFraction: 0.5, requiresOutOfCombat: true }),
  }),
  Object.freeze({
    id: 'item_warp_core',
    category: 'consumable',
    slot: 'consumable',
    name: 'Emergency Hub Recall',
    description: 'Fast spool warp back to Hub.',
    cost: 15,
    limited: false,
    effect: Object.freeze({ type: 'hub_recall', destination: 'hub', fastSpool: true }),
  }),
  Object.freeze({
    id: 'item_deep_probe',
    category: 'consumable',
    slot: 'consumable',
    name: 'Deep-Scan Probe',
    description: 'Reveals nearest rich asteroid & gas cloud.',
    cost: 10,
    limited: false,
    effect: Object.freeze({ type: 'deep_scan', reveals: Object.freeze(['rich_asteroid', 'gas_cloud']) }),
  }),
  Object.freeze({
    id: 'item_rare_crate',
    category: 'consumable',
    slot: 'consumable',
    name: 'Exotic Bait Crate',
    description: 'Grants 5 rare bait charges.',
    cost: 15,
    limited: false,
    effect: Object.freeze({ type: 'grant_rare_bait', charges: 5 }),
  }),
]);

const BOON_BY_ID = Object.freeze(Object.fromEntries(BOON_CATALOG.map(b => [b.id, b])));
const CONSUMABLE_BY_ID = Object.freeze(Object.fromEntries(CONSUMABLE_CATALOG.map(c => [c.id, c])));
const COSMETIC_BY_ID = Object.freeze(Object.fromEntries(COSMETIC_POOL.map(c => [c.id, c])));

function toTimestampMs(now) {
  if (now === undefined || now === null) return Date.now();
  if (now instanceof Date) {
    const ms = now.getTime();
    if (!Number.isFinite(ms)) throw new RangeError('Invalid Date timestamp.');
    return Math.floor(ms);
  }
  if (typeof now === 'number' && Number.isFinite(now)) return Math.floor(now);
  throw new RangeError('Timestamp must be a finite number or Date.');
}

function pad2(n) {
  return n < 10 ? `0${n}` : `${n}`;
}

function utcDailyKey(now) {
  const d = new Date(toTimestampMs(now));
  const y = d.getUTCFullYear();
  const m = pad2(d.getUTCMonth() + 1);
  const day = pad2(d.getUTCDate());
  return `${y}-${m}-${day}`;
}

function isoWeeklyKey(now) {
  const d = new Date(toTimestampMs(now));
  // ISO-8601 week date: shift to nearest Thursday in UTC.
  const utcDay = d.getUTCDay() || 7; // Mon=1 .. Sun=7
  const thursday = new Date(Date.UTC(d.getUTCFullYear(), d.getUTCMonth(), d.getUTCDate() + 4 - utcDay));
  const isoYear = thursday.getUTCFullYear();
  const yearStart = new Date(Date.UTC(isoYear, 0, 1));
  const weekNo = Math.ceil(((thursday - yearStart) / DAY_MS + 1) / 7);
  return `${isoYear}-W${pad2(weekNo)}`;
}

function nextDailyResetMs(now) {
  const d = new Date(toTimestampMs(now));
  return Date.UTC(d.getUTCFullYear(), d.getUTCMonth(), d.getUTCDate() + 1, 0, 0, 0, 0);
}

function nextWeeklyResetMs(now) {
  const d = new Date(toTimestampMs(now));
  const utcDay = d.getUTCDay() || 7; // Mon=1 .. Sun=7
  const daysUntilNextMonday = 8 - utcDay;
  return Date.UTC(d.getUTCFullYear(), d.getUTCMonth(), d.getUTCDate() + daysUntilNextMonday, 0, 0, 0, 0);
}

// Deterministic FNV-1a 32-bit hash + xorshift32 PRNG.
function fnv1a32(str) {
  let h = 0x811c9dc5;
  for (let i = 0; i < str.length; i++) {
    h ^= str.charCodeAt(i);
    h = Math.imul(h, 0x01000193);
  }
  return h >>> 0;
}

function createPrng(seedStr) {
  let state = fnv1a32(seedStr) || 0x9e3779b9;
  return () => {
    state ^= state << 13;
    state ^= state >>> 17;
    state ^= state << 5;
    return (state >>> 0) / 0x100000000;
  };
}

function pickDeterministic(pool, count, seedStr) {
  const copy = pool.slice();
  const rand = createPrng(seedStr);
  for (let i = copy.length - 1; i > 0; i--) {
    const j = Math.floor(rand() * (i + 1));
    const tmp = copy[i];
    copy[i] = copy[j];
    copy[j] = tmp;
  }
  return copy.slice(0, Math.min(count, copy.length));
}

function dailyQuestsForKey(dailyKey) {
  return pickDeterministic(DAILY_QUEST_POOL, DAILY_QUEST_COUNT, `qub3:daily:${dailyKey}`);
}

function weeklyQuestsForKey(weeklyKey) {
  return pickDeterministic(WEEKLY_QUEST_POOL, WEEKLY_QUEST_COUNT, `qub3:weekly:${weeklyKey}`);
}

function weeklyCosmeticsForKey(weeklyKey) {
  // Always feature 1 title, 1 cockpit/trail accent, and 1 finish for balanced weekly variety.
  const titles = COSMETIC_POOL.filter(c => c.slot === 'title');
  const accents = COSMETIC_POOL.filter(c => c.slot === 'trail' || c.slot === 'cockpit');
  const finishes = COSMETIC_POOL.filter(c => c.slot === 'finish');
  return [
    pickDeterministic(titles, 1, `qub3:shop:title:${weeklyKey}`)[0],
    pickDeterministic(accents, 1, `qub3:shop:accent:${weeklyKey}`)[0],
    pickDeterministic(finishes, 1, `qub3:shop:finish:${weeklyKey}`)[0],
  ].filter(Boolean);
}

function shopCatalog(now) {
  const nowMs = toTimestampMs(now);
  const weeklyKey = isoWeeklyKey(nowMs);
  const cosmetics = weeklyCosmeticsForKey(weeklyKey).map(item => ({ ...item }));
  const boons = BOON_CATALOG.map(item => ({ ...item, modifiers: { ...item.modifiers } }));
  const consumables = CONSUMABLE_CATALOG.map(item => ({ ...item, effect: { ...item.effect } }));
  return {
    weeklyKey,
    resetsAt: nextWeeklyResetMs(nowMs),
    cosmetics,
    boons,
    consumables,
    items: [...cosmetics, ...boons, ...consumables],
  };
}

function isPlainObject(v) {
  return !!v && typeof v === 'object' && !Array.isArray(v);
}

function ensurePilotQuestData(pilot) {
  if (!isPlainObject(pilot)) throw new TypeError('Pilot must be an object.');
  if (!Number.isSafeInteger(pilot.novaTokens) || pilot.novaTokens < 0) pilot.novaTokens = 0;
  if (!Number.isFinite(pilot.credits) || pilot.credits < 0) pilot.credits = 0;
  if (!Array.isArray(pilot.novaCosmetics)) pilot.novaCosmetics = [];
  if (!isPlainObject(pilot.consumables)) pilot.consumables = {};
  if (!isPlainObject(pilot.activeBoons)) pilot.activeBoons = {};
  if (!Number.isSafeInteger(pilot.rareBaitCharges) || pilot.rareBaitCharges < 0) pilot.rareBaitCharges = 0;
  if (!isPlainObject(pilot.quests)) pilot.quests = {};
  if (!isPlainObject(pilot.quests.daily)) pilot.quests.daily = { key: null, progress: {}, claimed: {} };
  if (!isPlainObject(pilot.quests.daily.progress)) pilot.quests.daily.progress = {};
  if (!isPlainObject(pilot.quests.daily.claimed)) pilot.quests.daily.claimed = {};
  if (!isPlainObject(pilot.quests.weekly)) pilot.quests.weekly = { key: null, progress: {}, claimed: {} };
  if (!isPlainObject(pilot.quests.weekly.progress)) pilot.quests.weekly.progress = {};
  if (!isPlainObject(pilot.quests.weekly.claimed)) pilot.quests.weekly.claimed = {};
  return pilot;
}

function syncPilotQuests(pilot, nowMs) {
  ensurePilotQuestData(pilot);
  const dKey = utcDailyKey(nowMs);
  const wKey = isoWeeklyKey(nowMs);

  if (pilot.quests.daily.key !== dKey) {
    pilot.quests.daily = { key: dKey, progress: {}, claimed: {} };
  }
  if (pilot.quests.weekly.key !== wKey) {
    pilot.quests.weekly = { key: wKey, progress: {}, claimed: {} };
  }

  return {
    dailyKey: dKey,
    weeklyKey: wKey,
    dailyDefs: dailyQuestsForKey(dKey),
    weeklyDefs: weeklyQuestsForKey(wKey),
  };
}

function pruneExpiredBoons(pilot, nowMs) {
  ensurePilotQuestData(pilot);
  for (const [boonId, entry] of Object.entries(pilot.activeBoons)) {
    if (!isPlainObject(entry) || !Number.isFinite(entry.expiresAt) || entry.expiresAt <= nowMs) {
      delete pilot.activeBoons[boonId];
    }
  }
}

function formatQuestEntry(def, bucket) {
  const rawProgress = Number.isFinite(bucket.progress[def.id]) ? Math.floor(bucket.progress[def.id]) : 0;
  const progress = Math.max(0, Math.min(def.target, rawProgress));
  const claimed = Boolean(bucket.claimed[def.id]);
  return {
    id: def.id,
    cadence: def.cadence,
    kind: def.kind,
    title: def.title,
    description: def.description,
    target: def.target,
    progress,
    completed: progress >= def.target,
    claimed,
    rewardTokens: def.rewardTokens,
    rewardCredits: def.rewardCredits,
  };
}

function createQuestEngine(options = {}) {
  const internalPilots = new Map();
  const db =
    options.db && typeof options.db.get === 'function' && typeof options.db.set === 'function' ? options.db : null;
  const dbTable = typeof options.table === 'string' && options.table ? options.table : 'quests';
  const customGetPilot = typeof options.getPilot === 'function' ? options.getPilot : null;
  const onSave = typeof options.onSave === 'function' ? options.onSave : null;
  const onReward = typeof options.onReward === 'function' ? options.onReward : null;

  function resolvePilot(pilotOrId) {
    if (isPlainObject(pilotOrId)) {
      return ensurePilotQuestData(pilotOrId);
    }
    if (typeof pilotOrId !== 'string' || !pilotOrId.trim()) {
      throw new TypeError('pilotId must be a non-empty string or pilot object.');
    }
    if (customGetPilot) {
      const p = customGetPilot(pilotOrId);
      if (!p) throw new Error(`Unknown pilot: ${pilotOrId}`);
      return ensurePilotQuestData(p);
    }
    let p = internalPilots.get(pilotOrId);
    if (!p && db) {
      const stored = db.get(dbTable, pilotOrId);
      if (stored && isPlainObject(stored)) {
        p = ensurePilotQuestData(stored);
        internalPilots.set(pilotOrId, p);
      }
    }
    if (!p) {
      p = ensurePilotQuestData({ id: pilotOrId });
      internalPilots.set(pilotOrId, p);
    }
    return p;
  }

  function markSaved(pilotOrId, pilot) {
    const pid = typeof pilotOrId === 'string' ? pilotOrId : pilot.id;
    if (db && typeof pid === 'string' && pid) {
      db.set(dbTable, pid, pilot);
    }
    if (onSave) onSave(pid, pilot);
  }

  function grantTokens(pilotId, amount) {
    const delta = Number.isFinite(amount) ? Math.floor(amount) : 0;
    const pilot = resolvePilot(pilotId);
    if (delta > 0) {
      pilot.novaTokens += delta;
      markSaved(pilotId, pilot);
    }
    return pilot.novaTokens;
  }

  function recordProgress(pilotId, kind, amount = 1, now) {
    const nowMs = toTimestampMs(now);
    const pilot = resolvePilot(pilotId);
    const { dailyDefs, weeklyDefs } = syncPilotQuests(pilot, nowMs);

    const delta = Number.isFinite(amount) ? Math.floor(amount) : 0;
    if (typeof kind !== 'string' || !kind || delta <= 0) {
      return { updated: [], newlyCompleted: [] };
    }

    const updated = [];
    const newlyCompleted = [];

    const applyToList = (defs, bucket) => {
      for (const def of defs) {
        if (!def.kinds.includes(kind)) continue;
        const prev = Number.isFinite(bucket.progress[def.id]) ? Math.floor(bucket.progress[def.id]) : 0;
        if (prev >= def.target) continue;
        const next = Math.min(def.target, prev + delta);
        bucket.progress[def.id] = next;
        const entry = formatQuestEntry(def, bucket);
        updated.push(entry);
        if (prev < def.target && next >= def.target) {
          newlyCompleted.push(entry);
        }
      }
    };

    applyToList(dailyDefs, pilot.quests.daily);
    applyToList(weeklyDefs, pilot.quests.weekly);

    if (updated.length > 0) markSaved(pilotId, pilot);
    return { updated, newlyCompleted };
  }

  function claimQuest(pilotId, questId, now) {
    const nowMs = toTimestampMs(now);
    const pilot = resolvePilot(pilotId);
    const { dailyDefs, weeklyDefs } = syncPilotQuests(pilot, nowMs);

    let def = dailyDefs.find(q => q.id === questId);
    let bucket = pilot.quests.daily;
    if (!def) {
      def = weeklyDefs.find(q => q.id === questId);
      bucket = pilot.quests.weekly;
    }

    if (!def) {
      return { ok: false, reason: 'quest_not_active', questId };
    }

    if (bucket.claimed[def.id]) {
      return {
        ok: false,
        reason: 'already_claimed',
        alreadyClaimed: true,
        questId: def.id,
        novaTokens: pilot.novaTokens,
        credits: pilot.credits,
      };
    }

    const progress = Number.isFinite(bucket.progress[def.id]) ? Math.floor(bucket.progress[def.id]) : 0;
    if (progress < def.target) {
      return {
        ok: false,
        reason: 'not_completed',
        questId: def.id,
        progress,
        target: def.target,
      };
    }

    bucket.claimed[def.id] = nowMs;
    pilot.novaTokens += def.rewardTokens;
    pilot.credits += def.rewardCredits;

    if (onReward) {
      onReward(typeof pilotId === 'string' ? pilotId : pilot.id, {
        questId: def.id,
        cadence: def.cadence,
        rewardTokens: def.rewardTokens,
        rewardCredits: def.rewardCredits,
      });
    }
    markSaved(pilotId, pilot);

    return {
      ok: true,
      questId: def.id,
      cadence: def.cadence,
      rewardTokens: def.rewardTokens,
      rewardCredits: def.rewardCredits,
      novaTokens: pilot.novaTokens,
      credits: pilot.credits,
    };
  }

  function purchaseShopItem(pilotId, itemId, now) {
    const nowMs = toTimestampMs(now);
    const pilot = resolvePilot(pilotId);
    const catalog = shopCatalog(nowMs);
    const item = catalog.items.find(entry => entry.id === itemId);

    if (!item) {
      return { ok: false, reason: 'item_not_in_shop', itemId };
    }

    if (item.category === 'cosmetic' && pilot.novaCosmetics.includes(item.id)) {
      return { ok: false, reason: 'already_owned', itemId, novaTokens: pilot.novaTokens };
    }

    if (pilot.novaTokens < item.cost) {
      return {
        ok: false,
        reason: 'insufficient_tokens',
        itemId,
        cost: item.cost,
        novaTokens: pilot.novaTokens,
      };
    }

    pilot.novaTokens -= item.cost;

    if (item.category === 'cosmetic') {
      pilot.novaCosmetics.push(item.id);
    } else {
      const current = Number.isSafeInteger(pilot.consumables[item.id]) ? pilot.consumables[item.id] : 0;
      pilot.consumables[item.id] = current + 1;
    }

    markSaved(pilotId, pilot);
    return {
      ok: true,
      itemId: item.id,
      category: item.category,
      cost: item.cost,
      novaTokens: pilot.novaTokens,
      ownedCount: item.category === 'cosmetic' ? 1 : pilot.consumables[item.id],
    };
  }

  function activateBoon(pilotId, boonId, now) {
    const nowMs = toTimestampMs(now);
    const pilot = resolvePilot(pilotId);
    pruneExpiredBoons(pilot, nowMs);

    const def = BOON_BY_ID[boonId];
    if (!def) {
      return { ok: false, reason: 'unknown_boon', boonId };
    }

    const owned = Number.isSafeInteger(pilot.consumables[boonId]) ? pilot.consumables[boonId] : 0;
    if (owned <= 0) {
      return { ok: false, reason: 'not_owned', boonId };
    }

    if (owned === 1) delete pilot.consumables[boonId];
    else pilot.consumables[boonId] = owned - 1;

    const existing = pilot.activeBoons[boonId];
    const baseStart =
      existing && Number.isFinite(existing.expiresAt) && existing.expiresAt > nowMs ? existing.expiresAt : nowMs;
    const activatedAt = existing && Number.isFinite(existing.activatedAt) ? existing.activatedAt : nowMs;
    const expiresAt = baseStart + def.durationMs;

    pilot.activeBoons[boonId] = {
      id: def.id,
      activatedAt,
      expiresAt,
    };

    markSaved(pilotId, pilot);
    return {
      ok: true,
      boonId: def.id,
      activatedAt,
      expiresAt,
      remainingSeconds: Math.max(0, Math.ceil((expiresAt - nowMs) / 1000)),
      remainingConsumables: pilot.consumables[boonId] || 0,
      modifiers: activeModifiers(pilot, nowMs),
    };
  }

  function useConsumable(pilotId, itemId, ctx = {}, now) {
    const nowMs = toTimestampMs(now);
    const pilot = resolvePilot(pilotId);

    const def = CONSUMABLE_BY_ID[itemId];
    if (!def) {
      return { ok: false, reason: 'unknown_consumable', itemId };
    }

    const owned = Number.isSafeInteger(pilot.consumables[itemId]) ? pilot.consumables[itemId] : 0;
    if (owned <= 0) {
      return { ok: false, reason: 'not_owned', itemId };
    }

    if (def.effect.requiresOutOfCombat && ctx && ctx.inCombat) {
      return { ok: false, reason: 'in_combat', itemId, remainingConsumables: owned };
    }

    if (owned === 1) delete pilot.consumables[itemId];
    else pilot.consumables[itemId] = owned - 1;

    let applied;
    switch (def.id) {
      case 'item_nanites': {
        const maxHull = Number.isFinite(ctx && ctx.maxHull) && ctx.maxHull > 0 ? ctx.maxHull : null;
        const currentHull = Number.isFinite(ctx && ctx.hull) && ctx.hull >= 0 ? ctx.hull : null;
        const restoreFraction = def.effect.hullFraction;
        const restoredHull =
          maxHull !== null ? Math.min(maxHull - (currentHull ?? 0), Math.round(maxHull * restoreFraction)) : null;
        applied = {
          type: 'hull_repair',
          hullFraction: restoreFraction,
          restoredHull,
        };
        break;
      }
      case 'item_warp_core':
        applied = {
          type: 'hub_recall',
          destination: 'hub',
          fastSpool: true,
        };
        break;
      case 'item_deep_probe':
        applied = {
          type: 'deep_scan',
          reveals: ['rich_asteroid', 'gas_cloud'],
        };
        break;
      case 'item_rare_crate':
        pilot.rareBaitCharges += def.effect.charges;
        applied = {
          type: 'grant_rare_bait',
          grantedCharges: def.effect.charges,
          rareBaitCharges: pilot.rareBaitCharges,
        };
        break;
      default:
        applied = { type: def.effect.type };
        break;
    }

    markSaved(pilotId, pilot);
    return {
      ok: true,
      itemId: def.id,
      effect: applied,
      remainingConsumables: pilot.consumables[itemId] || 0,
    };
  }

  function activeModifiers(pilotId, now) {
    const nowMs = toTimestampMs(now);
    const pilot = resolvePilot(pilotId);
    pruneExpiredBoons(pilot, nowMs);

    const mods = {
      miningYield: 1,
      fishRarity: 1,
      xpMult: 1,
      shieldRegen: 1,
      boostRecharge: 1,
    };

    for (const boonId of Object.keys(pilot.activeBoons)) {
      const def = BOON_BY_ID[boonId];
      if (!def) continue;
      for (const [k, mult] of Object.entries(def.modifiers)) {
        if (typeof mods[k] === 'number') {
          mods[k] = Number((mods[k] * mult).toFixed(4));
        }
      }
    }

    return mods;
  }

  function buildClientSnapshot(pilotId, now) {
    const nowMs = toTimestampMs(now);
    const pilot = resolvePilot(pilotId);
    const { dailyKey, weeklyKey, dailyDefs, weeklyDefs } = syncPilotQuests(pilot, nowMs);
    pruneExpiredBoons(pilot, nowMs);

    const catalog = shopCatalog(nowMs);
    const ownedCosmeticSet = new Set(pilot.novaCosmetics);

    const activeBoons = [];
    for (const [boonId, entry] of Object.entries(pilot.activeBoons)) {
      const def = BOON_BY_ID[boonId];
      if (!def) continue;
      activeBoons.push({
        id: def.id,
        name: def.name,
        description: def.description,
        activatedAt: entry.activatedAt,
        expiresAt: entry.expiresAt,
        remainingSeconds: Math.max(0, Math.ceil((entry.expiresAt - nowMs) / 1000)),
        modifiers: { ...def.modifiers },
      });
    }
    activeBoons.sort((a, b) => a.expiresAt - b.expiresAt);

    const consumables = {};
    for (const [id, count] of Object.entries(pilot.consumables)) {
      if (Number.isSafeInteger(count) && count > 0) consumables[id] = count;
    }

    return {
      now: nowMs,
      dailyKey,
      weeklyKey,
      dailyResetAt: nextDailyResetMs(nowMs),
      weeklyResetAt: nextWeeklyResetMs(nowMs),
      novaTokens: pilot.novaTokens,
      rareBaitCharges: pilot.rareBaitCharges,
      daily: dailyDefs.map(def => formatQuestEntry(def, pilot.quests.daily)),
      weekly: weeklyDefs.map(def => formatQuestEntry(def, pilot.quests.weekly)),
      shop: {
        weeklyKey: catalog.weeklyKey,
        resetsAt: catalog.resetsAt,
        cosmetics: catalog.cosmetics.map(item => ({
          ...item,
          owned: ownedCosmeticSet.has(item.id),
        })),
        boons: catalog.boons.map(item => ({ ...item, owned: false })),
        consumables: catalog.consumables.map(item => ({ ...item, owned: false })),
      },
      novaCosmetics: pilot.novaCosmetics.slice(),
      consumables,
      activeBoons,
      modifiers: activeModifiers(pilot, nowMs),
    };
  }

  return {
    recordProgress,
    claimQuest,
    purchaseShopItem,
    activateBoon,
    useConsumable,
    grantTokens,
    activeModifiers,
    buildClientSnapshot,
    getPilotState: buildClientSnapshot,
    shopCatalog,
    resolvePilot,
  };
}

const defaultEngine = createQuestEngine();

module.exports = {
  // Constants & catalogs
  DAY_MS,
  BOON_DURATION_MS,
  DAILY_QUEST_COUNT,
  WEEKLY_QUEST_COUNT,
  DAILY_QUEST_POOL,
  WEEKLY_QUEST_POOL,
  COSMETIC_POOL,
  BOON_CATALOG,
  CONSUMABLE_CATALOG,
  BOON_BY_ID,
  CONSUMABLE_BY_ID,
  COSMETIC_BY_ID,

  // Deterministic UTC & ISO week utilities
  utcDailyKey,
  isoWeeklyKey,
  nextDailyResetMs,
  nextWeeklyResetMs,
  dailyQuestsForKey,
  weeklyQuestsForKey,
  weeklyCosmeticsForKey,
  shopCatalog,
  ensurePilotQuestData,

  // Engine factory & default engine bindings
  createQuestEngine,
  recordProgress: defaultEngine.recordProgress,
  claimQuest: defaultEngine.claimQuest,
  purchaseShopItem: defaultEngine.purchaseShopItem,
  activateBoon: defaultEngine.activateBoon,
  useConsumable: defaultEngine.useConsumable,
  activeModifiers: defaultEngine.activeModifiers,
  buildClientSnapshot: defaultEngine.buildClientSnapshot,
  getPilotState: defaultEngine.getPilotState,
};
