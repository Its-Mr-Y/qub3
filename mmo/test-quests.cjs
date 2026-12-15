'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const quests = require('./quests.js');

const {
  createQuestEngine,
  utcDailyKey,
  isoWeeklyKey,
  nextDailyResetMs,
  nextWeeklyResetMs,
  dailyQuestsForKey,
  weeklyQuestsForKey,
  shopCatalog,
  BOON_DURATION_MS,
  DAILY_QUEST_COUNT,
  WEEKLY_QUEST_COUNT,
} = quests;

test('UTC daily key and ISO weekly key formatting & year-boundary edge cases', () => {
  assert.equal(utcDailyKey(Date.UTC(2026, 11, 15, 0, 0, 0)), '2026-12-15');
  assert.equal(utcDailyKey(Date.UTC(2026, 11, 15, 23, 59, 59)), '2026-12-15');
  assert.equal(utcDailyKey(Date.UTC(2026, 11, 16, 0, 0, 0)), '2026-12-16');

  // ISO week boundaries:
  // 2026-01-01 is Thursday -> 2026-W01
  assert.equal(isoWeeklyKey(Date.UTC(2026, 0, 1, 12, 0, 0)), '2026-W01');
  // 2026-12-28 (Monday) is 2026-W53 (2026 has 53 ISO weeks because Jan 1 is Thursday)
  assert.equal(isoWeeklyKey(Date.UTC(2026, 11, 28, 0, 0, 0)), '2026-W53');
  // 2027-01-03 (Sunday) is still 2026-W53; 2027-01-04 (Monday) is 2027-W01
  assert.equal(isoWeeklyKey(Date.UTC(2027, 0, 3, 23, 59, 59)), '2026-W53');
  assert.equal(isoWeeklyKey(Date.UTC(2027, 0, 4, 0, 0, 0)), '2027-W01');

  // Next reset timestamps
  const tueNoon = Date.UTC(2026, 11, 15, 12, 30, 0); // Tuesday
  assert.equal(nextDailyResetMs(tueNoon), Date.UTC(2026, 11, 16, 0, 0, 0));
  assert.equal(nextWeeklyResetMs(tueNoon), Date.UTC(2026, 11, 21, 0, 0, 0)); // Next Monday
});

test('Deterministic daily (3) and weekly (2) quest rotation with reward bounds', () => {
  const d1 = dailyQuestsForKey('2026-12-15');
  const d1Again = dailyQuestsForKey('2026-12-15');
  assert.equal(d1.length, DAILY_QUEST_COUNT);
  assert.deepEqual(
    d1.map(q => q.id),
    d1Again.map(q => q.id),
  );

  for (const q of d1) {
    assert.ok(q.rewardTokens >= 15 && q.rewardTokens <= 25, `Daily token reward out of range: ${q.rewardTokens}`);
    assert.ok(q.rewardCredits > 0);
  }

  const w1 = weeklyQuestsForKey('2026-W51');
  const w1Again = weeklyQuestsForKey('2026-W51');
  assert.equal(w1.length, WEEKLY_QUEST_COUNT);
  assert.deepEqual(
    w1.map(q => q.id),
    w1Again.map(q => q.id),
  );

  for (const q of w1) {
    assert.ok(q.rewardTokens >= 75 && q.rewardTokens <= 120, `Weekly token reward out of range: ${q.rewardTokens}`);
    assert.ok(q.rewardCredits > 0);
  }

  // Verify rotation actually varies across a span of days and weeks
  const dailySignatures = new Set();
  for (let day = 1; day <= 10; day++) {
    dailySignatures.add(
      dailyQuestsForKey(`2026-12-${String(day).padStart(2, '0')}`)
        .map(q => q.id)
        .join(','),
    );
  }
  assert.ok(dailySignatures.size > 1, 'Daily quests should rotate across days');

  const weeklySignatures = new Set();
  for (let wk = 1; wk <= 8; wk++) {
    weeklySignatures.add(
      weeklyQuestsForKey(`2026-W${String(wk).padStart(2, '0')}`)
        .map(q => q.id)
        .join(','),
    );
  }
  assert.ok(weeklySignatures.size > 1, 'Weekly quests should rotate across weeks');
});

