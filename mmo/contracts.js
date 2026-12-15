'use strict';

// Update 4: Contract Board, Hauling Missions & Player Bounties
// Pure CommonJS, zero external dependencies (Node.js v20+ compatible).

const { randomUUID } = require('node:crypto');

const HOUR_MS = 60 * 60 * 1000;
const NPC_ACTIVE_COUNT = 6;
const MAX_DEADLINE_MS = 7 * 24 * HOUR_MS;
const MIN_DEADLINE_MS = 5 * 60 * 1000;

const FACTIONS = Object.freeze({
  'foundry-guild': Object.freeze({
    id: 'foundry-guild',
    name: 'Foundry Guild',
    specialty: 'mining',
  }),
  'drift-salvagers': Object.freeze({
    id: 'drift-salvagers',
    name: 'Drift Salvagers Union',
    specialty: 'salvage',
  }),
  'cloud-harvesters': Object.freeze({
    id: 'cloud-harvesters',
    name: 'Cloud Harvesters Syndicate',
    specialty: 'fishing',
  }),
  'vanguard-command': Object.freeze({
    id: 'vanguard-command',
    name: 'Hub Vanguard Command',
    specialty: 'combat',
  }),
});

const FACTION_RANKS = Object.freeze([
  { name: 'Neutral', minRep: 0 },
  { name: 'Associate', minRep: 100 },
  { name: 'Trusted', minRep: 350 },
  { name: 'Honored', minRep: 800 },
  { name: 'Exalted', minRep: 1600 },
]);

const NPC_CONTRACT_TEMPLATES = Object.freeze([
  // Mining quotas
  {
    templateId: 'mine-ferrite-haven',
    category: 'mining',
    factionId: 'foundry-guild',
    title: 'Ferrite Hull Quota',
    description: 'Mine and deliver raw Ferrite ore to the Hub Foundry.',
    sector: 'haven',
    target: 'ferrite',
    qty: 60,
    rewards: { credits: 1400, novaTokens: 1, rep: 35 },
  },
  {
    templateId: 'mine-lumen-haven',
    category: 'mining',
    factionId: 'foundry-guild',
    title: 'Optic Seam Extraction',
    description: 'Harvest Lumen seams in Haven for lens fabrication.',
    sector: 'haven',
    target: 'lumen',
    qty: 45,
    rewards: { credits: 1850, novaTokens: 2, rep: 45 },
  },
  {
    templateId: 'mine-pyrene-drift',
    category: 'mining',
    factionId: 'foundry-guild',
    title: 'Pyrene Charge Stockpile',
    description: 'Mine volatile Pyrene in The Drift for station munition runs.',
    sector: 'drift',
    target: 'pyrene',
    qty: 40,
    rewards: { credits: 2600, novaTokens: 2, rep: 60 },
  },
  {
    templateId: 'mine-qubite-rim',
    category: 'mining',
    factionId: 'foundry-guild',
    title: 'Black Rim Qubite Survey',
    description: 'Extract high-grade Qubite from Black Rim asteroid clusters.',
    sector: 'rim',
    target: 'qubite',
    qty: 25,
    rewards: { credits: 4200, novaTokens: 4, rep: 90 },
  },

  // Salvage recoveries
  {
    templateId: 'salvage-scrap-drift',
    category: 'salvage',
    factionId: 'drift-salvagers',
    title: 'Bulkhead Scrap Recovery',
    description: 'Recover intact hull scrap from wrecks in The Drift.',
    sector: 'drift',
    target: 'scrap',
    qty: 35,
    rewards: { credits: 1650, novaTokens: 1, rep: 40 },
  },
  {
    templateId: 'salvage-circuitry-drift',
    category: 'salvage',
    factionId: 'drift-salvagers',
    title: 'Avionics Circuitry Sweep',
    description: 'Pull surviving circuitry boards from Drift derelicts.',
    sector: 'drift',
    target: 'circuitry',
    qty: 20,
    rewards: { credits: 2400, novaTokens: 2, rep: 55 },
  },
  {
    templateId: 'salvage-core-rim',
    category: 'salvage',
    factionId: 'drift-salvagers',
    title: 'Pirate Core Retrieval',
    description: 'Recover intact Pirate cores from destroyed hulls in Black Rim.',
    sector: 'rim',
    target: 'core',
    qty: 6,
    rewards: { credits: 3900, novaTokens: 4, rep: 85 },
  },

  // Rare fish deliveries
  {
    templateId: 'fish-rare-haven',
    category: 'fishing',
    factionId: 'cloud-harvesters',
    title: 'Haven Rare Cloud Specimens',
    description: 'Deliver rare gas-cloud specimens caught in Haven.',
    sector: 'haven',
    target: 'rare-fish',
    qty: 4,
    rewards: { credits: 1900, novaTokens: 2, rep: 45 },
  },
  {
    templateId: 'fish-rare-drift',
    category: 'fishing',
    factionId: 'cloud-harvesters',
    title: 'Drift Abyssal Catch',
    description: 'Deliver rare or legendary creatures harvested from The Drift clouds.',
    sector: 'drift',
    target: 'rare-fish',
    qty: 5,
    rewards: { credits: 2950, novaTokens: 3, rep: 65 },
  },
  {
    templateId: 'fish-keelwander-drift',
    category: 'fishing',
    factionId: 'cloud-harvesters',
    title: 'Keelwander Research Sample',
    description: 'Land a rare Keelwander specimen from derelict clouds in The Drift.',
    sector: 'drift',
    target: 'drift_keelwander',
    qty: 1,
    rewards: { credits: 4500, novaTokens: 4, rep: 95 },
  },

  // Pirate eliminations
  {
    templateId: 'combat-pirates-drift',
    category: 'combat',
    factionId: 'vanguard-command',
    title: 'Drift Raider Patrol',
    description: 'Eliminate hostile pirate raiders operating in The Drift.',
    sector: 'drift',
    target: 'pirate',
    qty: 6,
    rewards: { credits: 2300, novaTokens: 2, rep: 55 },
  },
  {
    templateId: 'combat-pirates-rim',
    category: 'combat',
    factionId: 'vanguard-command',
    title: 'Black Rim Marauder Sweep',
    description: 'Destroy pirate ships patrolling the outer Black Rim lanes.',
    sector: 'rim',
    target: 'pirate',
    qty: 8,
    rewards: { credits: 3800, novaTokens: 4, rep: 85 },
  },
  {
    templateId: 'combat-hunters-rim',
    category: 'combat',
    factionId: 'vanguard-command',
    title: 'Hunter Interdiction',
    description: 'Neutralize elite Hunter craft threatening Black Rim convoys.',
    sector: 'rim',
    target: 'hunter',
    qty: 3,
    rewards: { credits: 4800, novaTokens: 5, rep: 100 },
  },
]);

