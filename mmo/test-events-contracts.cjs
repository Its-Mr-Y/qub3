'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');

const { VALID_SECTORS, EVENT_ARCHETYPES, createWorldEventDirector } = require('./world-events.js');

const { HOUR_MS, NPC_ACTIVE_COUNT, createInMemoryWallet, createContractBoard } = require('./contracts.js');

// ============================================================================
// Update 3: Dynamic Sector World Events & Co-op Boss Director Tests
// ============================================================================

test('WorldEvents: dreadnought-incursion multi-phase boss, escort waves, leaderboard & tiered payouts', () => {
  let clock = 1_700_000_000_000;
  const phaseEvents = [];
  let completedPayload = null;

  const director = createWorldEventDirector({
    now: () => clock,
    onPhaseChanged: (_evt, info) => phaseEvents.push(info),
    onEventCompleted: (evt, payouts) => {
      completedPayload = { evt, payouts };
    },
  });

  // Invalid sector rejected (haven does not allow dreadnought-incursion)
  const bad = director.spawnEvent('dreadnought-incursion', 'haven');
  assert.equal(bad.ok, false);

  // Spawn Crimson Sovereign in drift (shield=12000, hull=24000)
  const spawned = director.spawnEvent('dreadnought-incursion', 'drift');
  assert.equal(spawned.ok, true);
  assert.equal(spawned.event.boss.name, 'Crimson Sovereign');
  assert.equal(spawned.event.boss.shield, 12000);
  assert.equal(spawned.event.boss.hull, 24000);
  assert.equal(spawned.event.boss.phase, 1);
  const eventId = spawned.event.id;

  // Pilot A deals 6000 shield damage -> drops shield to 50% -> Phase 2 + Escort Wave 1
  clock += 5000;
  const hit1 = director.recordBossDamage(eventId, 'pilot-a', 'Ace', 6000);
  assert.equal(hit1.ok, true);
  assert.equal(hit1.shieldDamage, 6000);
  assert.equal(hit1.hullDamage, 0);
  assert.equal(hit1.boss.phase, 2);
  assert.equal(hit1.boss.phaseId, 'shield-break');
  assert.equal(hit1.boss.escortWavesTriggered, 1);

  // Pilot B deals 7000 damage -> breaks remaining 6000 shield + 1000 hull -> Phase 3 + Escort Wave 2
  clock += 5000;
  const hit2 = director.recordBossDamage(eventId, 'pilot-b', 'Valkyrie', 7000);
  assert.equal(hit2.ok, true);
  assert.equal(hit2.shieldDamage, 6000);
  assert.equal(hit2.hullDamage, 1000);
  assert.equal(hit2.boss.shield, 0);
  assert.equal(hit2.boss.hull, 23000);
  assert.equal(hit2.boss.phase, 3);
  assert.equal(hit2.boss.phaseId, 'hull-breach');
  assert.equal(hit2.boss.escortWavesTriggered, 2);

  // Pilot C kills 4 escort ships (4 * 350 = 1400 pts -> bronze tier)
  clock += 2000;
  const escortRes = director.recordEscortKill(eventId, 'pilot-c', 'Rook', 4);
  assert.equal(escortRes.ok, true);
  assert.equal(escortRes.pilotScore, 1400);

  // Pilot D deals 500 damage -> participant tier
  clock += 2000;
  director.recordBossDamage(eventId, 'pilot-d', 'Newbie', 500);

  // Pilot A deals 11000 hull damage -> hull drops to 11500 (<=50%) -> Phase 4 + Enrage + Escort Wave 3
  clock += 5000;
  const hit3 = director.recordBossDamage(eventId, 'pilot-a', 'Ace', 11000);
  assert.equal(hit3.boss.phase, 4);
  assert.equal(hit3.boss.phaseId, 'desperation');
  assert.equal(hit3.boss.enraged, true);
  assert.equal(hit3.boss.escortWavesTriggered, 3);
  assert.equal(phaseEvents.length, 3);

  // Sector snapshot while active
  const sectorSnap = director.snapshotForSector('drift', { pilotId: 'pilot-a' });
  assert.equal(sectorSnap.activeCount, 1);
  assert.equal(sectorSnap.events[0].leaderboard.length, 3); // top-3 leaderboard
  assert.equal(sectorSnap.events[0].leaderboard[0].pilotId, 'pilot-a');
  assert.equal(sectorSnap.events[0].myContribution.score, 17000);
  assert.equal(sectorSnap.events[0].myContribution.tier, 'gold');

  // Pilot B finishes remaining 11500 hull -> boss defeated -> event completes!
  clock += 5000;
  const killHit = director.recordBossDamage(eventId, 'pilot-b', 'Valkyrie', 15000);
  assert.equal(killHit.ok, true);
  assert.equal(killHit.hullDamage, 11500);
  assert.equal(killHit.completed, true);
  assert.equal(killHit.boss.defeated, true);

  assert.ok(completedPayload);
  assert.equal(completedPayload.evt.outcome, 'success');
  assert.equal(completedPayload.payouts.length, 4);

  // Check rankings & tiers: pilot-b (18500, gold, #1), pilot-a (17000, gold, #2), pilot-c (1400, bronze, #3), pilot-d (500, participant, #4)
  const payouts = director.getPayouts(eventId);
  assert.equal(payouts[0].pilotId, 'pilot-b');
  assert.equal(payouts[0].tier, 'gold');
  assert.equal(payouts[0].rank, 1);
  assert.equal(payouts[0].credits, 8500 + 2500); // gold base + #1 podium
  assert.equal(payouts[0].novaTokens, 8 + 3);
  assert.ok(payouts[0].materials.hcore >= 1);

  assert.equal(payouts[2].pilotId, 'pilot-c');
  assert.equal(payouts[2].tier, 'bronze');
  assert.equal(payouts[3].pilotId, 'pilot-d');
  assert.equal(payouts[3].tier, 'participant');

  // Idempotent reward claim
  const claim1 = director.claimReward(eventId, 'pilot-b');
  assert.equal(claim1.ok, true);
  assert.equal(claim1.payout.credits, 11000);
  const claim2 = director.claimReward(eventId, 'pilot-b');
  assert.equal(claim2.ok, false);
});

