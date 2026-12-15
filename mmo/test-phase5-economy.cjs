'use strict';

const { describe, it, beforeEach, afterEach } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('fs');
const os = require('os');
const path = require('path');

const { WalDatabase } = require('./db.js');
const {
  MARKET_FEE_RATE,
  LISTING_TTL_MS,
  LISTABLE_RARITIES,
  GEAR_EXCHANGE_TABLE,
  GearExchange,
  GUILD_HALL_TABLE,
  MAX_FACILITY_TIER,
  GUILD_HALL_UPGRADES,
  FACILITY_IDS,
  GuildHallService,
  LEADERBOARD_TABLE,
  LEADERBOARD_CATEGORIES,
  SEASON_REWARD_TITLES,
  getSeasonKey,
  rewardTitleForRank,
  SeasonalLeaderboards,
} = require('./mmo-economy.js');

function makeTempDir(prefix) {
  return fs.mkdtempSync(path.join(os.tmpdir(), prefix));
}

function makeGear(overrides = {}) {
  return {
    id: `item_${Math.random().toString(36).slice(2, 10)}`,
    name: 'Exotic Plasma Lance',
    slot: 'weapon',
    rarity: 'exotic',
    powerMult: 1.12,
    equipped: false,
    perks: [
      { id: 'thermal_vent', name: 'Thermal Vent', statKey: 'heatVentMult', value: 19, unit: '%' },
      { id: 'overclocked_beam', name: 'Overclocked Beam', statKey: 'weaponDmgMult', value: 11, unit: '%' },
    ],
    ...overrides,
  };
}

