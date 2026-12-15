'use strict';

/**
 * QUB3 Update 8 — Living Social Hub 2.0
 * - Atomic direct pilot-to-pilot trade session manager (with anti-scam unlock-on-offer-change)
 * - Pilot Profile Inspection card builder
 * - Multi-channel chat router (global, sector, guild, trade, party) with per-channel rate limiting & history
 *
 * Pure CommonJS, zero external dependencies (Node.js v20+).
 */

function cloneOffer(offer) {
  return {
    credits: offer.credits,
    items: { ...offer.items },
  };
}

function sanitizeOffer(raw = {}) {
  const credits = raw.credits == null ? 0 : Number(raw.credits);
  if (!Number.isInteger(credits) || credits < 0) {
    return { ok: false, error: 'invalid_credits' };
  }

  const items = {};
  if (raw.items != null) {
    if (typeof raw.items !== 'object' || Array.isArray(raw.items)) {
      return { ok: false, error: 'invalid_items' };
    }
    for (const [itemId, qtyRaw] of Object.entries(raw.items)) {
      if (typeof itemId !== 'string' || !itemId.trim()) {
        return { ok: false, error: 'invalid_item_id' };
      }
      const qty = Number(qtyRaw);
      if (!Number.isInteger(qty) || qty < 0) {
        return { ok: false, error: 'invalid_item_qty' };
      }
      if (qty > 0) items[itemId] = qty;
    }
  }

  return { ok: true, offer: { credits, items } };
}

/**
 * Creates an in-memory atomic direct trade session manager.
 */
