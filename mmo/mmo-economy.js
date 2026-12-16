'use strict';

/**
 * QUB3 Phase 5 — MMO Economy, Gear Exchange, Guild Hall Buffs & Seasonal Leaderboards
 * Pure CommonJS, zero external dependencies.
 *
 * Modules:
 *   1. GearExchange          — Player-to-player rolled gear marketplace (Uncommon+ / god-roll, 5% fee, 48h TTL, WAL-backed)
 *   2. GuildHallService      — 5 upgradeable Guild Hall facilities (Tier 1-3) granting passive guild-wide buffs & Prestige
 *   3. SeasonalLeaderboards  — 5 quarterly seasonal leaderboards (YYYY-Q#) with max/add scoring & seasonal reward titles
 */

const crypto = require('crypto');

// ---------------------------------------------------------------------------
// Shared Helpers
// ---------------------------------------------------------------------------

function deepClone(value) {
  if (value === null || value === undefined || typeof value !== 'object') {
    return value;
  }
  return JSON.parse(JSON.stringify(value));
}

function makeId(prefix) {
  return `${prefix}_${Date.now().toString(36)}_${crypto.randomBytes(4).toString('hex')}`;
}

function isWalLike(obj) {
  return Boolean(
    obj &&
    typeof obj === 'object' &&
    typeof obj.get === 'function' &&
    typeof obj.set === 'function' &&
    typeof obj.values === 'function',
  );
}

function ensureWalTable(walDb, tableName) {
  if (!isWalLike(walDb)) return false;
  if (walDb.tables && typeof walDb.tables === 'object') {
    if (!Object.prototype.hasOwnProperty.call(walDb.tables, tableName)) {
      walDb.tables[tableName] = Object.create(null);
      if (Array.isArray(walDb.tableNames) && !walDb.tableNames.includes(tableName)) {
        walDb.tableNames.push(tableName);
      }
    }
  }
  return true;
}

function runInTx(walDb, fn) {
  if (walDb && typeof walDb.transaction === 'function') {
    return walDb.transaction(fn);
  }
  return fn(walDb);
}

function roundMult(val) {
  return Math.round(val * 10000) / 10000;
}

// ---------------------------------------------------------------------------
// 1. Rolled Gear Player Exchange
// ---------------------------------------------------------------------------

const MARKET_FEE_RATE = 0.05;
const LISTING_TTL_MS = 48 * 60 * 60 * 1000; // 48 hours
const GEAR_EXCHANGE_TABLE = 'gear_exchange';

const LISTABLE_RARITIES = Object.freeze(['uncommon', 'rare', 'exotic', 'legendary', 'ascended', 'unique']);

const LISTABLE_RARITY_SET = new Set(LISTABLE_RARITIES);

function normalizeRarity(raw) {
  if (typeof raw !== 'string') return '';
  return raw.trim().toLowerCase();
}

function normalizeSlot(raw) {
  if (typeof raw !== 'string') return '';
  return raw.trim().toLowerCase();
}

function isGodRollItem(item) {
  if (!item || typeof item !== 'object') return false;
  if (item.godRoll === true || item.isGodRoll === true) return true;
  const r = normalizeRarity(item.rarity);
  return r === 'ascended' || r === 'unique';
}

function matchesSearch(listing, query) {
  if (!query) return true;
  const q = String(query).trim().toLowerCase();
  if (!q) return true;
  const item = listing.item || {};
  if (typeof item.name === 'string' && item.name.toLowerCase().includes(q)) return true;
  if (typeof item.slot === 'string' && item.slot.toLowerCase().includes(q)) return true;
  if (typeof item.rarity === 'string' && item.rarity.toLowerCase().includes(q)) return true;
  if (typeof listing.sellerName === 'string' && listing.sellerName.toLowerCase().includes(q)) return true;
  if (Array.isArray(item.perks)) {
    for (const perk of item.perks) {
      if (!perk || typeof perk !== 'object') continue;
      if (typeof perk.name === 'string' && perk.name.toLowerCase().includes(q)) return true;
      if (typeof perk.id === 'string' && perk.id.toLowerCase().includes(q)) return true;
      if (typeof perk.desc === 'string' && perk.desc.toLowerCase().includes(q)) return true;
    }
  }
  return false;
}