function resolveFactionRank(rep) {
  let rank = FACTION_RANKS[0].name;
  for (const r of FACTION_RANKS) {
    if (rep >= r.minRep) rank = r.name;
  }
  return rank;
}

function normalizeWalletResult(res) {
  if (res === true) return { ok: true };
  if (res && typeof res === 'object' && res.ok === true) return { ok: true };
  return {
    ok: false,
    error: (res && typeof res === 'object' && res.error) || 'Wallet transaction failed',
  };
}

/**
 * Simple in-memory wallet helper (useful for standalone mode and unit tests).
 */
function createInMemoryWallet(initialBalances = {}) {
  const balances = new Map();
  for (const [pilotId, amount] of Object.entries(initialBalances)) {
    balances.set(pilotId, Math.max(0, Math.floor(Number(amount) || 0)));
  }
  const log = [];

  return {
    getBalance(pilotId) {
      return balances.get(pilotId) || 0;
    },
    setBalance(pilotId, amount) {
      balances.set(pilotId, Math.max(0, Math.floor(Number(amount) || 0)));
    },
    debit(pilotId, amount, reason, meta = {}) {
      if (!Number.isSafeInteger(amount) || amount <= 0) {
        return { ok: false, error: 'Debit amount must be a positive integer' };
      }
      const bal = balances.get(pilotId) || 0;
      if (bal < amount) {
        return { ok: false, error: 'Insufficient credits' };
      }
      balances.set(pilotId, bal - amount);
      log.push({ type: 'debit', pilotId, amount, reason, meta });
      return { ok: true, balance: bal - amount };
    },
    credit(pilotId, amount, reason, meta = {}) {
      if (!Number.isSafeInteger(amount) || amount <= 0) {
        return { ok: false, error: 'Credit amount must be a positive integer' };
      }
      const bal = balances.get(pilotId) || 0;
      balances.set(pilotId, bal + amount);
      log.push({ type: 'credit', pilotId, amount, reason, meta });
      return { ok: true, balance: bal + amount };
    },
    getLog() {
      return log.slice();
    },
  };
}

/**
 * Deterministic PRNG (mulberry32) for hourly NPC rotation selection.
 */