function createTradeManager() {
  let nextSeq = 1;
  const trades = new Map();
  const activeByPilot = new Map();

  function snapshotTrade(trade) {
    if (!trade) return null;
    return {
      id: trade.id,
      status: trade.status,
      revision: trade.revision,
      createdAt: trade.createdAt,
      updatedAt: trade.updatedAt,
      completedAt: trade.completedAt,
      cancelReason: trade.cancelReason,
      pilots: [trade.pilots[0], trade.pilots[1]],
      sides: {
        [trade.pilots[0]]: {
          offer: cloneOffer(trade.sides[trade.pilots[0]].offer),
          locked: trade.sides[trade.pilots[0]].locked,
          confirmed: trade.sides[trade.pilots[0]].confirmed,
        },
        [trade.pilots[1]]: {
          offer: cloneOffer(trade.sides[trade.pilots[1]].offer),
          locked: trade.sides[trade.pilots[1]].locked,
          confirmed: trade.sides[trade.pilots[1]].confirmed,
        },
      },
    };
  }

  function releasePilots(trade) {
    for (const pid of trade.pilots) {
      if (activeByPilot.get(pid) === trade.id) {
        activeByPilot.delete(pid);
      }
    }
  }

  function proposeTrade(fromPilotId, toPilotId, now = Date.now()) {
    if (!fromPilotId || !toPilotId || typeof fromPilotId !== 'string' || typeof toPilotId !== 'string') {
      return { ok: false, error: 'invalid_pilot' };
    }
    if (fromPilotId === toPilotId) {
      return { ok: false, error: 'cannot_trade_self' };
    }
    if (activeByPilot.has(fromPilotId) || activeByPilot.has(toPilotId)) {
      return { ok: false, error: 'pilot_already_in_trade' };
    }

    const id = `trade_${nextSeq++}`;
    const trade = {
      id,
      status: 'open',
      revision: 1,
      createdAt: now,
      updatedAt: now,
      completedAt: null,
      cancelReason: null,
      pilots: [fromPilotId, toPilotId],
      sides: {
        [fromPilotId]: { offer: { credits: 0, items: {} }, locked: false, confirmed: false },
        [toPilotId]: { offer: { credits: 0, items: {} }, locked: false, confirmed: false },
      },
    };

    trades.set(id, trade);
    activeByPilot.set(fromPilotId, id);
    activeByPilot.set(toPilotId, id);
    return { ok: true, trade: snapshotTrade(trade) };
  }

  function setOffer(tradeId, pilotId, offerInput, now = Date.now()) {
    const trade = trades.get(tradeId);
    if (!trade) return { ok: false, error: 'trade_not_found' };
    if (trade.status !== 'open') return { ok: false, error: 'trade_not_open' };
    if (!trade.sides[pilotId]) return { ok: false, error: 'not_participant' };

    const parsed = sanitizeOffer(offerInput);
    if (!parsed.ok) return parsed;

    trade.sides[pilotId].offer = parsed.offer;
    // Anti-scam safeguard: ANY offer change immediately unlocks and unconfirms BOTH pilots.
    for (const pid of trade.pilots) {
      trade.sides[pid].locked = false;
      trade.sides[pid].confirmed = false;
    }
    trade.revision += 1;
    trade.updatedAt = now;

    return { ok: true, trade: snapshotTrade(trade) };
  }

  function toggleLock(tradeId, pilotId, now = Date.now()) {
    const trade = trades.get(tradeId);
    if (!trade) return { ok: false, error: 'trade_not_found' };
    if (trade.status !== 'open') return { ok: false, error: 'trade_not_open' };
    const side = trade.sides[pilotId];
    if (!side) return { ok: false, error: 'not_participant' };

    side.locked = !side.locked;
    if (!side.locked) {
      // Unlocking resets confirmation on both sides so neither party can be caught off-guard.
      for (const pid of trade.pilots) {
        trade.sides[pid].confirmed = false;
      }
    }
    trade.updatedAt = now;
    return { ok: true, locked: side.locked, trade: snapshotTrade(trade) };
  }

  /**
   * Confirms a locked trade. When both pilots have locked & confirmed,
   * atomically validates and swaps credits + items in `accounts`.
   *
   * `accounts` shape: { [pilotId]: { credits: number, inventory: Record<string, number> } }
   */
  function confirmTrade(tradeId, pilotId, accounts, now = Date.now()) {
    const trade = trades.get(tradeId);
    if (!trade) return { ok: false, error: 'trade_not_found' };
    if (trade.status !== 'open') return { ok: false, error: 'trade_not_open' };
    const side = trade.sides[pilotId];
    if (!side) return { ok: false, error: 'not_participant' };

    const [pA, pB] = trade.pilots;
    const sideA = trade.sides[pA];
    const sideB = trade.sides[pB];

    if (!sideA.locked || !sideB.locked) {
      return { ok: false, error: 'both_must_lock_first', trade: snapshotTrade(trade) };
    }

    side.confirmed = true;
    trade.updatedAt = now;

    if (!sideA.confirmed || !sideB.confirmed) {
      return { ok: true, executed: false, waitingFor: sideA.confirmed ? pB : pA, trade: snapshotTrade(trade) };
    }

    // Both pilots are locked and confirmed -> validate both accounts BEFORE mutating anything.
    const accA = accounts && accounts[pA];
    const accB = accounts && accounts[pB];
    if (!accA || !accB) {
      sideA.confirmed = false;
      sideB.confirmed = false;
      return { ok: false, error: 'missing_account', trade: snapshotTrade(trade) };
    }

    const checkSide = (pid, acc, offer) => {
      const credits = Number(acc.credits) || 0;
      if (credits < offer.credits) {
        return { ok: false, pilotId: pid, reason: 'insufficient_credits' };
      }
      const inv = acc.inventory || {};
      for (const [itemId, qty] of Object.entries(offer.items)) {
        const have = Number(inv[itemId]) || 0;
        if (have < qty) {
          return { ok: false, pilotId: pid, reason: 'insufficient_item', itemId };
        }
      }
      return { ok: true };
    };

    const checkA = checkSide(pA, accA, sideA.offer);
    if (!checkA.ok) {
      sideA.confirmed = false;
      sideB.confirmed = false;
      return { ok: false, error: 'insufficient_assets', detail: checkA, trade: snapshotTrade(trade) };
    }
    const checkB = checkSide(pB, accB, sideB.offer);
    if (!checkB.ok) {
      sideA.confirmed = false;
      sideB.confirmed = false;
      return { ok: false, error: 'insufficient_assets', detail: checkB, trade: snapshotTrade(trade) };
    }

    // Atomic swap (all preconditions verified)
    if (!accA.inventory) accA.inventory = {};
    if (!accB.inventory) accB.inventory = {};

    accA.credits = (Number(accA.credits) || 0) - sideA.offer.credits + sideB.offer.credits;
    accB.credits = (Number(accB.credits) || 0) - sideB.offer.credits + sideA.offer.credits;

    const transferItems = (fromInv, toInv, items) => {
      for (const [itemId, qty] of Object.entries(items)) {
        const nextFrom = (Number(fromInv[itemId]) || 0) - qty;
        if (nextFrom <= 0) delete fromInv[itemId];
        else fromInv[itemId] = nextFrom;
        toInv[itemId] = (Number(toInv[itemId]) || 0) + qty;
      }
    };

    transferItems(accA.inventory, accB.inventory, sideA.offer.items);
    transferItems(accB.inventory, accA.inventory, sideB.offer.items);

    trade.status = 'completed';
    trade.completedAt = now;
    trade.updatedAt = now;
    releasePilots(trade);

    return {
      ok: true,
      executed: true,
      trade: snapshotTrade(trade),
    };
  }

  function cancelTrade(tradeId, pilotId, reason = 'cancelled_by_pilot', now = Date.now()) {
    const trade = trades.get(tradeId);
    if (!trade) return { ok: false, error: 'trade_not_found' };
    if (trade.status !== 'open') return { ok: false, error: 'trade_not_open' };
    if (pilotId && !trade.sides[pilotId]) return { ok: false, error: 'not_participant' };

    trade.status = 'cancelled';
    trade.cancelReason = reason;
    trade.updatedAt = now;
    releasePilots(trade);
    return { ok: true, trade: snapshotTrade(trade) };
  }

  function getTrade(tradeId) {
    return snapshotTrade(trades.get(tradeId));
  }

  function getPilotTrade(pilotId) {
    const id = activeByPilot.get(pilotId);
    return id ? snapshotTrade(trades.get(id)) : null;
  }

  return {
    proposeTrade,
    setOffer,
    toggleLock,
    confirmTrade,
    cancelTrade,
    getTrade,
    getPilotTrade,
  };
}