class GearExchange {
  /**
   * @param {object} [options] - Either `{ walDb, feeRate, ttlMs, tableName, nowFn }` or a `WalDatabase` instance.
   */
  constructor(options = {}) {
    const opts = isWalLike(options) ? { walDb: options } : options || {};
    this.walDb = isWalLike(opts.walDb) ? opts.walDb : null;
    this.tableName =
      typeof opts.tableName === 'string' && opts.tableName.trim() ? opts.tableName.trim() : GEAR_EXCHANGE_TABLE;
    this.feeRate =
      typeof opts.feeRate === 'number' && opts.feeRate >= 0 && opts.feeRate < 1 ? opts.feeRate : MARKET_FEE_RATE;
    this.ttlMs = typeof opts.ttlMs === 'number' && opts.ttlMs > 0 ? Math.floor(opts.ttlMs) : LISTING_TTL_MS;
    this._now = typeof opts.nowFn === 'function' ? opts.nowFn : () => Date.now();

    this._listings = new Map();

    if (this.walDb && ensureWalTable(this.walDb, this.tableName)) {
      const stored = this.walDb.values(this.tableName);
      for (const row of stored) {
        if (row && typeof row === 'object' && typeof row.id === 'string') {
          this._listings.set(row.id, deepClone(row));
        }
      }
    }
  }

  _persistListing(listing, tx) {
    if (!this.walDb) return;
    ensureWalTable(this.walDb, this.tableName);
    const target = tx || this.walDb;
    target.set(this.tableName, listing.id, listing);
  }

  _hasActiveItemId(itemId) {
    for (const listing of this._listings.values()) {
      if (listing.status === 'active' && listing.item && listing.item.id === itemId) {
        return true;
      }
    }
    return false;
  }

  getListing(listingId) {
    if (typeof listingId !== 'string' || !listingId) return null;
    const found = this._listings.get(listingId);
    return found ? deepClone(found) : null;
  }

  /**
   * List a non-equipped Uncommon+ (or god-roll) gear item for Credits.
   */
  listItem({ sellerId, sellerName, item, price, now } = {}) {
    const ts = typeof now === 'number' && Number.isFinite(now) ? now : this._now();

    if (sellerId === undefined || sellerId === null || String(sellerId).trim() === '') {
      return { ok: false, code: 'INVALID_SELLER', error: 'sellerId is required' };
    }
    if (!item || typeof item !== 'object') {
      return { ok: false, code: 'INVALID_ITEM', error: 'item must be an object' };
    }
    if (typeof item.id !== 'string' || item.id.trim() === '') {
      return { ok: false, code: 'INVALID_ITEM', error: 'item.id must be a non-empty string' };
    }
    if (typeof item.name !== 'string' || item.name.trim() === '') {
      return { ok: false, code: 'INVALID_ITEM', error: 'item.name must be a non-empty string' };
    }
    const slot = normalizeSlot(item.slot);
    if (!slot) {
      return { ok: false, code: 'INVALID_ITEM', error: 'item.slot must be a non-empty string' };
    }
    if (item.equipped === true) {
      return { ok: false, code: 'ITEM_EQUIPPED', error: 'Equipped items cannot be listed on the Gear Exchange' };
    }
    if (item.soulbound === true) {
      return { ok: false, code: 'ITEM_SOULBOUND', error: 'Soulbound items cannot be listed on the Gear Exchange' };
    }

    const rarity = normalizeRarity(item.rarity);
    const godRoll = isGodRollItem(item);
    if (!LISTABLE_RARITY_SET.has(rarity) && !godRoll) {
      return {
        ok: false,
        code: 'RARITY_TOO_LOW',
        error: 'Only Uncommon+ or god-roll gear can be listed on the Gear Exchange',
      };
    }

    if (typeof price !== 'number' || !Number.isInteger(price) || price <= 0) {
      return { ok: false, code: 'INVALID_PRICE', error: 'price must be a positive integer' };
    }

    if (this._hasActiveItemId(item.id)) {
      return { ok: false, code: 'ALREADY_LISTED', error: 'Item is already actively listed' };
    }

    const clonedItem = deepClone(item);
    clonedItem.slot = slot;
    if (rarity) clonedItem.rarity = rarity;

    const listing = {
      id: makeId('gex'),
      sellerId: String(sellerId),
      sellerName: typeof sellerName === 'string' && sellerName.trim() ? sellerName.trim() : String(sellerId),
      item: clonedItem,
      price,
      feeRate: this.feeRate,
      godRoll,
      status: 'active',
      createdAt: ts,
      expiresAt: ts + this.ttlMs,
      buyerId: null,
      soldAt: null,
      fee: 0,
      sellerProceeds: 0,
      cancelledAt: null,
      expiredAt: null,
    };

    runInTx(this.walDb, tx => {
      this._persistListing(listing, tx);
      this._listings.set(listing.id, listing);
    });

    return { ok: true, listing: deepClone(listing) };
  }