test('WorldEvents: rich-vein-storm (+50% mining modifier) and cloud-migration (rare/legendary bite boost)', () => {
  let clock = 1_700_000_000_000;
  const director = createWorldEventDirector({ now: () => clock });

  // Spawn rich-vein-storm in haven
  const vein = director.spawnEvent('rich-vein-storm', 'haven', { communityGoal: 300 });
  assert.equal(vein.ok, true);
  const havenMods = director.getSectorModifiers('haven');
  assert.equal(havenMods.miningYieldMultiplier, 1.5);
  assert.equal(havenMods.bonusYieldPct, 50);

  // Spawn cloud-migration in drift
  const cloud = director.spawnEvent('cloud-migration', 'drift');
  assert.equal(cloud.ok, true);
  const driftMods = director.getSectorModifiers('drift');
  assert.equal(driftMods.rareBiteMultiplier, 2.5);
  assert.equal(driftMods.legendaryBiteMultiplier, 3.0);

  // Record ore mined for rich-vein-storm until community goal reached
  director.recordContribution(vein.event.id, 'miner-1', 'Drill', 150, { kind: 'ore-mined' });
  const doneVein = director.recordContribution(vein.event.id, 'miner-2', 'Crusher', 160, { kind: 'ore-mined' });
  assert.equal(doneVein.ok, true);
  assert.equal(doneVein.completed, true);

  // Community goal completion pays +25% bonus credits
  const veinPayouts = director.getPayouts(vein.event.id);
  assert.equal(veinPayouts.length, 2);
  assert.equal(veinPayouts[0].pilotId, 'miner-2');
  assert.equal(veinPayouts[0].tier, 'silver');

  // Record fish catches weighted by rarity in cloud-migration
  const catch1 = director.recordContribution(cloud.event.id, 'angler-1', 'Reel', 2, { rarity: 'legendary' });
  assert.equal(catch1.ok, true);
  assert.equal(catch1.pilotScore, 300); // 2 * 150
  const catch2 = director.recordContribution(cloud.event.id, 'angler-2', 'Cast', 1, { rarity: 'rare' });
  assert.equal(catch2.pilotScore, 60);

  // Expire cloud-migration via tick -> timed harvest still pays earned tiers
  clock += EVENT_ARCHETYPES['cloud-migration'].durationMs + 1000;
  const tickRes = director.tick();
  assert.deepEqual(tickRes.ended, [cloud.event.id]);
  const cloudPayouts = director.getPayouts(cloud.event.id);
  assert.equal(cloudPayouts.length, 2);
  assert.equal(cloudPayouts[0].pilotId, 'angler-1');
  assert.ok(cloudPayouts[0].credits > 0);
  assert.ok(cloudPayouts[0].novaTokens > 0);
});