test('Progress recording, clamping, and idempotent quest claiming', () => {
  const engine = createQuestEngine();
  const now = Date.UTC(2026, 11, 15, 10, 0, 0);
  const pid = 'pilot_alpha';

  const snap0 = engine.buildClientSnapshot(pid, now);
  const targetDaily = snap0.daily[0];
  assert.equal(targetDaily.progress, 0);
  assert.equal(targetDaily.completed, false);
  assert.equal(targetDaily.claimed, false);

  // Attempting to claim before completion fails
  const earlyClaim = engine.claimQuest(pid, targetDaily.id, now);
  assert.equal(earlyClaim.ok, false);
  assert.equal(earlyClaim.reason, 'not_completed');

  // Partial progress
  if (targetDaily.target > 1) {
    const res1 = engine.recordProgress(pid, targetDaily.kind, 1, now);
    assert.ok(res1.updated.some(q => q.id === targetDaily.id && q.progress === 1));
    assert.equal(
      res1.newlyCompleted.some(q => q.id === targetDaily.id),
      false,
    );
  }

  // Over-progress clamps at target and marks newlyCompleted once
  const res2 = engine.recordProgress(pid, targetDaily.kind, targetDaily.target + 999, now);
  const completedEntry = res2.newlyCompleted.find(q => q.id === targetDaily.id);
  assert.ok(completedEntry);
  assert.equal(completedEntry.progress, targetDaily.target);
  assert.equal(completedEntry.completed, true);

  // Additional progress after completion is a no-op for that quest
  const res3 = engine.recordProgress(pid, targetDaily.kind, 5, now);
  assert.equal(
    res3.updated.some(q => q.id === targetDaily.id),
    false,
  );

  // First claim succeeds and awards Nova Tokens + credits
  const claim1 = engine.claimQuest(pid, targetDaily.id, now);
  assert.equal(claim1.ok, true);
  assert.equal(claim1.rewardTokens, targetDaily.rewardTokens);
  assert.equal(claim1.rewardCredits, targetDaily.rewardCredits);
  assert.equal(claim1.novaTokens, targetDaily.rewardTokens);
  assert.equal(claim1.credits, targetDaily.rewardCredits);

  // Second claim is strictly idempotent and NEVER double-grants
  const claim2 = engine.claimQuest(pid, targetDaily.id, now + 1000);
  assert.equal(claim2.ok, false);
  assert.equal(claim2.reason, 'already_claimed');
  assert.equal(claim2.alreadyClaimed, true);
  assert.equal(claim2.novaTokens, targetDaily.rewardTokens);
  assert.equal(claim2.credits, targetDaily.rewardCredits);
});

test('UTC daily rollover resets daily quests while preserving weekly progress; weekly rollover resets weekly', () => {
  const engine = createQuestEngine();
  const day1 = Date.UTC(2026, 11, 15, 22, 0, 0); // Tuesday 2026-W51
  const day2 = Date.UTC(2026, 11, 16, 1, 0, 0); // Wednesday 2026-W51
  const nextWeek = Date.UTC(2026, 11, 21, 0, 5, 0); // Monday 2026-W52
  const pid = 'pilot_rollover';

  const snapDay1 = engine.buildClientSnapshot(pid, day1);
  const dailyQ = snapDay1.daily[0];
  const weeklyQ = snapDay1.weekly[0];

  engine.recordProgress(pid, dailyQ.kind, dailyQ.target, day1);
  engine.recordProgress(pid, weeklyQ.kind, 2, day1);

  const claimDay1 = engine.claimQuest(pid, dailyQ.id, day1);
  assert.equal(claimDay1.ok, true);

  // Next UTC day (same ISO week): daily resets, weekly progress is preserved!
  const snapDay2 = engine.buildClientSnapshot(pid, day2);
  assert.equal(snapDay2.dailyKey, '2026-12-16');
  assert.equal(snapDay2.weeklyKey, snapDay1.weeklyKey);
  assert.ok(snapDay2.daily.every(q => q.progress === 0 && !q.claimed));
  const preservedWeekly = snapDay2.weekly.find(q => q.id === weeklyQ.id);
  assert.ok(preservedWeekly);
  assert.ok(preservedWeekly.progress >= 2, 'Weekly progress should survive daily rollover');

  // Next ISO week: weekly resets!
  const snapNextWeek = engine.buildClientSnapshot(pid, nextWeek);
  assert.notEqual(snapNextWeek.weeklyKey, snapDay1.weeklyKey);
  assert.ok(snapNextWeek.weekly.every(q => q.progress === 0 && !q.claimed));
});