  /**
   * Atomically purchase an active listing. Deducts 5% market fee from seller proceeds.
   */
  buyItem({ listingId, buyerId, buyerCredits, now } = {}) {
    const ts = typeof now === 'number' && Number.isFinite(now) ? now : this._now();

    if (typeof listingId !== 'string' || !listingId) {
      return { ok: false, code: 'LISTING_NOT_FOUND', error: 'Listing not found' };
    }
    if (buyerId === undefined || buyerId === null || String(buyerId).trim() === '') {
      return { ok: false, code: 'INVALID_BUYER', error: 'buyerId is required' };
    }
    if (typeof buyerCredits !== 'number' || !Number.isFinite(buyerCredits) || buyerCredits < 0) {
      return { ok: false, code: 'INVALID_CREDITS', error: 'buyerCredits must be a non-negative number' };
    }

    const listing = this._listings.get(listingId);
    if (!listing) {
      return { ok: false, code: 'LISTING_NOT_FOUND', error: 'Listing not found' };
    }
    if (listing.status !== 'active') {
      return { ok: false, code: 'LISTING_NOT_ACTIVE', error: `Listing is already ${listing.status}` };
    }

    if (ts >= listing.expiresAt) {
      const expired = deepClone(listing);
      expired.status = 'expired';
      expired.expiredAt = ts;
      runInTx(this.walDb, tx => {
        this._persistListing(expired, tx);
        this._listings.set(expired.id, expired);
      });
      return { ok: false, code: 'LISTING_EXPIRED', error: 'Listing has expired' };
    }

    const buyerKey = String(buyerId);
    if (buyerKey === listing.sellerId) {
      return { ok: false, code: 'CANNOT_BUY_OWN_LISTING', error: 'Seller cannot purchase their own listing' };
    }
    if (buyerCredits < listing.price) {
      return { ok: false, code: 'INSUFFICIENT_CREDITS', error: 'Buyer has insufficient credits' };
    }

    const fee = Math.floor(listing.price * listing.feeRate);
    const sellerProceeds = listing.price - fee;

    const updated = deepClone(listing);
    updated.status = 'sold';
    updated.buyerId = buyerKey;
    updated.soldAt = ts;
    updated.fee = fee;
    updated.sellerProceeds = sellerProceeds;

    runInTx(this.walDb, tx => {
      this._persistListing(updated, tx);
      this._listings.set(updated.id, updated);
    });

    return {
      ok: true,
      listing: deepClone(updated),
      item: deepClone(updated.item),
      price: updated.price,
      fee,
      sellerProceeds,
      buyerRemainingCredits: buyerCredits - updated.price,
    };
  }

  /**
   * Atomically cancel an active listing by its seller.
   */
  cancelListing({ listingId, sellerId, now } = {}) {
    const ts = typeof now === 'number' && Number.isFinite(now) ? now : this._now();

    if (typeof listingId !== 'string' || !listingId) {
      return { ok: false, code: 'LISTING_NOT_FOUND', error: 'Listing not found' };
    }
    if (sellerId === undefined || sellerId === null || String(sellerId).trim() === '') {
      return { ok: false, code: 'INVALID_SELLER', error: 'sellerId is required' };
    }

    const listing = this._listings.get(listingId);
    if (!listing) {
      return { ok: false, code: 'LISTING_NOT_FOUND', error: 'Listing not found' };
    }
    if (listing.status !== 'active') {
      return { ok: false, code: 'LISTING_NOT_ACTIVE', error: `Listing is already ${listing.status}` };
    }
    if (String(sellerId) !== listing.sellerId) {
      return { ok: false, code: 'NOT_SELLER', error: 'Only the listing seller can cancel this listing' };
    }

    const updated = deepClone(listing);
    updated.status = 'cancelled';
    updated.cancelledAt = ts;

    runInTx(this.walDb, tx => {
      this._persistListing(updated, tx);
      this._listings.set(updated.id, updated);
    });

    return {
      ok: true,
      listing: deepClone(updated),
      item: deepClone(updated.item),
    };
  }