/**
 * Builds a safe, UI-ready Pilot Profile Inspection Card.
 * Strips sensitive fields (passwordHash, email, tokens, etc.).
 */
function buildInspectCard(pilot = {}, guildTag = null, activeBoons = []) {
  const safeGuildTag =
    typeof guildTag === 'string' && guildTag.trim() ? guildTag.trim().toUpperCase().slice(0, 6) : null;

  const callsign = String(pilot.callsign || pilot.name || 'Unknown Pilot');
  const displayName = safeGuildTag ? `[${safeGuildTag}] ${callsign}` : callsign;

  const rawSkills = pilot.skills && typeof pilot.skills === 'object' ? pilot.skills : {};
  const skills = {
    mining: Math.max(1, Math.floor(Number(rawSkills.mining) || 1)),
    salvage: Math.max(1, Math.floor(Number(rawSkills.salvage) || 1)),
    combat: Math.max(1, Math.floor(Number(rawSkills.combat) || 1)),
    engineering: Math.max(1, Math.floor(Number(rawSkills.engineering) || 1)),
    fishing: Math.max(1, Math.floor(Number(rawSkills.fishing) || 1)),
    hauling: Math.max(1, Math.floor(Number(rawSkills.hauling) || 1)),
  };
  const totalLevel =
    skills.mining + skills.salvage + skills.combat + skills.engineering + skills.fishing + skills.hauling;

  const rawStats = pilot.stats && typeof pilot.stats === 'object' ? pilot.stats : {};
  const kills = Math.max(0, Math.floor(Number(rawStats.kills) || 0));
  const deaths = Math.max(0, Math.floor(Number(rawStats.deaths) || 0));
  const kdr = deaths === 0 ? kills : Math.round((kills / deaths) * 100) / 100;

  const boons = Array.isArray(activeBoons)
    ? activeBoons
        .filter(b => b && (b.id || b.name))
        .map(b => ({
          id: String(b.id || b.name),
          name: String(b.name || b.id),
          effect: String(b.effect || ''),
          expiresAt: typeof b.expiresAt === 'number' ? b.expiresAt : null,
        }))
    : [];

  return {
    pilotId: pilot.id || null,
    callsign,
    displayName,
    guildTag: safeGuildTag,
    title: pilot.title || 'Pilot',
    sector: pilot.sector || 'hub',
    status: pilot.status || 'online',
    ship: {
      hullId: pilot.hull || 'fighter',
      role: pilot.role || 'general',
      tier: Number(pilot.hullTier) || 1,
      modules: Array.isArray(pilot.modules) ? pilot.modules.slice(0, 8) : [],
    },
    skills: { ...skills, totalLevel },
    stats: {
      kills,
      deaths,
      kdr,
      minedCubes: Math.max(0, Math.floor(Number(rawStats.minedCubes) || 0)),
      fishCaught: Math.max(0, Math.floor(Number(rawStats.fishCaught) || 0)),
      playHours: Math.max(0, Math.round((Number(rawStats.playHours) || 0) * 10) / 10),
    },
    activeBoons: boons,
    inspectedAt: Date.now(),
  };
}