test('Rotating weekly limited-time shop, Nova Token purchases, and cosmetic ownership', () => {
  const engine = createQuestEngine();
  const weekA = Date.UTC(2026, 11, 15, 12, 0, 0); // 2026-W51
  const weekB = Date.UTC(2026, 11, 22, 12, 0, 0); // 2026-W52
  const pid = 'pilot_shopper';

  const catA = shopCatalog(weekA);
  const catB = shopCatalog(weekB);

  assert.equal(catA.cosmetics.length, 3);
  assert.equal(catA.boons.length, 4);
  assert.equal(catA.consumables.length, 4);
  assert.ok(catA.cosmetics.every(c => c.cost >= 80 && c.cost <= 200 && c.limited));

  // Ensure cosmetics rotate across weeks over a few weeks
  const seenCosmeticSets = new Set();
  for (let i = 0; i < 6; i++) {
    const t = weekA + i * 7 * 24 * 3600 * 1000;
    seenCosmeticSets.add(
      shopCatalog(t)
        .cosmetics.map(c => c.id)
        .join(','),
    );
  }
  assert.ok(seenCosmeticSets.size > 1, 'Limited cosmetics should rotate across weeks');

  // Purchase fails with insufficient Nova Tokens
  const cosmetic = catA.cosmetics[0];
  const broke = engine.purchaseShopItem(pid, cosmetic.id, weekA);
  assert.equal(broke.ok, false);
  assert.equal(broke.reason, 'insufficient_tokens');

  // Grant pilot Nova Tokens directly via pilot record and buy cosmetic
  const pilot = engine.resolvePilot(pid);
  pilot.novaTokens = 500;

  const buyCos = engine.purchaseShopItem(pid, cosmetic.id, weekA);
  assert.equal(buyCos.ok, true);
  assert.equal(buyCos.novaTokens, 500 - cosmetic.cost);
  assert.ok(pilot.novaCosmetics.includes(cosmetic.id));

  // Duplicate cosmetic purchase is rejected without spending tokens
  const dupCos = engine.purchaseShopItem(pid, cosmetic.id, weekA);
  assert.equal(dupCos.ok, false);
  assert.equal(dupCos.reason, 'already_owned');
  assert.equal(pilot.novaTokens, 500 - cosmetic.cost);

  // Off-rotation cosmetic is rejected
  const offRotation = quests.COSMETIC_POOL.find(c => !catA.cosmetics.some(x => x.id === c.id));
  assert.ok(offRotation);
  const offRes = engine.purchaseShopItem(pid, offRotation.id, weekA);
  assert.equal(offRes.ok, false);
  assert.equal(offRes.reason, 'item_not_in_shop');

  // Verify catB has a valid weekly key
  assert.notEqual(catA.weeklyKey, catB.weeklyKey);
});