test('WorldEvents: derelict-raid multi-stage salvage bonus progression & global wire snapshot', () => {
  let clock = 1_700_000_000_000;
  const director = createWorldEventDirector({ now: () => clock });

  const raid = director.spawnEvent('derelict-raid', 'rim', { totalProgressRequired: 300 });
  assert.equal(raid.ok, true);
  assert.equal(raid.event.raid.stage, 1);
  assert.equal(director.getSectorModifiers('rim').salvageBonusMultiplier, 1.25);

  // Advance past 33% (100/300) -> Stage 2 (1.6x)
  const step1 = director.recordContribution(raid.event.id, 'hacker-1', 'Cipher', 110);
  assert.equal(step1.ok, true);
  assert.equal(step1.phaseChanged.stage, 2);
  assert.equal(director.getSectorModifiers('rim').salvageBonusMultiplier, 1.6);

  // Advance past 66% (210/300) -> Stage 3 (2.0x)
  const step2 = director.recordContribution(raid.event.id, 'hacker-2', 'Wrench', 100);
  assert.equal(step2.phaseChanged.stage, 3);
  assert.equal(director.getSectorModifiers('rim').salvageBonusMultiplier, 2.0);

  // Verify global snapshot structure
  const globalSnap = director.snapshotGlobal();
  assert.equal(globalSnap.activeCount, 1);
  assert.deepEqual(Object.keys(globalSnap.sectors).sort(), [...VALID_SECTORS].sort());
  assert.equal(globalSnap.sectors.rim.events[0].raid.stage, 3);

  // Complete raid (300/300)
  const step3 = director.recordContribution(raid.event.id, 'hacker-1', 'Cipher', 90);
  assert.equal(step3.completed, true);

  const payouts = director.getPayouts(raid.event.id);
  assert.equal(payouts[0].pilotId, 'hacker-1');
  assert.equal(payouts[0].tier, 'gold'); // 200 >= 180
  // Stage 3 salvageBonusMultiplier (2.0x) scales materials
  assert.equal(payouts[0].materials.core, 8); // base 4 * 2.0
});

// ============================================================================
// Update 4: Contract Board, Hauling Missions & Player Bounties Tests
// ============================================================================

test('Contracts: rotating NPC faction contracts (6 active, hourly rotation, completion & rep)', () => {
  let clock = 100 * HOUR_MS + 1000;
  const wallet = createInMemoryWallet({ 'pilot-1': 500 });
  const board = createContractBoard({ now: () => clock, wallet });

  const npcList = board.getActiveNpcContracts();
  assert.equal(npcList.length, NPC_ACTIVE_COUNT);

  // All 4 categories guaranteed present on the Hub board
  const categories = new Set(npcList.map(c => c.category));
  assert.equal(categories.has('mining'), true);
  assert.equal(categories.has('salvage'), true);
  assert.equal(categories.has('fishing'), true);
  assert.equal(categories.has('combat'), true);

  // Accept a mining contract, advance progress, complete it
  const miningContract = npcList.find(c => c.category === 'mining');
  const acceptRes = board.acceptNpcContract('pilot-1', miningContract.id);
  assert.equal(acceptRes.ok, true);

  // Cannot complete before quota met
  const earlyComplete = board.completeNpcContract('pilot-1', miningContract.id);
  assert.equal(earlyComplete.ok, false);

  // Advance via pilot activity helper
  const updated = board.recordPilotActivity('pilot-1', {
    category: 'mining',
    target: miningContract.target,
    sector: miningContract.sector,
    amount: miningContract.qty,
  });
  assert.equal(updated.length, 1);
  assert.equal(updated[0].readyToComplete, true);

  const doneRes = board.completeNpcContract('pilot-1', miningContract.id);
  assert.equal(doneRes.ok, true);
  assert.equal(doneRes.payout.credits, miningContract.rewards.credits);
  assert.equal(doneRes.payout.novaTokens, miningContract.rewards.novaTokens);
  assert.equal(doneRes.payout.repGained, miningContract.rewards.rep);
  assert.equal(wallet.getBalance('pilot-1'), 500 + miningContract.rewards.credits);

  // Cannot complete twice
  const dupComplete = board.completeNpcContract('pilot-1', miningContract.id);
  assert.equal(dupComplete.ok, false);

  // Faction rep updated
  const rep = board.getFactionRep('pilot-1');
  assert.equal(rep[miningContract.factionId].rep, miningContract.rewards.rep);

  // Advance clock by 1 hour -> hourly rotation refreshes board with new IDs
  const oldIds = new Set(npcList.map(c => c.id));
  clock += HOUR_MS;
  const tickRes = board.tick();
  assert.equal(tickRes.npcRotated, true);
  const nextList = board.getActiveNpcContracts();
  assert.equal(nextList.length, NPC_ACTIVE_COUNT);
  assert.equal(
    nextList.some(c => oldIds.has(c.id)),
    false,
  );
});