function seededRng(seed) {
  let a = seed >>> 0;
  return function next() {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

class ContractBoard {
  constructor(options = {}) {
    this._now = typeof options.now === 'function' ? options.now : () => Date.now();
    this._rotationIntervalMs =
      Number.isFinite(options.rotationIntervalMs) && options.rotationIntervalMs > 0
        ? Math.floor(options.rotationIntervalMs)
        : HOUR_MS;
    this._npcActiveCount =
      Number.isInteger(options.npcActiveCount) && options.npcActiveCount > 0
        ? options.npcActiveCount
        : NPC_ACTIVE_COUNT;
    this._wallet = options.wallet || null;
    this._onRewardAwarded = typeof options.onRewardAwarded === 'function' ? options.onRewardAwarded : null;

    // NPC rotation state
    this._currentRotationId = -1;
    /** @type {Map<string, object>} */
    this._npcBoard = new Map();
    /** @type {Map<string, Map<string, object>>} pilotId -> Map<contractId, pilotContractState> */
    this._pilotNpcContracts = new Map();
    /** @type {Map<string, Map<string, number>>} pilotId -> Map<factionId, rep> */
    this._factionRep = new Map();

    // Player-posted contracts
    /** @type {Map<string, object>} */
    this._haulingContracts = new Map();
    /** @type {Map<string, object>} */
    this._bounties = new Map();

    // Audit trail of escrowed credits
    this._escrowLog = [];

    // Initialize current hourly NPC rotation
    this.refreshNpcContracts(this._now());
  }

  _debitEscrow(pilotId, amount, reason, meta) {
    if (this._wallet) {
      const res = normalizeWalletResult(this._wallet.debit(pilotId, amount, reason, meta));
      if (!res.ok) return res;
    }
    this._escrowLog.push({ op: 'escrow-in', pilotId, amount, reason, meta, at: this._now() });
    return { ok: true };
  }

  _releaseEscrow(pilotId, amount, reason, meta) {
    if (this._wallet) {
      const res = normalizeWalletResult(this._wallet.credit(pilotId, amount, reason, meta));
      if (!res.ok) return res;
    }
    this._escrowLog.push({ op: 'escrow-out', pilotId, amount, reason, meta, at: this._now() });
    return { ok: true };
  }

  // =========================================================================
  // 1. Rotating NPC Faction Contracts (6 active at Hub, refreshed hourly)
  // =========================================================================

  refreshNpcContracts(nowOverride) {
    const now = Number.isFinite(nowOverride) ? nowOverride : this._now();
    const rotationId = Math.floor(now / this._rotationIntervalMs);
    if (rotationId === this._currentRotationId && this._npcBoard.size === this._npcActiveCount) {
      return { rotated: false, rotationId, contracts: this.getActiveNpcContracts(now) };
    }

    this._currentRotationId = rotationId;
    const windowStart = rotationId * this._rotationIntervalMs;
    const windowEnd = windowStart + this._rotationIntervalMs;
    const rng = seededRng(rotationId ^ 0x517cc1b7);

    // Guarantee at least 1 contract from each of the 4 categories, then fill to npcActiveCount.
    const categories = ['mining', 'salvage', 'fishing', 'combat'];
    const picked = [];
    const usedTemplateIds = new Set();

    for (const cat of categories) {
      const pool = NPC_CONTRACT_TEMPLATES.filter(t => t.category === cat);
      if (pool.length > 0) {
        const chosen = pool[Math.floor(rng() * pool.length) % pool.length];
        picked.push(chosen);
        usedTemplateIds.add(chosen.templateId);
      }
    }

    const remainingPool = NPC_CONTRACT_TEMPLATES.filter(t => !usedTemplateIds.has(t.templateId));
    while (picked.length < this._npcActiveCount && remainingPool.length > 0) {
      const idx = Math.floor(rng() * remainingPool.length) % remainingPool.length;
      const [chosen] = remainingPool.splice(idx, 1);
      picked.push(chosen);
      usedTemplateIds.add(chosen.templateId);
    }

    this._npcBoard.clear();
    for (let i = 0; i < picked.length; i++) {
      const tpl = picked[i];
      const faction = FACTIONS[tpl.factionId];
      const id = `npc_${rotationId}_${i}_${tpl.templateId}`;
      this._npcBoard.set(id, {
        id,
        templateId: tpl.templateId,
        rotationId,
        category: tpl.category,
        factionId: tpl.factionId,
        factionName: faction ? faction.name : tpl.factionId,
        title: tpl.title,
        description: tpl.description,
        sector: tpl.sector,
        target: tpl.target,
        qty: tpl.qty,
        rewards: { ...tpl.rewards },
        postedAt: windowStart,
        expiresAt: windowEnd,
      });
    }

    return { rotated: true, rotationId, contracts: this.getActiveNpcContracts(now) };
  }

  getActiveNpcContracts(nowOverride) {
    const now = Number.isFinite(nowOverride) ? nowOverride : this._now();
    const expectedRotation = Math.floor(now / this._rotationIntervalMs);
    if (expectedRotation !== this._currentRotationId) {
      this.refreshNpcContracts(now);
    }
    return Array.from(this._npcBoard.values()).map(c => ({
      ...c,
      rewards: { ...c.rewards },
      remainingMs: Math.max(0, c.expiresAt - now),
    }));
  }

  acceptNpcContract(pilotId, contractId) {
    if (!pilotId || typeof pilotId !== 'string') return { ok: false, error: 'Valid pilotId is required' };
    const now = this._now();
    this.refreshNpcContracts(now);

    const def = this._npcBoard.get(contractId);
    if (!def) return { ok: false, error: 'NPC contract not found on current Hub board' };

    let pilotMap = this._pilotNpcContracts.get(pilotId);
    if (!pilotMap) {
      pilotMap = new Map();
      this._pilotNpcContracts.set(pilotId, pilotMap);
    }
    const existing = pilotMap.get(contractId);
    if (existing) {
      return { ok: false, error: `Contract already ${existing.status}` };
    }

    const activeCount = Array.from(pilotMap.values()).filter(c => c.status === 'active').length;
    if (activeCount >= 6) {
      return { ok: false, error: 'Maximum of 6 active NPC contracts reached' };
    }

    const entry = {
      id: def.id,
      templateId: def.templateId,
      category: def.category,
      factionId: def.factionId,
      factionName: def.factionName,
      title: def.title,
      sector: def.sector,
      target: def.target,
      qty: def.qty,
      progress: 0,
      rewards: { ...def.rewards },
      status: 'active',
      acceptedAt: now,
      expiresAt: def.expiresAt,
      completedAt: null,
    };
    pilotMap.set(contractId, entry);
    return { ok: true, contract: { ...entry, rewards: { ...entry.rewards } } };
  }

  recordNpcProgress(pilotId, contractId, amount = 1) {
    const pilotMap = this._pilotNpcContracts.get(pilotId);
    if (!pilotMap) return { ok: false, error: 'No accepted NPC contracts for pilot' };
    const entry = pilotMap.get(contractId);
    if (!entry || entry.status !== 'active') return { ok: false, error: 'Active NPC contract not found' };
    if (!Number.isFinite(amount) || amount <= 0) return { ok: false, error: 'Progress amount must be positive' };

    entry.progress = Math.min(entry.qty, entry.progress + Math.floor(amount));
    return {
      ok: true,
      contract: { ...entry, rewards: { ...entry.rewards } },
      readyToComplete: entry.progress >= entry.qty,
    };
  }

  /**
   * Convenience helper: advances all active NPC contracts matching { category, target, sector }.
   */
  recordPilotActivity(pilotId, { category, target, sector, amount = 1 }) {
    const pilotMap = this._pilotNpcContracts.get(pilotId);
    if (!pilotMap || !Number.isFinite(amount) || amount <= 0) return [];
    const updated = [];
    for (const entry of pilotMap.values()) {
      if (entry.status !== 'active') continue;
      if (entry.category !== category) continue;
      if (entry.target !== target && !(entry.target === 'rare-fish' && target === 'rare-fish')) continue;
      if (sector && entry.sector && entry.sector !== sector) continue;
      entry.progress = Math.min(entry.qty, entry.progress + Math.floor(amount));
      updated.push({
        id: entry.id,
        progress: entry.progress,
        qty: entry.qty,
        readyToComplete: entry.progress >= entry.qty,
      });
    }
    return updated;
  }

  completeNpcContract(pilotId, contractId) {
    const pilotMap = this._pilotNpcContracts.get(pilotId);
    if (!pilotMap) return { ok: false, error: 'No accepted NPC contracts for pilot' };
    const entry = pilotMap.get(contractId);
    if (!entry) return { ok: false, error: 'NPC contract not accepted by pilot' };
    if (entry.status !== 'active') return { ok: false, error: `Contract is already ${entry.status}` };
    if (entry.progress < entry.qty) {
      return { ok: false, error: `Contract incomplete (${entry.progress}/${entry.qty})` };
    }

    const now = this._now();
    entry.status = 'completed';
    entry.completedAt = now;

    // Award credits via wallet if present
    if (this._wallet && entry.rewards.credits > 0) {
      const creditRes = normalizeWalletResult(
        this._wallet.credit(pilotId, entry.rewards.credits, 'npc-contract-reward', {
          contractId: entry.id,
          factionId: entry.factionId,
        }),
      );
      if (!creditRes.ok) {
        // Rollback status if wallet credit failed
        entry.status = 'active';
        entry.completedAt = null;
        return creditRes;
      }
    }

    // Update faction reputation
    const newRep = this._addFactionRep(pilotId, entry.factionId, entry.rewards.rep);

    const payout = {
      contractId: entry.id,
      factionId: entry.factionId,
      credits: entry.rewards.credits,
      novaTokens: entry.rewards.novaTokens,
      repGained: entry.rewards.rep,
      totalFactionRep: newRep.rep,
      factionRank: newRep.rank,
    };

    if (this._onRewardAwarded) {
      this._onRewardAwarded(pilotId, payout);
    }

    return { ok: true, payout };
  }

  abandonNpcContract(pilotId, contractId) {
    const pilotMap = this._pilotNpcContracts.get(pilotId);
    if (!pilotMap) return { ok: false, error: 'No accepted NPC contracts for pilot' };
    const entry = pilotMap.get(contractId);
    if (!entry || entry.status !== 'active') return { ok: false, error: 'Active NPC contract not found' };
    entry.status = 'abandoned';
    return { ok: true, contractId };
  }

  _addFactionRep(pilotId, factionId, delta) {
    let map = this._factionRep.get(pilotId);
    if (!map) {
      map = new Map();
      this._factionRep.set(pilotId, map);
    }
    const next = Math.max(0, (map.get(factionId) || 0) + Math.floor(delta));
    map.set(factionId, next);
    return { factionId, rep: next, rank: resolveFactionRank(next) };
  }

  getFactionRep(pilotId) {
    const map = this._factionRep.get(pilotId);
    const out = {};
    for (const fId of Object.keys(FACTIONS)) {
      const rep = map ? map.get(fId) || 0 : 0;
      out[fId] = {
        factionId: fId,
        name: FACTIONS[fId].name,
        rep,
        rank: resolveFactionRank(rep),
      };
    }
    return out;
  }

  // =========================================================================
  // 2. Player-Posted Hauling Jobs (Escrowed)
  // =========================================================================

  postHaulingContract({
    posterId,
    posterName,
    item,
    qty,
    rewardCredits,
    deadlineMs,
    originSector = 'hub',
    destSector = 'hub',
  }) {
    if (!posterId || typeof posterId !== 'string') return { ok: false, error: 'Valid posterId is required' };
    if (!item || typeof item !== 'string') return { ok: false, error: 'Valid item is required' };
    if (!Number.isSafeInteger(qty) || qty <= 0 || qty > 100000) {
      return { ok: false, error: 'qty must be a positive integer (1..100000)' };
    }
    if (!Number.isSafeInteger(rewardCredits) || rewardCredits <= 0 || rewardCredits > 100000000) {
      return { ok: false, error: 'rewardCredits must be a positive integer' };
    }
    if (!Number.isFinite(deadlineMs) || deadlineMs < MIN_DEADLINE_MS || deadlineMs > MAX_DEADLINE_MS) {
      return {
        ok: false,
        error: `deadlineMs must be between ${MIN_DEADLINE_MS} and ${MAX_DEADLINE_MS} ms`,
      };
    }

    const id = `haul_${randomUUID()}`;
    const debitRes = this._debitEscrow(posterId, rewardCredits, 'hauling-escrow', { contractId: id, item, qty });
    if (!debitRes.ok) return debitRes;

    const now = this._now();
    const contract = {
      id,
      kind: 'hauling',
      posterId,
      posterName: posterName || posterId,
      item,
      qty,
      rewardCredits,
      escrowedCredits: rewardCredits,
      originSector,
      destSector,
      status: 'open', // open | accepted | completed | cancelled | expired
      acceptedBy: null,
      acceptedByName: null,
      acceptedAt: null,
      completedAt: null,
      createdAt: now,
      deadlineMs: Math.floor(deadlineMs),
      expiresAt: now + Math.floor(deadlineMs),
    };

    this._haulingContracts.set(id, contract);
    return { ok: true, contract: { ...contract } };
  }

  acceptHaulingContract(pilotId, contractId, pilotName = null) {
    if (!pilotId || typeof pilotId !== 'string') return { ok: false, error: 'Valid pilotId is required' };
    const contract = this._haulingContracts.get(contractId);
    if (!contract) return { ok: false, error: 'Hauling contract not found' };

    const now = this._now();
    if (contract.status === 'open' && now >= contract.expiresAt) {
      this._expireHauling(contract, now);
      return { ok: false, error: 'Hauling contract has expired' };
    }
    if (contract.status !== 'open') {
      return { ok: false, error: `Hauling contract is not open (status: ${contract.status})` };
    }
    // Anti-self-claim guard
    if (contract.posterId === pilotId) {
      return { ok: false, error: 'Cannot accept your own hauling contract' };
    }

    // Atomic state transition
    contract.status = 'accepted';
    contract.acceptedBy = pilotId;
    contract.acceptedByName = pilotName || pilotId;
    contract.acceptedAt = now;
    return { ok: true, contract: { ...contract } };
  }

  completeHaulingContract(pilotId, contractId, delivery = null) {
    if (!pilotId || typeof pilotId !== 'string') return { ok: false, error: 'Valid pilotId is required' };
    const contract = this._haulingContracts.get(contractId);
    if (!contract) return { ok: false, error: 'Hauling contract not found' };

    const now = this._now();
    if (contract.status === 'accepted' && now >= contract.expiresAt) {
      this._expireHauling(contract, now);
      return { ok: false, error: 'Hauling contract has expired' };
    }
    if (contract.status !== 'accepted') {
      return { ok: false, error: `Hauling contract cannot be completed (status: ${contract.status})` };
    }
    if (contract.posterId === pilotId) {
      return { ok: false, error: 'Cannot complete your own hauling contract' };
    }
    if (contract.acceptedBy !== pilotId) {
      return { ok: false, error: 'Hauling contract is assigned to a different pilot' };
    }
    if (delivery) {
      if (delivery.item && delivery.item !== contract.item) {
        return { ok: false, error: `Delivered item mismatch (expected ${contract.item})` };
      }
      if (Number.isFinite(delivery.qty) && delivery.qty < contract.qty) {
        return { ok: false, error: `Insufficient delivered quantity (${delivery.qty}/${contract.qty})` };
      }
    }

    // Atomic settle
    const payout = contract.escrowedCredits;
    contract.status = 'completed';
    contract.escrowedCredits = 0;
    contract.completedAt = now;

    const releaseRes = this._releaseEscrow(pilotId, payout, 'hauling-complete', {
      contractId: contract.id,
      posterId: contract.posterId,
      item: contract.item,
      qty: contract.qty,
    });
    if (!releaseRes.ok) {
      // Rollback
      contract.status = 'accepted';
      contract.escrowedCredits = payout;
      contract.completedAt = null;
      return releaseRes;
    }

    return {
      ok: true,
      contract: { ...contract },
      payoutCredits: payout,
    };
  }

  cancelHaulingContract(posterId, contractId) {
    const contract = this._haulingContracts.get(contractId);
    if (!contract) return { ok: false, error: 'Hauling contract not found' };
    if (contract.posterId !== posterId) {
      return { ok: false, error: 'Only the contract poster can cancel this hauling job' };
    }
    if (contract.status !== 'open') {
      return { ok: false, error: `Cannot cancel hauling contract in status: ${contract.status}` };
    }

    const refund = contract.escrowedCredits;
    contract.status = 'cancelled';
    contract.escrowedCredits = 0;

    if (refund > 0) {
      this._releaseEscrow(posterId, refund, 'hauling-cancel-refund', { contractId: contract.id });
    }
    return { ok: true, contract: { ...contract }, refundedCredits: refund };
  }

  _expireHauling(contract, now) {
    if (contract.status !== 'open' && contract.status !== 'accepted') return false;
    const refund = contract.escrowedCredits;
    contract.status = 'expired';
    contract.escrowedCredits = 0;
    contract.expiredAt = now;
    if (refund > 0) {
      this._releaseEscrow(contract.posterId, refund, 'hauling-expire-refund', { contractId: contract.id });
    }
    return true;
  }

  // =========================================================================
  // 3. Player Bounties (Escrowed + Anti-Self-Claim Guard)
  // =========================================================================

  postBounty({
    posterId,
    posterName,
    targetPilotId,
    targetName,
    rewardCredits,
    reason = '',
    deadlineMs = 24 * HOUR_MS,
  }) {
    if (!posterId || typeof posterId !== 'string') return { ok: false, error: 'Valid posterId is required' };
    if (!targetPilotId || typeof targetPilotId !== 'string')
      return { ok: false, error: 'Valid targetPilotId is required' };
    if (posterId === targetPilotId) {
      return { ok: false, error: 'Cannot place a bounty on yourself' };
    }
    if (!Number.isSafeInteger(rewardCredits) || rewardCredits <= 0 || rewardCredits > 100000000) {
      return { ok: false, error: 'rewardCredits must be a positive integer' };
    }
    if (!Number.isFinite(deadlineMs) || deadlineMs < MIN_DEADLINE_MS || deadlineMs > MAX_DEADLINE_MS) {
      return {
        ok: false,
        error: `deadlineMs must be between ${MIN_DEADLINE_MS} and ${MAX_DEADLINE_MS} ms`,
      };
    }

    const id = `bty_${randomUUID()}`;
    const debitRes = this._debitEscrow(posterId, rewardCredits, 'bounty-escrow', {
      bountyId: id,
      targetPilotId,
    });
    if (!debitRes.ok) return debitRes;

    const now = this._now();
    const bounty = {
      id,
      kind: 'bounty',
      posterId,
      posterName: posterName || posterId,
      targetPilotId,
      targetName: targetName || targetPilotId,
      rewardCredits,
      escrowedCredits: rewardCredits,
      reason: String(reason || '').slice(0, 140),
      status: 'open', // open | claimed | cancelled | expired
      claimedBy: null,
      claimedByName: null,
      claimedAt: null,
      createdAt: now,
      deadlineMs: Math.floor(deadlineMs),
      expiresAt: now + Math.floor(deadlineMs),
    };

    this._bounties.set(id, bounty);
    return { ok: true, bounty: { ...bounty } };
  }

  claimBounty(hunterId, hunterName, bountyId) {
    if (!hunterId || typeof hunterId !== 'string') return { ok: false, error: 'Valid hunterId is required' };
    const bounty = this._bounties.get(bountyId);
    if (!bounty) return { ok: false, error: 'Bounty not found' };

    const now = this._now();
    if (bounty.status === 'open' && now >= bounty.expiresAt) {
      this._expireBounty(bounty, now);
      return { ok: false, error: 'Bounty has expired' };
    }
    if (bounty.status !== 'open') {
      return { ok: false, error: `Bounty is not open (status: ${bounty.status})` };
    }
    // Anti-self-claim guard (neither the poster nor the target can claim the bounty)
    if (hunterId === bounty.posterId) {
      return { ok: false, error: 'Cannot claim a bounty you posted yourself' };
    }
    if (hunterId === bounty.targetPilotId) {
      return { ok: false, error: 'Target pilot cannot claim their own bounty' };
    }

    const payout = bounty.escrowedCredits;
    bounty.status = 'claimed';
    bounty.escrowedCredits = 0;
    bounty.claimedBy = hunterId;
    bounty.claimedByName = hunterName || hunterId;
    bounty.claimedAt = now;

    const releaseRes = this._releaseEscrow(hunterId, payout, 'bounty-claim', {
      bountyId: bounty.id,
      posterId: bounty.posterId,
      targetPilotId: bounty.targetPilotId,
    });
    if (!releaseRes.ok) {
      // Rollback
      bounty.status = 'open';
      bounty.escrowedCredits = payout;
      bounty.claimedBy = null;
      bounty.claimedByName = null;
      bounty.claimedAt = null;
      return releaseRes;
    }

    return {
      ok: true,
      bounty: { ...bounty },
      payoutCredits: payout,
    };
  }

  /**
   * Settle all eligible open bounties on victimId when killed by killerId.
   * Respects anti-self-claim guard (skips any bounty posted by killerId or if killerId === victimId).
   */
  claimBountiesForKill(killerId, killerName, victimId) {
    if (!killerId || !victimId || killerId === victimId) {
      return { ok: true, claimed: [], skipped: [], totalCredits: 0 };
    }
    const now = this._now();
    const claimed = [];
    const skipped = [];
    let totalCredits = 0;

    for (const bounty of this._bounties.values()) {
      if (bounty.status !== 'open' || bounty.targetPilotId !== victimId) continue;
      if (now >= bounty.expiresAt) {
        this._expireBounty(bounty, now);
        continue;
      }
      if (bounty.posterId === killerId) {
        skipped.push({ bountyId: bounty.id, reason: 'self-posted' });
        continue;
      }
      const res = this.claimBounty(killerId, killerName, bounty.id);
      if (res.ok) {
        claimed.push(res.bounty);
        totalCredits += res.payoutCredits;
      }
    }

    return { ok: true, claimed, skipped, totalCredits };
  }

  cancelBounty(posterId, bountyId) {
    const bounty = this._bounties.get(bountyId);
    if (!bounty) return { ok: false, error: 'Bounty not found' };
    if (bounty.posterId !== posterId) {
      return { ok: false, error: 'Only the bounty poster can cancel it' };
    }
    if (bounty.status !== 'open') {
      return { ok: false, error: `Cannot cancel bounty in status: ${bounty.status}` };
    }

    const refund = bounty.escrowedCredits;
    bounty.status = 'cancelled';
    bounty.escrowedCredits = 0;

    if (refund > 0) {
      this._releaseEscrow(posterId, refund, 'bounty-cancel-refund', { bountyId: bounty.id });
    }
    return { ok: true, bounty: { ...bounty }, refundedCredits: refund };
  }

  _expireBounty(bounty, now) {
    if (bounty.status !== 'open') return false;
    const refund = bounty.escrowedCredits;
    bounty.status = 'expired';
    bounty.escrowedCredits = 0;
    bounty.expiredAt = now;
    if (refund > 0) {
      this._releaseEscrow(bounty.posterId, refund, 'bounty-expire-refund', { bountyId: bounty.id });
    }
    return true;
  }

  // =========================================================================
  // 4. Lifecycle Tick & Wire Snapshots
  // =========================================================================

  tick(nowOverride) {
    const now = Number.isFinite(nowOverride) ? nowOverride : this._now();
    const npcRefresh = this.refreshNpcContracts(now);
    const expiredHauling = [];
    const expiredBounties = [];

    for (const contract of this._haulingContracts.values()) {
      if ((contract.status === 'open' || contract.status === 'accepted') && now >= contract.expiresAt) {
        if (this._expireHauling(contract, now)) {
          expiredHauling.push(contract.id);
        }
      }
    }

    for (const bounty of this._bounties.values()) {
      if (bounty.status === 'open' && now >= bounty.expiresAt) {
        if (this._expireBounty(bounty, now)) {
          expiredBounties.push(bounty.id);
        }
      }
    }

    return {
      now,
      npcRotated: npcRefresh.rotated,
      rotationId: npcRefresh.rotationId,
      expiredHauling,
      expiredBounties,
    };
  }

  getHaulingContract(contractId) {
    const c = this._haulingContracts.get(contractId);
    return c ? { ...c } : null;
  }

  getBounty(bountyId) {
    const b = this._bounties.get(bountyId);
    return b ? { ...b } : null;
  }

  getEscrowLog() {
    return this._escrowLog.slice();
  }

  /**
   * Clean wire snapshot of the Hub Contract Board & Bounties for a pilot.
   */
  snapshotBoard(pilotId = null, nowOverride = null) {
    const now = Number.isFinite(nowOverride) ? nowOverride : this._now();
    this.tick(now);

    const npcContracts = this.getActiveNpcContracts(now);
    const nextNpcRefreshAt = (this._currentRotationId + 1) * this._rotationIntervalMs;

    const haulingContracts = Array.from(this._haulingContracts.values())
      .filter(c => c.status === 'open' || (pilotId && (c.posterId === pilotId || c.acceptedBy === pilotId)))
      .map(c => ({
        ...c,
        remainingMs: c.status === 'open' || c.status === 'accepted' ? Math.max(0, c.expiresAt - now) : 0,
      }));

    const bounties = Array.from(this._bounties.values())
      .filter(b => b.status === 'open' || (pilotId && (b.posterId === pilotId || b.targetPilotId === pilotId)))
      .map(b => ({
        ...b,
        remainingMs: b.status === 'open' ? Math.max(0, b.expiresAt - now) : 0,
      }));

    const myNpcContracts = pilotId
      ? Array.from((this._pilotNpcContracts.get(pilotId) || new Map()).values()).map(c => ({
          ...c,
          rewards: { ...c.rewards },
        }))
      : [];

    return {
      timestamp: now,
      rotationId: this._currentRotationId,
      nextNpcRefreshAt,
      npcContracts,
      haulingContracts,
      bounties,
      myNpcContracts,
      factionRep: pilotId ? this.getFactionRep(pilotId) : null,
    };
  }
}

function createContractBoard(options) {
  return new ContractBoard(options);
}

module.exports = {
  HOUR_MS,
  NPC_ACTIVE_COUNT,
  FACTIONS,
  FACTION_RANKS,
  NPC_CONTRACT_TEMPLATES,
  createInMemoryWallet,
  ContractBoard,
  createContractBoard,
};