describe('Phase 5 — GearExchange (mmo/mmo-economy.js)', () => {
  let tmpDir;

  beforeEach(() => {
    tmpDir = makeTempDir('qub3-phase5-gex-');
  });

  afterEach(() => {
    if (tmpDir && fs.existsSync(tmpDir)) {
      fs.rmSync(tmpDir, { recursive: true, force: true });
    }
  });

  it('enforces Uncommon+ / god-roll and non-equipped listing rules', () => {
    const now = 1_700_000_000_000;
    const gex = new GearExchange({ nowFn: () => now });

    // Reject common non-god-roll
    const commonRes = gex.listItem({
      sellerId: 'p1',
      sellerName: 'Nova',
      item: makeGear({ id: 'c1', rarity: 'common', name: 'Common Blaster' }),
      price: 500,
    });
    assert.equal(commonRes.ok, false);
    assert.equal(commonRes.code, 'RARITY_TOO_LOW');

    // Allow god-roll flagged item even if common
    const godRollRes = gex.listItem({
      sellerId: 'p1',
      sellerName: 'Nova',
      item: makeGear({ id: 'gr1', rarity: 'common', godRoll: true, name: 'God-Roll Prototype' }),
      price: 2500,
    });
    assert.equal(godRollRes.ok, true);
    assert.equal(godRollRes.listing.godRoll, true);

    // Reject equipped item
    const equippedRes = gex.listItem({
      sellerId: 'p1',
      sellerName: 'Nova',
      item: makeGear({ id: 'eq1', rarity: 'ascended', equipped: true }),
      price: 9000,
    });
    assert.equal(equippedRes.ok, false);
    assert.equal(equippedRes.code, 'ITEM_EQUIPPED');

    // Allow all listable rarities (Uncommon+)
    for (const rarity of LISTABLE_RARITIES) {
      const res = gex.listItem({
        sellerId: 'p1',
        sellerName: 'Nova',
        item: makeGear({ id: `r_${rarity}`, rarity, name: `${rarity} Gear` }),
        price: 1000,
      });
      assert.equal(res.ok, true, `Expected ${rarity} to be listable`);
      assert.equal(res.listing.expiresAt, now + LISTING_TTL_MS);
    }

    // Reject duplicate active listing of same item.id
    const dupRes = gex.listItem({
      sellerId: 'p1',
      sellerName: 'Nova',
      item: makeGear({ id: 'r_exotic', rarity: 'exotic' }),
      price: 1200,
    });
    assert.equal(dupRes.ok, false);
    assert.equal(dupRes.code, 'ALREADY_LISTED');

    // Reject invalid price
    const badPrice = gex.listItem({
      sellerId: 'p1',
      sellerName: 'Nova',
      item: makeGear({ id: 'badp', rarity: 'rare' }),
      price: 0,
    });
    assert.equal(badPrice.ok, false);
    assert.equal(badPrice.code, 'INVALID_PRICE');
  });

  it('handles atomic buyItem with 5% market fee and prevents double-buy or self-buy', () => {
    const now = 1_700_000_000_000;
    const gex = new GearExchange({ nowFn: () => now });
    const item = makeGear({ id: 'wep_1', rarity: 'ascended', name: 'Ascended Railgun' });

    const listed = gex.listItem({ sellerId: 'seller1', sellerName: 'Vega', item, price: 10_000 });
    assert.equal(listed.ok, true);
    const listingId = listed.listing.id;

    // Cannot buy own listing
    const selfBuy = gex.buyItem({ listingId, buyerId: 'seller1', buyerCredits: 20_000 });
    assert.equal(selfBuy.ok, false);
    assert.equal(selfBuy.code, 'CANNOT_BUY_OWN_LISTING');

    // Insufficient credits
    const poorBuy = gex.buyItem({ listingId, buyerId: 'buyer1', buyerCredits: 9_999 });
    assert.equal(poorBuy.ok, false);
    assert.equal(poorBuy.code, 'INSUFFICIENT_CREDITS');

    // Valid purchase
    const buyRes = gex.buyItem({ listingId, buyerId: 'buyer1', buyerCredits: 15_000 });
    assert.equal(buyRes.ok, true);
    assert.equal(MARKET_FEE_RATE, 0.05);
    assert.equal(buyRes.price, 10_000);
    assert.equal(buyRes.fee, 500);
    assert.equal(buyRes.sellerProceeds, 9_500);
    assert.equal(buyRes.buyerRemainingCredits, 5_000);
    assert.equal(buyRes.item.id, 'wep_1');
    assert.equal(buyRes.listing.status, 'sold');
    assert.equal(buyRes.listing.buyerId, 'buyer1');

    // Second buy attempt fails atomically
    const secondBuy = gex.buyItem({ listingId, buyerId: 'buyer2', buyerCredits: 50_000 });
    assert.equal(secondBuy.ok, false);
    assert.equal(secondBuy.code, 'LISTING_NOT_ACTIVE');

    // Sold listing no longer appears in browse()
    assert.equal(gex.browse().length, 0);
  });

  it('handles atomic cancelListing and enforces seller ownership', () => {
    const gex = new GearExchange();
    const item = makeGear({ id: 'shd_1', slot: 'shield', rarity: 'rare', name: 'Rare Aegis' });
    const listed = gex.listItem({ sellerId: 'seller1', sellerName: 'Vega', item, price: 2000 });
    const listingId = listed.listing.id;

    // Non-seller cannot cancel
    const badCancel = gex.cancelListing({ listingId, sellerId: 'intruder' });
    assert.equal(badCancel.ok, false);
    assert.equal(badCancel.code, 'NOT_SELLER');

    // Seller cancels
    const okCancel = gex.cancelListing({ listingId, sellerId: 'seller1' });
    assert.equal(okCancel.ok, true);
    assert.equal(okCancel.listing.status, 'cancelled');
    assert.equal(okCancel.item.id, 'shd_1');

    // Cannot cancel twice or buy cancelled listing
    assert.equal(gex.cancelListing({ listingId, sellerId: 'seller1' }).code, 'LISTING_NOT_ACTIVE');
    assert.equal(gex.buyItem({ listingId, buyerId: 'buyer1', buyerCredits: 5000 }).code, 'LISTING_NOT_ACTIVE');
  });

  it('filters browse() by slot, rarity, search (name, seller, perk), and price', () => {
    const gex = new GearExchange({ nowFn: () => 1_700_000_000_000 });

    gex.listItem({
      sellerId: 's1',
      sellerName: 'Orion',
      item: makeGear({
        id: 'i1',
        name: 'Exotic Solar Beam',
        slot: 'weapon',
        rarity: 'exotic',
        perks: [{ id: 'siphon_rounds', name: 'Siphon Rounds', value: 10 }],
      }),
      price: 4000,
    });
    gex.listItem({
      sellerId: 's2',
      sellerName: 'Lyra',
      item: makeGear({
        id: 'i2',
        name: 'Ascended Phase Thruster',
        slot: 'thruster',
        rarity: 'ascended',
        perks: [{ id: 'afterburn_efficiency', name: 'Afterburn Efficiency', value: 21 }],
      }),
      price: 12000,
    });
    gex.listItem({
      sellerId: 's3',
      sellerName: 'Draco',
      item: makeGear({
        id: 'i3',
        name: 'Rare Mining Rig',
        slot: 'utility',
        rarity: 'rare',
        perks: [{ id: 'twin_cast_lure', name: 'Twin Cast Lure', value: 14 }],
      }),
      price: 1500,
    });

    assert.equal(gex.browse().length, 3);
    assert.equal(gex.browse({ slot: 'weapon' }).length, 1);
    assert.equal(gex.browse({ rarity: 'ascended' }).length, 1);
    assert.equal(gex.browse({ search: 'siphon' }).length, 1);
    assert.equal(gex.browse({ search: 'lyra' }).length, 1);
    assert.equal(gex.browse({ search: 'mining' }).length, 1);
    assert.equal(gex.browse({ slot: 'thruster', rarity: 'ascended', search: 'phase' }).length, 1);
    assert.equal(gex.browse({ slot: 'weapon', rarity: 'rare' }).length, 0);

    const ascSorted = gex.browse({ sortBy: 'price_asc' });
    assert.deepEqual(
      ascSorted.map(l => l.price),
      [1500, 4000, 12000],
    );
  });

  it('expires listings atomically after 48h via tickExpiry(now) and blocks late buys', () => {
    let clock = 1_700_000_000_000;
    const gex = new GearExchange({ nowFn: () => clock });

    const r1 = gex.listItem({
      sellerId: 's1',
      sellerName: 'Orion',
      item: makeGear({ id: 'exp_1', rarity: 'rare' }),
      price: 1000,
      now: clock,
    });
    const r2 = gex.listItem({
      sellerId: 's2',
      sellerName: 'Lyra',
      item: makeGear({ id: 'exp_2', rarity: 'exotic' }),
      price: 5000,
      now: clock + 10_000,
    });

    // 47h 59m later: nothing expired
    const before = gex.tickExpiry(clock + LISTING_TTL_MS - 1);
    assert.equal(before.expiredCount, 0);
    assert.equal(gex.browse({ now: clock + LISTING_TTL_MS - 1 }).length, 2);

    // Exactly at 48h for r1, r2 still has 10s left
    const mid = gex.tickExpiry(clock + LISTING_TTL_MS);
    assert.equal(mid.expiredCount, 1);
    assert.equal(mid.expired[0].listingId, r1.listing.id);
    assert.equal(mid.expired[0].sellerId, 's1');
    assert.equal(mid.expired[0].item.id, 'exp_1');
    assert.equal(gex.getListing(r1.listing.id).status, 'expired');

    // Buying r2 after its expiry timestamp auto-expires it and fails
    const lateBuy = gex.buyItem({
      listingId: r2.listing.id,
      buyerId: 'buyer1',
      buyerCredits: 10_000,
      now: clock + 10_000 + LISTING_TTL_MS,
    });
    assert.equal(lateBuy.ok, false);
    assert.equal(lateBuy.code, 'LISTING_EXPIRED');
    assert.equal(gex.getListing(r2.listing.id).status, 'expired');
  });

  it('persists gear_exchange listings in WalDatabase across close and reopen', () => {
    const db1 = new WalDatabase(tmpDir, { tables: [GEAR_EXCHANGE_TABLE] });
    const gex1 = new GearExchange({ walDb: db1, nowFn: () => 1_700_000_000_000 });

    const listed = gex1.listItem({
      sellerId: 'p1',
      sellerName: 'Captain',
      item: makeGear({ id: 'persist_1', rarity: 'unique', name: 'Chrono Lance' }),
      price: 25_000,
    });
    assert.equal(listed.ok, true);
    db1.close();

    // Reopen fresh WalDatabase and GearExchange
    const db2 = new WalDatabase(tmpDir, { tables: [GEAR_EXCHANGE_TABLE] });
    const gex2 = new GearExchange({ walDb: db2, nowFn: () => 1_700_000_001_000 });

    const active = gex2.browse();
    assert.equal(active.length, 1);
    assert.equal(active[0].id, listed.listing.id);
    assert.equal(active[0].item.name, 'Chrono Lance');

    const bought = gex2.buyItem({ listingId: listed.listing.id, buyerId: 'p2', buyerCredits: 30_000 });
    assert.equal(bought.ok, true);
    assert.equal(bought.fee, 1250);
    assert.equal(bought.sellerProceeds, 23_750);
    db2.compact();
    db2.close();

    // Reopen after compact: listing stays sold and is not in browse()
    const db3 = new WalDatabase(tmpDir, { tables: [GEAR_EXCHANGE_TABLE] });
    const gex3 = new GearExchange({ walDb: db3, nowFn: () => 1_700_000_002_000 });
    assert.equal(gex3.browse().length, 0);
    assert.equal(gex3.getListing(listed.listing.id).status, 'sold');
    db3.close();
  });
});