test('Timed boons: purchase, activation, stacking duration, activeModifiers, and expiration', () => {
  const engine = createQuestEngine();
  const t0 = Date.UTC(2026, 11, 15, 14, 0, 0);
  const pid = 'pilot_boons';
  const pilot = engine.resolvePilot(pid);
  pilot.novaTokens = 200;

  // Baseline modifiers are all 1.0
  assert.deepEqual(engine.activeModifiers(pid, t0), {
    miningYield: 1,
    fishRarity: 1,
    xpMult: 1,
    shieldRegen: 1,
    boostRecharge: 1,
  });

  // Cannot activate unowned boon
  const unowned = engine.activateBoon(pid, 'boon_mining', t0);
  assert.equal(unowned.ok, false);
  assert.equal(unowned.reason, 'not_owned');

  // Purchase all 4 boons (20 + 20 + 25 + 20 = 85 tokens) + 1 extra boon_mining (20 tokens)
  assert.equal(engine.purchaseShopItem(pid, 'boon_mining', t0).ok, true);
  assert.equal(engine.purchaseShopItem(pid, 'boon_mining', t0).ok, true);
  assert.equal(engine.purchaseShopItem(pid, 'boon_fishing', t0).ok, true);
  assert.equal(engine.purchaseShopItem(pid, 'boon_xp', t0).ok, true);
  assert.equal(engine.purchaseShopItem(pid, 'boon_shield', t0).ok, true);
  assert.equal(pilot.novaTokens, 95);
  assert.equal(pilot.consumables.boon_mining, 2);

  // Activate all 4 boons
  const actMining = engine.activateBoon(pid, 'boon_mining', t0);
  assert.equal(actMining.ok, true);
  assert.equal(actMining.expiresAt, t0 + BOON_DURATION_MS);
  assert.equal(actMining.remainingSeconds, 1800);
  assert.equal(actMining.remainingConsumables, 1);

  assert.equal(engine.activateBoon(pid, 'boon_fishing', t0).ok, true);
  assert.equal(engine.activateBoon(pid, 'boon_xp', t0).ok, true);
  assert.equal(engine.activateBoon(pid, 'boon_shield', t0).ok, true);

  // Check combined activeModifiers mid-duration
  const mid = t0 + 10 * 60 * 1000;
  assert.deepEqual(engine.activeModifiers(pid, mid), {
    miningYield: 1.25,
    fishRarity: 1.3,
    xpMult: 1.2,
    shieldRegen: 1.15,
    boostRecharge: 1.1,
  });

  // Re-activating boon_mining extends its expiration by another 30 min from existing expiresAt
  const extMining = engine.activateBoon(pid, 'boon_mining', mid);
  assert.equal(extMining.ok, true);
  assert.equal(extMining.expiresAt, t0 + 2 * BOON_DURATION_MS);

  // At t0 + 30 min: fishing, xp, shield expire; extended mining remains active!
  const after30 = t0 + BOON_DURATION_MS;
  assert.deepEqual(engine.activeModifiers(pid, after30), {
    miningYield: 1.25,
    fishRarity: 1,
    xpMult: 1,
    shieldRegen: 1,
    boostRecharge: 1,
  });

  // At t0 + 60 min: everything expired, modifiers back to neutral
  const after60 = t0 + 2 * BOON_DURATION_MS;
  assert.deepEqual(engine.activeModifiers(pid, after60), {
    miningYield: 1,
    fishRarity: 1,
    xpMult: 1,
    shieldRegen: 1,
    boostRecharge: 1,
  });
});