test('Contracts: player hauling jobs with atomic escrow, anti-self-claim, cancel & expiry refund', () => {
  let clock = 1_700_000_000_000;
  const wallet = createInMemoryWallet({
    poster: 10000,
    hauler1: 1000,
    hauler2: 1000,
  });
  const board = createContractBoard({ now: () => clock, wallet });

  // Insufficient funds rejected
  const broke = board.postHaulingContract({
    posterId: 'poster',
    item: 'qubite',
    qty: 10,
    rewardCredits: 99999,
    deadlineMs: HOUR_MS,
  });
  assert.equal(broke.ok, false);
  assert.equal(wallet.getBalance('poster'), 10000);

  // Post hauling job (escrows 3000 cr atomically)
  const postRes = board.postHaulingContract({
    posterId: 'poster',
    posterName: 'Merchant',
    item: 'qubite',
    qty: 20,
    rewardCredits: 3000,
    deadlineMs: HOUR_MS,
  });
  assert.equal(postRes.ok, true);
  assert.equal(wallet.getBalance('poster'), 7000);
  const jobId = postRes.contract.id;

  // Anti-self-claim guard: poster cannot accept their own hauling contract
  const selfAccept = board.acceptHaulingContract('poster', jobId);
  assert.equal(selfAccept.ok, false);

  // Hauler 1 accepts atomically; Hauler 2 is rejected
  const acc1 = board.acceptHaulingContract('hauler1', jobId, 'Trucker');
  assert.equal(acc1.ok, true);
  const acc2 = board.acceptHaulingContract('hauler2', jobId, 'Latecomer');
  assert.equal(acc2.ok, false);

  // Poster cannot cancel once accepted
  const badCancel = board.cancelHaulingContract('poster', jobId);
  assert.equal(badCancel.ok, false);

  // Wrong pilot cannot complete
  const wrongComplete = board.completeHaulingContract('hauler2', jobId, { item: 'qubite', qty: 20 });
  assert.equal(wrongComplete.ok, false);

  // Hauler 1 completes delivery -> receives escrowed 3000 cr
  const completeRes = board.completeHaulingContract('hauler1', jobId, { item: 'qubite', qty: 20 });
  assert.equal(completeRes.ok, true);
  assert.equal(completeRes.payoutCredits, 3000);
  assert.equal(wallet.getBalance('hauler1'), 4000);

  // Post a second job and cancel it while open -> full refund to poster
  const post2 = board.postHaulingContract({
    posterId: 'poster',
    item: 'ferrite',
    qty: 50,
    rewardCredits: 2000,
    deadlineMs: HOUR_MS,
  });
  assert.equal(wallet.getBalance('poster'), 5000);
  const cancelRes = board.cancelHaulingContract('poster', post2.contract.id);
  assert.equal(cancelRes.ok, true);
  assert.equal(cancelRes.refundedCredits, 2000);
  assert.equal(wallet.getBalance('poster'), 7000);

  // Post a third job and let it expire -> automatic escrow refund on tick
  const post3 = board.postHaulingContract({
    posterId: 'poster',
    item: 'lumen',
    qty: 30,
    rewardCredits: 1500,
    deadlineMs: HOUR_MS,
  });
  assert.equal(wallet.getBalance('poster'), 5500);
  clock += HOUR_MS + 1;
  const tickRes = board.tick();
  assert.deepEqual(tickRes.expiredHauling, [post3.contract.id]);
  assert.equal(wallet.getBalance('poster'), 7000);
  assert.equal(board.getHaulingContract(post3.contract.id).status, 'expired');
});