describe('Phase 5 — GuildHallService & GUILD_HALL_UPGRADES (mmo/mmo-economy.js)', () => {
  let tmpDir;

  beforeEach(() => {
    tmpDir = makeTempDir('qub3-phase5-hall-');
  });

  afterEach(() => {
    if (tmpDir && fs.existsSync(tmpDir)) {
      fs.rmSync(tmpDir, { recursive: true, force: true });
    }
  });

  it('defines all 5 facilities with Tier 1-3 (+5%/10%/15%) buffs', () => {
    assert.deepEqual(FACILITY_IDS.slice().sort(), [
      'anglers_dock',
      'loot_vault',
      'mining_bay',
      'war_room',
      'warp_beacon',
    ]);
    assert.equal(MAX_FACILITY_TIER, 3);

    for (const fid of FACILITY_IDS) {
      const def = GUILD_HALL_UPGRADES[fid];
      assert.equal(def.tiers.length, 3);
      assert.deepEqual(
        def.tiers.map(t => t.bonusPct),
        [5, 10, 15],
      );
    }
  });

  it('upgrades facilities from Guild Vault credits and aggregates multipliers + Prestige', () => {
    const svc = new GuildHallService();
    const initialHall = svc.getHall('guild_alpha');
    assert.equal(initialHall.prestige, 0);
    assert.equal(initialHall.facilities.mining_bay, 0);

    const initialBuffs = svc.getGuildBuffs('guild_alpha');
    assert.equal(initialBuffs.miningYieldMult, 1);
    assert.equal(initialBuffs.wvwXpMult, 1);
    assert.equal(initialBuffs.bossDamageMult, 1);
    assert.equal(initialBuffs.fishingLuckMult, 1);
    assert.equal(initialBuffs.pilotXpMult, 1);
    assert.equal(initialBuffs.rareDropLuckMult, 1);
    assert.equal(initialBuffs.prestige, 0);

    // Insufficient credits
    const failRes = svc.upgradeFacility('guild_alpha', 'mining_bay', 100);
    assert.equal(failRes.ok, false);
    assert.equal(failRes.code, 'INSUFFICIENT_VAULT_CREDITS');

    // Unknown facility
    const unknownRes = svc.upgradeFacility('guild_alpha', 'laser_spa', 999_999);
    assert.equal(unknownRes.ok, false);
    assert.equal(unknownRes.code, 'UNKNOWN_FACILITY');

    // Upgrade mining_bay Tier 1 -> 2 -> 3
    let vault = 500_000;
    const mb1 = svc.upgradeFacility('guild_alpha', 'mining_bay', vault);
    assert.equal(mb1.ok, true);
    assert.equal(mb1.newTier, 1);
    assert.equal(mb1.buffs.miningYieldMult, 1.05);
    vault -= mb1.cost;

    const mb2 = svc.upgradeFacility('guild_alpha', 'mining_bay', vault);
    assert.equal(mb2.ok, true);
    assert.equal(mb2.newTier, 2);
    assert.equal(mb2.buffs.miningYieldMult, 1.1);
    vault -= mb2.cost;

    const mb3 = svc.upgradeFacility('guild_alpha', 'mining_bay', vault);
    assert.equal(mb3.ok, true);
    assert.equal(mb3.newTier, 3);
    assert.equal(mb3.buffs.miningYieldMult, 1.15);
    vault -= mb3.cost;

    // Cannot exceed Tier 3
    const mb4 = svc.upgradeFacility('guild_alpha', 'mining_bay', vault);
    assert.equal(mb4.ok, false);
    assert.equal(mb4.code, 'MAX_TIER_REACHED');

    // Upgrade remaining 4 facilities to various tiers
    const wr2a = svc.upgradeFacility('guild_alpha', 'war_room', vault);
    vault -= wr2a.cost;
    const wr2b = svc.upgradeFacility('guild_alpha', 'war_room', vault);
    vault -= wr2b.cost;
    assert.equal(wr2b.buffs.wvwXpMult, 1.1);
    assert.equal(wr2b.buffs.bossDamageMult, 1.1);

    const ad1 = svc.upgradeFacility('guild_alpha', 'anglers_dock', vault);
    vault -= ad1.cost;
    assert.equal(ad1.buffs.fishingLuckMult, 1.05);

    const wb1 = svc.upgradeFacility('guild_alpha', 'warp_beacon', vault);
    vault -= wb1.cost;
    assert.equal(wb1.buffs.pilotXpMult, 1.05);

    const lv1 = svc.upgradeFacility('guild_alpha', 'loot_vault', vault);
    vault -= lv1.cost;
    assert.equal(lv1.buffs.rareDropLuckMult, 1.05);

    const finalBuffs = svc.getGuildBuffs('guild_alpha');
    assert.equal(finalBuffs.miningYieldMult, 1.15);
    assert.equal(finalBuffs.wvwXpMult, 1.1);
    assert.equal(finalBuffs.bossDamageMult, 1.1);
    assert.equal(finalBuffs.fishingLuckMult, 1.05);
    assert.equal(finalBuffs.pilotXpMult, 1.05);
    assert.equal(finalBuffs.rareDropLuckMult, 1.05);
    // Prestige: Tier3 (600) + Tier2 (300) + 3 * Tier1 (100) = 1200
    assert.equal(finalBuffs.prestige, 1200);
    assert.equal(finalBuffs.totalTiers, 8);
  });

  it('persists Guild Hall upgrades in WalDatabase across restart', () => {
    const db1 = new WalDatabase(tmpDir, { tables: [GUILD_HALL_TABLE] });
    const svc1 = new GuildHallService({ walDb: db1 });
    const res = svc1.upgradeFacility('guild_omega', 'loot_vault', 100_000);
    assert.equal(res.ok, true);
    db1.close();

    const db2 = new WalDatabase(tmpDir, { tables: [GUILD_HALL_TABLE] });
    const svc2 = new GuildHallService({ walDb: db2 });
    const buffs = svc2.getGuildBuffs('guild_omega');
    assert.equal(buffs.rareDropLuckMult, 1.05);
    assert.equal(buffs.prestige, 100);
    db2.close();
  });
});