  /**
   * Browse active, non-expired listings with optional slot, rarity, search, price, and seller filters.
   */
  browse({ slot, rarity, search, minPrice, maxPrice, sellerId, sortBy, now } = {}) {
    const ts = typeof now === 'number' && Number.isFinite(now) ? now : this._now();
    const wantSlot = normalizeSlot(slot);
    const wantRarity = normalizeRarity(rarity);
    const wantSeller = sellerId !== undefined && sellerId !== null && String(sellerId) !== '' ? String(sellerId) : null;

    const results = [];
    for (const listing of this._listings.values()) {
      if (listing.status !== 'active') continue;
      if (ts >= listing.expiresAt) continue;

      if (wantSlot && normalizeSlot(listing.item.slot) !== wantSlot) continue;
      if (wantRarity && normalizeRarity(listing.item.rarity) !== wantRarity) continue;
      if (wantSeller && listing.sellerId !== wantSeller) continue;
      if (typeof minPrice === 'number' && Number.isFinite(minPrice) && listing.price < minPrice) continue;
      if (typeof maxPrice === 'number' && Number.isFinite(maxPrice) && listing.price > maxPrice) continue;
      if (search && !matchesSearch(listing, search)) continue;

      results.push(deepClone(listing));
    }

    if (sortBy === 'price_asc') {
      results.sort((a, b) => a.price - b.price || a.createdAt - b.createdAt);
    } else if (sortBy === 'price_desc') {
      results.sort((a, b) => b.price - a.price || a.createdAt - b.createdAt);
    } else {
      results.sort((a, b) => b.createdAt - a.createdAt || a.id.localeCompare(b.id));
    }

    return results;
  }

  /**
   * Atomically expire all active listings whose 48h TTL has elapsed at `now`.
   */
  tickExpiry(now = this._now()) {
    const ts = typeof now === 'number' && Number.isFinite(now) ? now : this._now();
    const toExpire = [];

    for (const listing of this._listings.values()) {
      if (listing.status === 'active' && ts >= listing.expiresAt) {
        toExpire.push(listing);
      }
    }

    if (toExpire.length === 0) {
      return { expiredCount: 0, expired: [] };
    }

    const expiredRecords = [];
    runInTx(this.walDb, tx => {
      for (const listing of toExpire) {
        const updated = deepClone(listing);
        updated.status = 'expired';
        updated.expiredAt = ts;
        this._persistListing(updated, tx);
        this._listings.set(updated.id, updated);
        expiredRecords.push({
          listingId: updated.id,
          sellerId: updated.sellerId,
          item: deepClone(updated.item),
          listing: deepClone(updated),
        });
      }
    });

    return {
      expiredCount: expiredRecords.length,
      expired: expiredRecords,
    };
  }
}

// ---------------------------------------------------------------------------
// 2. Guild Hall Upgrades & Passive Buffs
// ---------------------------------------------------------------------------

const GUILD_HALL_TABLE = 'guild_halls';
const MAX_FACILITY_TIER = 3;