test('Single-use consumables: nanites combat check, warp core, deep probe, exotic bait crate', () => {
  const engine = createQuestEngine();
  const now = Date.UTC(2026, 11, 15, 16, 0, 0);
  const pid = 'pilot_items';
  const pilot = engine.resolvePilot(pid);
  pilot.novaTokens = 100;

  // Buy one of each consumable (10 + 15 + 10 + 15 = 50 tokens)
  assert.equal(engine.purchaseShopItem(pid, 'item_nanites', now).ok, true);
  assert.equal(engine.purchaseShopItem(pid, 'item_warp_core', now).ok, true);
  assert.equal(engine.purchaseShopItem(pid, 'item_deep_probe', now).ok, true);
  assert.equal(engine.purchaseShopItem(pid, 'item_rare_crate', now).ok, true);
  assert.equal(pilot.novaTokens, 50);

  // Instant Hull Nanites rejected in combat WITHOUT consuming item
  const inCombat = engine.useConsumable(pid, 'item_nanites', { inCombat: true, hull: 40, maxHull: 200 }, now);
  assert.equal(inCombat.ok, false);
  assert.equal(inCombat.reason, 'in_combat');
  assert.equal(pilot.consumables.item_nanites, 1);

  // Instant Hull Nanites succeeds out of combat and restores 50% hull
  const heal = engine.useConsumable(pid, 'item_nanites', { inCombat: false, hull: 40, maxHull: 200 }, now);
  assert.equal(heal.ok, true);
  assert.equal(heal.effect.type, 'hull_repair');
  assert.equal(heal.effect.hullFraction, 0.5);
  assert.equal(heal.effect.restoredHull, 100);
  assert.equal(heal.remainingConsumables, 0);

  // Using again with 0 stock fails
  const emptyUse = engine.useConsumable(pid, 'item_nanites', { inCombat: false }, now);
  assert.equal(emptyUse.ok, false);
  assert.equal(emptyUse.reason, 'not_owned');

  // Emergency Hub Recall
  const warp = engine.useConsumable(pid, 'item_warp_core', {}, now);
  assert.equal(warp.ok, true);
  assert.equal(warp.effect.type, 'hub_recall');
  assert.equal(warp.effect.destination, 'hub');
  assert.equal(warp.effect.fastSpool, true);

  // Deep-Scan Probe
  const probe = engine.useConsumable(pid, 'item_deep_probe', {}, now);
  assert.equal(probe.ok, true);
  assert.equal(probe.effect.type, 'deep_scan');
  assert.deepEqual(probe.effect.reveals, ['rich_asteroid', 'gas_cloud']);

  // Exotic Bait Crate grants 5 rare bait charges
  const crate = engine.useConsumable(pid, 'item_rare_crate', {}, now);
  assert.equal(crate.ok, true);
  assert.equal(crate.effect.type, 'grant_rare_bait');
  assert.equal(crate.effect.grantedCharges, 5);
  assert.equal(crate.effect.rareBaitCharges, 5);
  assert.equal(pilot.rareBaitCharges, 5);
});

test('Client snapshot JSON matches NativeQuestState schema', () => {
  const engine = createQuestEngine();
  const now = Date.UTC(2026, 11, 15, 18, 0, 0);
  const pid = 'pilot_snapshot';
  const pilot = engine.resolvePilot(pid);
  pilot.novaTokens = 250;

  const catalog = shopCatalog(now);
  engine.purchaseShopItem(pid, catalog.cosmetics[0].id, now);
  engine.purchaseShopItem(pid, 'boon_xp', now);
  engine.purchaseShopItem(pid, 'item_deep_probe', now);
  engine.activateBoon(pid, 'boon_xp', now);

  const snap = engine.buildClientSnapshot(pid, now + 60 * 1000);
  const roundTrip = JSON.parse(JSON.stringify(snap));

  assert.equal(roundTrip.dailyKey, '2026-12-15');
  assert.equal(roundTrip.weeklyKey, '2026-W51');
  assert.equal(roundTrip.daily.length, 3);
  assert.equal(roundTrip.weekly.length, 2);
  assert.equal(roundTrip.shop.cosmetics[0].owned, true);
  assert.equal(roundTrip.consumables.item_deep_probe, 1);
  assert.equal(roundTrip.activeBoons.length, 1);
  assert.equal(roundTrip.activeBoons[0].id, 'boon_xp');
  assert.equal(roundTrip.activeBoons[0].remainingSeconds, 1740);
  assert.equal(roundTrip.modifiers.xpMult, 1.2);
});