const CHAT_CHANNELS = Object.freeze({
  global: Object.freeze({ id: 'global', scoped: false, maxPerWindow: 4, windowMs: 10000, minIntervalMs: 1500 }),
  sector: Object.freeze({ id: 'sector', scoped: true, maxPerWindow: 6, windowMs: 10000, minIntervalMs: 800 }),
  guild: Object.freeze({ id: 'guild', scoped: true, maxPerWindow: 8, windowMs: 10000, minIntervalMs: 500 }),
  trade: Object.freeze({ id: 'trade', scoped: false, maxPerWindow: 2, windowMs: 20000, minIntervalMs: 5000 }),
  party: Object.freeze({ id: 'party', scoped: true, maxPerWindow: 12, windowMs: 10000, minIntervalMs: 300 }),
});

/**
 * Multi-channel chat router with per-channel rate limiting & bounded recent history.
 */
function createChatRouter(options = {}) {
  const historyLimit = Math.max(1, Math.floor(Number(options.historyLimit) || 50));
  const maxMessageLength = Math.max(16, Math.floor(Number(options.maxMessageLength) || 240));
  const channelOverrides = options.channels || {};

  const histories = new Map(); // `${channel}:${scopeKey}` -> Array<Message>
  const rateBuckets = new Map(); // `${channel}:${senderId}` -> Array<timestamp>
  let msgSeq = 1;

  function getChannelConfig(channel) {
    const base = CHAT_CHANNELS[channel];
    if (!base) return null;
    const override = channelOverrides[channel];
    return override ? { ...base, ...override } : base;
  }

  function sendMessage({ channel, senderId, senderName, guildTag = null, text, scopeId = null, now = Date.now() }) {
    const cfg = getChannelConfig(channel);
    if (!cfg) return { ok: false, error: 'unknown_channel' };
    if (!senderId || typeof senderId !== 'string') return { ok: false, error: 'invalid_sender' };
    if (cfg.scoped && (!scopeId || typeof scopeId !== 'string')) {
      return { ok: false, error: 'scope_required' };
    }

    const cleaned = String(text == null ? '' : text)
      .replace(/\s+/g, ' ')
      .trim();
    if (!cleaned) return { ok: false, error: 'empty_message' };
    const clipped = cleaned.slice(0, maxMessageLength);

    // Rate limiting check (per sender, per channel)
    const bucketKey = `${channel}:${senderId}`;
    const timestamps = (rateBuckets.get(bucketKey) || []).filter(t => now - t < cfg.windowMs);

    if (timestamps.length > 0) {
      const sinceLast = now - timestamps[timestamps.length - 1];
      if (sinceLast < cfg.minIntervalMs) {
        rateBuckets.set(bucketKey, timestamps);
        return {
          ok: false,
          error: 'rate_limited',
          retryAfterMs: cfg.minIntervalMs - sinceLast,
        };
      }
    }
    if (timestamps.length >= cfg.maxPerWindow) {
      const oldest = timestamps[0];
      rateBuckets.set(bucketKey, timestamps);
      return {
        ok: false,
        error: 'rate_limited',
        retryAfterMs: Math.max(1, cfg.windowMs - (now - oldest)),
      };
    }

    timestamps.push(now);
    rateBuckets.set(bucketKey, timestamps);

    const scopeKey = cfg.scoped ? scopeId : 'all';
    const historyKey = `${channel}:${scopeKey}`;
    const list = histories.get(historyKey) || [];

    const message = {
      id: `msg_${msgSeq++}`,
      channel,
      scopeId: cfg.scoped ? scopeId : null,
      senderId,
      senderName: String(senderName || senderId),
      guildTag: typeof guildTag === 'string' && guildTag.trim() ? guildTag.trim().toUpperCase().slice(0, 6) : null,
      text: clipped,
      timestamp: now,
    };

    list.push(message);
    if (list.length > historyLimit) {
      list.splice(0, list.length - historyLimit);
    }
    histories.set(historyKey, list);

    return { ok: true, message };
  }

  function getHistory(channel, scopeId = null, limit = historyLimit) {
    const cfg = getChannelConfig(channel);
    if (!cfg) return [];
    const scopeKey = cfg.scoped ? scopeId : 'all';
    if (cfg.scoped && !scopeKey) return [];
    const list = histories.get(`${channel}:${scopeKey}`) || [];
    const n = Math.max(0, Math.floor(Number(limit) || historyLimit));
    return n === 0 ? [] : list.slice(-n).map(m => ({ ...m }));
  }

  return {
    channels: Object.keys(CHAT_CHANNELS),
    sendMessage,
    getHistory,
  };
}

module.exports = {
  createTradeManager,
  buildInspectCard,
  CHAT_CHANNELS,
  createChatRouter,
};