const GUILD_HALL_UPGRADES = Object.freeze({
  mining_bay: Object.freeze({
    id: 'mining_bay',
    name: 'Mining Bay',
    description: 'Increases guild-wide Mining Yield.',
    maxTier: MAX_FACILITY_TIER,
    tiers: Object.freeze([
      Object.freeze({
        tier: 1,
        cost: 5000,
        bonusPct: 5,
        prestige: 100,
        buffs: Object.freeze({ miningYieldMult: 1.05 }),
      }),
      Object.freeze({
        tier: 2,
        cost: 15000,
        bonusPct: 10,
        prestige: 300,
        buffs: Object.freeze({ miningYieldMult: 1.1 }),
      }),
      Object.freeze({
        tier: 3,
        cost: 40000,
        bonusPct: 15,
        prestige: 600,
        buffs: Object.freeze({ miningYieldMult: 1.15 }),
      }),
    ]),
  }),
  war_room: Object.freeze({
    id: 'war_room',
    name: 'War Room',
    description: 'Increases guild-wide WvW Warfront XP and Boss Damage.',
    maxTier: MAX_FACILITY_TIER,
    tiers: Object.freeze([
      Object.freeze({
        tier: 1,
        cost: 6000,
        bonusPct: 5,
        prestige: 100,
        buffs: Object.freeze({ wvwXpMult: 1.05, bossDamageMult: 1.05 }),
      }),
      Object.freeze({
        tier: 2,
        cost: 18000,
        bonusPct: 10,
        prestige: 300,
        buffs: Object.freeze({ wvwXpMult: 1.1, bossDamageMult: 1.1 }),
      }),
      Object.freeze({
        tier: 3,
        cost: 45000,
        bonusPct: 15,
        prestige: 600,
        buffs: Object.freeze({ wvwXpMult: 1.15, bossDamageMult: 1.15 }),
      }),
    ]),
  }),
  anglers_dock: Object.freeze({
    id: 'anglers_dock',
    name: "Angler's Dock",
    description: 'Increases guild-wide Fishing Luck.',
    maxTier: MAX_FACILITY_TIER,
    tiers: Object.freeze([
      Object.freeze({
        tier: 1,
        cost: 5000,
        bonusPct: 5,
        prestige: 100,
        buffs: Object.freeze({ fishingLuckMult: 1.05 }),
      }),
      Object.freeze({
        tier: 2,
        cost: 15000,
        bonusPct: 10,
        prestige: 300,
        buffs: Object.freeze({ fishingLuckMult: 1.1 }),
      }),
      Object.freeze({
        tier: 3,
        cost: 40000,
        bonusPct: 15,
        prestige: 600,
        buffs: Object.freeze({ fishingLuckMult: 1.15 }),
      }),
    ]),
  }),
  warp_beacon: Object.freeze({
    id: 'warp_beacon',
    name: 'Warp Beacon',
    description: 'Increases guild-wide Pilot XP Gain.',
    maxTier: MAX_FACILITY_TIER,
    tiers: Object.freeze([
      Object.freeze({ tier: 1, cost: 6000, bonusPct: 5, prestige: 100, buffs: Object.freeze({ pilotXpMult: 1.05 }) }),
      Object.freeze({ tier: 2, cost: 18000, bonusPct: 10, prestige: 300, buffs: Object.freeze({ pilotXpMult: 1.1 }) }),
      Object.freeze({ tier: 3, cost: 45000, bonusPct: 15, prestige: 600, buffs: Object.freeze({ pilotXpMult: 1.15 }) }),
    ]),
  }),
  loot_vault: Object.freeze({
    id: 'loot_vault',
    name: 'Loot Vault',
    description: 'Increases guild-wide Rare & Exotic Drop Luck.',
    maxTier: MAX_FACILITY_TIER,
    tiers: Object.freeze([
      Object.freeze({
        tier: 1,
        cost: 7500,
        bonusPct: 5,
        prestige: 100,
        buffs: Object.freeze({ rareDropLuckMult: 1.05 }),
      }),
      Object.freeze({
        tier: 2,
        cost: 20000,
        bonusPct: 10,
        prestige: 300,
        buffs: Object.freeze({ rareDropLuckMult: 1.1 }),
      }),
      Object.freeze({
        tier: 3,
        cost: 50000,
        bonusPct: 15,
        prestige: 600,
        buffs: Object.freeze({ rareDropLuckMult: 1.15 }),
      }),
    ]),
  }),
});

const FACILITY_IDS = Object.freeze(Object.keys(GUILD_HALL_UPGRADES));

function computeHallBuffs(hall) {
  const facilities = hall.facilities || {};
  let miningYieldMult = 1;
  let wvwXpMult = 1;
  let bossDamageMult = 1;
  let fishingLuckMult = 1;
  let pilotXpMult = 1;
  let rareDropLuckMult = 1;
  let prestige = 0;
  let totalTiers = 0;

  for (const facilityId of FACILITY_IDS) {
    const tier = Math.max(0, Math.min(MAX_FACILITY_TIER, Math.floor(Number(facilities[facilityId]) || 0)));
    totalTiers += tier;
    if (tier <= 0) continue;

    const def = GUILD_HALL_UPGRADES[facilityId];
    const tierDef = def.tiers[tier - 1];
    if (!tierDef) continue;

    prestige += tierDef.prestige;
    const b = tierDef.buffs;
    if (b.miningYieldMult) miningYieldMult = roundMult(miningYieldMult * b.miningYieldMult);
    if (b.wvwXpMult) wvwXpMult = roundMult(wvwXpMult * b.wvwXpMult);
    if (b.bossDamageMult) bossDamageMult = roundMult(bossDamageMult * b.bossDamageMult);
    if (b.fishingLuckMult) fishingLuckMult = roundMult(fishingLuckMult * b.fishingLuckMult);
    if (b.pilotXpMult) pilotXpMult = roundMult(pilotXpMult * b.pilotXpMult);
    if (b.rareDropLuckMult) rareDropLuckMult = roundMult(rareDropLuckMult * b.rareDropLuckMult);
  }

  return {
    guildId: hall.guildId,
    miningYieldMult,
    wvwXpMult,
    bossDamageMult,
    fishingLuckMult,
    pilotXpMult,
    rareDropLuckMult,
    prestige,
    totalTiers,
    maxTotalTiers: FACILITY_IDS.length * MAX_FACILITY_TIER,
    facilities: deepClone(facilities),
  };
}