test('Contracts: player bounties with escrow, anti-self-claim, kill settlement, cancel & expiry refunds', () => {
  let clock = 1_700_000_000_000;
  const wallet = createInMemoryWallet({
    victim: 20000,
    ally: 10000,
    hunter: 500,
    outlaw: 5000,
  });
  const board = createContractBoard({ now: () => clock, wallet });

  // Cannot post a bounty on yourself
  const selfPost = board.postBounty({
    posterId: 'outlaw',
    targetPilotId: 'outlaw',
    targetName: 'Blackbeard',
    rewardCredits: 1000,
  });
  assert.equal(selfPost.ok, false);

  // Two pilots post bounties on outlaw
  const b1 = board.postBounty({
    posterId: 'victim',
    posterName: 'Trader',
    targetPilotId: 'outlaw',
    targetName: 'Blackbeard',
    rewardCredits: 5000,
    deadlineMs: 2 * HOUR_MS,
  });
  const b2 = board.postBounty({
    posterId: 'ally',
    posterName: 'Escort',
    targetPilotId: 'outlaw',
    targetName: 'Blackbeard',
    rewardCredits: 3000,
    deadlineMs: 2 * HOUR_MS,
  });
  assert.equal(b1.ok, true);
  assert.equal(b2.ok, true);
  assert.equal(wallet.getBalance('victim'), 15000);
  assert.equal(wallet.getBalance('ally'), 7000);

  // Anti-self-claim guard: poster cannot claim own bounty; target cannot claim own bounty
  assert.equal(board.claimBounty('victim', 'Trader', b1.bounty.id).ok, false);
  assert.equal(board.claimBounty('outlaw', 'Blackbeard', b1.bounty.id).ok, false);

  // If victim kills outlaw, victim can claim ally's bounty (b2) but NOT their own (b1)!
  const killByVictim = board.claimBountiesForKill('victim', 'Trader', 'outlaw');
  assert.equal(killByVictim.claimed.length, 1);
  assert.equal(killByVictim.claimed[0].id, b2.bounty.id);
  assert.equal(killByVictim.skipped.length, 1);
  assert.equal(killByVictim.skipped[0].bountyId, b1.bounty.id);
  assert.equal(wallet.getBalance('victim'), 18000);

  // Independent hunter claims b1; double-claim rejected
  const claimB1 = board.claimBounty('hunter', 'Boba', b1.bounty.id);
  assert.equal(claimB1.ok, true);
  assert.equal(claimB1.payoutCredits, 5000);
  assert.equal(wallet.getBalance('hunter'), 5500);
  assert.equal(board.claimBounty('hunter', 'Boba', b1.bounty.id).ok, false);

  // Cancel & expire refunds
  const b3 = board.postBounty({
    posterId: 'victim',
    targetPilotId: 'outlaw',
    targetName: 'Blackbeard',
    rewardCredits: 2000,
    deadlineMs: HOUR_MS,
  });
  const b4 = board.postBounty({
    posterId: 'ally',
    targetPilotId: 'outlaw',
    targetName: 'Blackbeard',
    rewardCredits: 1500,
    deadlineMs: HOUR_MS,
  });
  assert.equal(wallet.getBalance('victim'), 16000);
  assert.equal(wallet.getBalance('ally'), 5500);

  // Cancel b3 -> victim refunded 2000
  const cancelB3 = board.cancelBounty('victim', b3.bounty.id);
  assert.equal(cancelB3.ok, true);
  assert.equal(wallet.getBalance('victim'), 18000);

  // Expire b4 -> ally refunded 1500
  clock += HOUR_MS + 10;
  const tickRes = board.tick();
  assert.deepEqual(tickRes.expiredBounties, [b4.bounty.id]);
  assert.equal(wallet.getBalance('ally'), 7000);

  // Snapshot check
  const snap = board.snapshotBoard('hunter');
  assert.equal(snap.npcContracts.length, NPC_ACTIVE_COUNT);
  assert.ok(snap.factionRep);
  assert.ok(snap.nextNpcRefreshAt > snap.timestamp);
});