describe('Phase 5 — SeasonalLeaderboards (mmo/mmo-economy.js)', () => {
  let tmpDir;

  beforeEach(() => {
    tmpDir = makeTempDir('qub3-phase5-lb-');
  });

  afterEach(() => {
    if (tmpDir && fs.existsSync(tmpDir)) {
      fs.rmSync(tmpDir, { recursive: true, force: true });
    }
  });

  it('computes YYYY-Q# season keys accurately across quarters', () => {
    assert.equal(getSeasonKey(Date.UTC(2026, 0, 15)), '2026-Q1');
    assert.equal(getSeasonKey(Date.UTC(2026, 4, 1)), '2026-Q2');
    assert.equal(getSeasonKey(Date.UTC(2026, 8, 30)), '2026-Q3');
    assert.equal(getSeasonKey(Date.UTC(2026, 11, 15)), '2026-Q4');
  });

  it('records max and add scores, ranks deterministically, and assigns seasonal reward titles', () => {
    let clock = Date.UTC(2026, 11, 15, 12, 0, 0);
    const lb = new SeasonalLeaderboards({ nowFn: () => (clock += 1000) });

    // Max mode: pilot_level
    lb.recordScore('pilot_level', 'p1', 'Nova', 'star', 45, 'max');
    lb.recordScore('pilot_level', 'p1', 'Nova', 'star', 30, 'max'); // lower ignored
    lb.recordScore('pilot_level', 'p2', 'Vega', 'void', 60, 'max');
    lb.recordScore('pilot_level', 'p3', 'Orion', 'star', 45, 'max'); // tied with p1, later timestamp

    const topPilots = lb.top('pilot_level', 10);
    assert.equal(topPilots.length, 3);
    assert.equal(topPilots[0].entryId, 'p2');
    assert.equal(topPilots[0].rank, 1);
    assert.equal(topPilots[0].guildTag, 'VOID');
    assert.equal(topPilots[0].rewardTitle, SEASON_REWARD_TITLES.pilot_level.rank1);

    // p1 reached 45 earlier than p3, so p1 ranks #2
    assert.equal(topPilots[1].entryId, 'p1');
    assert.equal(topPilots[1].rank, 2);
    assert.equal(topPilots[1].rewardTitle, SEASON_REWARD_TITLES.pilot_level.top3);
    assert.equal(topPilots[2].entryId, 'p3');
    assert.equal(topPilots[2].rank, 3);

    // Add mode: world_bosses
    lb.recordScore('world_bosses', 'p1', 'Nova', 'STAR', 3, 'add');
    lb.recordScore('world_bosses', 'p1', 'Nova', 'STAR', 4, 'add');
    lb.recordScore('world_bosses', 'p2', 'Vega', 'VOID', 5, 'add');

    const topBosses = lb.top('world_bosses', 5);
    assert.equal(topBosses[0].entryId, 'p1');
    assert.equal(topBosses[0].value, 7);
    assert.equal(topBosses[0].rewardTitle, rewardTitleForRank('world_bosses', 1));
    assert.equal(topBosses[1].entryId, 'p2');
    assert.equal(topBosses[1].value, 5);

    // Snapshot covers all 5 categories, seasonKey, and rewardTitles
    lb.recordScore('wvw_score', 'p1', 'Nova', 'STAR', 1200, 'add');
    lb.recordScore('instance_clears', 'p2', 'Vega', 'VOID', 12, 'add');
    lb.recordScore('guild_prestige', 'guild_star', 'Starlight Order', 'STAR', 1800, 'max');

    const snap = lb.snapshot(20);
    assert.equal(snap.seasonKey, '2026-Q4');
    assert.deepEqual(Object.keys(snap.categories).sort(), LEADERBOARD_CATEGORIES.slice().sort());
    assert.equal(snap.categories.wvw_score[0].value, 1200);
    assert.equal(snap.categories.instance_clears[0].value, 12);
    assert.equal(snap.categories.guild_prestige[0].value, 1800);
    assert.equal(snap.rewardTitles.guild_prestige.rank1, 'Grand Citadel');

    // Reject invalid category & mode
    assert.throws(() => lb.recordScore('invalid_cat', 'p1', 'Nova', null, 10));
    assert.throws(() => lb.recordScore('pilot_level', 'p1', 'Nova', null, 10, 'multiply'));
  });

  it('persists seasonal leaderboards in WalDatabase across restart', () => {
    const fixedTime = Date.UTC(2026, 11, 15, 14, 0, 0);
    const db1 = new WalDatabase(tmpDir, { tables: [LEADERBOARD_TABLE] });
    const lb1 = new SeasonalLeaderboards({ walDb: db1, nowFn: () => fixedTime });

    lb1.recordScore('wvw_score', 'p1', 'Nova', 'STAR', 500, 'add');
    lb1.recordScore('wvw_score', 'p1', 'Nova', 'STAR', 250, 'add');
    db1.close();

    const db2 = new WalDatabase(tmpDir, { tables: [LEADERBOARD_TABLE] });
    const lb2 = new SeasonalLeaderboards({ walDb: db2, nowFn: () => fixedTime + 5000 });
    const top = lb2.top('wvw_score', 10);
    assert.equal(top.length, 1);
    assert.equal(top[0].value, 750);
    assert.equal(top[0].displayName, 'Nova');
    db2.close();
  });
});