class GuildHallService {
  /**
   * @param {object} [options] - Either `{ walDb, tableName, nowFn }` or a `WalDatabase` instance.
   */
  constructor(options = {}) {
    const opts = isWalLike(options) ? { walDb: options } : options || {};
    this.walDb = isWalLike(opts.walDb) ? opts.walDb : null;
    this.tableName =
      typeof opts.tableName === 'string' && opts.tableName.trim() ? opts.tableName.trim() : GUILD_HALL_TABLE;
    this._now = typeof opts.nowFn === 'function' ? opts.nowFn : () => Date.now();
    this._halls = new Map();

    if (this.walDb && ensureWalTable(this.walDb, this.tableName)) {
      const stored = this.walDb.values(this.tableName);
      for (const row of stored) {
        if (row && typeof row === 'object' && typeof row.guildId === 'string') {
          this._halls.set(row.guildId, deepClone(row));
        }
      }
    }
  }

  _persistHall(hall, tx) {
    if (!this.walDb) return;
    ensureWalTable(this.walDb, this.tableName);
    const target = tx || this.walDb;
    target.set(this.tableName, hall.guildId, hall);
  }

  _getOrCreateHall(guildId) {
    const gid = String(guildId || '').trim();
    if (!gid) {
      throw new Error('guildId must be a non-empty string');
    }
    let hall = this._halls.get(gid);
    if (!hall) {
      const facilities = {};
      for (const fid of FACILITY_IDS) {
        facilities[fid] = 0;
      }
      hall = {
        guildId: gid,
        facilities,
        totalInvestedCredits: 0,
        prestige: 0,
        updatedAt: this._now(),
      };
      this._halls.set(gid, hall);
    }
    return hall;
  }

  getHall(guildId) {
    const hall = this._getOrCreateHall(guildId);
    const buffs = computeHallBuffs(hall);
    hall.prestige = buffs.prestige;
    return deepClone(hall);
  }

  /**
   * Upgrade a Guild Hall facility by 1 tier using Guild Vault credits.
   */
  upgradeFacility(guildId, facilityId, vaultCredits) {
    const gid = String(guildId || '').trim();
    if (!gid) {
      return {
        ok: false,
        code: 'INVALID_GUILD',
        error: 'guildId must be a non-empty string',
        cost: 0,
        newTier: 0,
        hall: null,
        buffs: null,
      };
    }

    const hall = this._getOrCreateHall(gid);
    const currentBuffs = computeHallBuffs(hall);
    const def = GUILD_HALL_UPGRADES[facilityId];

    if (!def) {
      return {
        ok: false,
        code: 'UNKNOWN_FACILITY',
        error: `Unknown Guild Hall facility: ${String(facilityId)}`,
        cost: 0,
        newTier: 0,
        hall: deepClone(hall),
        buffs: currentBuffs,
      };
    }

    const currentTier = hall.facilities[facilityId] || 0;
    if (currentTier >= def.maxTier) {
      return {
        ok: false,
        code: 'MAX_TIER_REACHED',
        error: `${def.name} is already at maximum tier (${def.maxTier})`,
        cost: 0,
        newTier: currentTier,
        hall: deepClone(hall),
        buffs: currentBuffs,
      };
    }

    const nextTierDef = def.tiers[currentTier];
    const cost = nextTierDef.cost;
    const credits = Number(vaultCredits);

    if (!Number.isFinite(credits) || credits < cost) {
      return {
        ok: false,
        code: 'INSUFFICIENT_VAULT_CREDITS',
        error: `Requires ${cost} Guild Vault credits (available: ${Number.isFinite(credits) ? credits : 0})`,
        cost,
        newTier: currentTier,
        hall: deepClone(hall),
        buffs: currentBuffs,
      };
    }

    const updated = deepClone(hall);
    updated.facilities[facilityId] = nextTierDef.tier;
    updated.totalInvestedCredits += cost;
    updated.updatedAt = this._now();

    const buffs = computeHallBuffs(updated);
    updated.prestige = buffs.prestige;

    runInTx(this.walDb, tx => {
      this._persistHall(updated, tx);
      this._halls.set(gid, updated);
    });

    return {
      ok: true,
      cost,
      newTier: nextTierDef.tier,
      remainingVaultCredits: credits - cost,
      hall: deepClone(updated),
      buffs,
    };
  }

  getGuildBuffs(guildId) {
    const hall = this._getOrCreateHall(guildId);
    return computeHallBuffs(hall);
  }
}

// ---------------------------------------------------------------------------
// 3. Seasonal MMO Leaderboards
// ---------------------------------------------------------------------------

const LEADERBOARD_TABLE = 'seasonal_leaderboards';

const LEADERBOARD_CATEGORIES = Object.freeze([
  'pilot_level',
  'world_bosses',
  'wvw_score',
  'instance_clears',
  'guild_prestige',
]);

const LEADERBOARD_CATEGORY_SET = new Set(LEADERBOARD_CATEGORIES);

const SEASON_REWARD_TITLES = Object.freeze({
  pilot_level: Object.freeze({
    rank1: 'Apex Navigator',
    top3: 'Starfarer Elite',
    top10: 'Veteran Pilot',
  }),
  world_bosses: Object.freeze({
    rank1: 'Titanbane Sovereign',
    top3: 'Leviathan Hunter',
    top10: 'Worldbreaker',
  }),
  wvw_score: Object.freeze({
    rank1: 'Warfront Overlord',
    top3: 'Sector Commander',
    top10: 'Frontline Ace',
  }),
  instance_clears: Object.freeze({
    rank1: 'Rift Conqueror',
    top3: 'Strike Vanguard',
    top10: 'Dungeon Delver',
  }),
  guild_prestige: Object.freeze({
    rank1: 'Grand Citadel',
    top3: 'Ascendant Order',
    top10: 'Renowned Guild',
  }),
});

function getSeasonKey(dateOrMs = Date.now()) {
  const d = dateOrMs instanceof Date ? dateOrMs : new Date(dateOrMs);
  const year = d.getUTCFullYear();
  const quarter = Math.floor(d.getUTCMonth() / 3) + 1;
  return `${year}-Q${quarter}`;
}

function rewardTitleForRank(category, rank) {
  const titles = SEASON_REWARD_TITLES[category];
  if (!titles || !Number.isInteger(rank) || rank < 1) return null;
  if (rank === 1) return titles.rank1;
  if (rank <= 3) return titles.top3;
  if (rank <= 10) return titles.top10;
  return null;
}

class SeasonalLeaderboards {
  /**
   * @param {object} [options] - Either `{ walDb, seasonKey, tableName, nowFn }` or a `WalDatabase` instance.
   */
  constructor(options = {}) {
    const opts = isWalLike(options) ? { walDb: options } : options || {};
    this.walDb = isWalLike(opts.walDb) ? opts.walDb : null;
    this.tableName =
      typeof opts.tableName === 'string' && opts.tableName.trim() ? opts.tableName.trim() : LEADERBOARD_TABLE;
    this._now = typeof opts.nowFn === 'function' ? opts.nowFn : () => Date.now();
    this._fixedSeasonKey =
      typeof opts.seasonKey === 'string' && /^\d{4}-Q[1-4]$/.test(opts.seasonKey.trim()) ? opts.seasonKey.trim() : null;

    // Map<seasonKey, Map<category, Map<entryId, entry>>>
    this._seasons = new Map();

    if (this.walDb && ensureWalTable(this.walDb, this.tableName)) {
      const stored = this.walDb.values(this.tableName);
      for (const row of stored) {
        if (!row || typeof row !== 'object') continue;
        if (!LEADERBOARD_CATEGORY_SET.has(row.category)) continue;
        if (typeof row.seasonKey !== 'string' || typeof row.entryId !== 'string') continue;
        const catMap = this._ensureCategoryMap(row.seasonKey, row.category);
        catMap.set(row.entryId, deepClone(row));
      }
    }
  }

  getCurrentSeasonKey() {
    return this._fixedSeasonKey || getSeasonKey(this._now());
  }

  _ensureCategoryMap(seasonKey, category) {
    let seasonMap = this._seasons.get(seasonKey);
    if (!seasonMap) {
      seasonMap = new Map();
      for (const cat of LEADERBOARD_CATEGORIES) {
        seasonMap.set(cat, new Map());
      }
      this._seasons.set(seasonKey, seasonMap);
    }
    return seasonMap.get(category);
  }

  _persistRow(row, tx) {
    if (!this.walDb) return;
    ensureWalTable(this.walDb, this.tableName);
    const target = tx || this.walDb;
    const key = `${row.seasonKey}:${row.category}:${row.entryId}`;
    target.set(this.tableName, key, row);
  }

  /**
   * Record a score into a seasonal leaderboard category.
   * @param {string} category
   * @param {string} entryId
   * @param {string} displayName
   * @param {string|null} guildTag
   * @param {number} value
   * @param {'max'|'add'} [mode='max']
   */
  recordScore(category, entryId, displayName, guildTag, value, mode = 'max') {
    if (!LEADERBOARD_CATEGORY_SET.has(category)) {
      throw new Error(`Unknown leaderboard category: ${String(category)}`);
    }
    if (entryId === undefined || entryId === null || String(entryId).trim() === '') {
      throw new Error('entryId must be a non-empty string');
    }
    if (typeof value !== 'number' || !Number.isFinite(value)) {
      throw new Error('value must be a finite number');
    }
    if (mode !== 'max' && mode !== 'add') {
      throw new Error(`Invalid score mode: ${String(mode)} (expected 'max' or 'add')`);
    }

    const seasonKey = this.getCurrentSeasonKey();
    const catMap = this._ensureCategoryMap(seasonKey, category);
    const id = String(entryId);
    const existing = catMap.get(id);
    const now = this._now();

    let nextValue;
    let updatedAt = now;
    if (!existing) {
      nextValue = value;
    } else if (mode === 'add') {
      nextValue = existing.value + value;
    } else {
      if (value > existing.value) {
        nextValue = value;
      } else {
        nextValue = existing.value;
        updatedAt = existing.updatedAt;
      }
    }

    const normalizedTag =
      typeof guildTag === 'string' && guildTag.trim()
        ? guildTag.trim().toUpperCase()
        : existing
          ? existing.guildTag
          : null;

    const normalizedName =
      typeof displayName === 'string' && displayName.trim() ? displayName.trim() : existing ? existing.displayName : id;

    const record = {
      seasonKey,
      category,
      entryId: id,
      displayName: normalizedName,
      guildTag: normalizedTag,
      value: nextValue,
      updatedAt,
    };

    runInTx(this.walDb, tx => {
      this._persistRow(record, tx);
      catMap.set(id, record);
    });

    return deepClone(record);
  }

  /**
   * Return the top `limit` entries for `category` in the current season.
   */
  top(category, limit = 20) {
    if (!LEADERBOARD_CATEGORY_SET.has(category)) {
      throw new Error(`Unknown leaderboard category: ${String(category)}`);
    }
    const maxItems = Math.max(0, Math.floor(Number(limit) || 0));
    const seasonKey = this.getCurrentSeasonKey();
    const catMap = this._ensureCategoryMap(seasonKey, category);

    const rows = Array.from(catMap.values());
    rows.sort((a, b) => {
      if (b.value !== a.value) return b.value - a.value;
      if (a.updatedAt !== b.updatedAt) return a.updatedAt - b.updatedAt;
      return a.entryId.localeCompare(b.entryId);
    });

    return rows.slice(0, maxItems).map((row, idx) => {
      const rank = idx + 1;
      return {
        ...deepClone(row),
        rank,
        rewardTitle: rewardTitleForRank(category, rank),
      };
    });
  }

  /**
   * Snapshot of all 5 seasonal leaderboards, current season key (YYYY-Q#), and seasonal reward titles.
   */
  snapshot(limit = 20) {
    const seasonKey = this.getCurrentSeasonKey();
    const categories = {};
    for (const cat of LEADERBOARD_CATEGORIES) {
      categories[cat] = this.top(cat, limit);
    }

    return {
      seasonKey,
      generatedAt: this._now(),
      categories,
      rewardTitles: deepClone(SEASON_REWARD_TITLES),
    };
  }
}

module.exports = {
  // Gear Exchange
  MARKET_FEE_RATE,
  LISTING_TTL_MS,
  LISTABLE_RARITIES,
  GEAR_EXCHANGE_TABLE,
  GearExchange,

  // Guild Hall Upgrades & Passive Buffs
  GUILD_HALL_TABLE,
  MAX_FACILITY_TIER,
  GUILD_HALL_UPGRADES,
  FACILITY_IDS,
  GuildHallService,

  // Seasonal MMO Leaderboards
  LEADERBOARD_TABLE,
  LEADERBOARD_CATEGORIES,
  SEASON_REWARD_TITLES,
  getSeasonKey,
  rewardTitleForRank,
  SeasonalLeaderboards,
};
