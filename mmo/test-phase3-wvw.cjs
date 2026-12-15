'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');

const { WalDatabase } = require('./db.js');
const {
  SECTOR_ID,
  SECTOR_META,
  ASSIGNMENT_MODE,
  FACTIONS,
  TEAMS,
  OBJECTIVES,
  REWARD_TRACK,
  createWvwEngine,
} = require('./wvw.js');

const BASE_TIME = Date.UTC(2026, 11, 14, 12, 0, 0); // 2026-12-14T12:00:00Z

test('WvW constants: 2 teams only (Solaris vs Obsidian), 5 objectives, 10-tier reward track', () => {
  assert.equal(SECTOR_ID, 'crucible');
  assert.equal(SECTOR_META.name, 'The Crucible');
  assert.equal(SECTOR_META.pvp, true);
  assert.equal(ASSIGNMENT_MODE, 'auto-balanced');

  assert.strictEqual(TEAMS, FACTIONS);
  assert.deepEqual(Object.keys(FACTIONS).sort(), ['obsidian', 'solaris']);
  assert.equal(FACTIONS.aether, undefined);
  assert.equal(FACTIONS.solaris.name, 'Solaris Vanguard');
  assert.equal(FACTIONS.solaris.color, '#3cf0ff');
  assert.equal(FACTIONS.obsidian.name, 'Obsidian Syndicate');
  assert.equal(FACTIONS.obsidian.color, '#ff4db8');

  assert.equal(Object.keys(OBJECTIVES).length, 5);
  assert.equal(OBJECTIVES.north_bastion.ptsPerTick, 15);
  assert.equal(OBJECTIVES.south_citadel.ptsPerTick, 15);
  assert.equal(OBJECTIVES.central_spire.ptsPerTick, 25);
  assert.equal(OBJECTIVES.alpha_refinery.ptsPerTick, 8);
  assert.equal(OBJECTIVES.beta_relay.ptsPerTick, 8);

  assert.equal(REWARD_TRACK.length, 10);
  assert.equal(REWARD_TRACK[0].xpRequired, 250);
  assert.equal(REWARD_TRACK[9].xpRequired, 5000);
  for (let i = 1; i < REWARD_TRACK.length; i += 1) {
    assert.ok(REWARD_TRACK[i].xpRequired > REWARD_TRACK[i - 1].xpRequired);
    assert.equal(REWARD_TRACK[i].tier, i + 1);
  }
  assert.ok(REWARD_TRACK.some(t => t.gearBox && t.gearBox.rarity === 'exotic'));
  assert.ok(REWARD_TRACK.some(t => t.gearBox && t.gearBox.rarity === 'ascended'));
  assert.ok(REWARD_TRACK.some(t => typeof t.title === 'string' && t.title.length > 0));
});

test('WvW auto-balanced 2-team assignment: even split, random tie-break & partyId cohesion', () => {
  let now = BASE_TIME;
  const rolls = [0.2, 0.8]; // 0.2 -> solaris, 0.8 -> obsidian
  let rollIdx = 0;
  const engine = createWvwEngine({
    walDb: null,
    nowFn: () => now,
    randomFn: () => rolls[rollIdx++ % rolls.length],
  });

  // 1. Tie at 0 vs 0 -> random roll 0.2 picks solaris
  const a1 = engine.assignBalancedTeam('solo-1', { solaris: 0, obsidian: 0 });
  assert.equal(a1.ok, true);
  assert.equal(a1.assignmentMode, 'auto-balanced');
  assert.equal(a1.faction.id, 'solaris');
  assert.equal(a1.reason, 'tie_random');

  // 2. Solaris leads 1 vs 0 -> next pilot auto-balances to obsidian
  const a2 = engine.assignBalancedTeam('solo-2', { solaris: 1, obsidian: 0 });
  assert.equal(a2.ok, true);
  assert.equal(a2.faction.id, 'obsidian');
  assert.equal(a2.reason, 'balance');

  // 3. Tie at 1 vs 1 -> random roll 0.8 picks obsidian
  const a3 = engine.assignBalancedTeam('solo-3', { solaris: 1, obsidian: 1 });
  assert.equal(a3.ok, true);
  assert.equal(a3.faction.id, 'obsidian');
  assert.equal(a3.reason, 'tie_random');

  // 4. Obsidian leads 2 vs 1 -> next pilot balances to solaris
  const a4 = engine.assignBalancedTeam('solo-4', { solaris: 1, obsidian: 2 });
  assert.equal(a4.ok, true);
  assert.equal(a4.faction.id, 'solaris');
  assert.equal(a4.reason, 'balance');

  // 5. Even split without explicit activeCounts (uses internal roster)
  const a5 = engine.assignBalancedTeam('solo-5'); // 2 vs 2 -> tie roll 0.2 -> solaris
  const a6 = engine.assignBalancedTeam('solo-6'); // 3 vs 2 -> balance -> obsidian
  assert.equal(a5.faction.id, 'solaris');
  assert.equal(a6.faction.id, 'obsidian');

  // 6. Party cohesion keeps grouped party members on the same side (NOT Guilds)
  const pLead = engine.assignBalancedTeam('party-lead', { solaris: 2, obsidian: 4 }, 'party-alpha');
  assert.equal(pLead.ok, true);
  assert.equal(pLead.faction.id, 'solaris');
  assert.equal(pLead.partyId, 'party-alpha');

  // Even though solaris now has more active players (5 vs 2), party-mate stays on solaris!
  const pMate = engine.assignBalancedTeam('party-mate', { solaris: 5, obsidian: 2 }, 'party-alpha');
  assert.equal(pMate.ok, true);
  assert.equal(pMate.faction.id, 'solaris');
  assert.equal(pMate.reason, 'party_cohesion');
  assert.equal(pMate.partyId, 'party-alpha');

  // 7. Re-calling assignBalancedTeam for an already assigned pilot preserves team
  const repeat = engine.assignBalancedTeam('party-mate', { solaris: 10, obsidian: 0 }, 'party-alpha');
  assert.equal(repeat.ok, true);
  assert.equal(repeat.alreadyAssigned, true);
  assert.equal(repeat.faction.id, 'solaris');

  // 8. Cannot switch team mid-week via joinFaction override
  const switchAttempt = engine.joinFaction('solo-1', 'obsidian');
  assert.equal(switchAttempt.ok, false);
  assert.equal(switchAttempt.error, 'faction_locked');

  // 9. Unknown 3rd faction rejected
  assert.equal(engine.joinFaction('new-pilot', 'aether').ok, false);
});

test('WvW capture ring 0..100 & ownership flips (Team Solaris vs Team Obsidian, zero Guild coupling)', () => {
  let now = BASE_TIME;
  const events = [];
  const engine = createWvwEngine({
    walDb: null,
    nowFn: () => now,
    onEvent: (type, payload) => events.push({ type, payload }),
  });

  engine.joinFaction('p-sol', 'solaris');
  engine.joinFaction('p-obs', 'obsidian');

  // Mismatched team rejected
  const mismatch = engine.captureStep('central_spire', 'obsidian', 'p-sol', 50);
  assert.equal(mismatch.ok, false);
  assert.equal(mismatch.error, 'faction_mismatch');

  // Partial capture 0 -> 60
  const step1 = engine.captureStep('central_spire', 'solaris', 'p-sol', 60);
  assert.equal(step1.ok, true);
  assert.equal(step1.flipped, false);
  assert.equal(step1.captureProgress, 60);
  assert.equal(step1.ownerFaction, null);

  // Complete capture 60 -> 100 flips ownership to Team Solaris
  const step2 = engine.captureStep('central_spire', 'solaris', 'p-sol', 45);
  assert.equal(step2.ok, true);
  assert.equal(step2.flipped, true);
  assert.equal(step2.ownerFaction, 'solaris');
  assert.equal(step2.warfrontXpAwarded, 250);
  assert.equal(step2.factionPointsAwarded, 40);
  assert.equal(step2.claimedByGuild, undefined);
  assert.equal(step2.guildBanner, undefined);

  const solState = engine.getPilotState('p-sol');
  assert.equal(solState.captures, 1);
  assert.equal(solState.warfrontXp, 250);
  assert.equal(solState.trackTier, 1);

  // Team Obsidian contests Central Spire
  const contest1 = engine.captureStep('central_spire', 'obsidian', 'p-obs', 50);
  assert.equal(contest1.flipped, false);
  assert.equal(contest1.ownerFaction, 'solaris');
  assert.equal(contest1.capturingFaction, 'obsidian');

  // Team Solaris defends & pushes back 20%
  const defend = engine.captureStep('central_spire', 'solaris', 'p-sol', 20);
  assert.equal(defend.flipped, false);
  assert.equal(defend.captureProgress, 30);

  // Team Obsidian finishes remaining 70% to flip
  const contest2 = engine.captureStep('central_spire', 'obsidian', 'p-obs', 70);
  assert.equal(contest2.flipped, true);
  assert.equal(contest2.ownerFaction, 'obsidian');
  assert.equal(events.filter(e => e.type === 'objective_captured').length, 2);
});

test('WvW supply convoys: escort fortification on arrival & enemy interception', () => {
  let now = BASE_TIME;
  const engine = createWvwEngine({ walDb: null, nowFn: () => now });

  engine.joinFaction('p-sol', 'solaris');
  engine.joinFaction('p-obs', 'obsidian');

  // Capture North Bastion for Solaris
  engine.captureStep('north_bastion', 'solaris', 'p-sol', 100);
  const scoreBefore = engine.snapshot('p-sol').scores.solaris;

  // Invalid depot / keep rejected
  assert.equal(engine.spawnConvoy('north_bastion', 'central_spire', 'solaris').ok, false);
  assert.equal(engine.spawnConvoy('alpha_refinery', 'beta_relay', 'solaris').ok, false);

  // Spawn supply convoy Alpha Refinery -> North Bastion
  const spawned = engine.spawnConvoy('alpha_refinery', 'north_bastion', 'solaris');
  assert.equal(spawned.ok, true);
  assert.equal(spawned.convoy.status, 'en_route');

  // Advance halfway (10s * 5/s = 50%)
  const mid = engine.advanceConvoys(10);
  assert.equal(mid.ok, true);
  assert.equal(mid.arrived.length, 0);
  assert.equal(mid.activeCount, 1);

  // Advance to arrival (another 10s)
  const done = engine.advanceConvoys(10);
  assert.equal(done.ok, true);
  assert.equal(done.arrived.length, 1);
  assert.equal(done.arrived[0].fortified, true);
  assert.equal(done.arrived[0].fortification, 1);
  assert.ok(engine.snapshot('p-sol').scores.solaris > scoreBefore);

  // Spawn a second convoy and have Obsidian intercept it
  const spawned2 = engine.spawnConvoy('beta_relay', 'north_bastion', 'solaris');
  assert.equal(spawned2.ok, true);

  // Friendly intercept rejected
  assert.equal(engine.interceptConvoy(spawned2.convoy.id, 'solaris', 'p-sol').ok, false);

  // Enemy intercept succeeds
  const intercepted = engine.interceptConvoy(spawned2.convoy.id, 'obsidian', 'p-obs');
  assert.equal(intercepted.ok, true);
  assert.equal(intercepted.convoy.status, 'intercepted');
  assert.ok(intercepted.warfrontPointsAwarded > 0);
  assert.ok(intercepted.warfrontXpAwarded > 0);

  const obsState = engine.getPilotState('p-obs');
  assert.equal(obsState.convoys, 1);
  assert.equal(obsState.convoysIntercepted, 1);
  assert.equal(obsState.warfrontXp, intercepted.warfrontXpAwarded);

  // Double-intercept rejected
  assert.equal(engine.interceptConvoy(spawned2.convoy.id, 'obsidian', 'p-obs').ok, false);
});

test('WvW PvP kills, skirmish scoring ticks, and idempotent 10-tier personal Reward Track claims', () => {
  let now = BASE_TIME;
  const engine = createWvwEngine({
    walDb: null,
    nowFn: () => now,
    tickIntervalMs: 60_000,
  });

  engine.joinFaction('ace', 'solaris');
  engine.joinFaction('rival', 'obsidian');

  // Self-kill and friendly fire rejected
  assert.equal(engine.recordPvpKill('ace', 'solaris', 'ace', 'solaris').ok, false);
  assert.equal(engine.recordPvpKill('ace', 'solaris', 'ally', 'solaris').ok, false);

  // 4 PvP kills -> 4 * 75 = 300 XP (unlocks Tier 1 at 250 XP)
  for (let i = 0; i < 4; i += 1) {
    const k = engine.recordPvpKill('ace', 'solaris', 'rival', 'obsidian');
    assert.equal(k.ok, true);
  }

  const aceState = engine.getPilotState('ace');
  assert.equal(aceState.kills, 4);
  assert.equal(aceState.warfrontXp, 300);
  assert.equal(aceState.trackTier, 1);
  assert.deepEqual(aceState.unclaimedTiers, [1]);

  // Tier 2 locked (requires 600 XP)
  const lockedClaim = engine.claimTrackReward('ace', 2);
  assert.equal(lockedClaim.ok, false);
  assert.equal(lockedClaim.error, 'tier_not_unlocked');

  // Claim Tier 1 succeeds
  const claim1 = engine.claimTrackReward('ace', 1);
  assert.equal(claim1.ok, true);
  assert.equal(claim1.reward.credits, 1500);
  assert.equal(claim1.reward.novaTokens, 2);
  assert.equal(claim1.reward.title, 'Crucible Recruit');

  // Duplicate claim is idempotently rejected
  const claim1Dup = engine.claimTrackReward('ace', 1);
  assert.equal(claim1Dup.ok, false);
  assert.equal(claim1Dup.alreadyClaimed, true);
  assert.equal(claim1Dup.reward, null);

  // Capture objectives and run skirmish ticks
  engine.captureStep('north_bastion', 'solaris', 'ace', 100); // 15 pts/tick
  engine.captureStep('alpha_refinery', 'solaris', 'ace', 100); // 8 pts/tick
  engine.captureStep('central_spire', 'obsidian', 'rival', 100); // 25 pts/tick

  const beforeTick = engine.snapshot('ace').scores;
  now += 2 * 60_000; // 2 ticks
  const tickRes = engine.tick(now);
  assert.equal(tickRes.ok, true);
  assert.equal(tickRes.ticksElapsed, 2);
  assert.equal(tickRes.scoredByFaction.solaris, (15 + 8) * 2);
  assert.equal(tickRes.scoredByFaction.obsidian, 25 * 2);
  assert.equal(tickRes.scores.solaris, beforeTick.solaris + 46);
  assert.equal(tickRes.scores.obsidian, beforeTick.obsidian + 50);
});

test('WvW WAL persistence across restarts, weekly rollover & Unity snapshot format', () => {
  const tmpDir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-wvw-'));
  let now = BASE_TIME;

  try {
    const db1 = new WalDatabase(tmpDir);
    const engine1 = createWvwEngine({ walDb: db1, nowFn: () => now, randomFn: () => 0.9 });

    const assigned = engine1.assignBalancedTeam('cmdr', { solaris: 0, obsidian: 0 }, 'party-7');
    assert.equal(assigned.faction.id, 'obsidian');

    engine1.captureStep('south_citadel', 'obsidian', 'cmdr', 100);
    engine1.captureStep('beta_relay', 'obsidian', 'cmdr', 100);
    engine1.spawnConvoy('beta_relay', 'south_citadel', 'obsidian');
    engine1.recordPvpKill('cmdr', 'obsidian', 'foe', 'solaris');
    engine1.claimTrackReward('cmdr', 1); // 150 + 100 + 75 = 325 XP -> Tier 1 unlocked

    now += 60_000;
    engine1.tick(now);
    const snap1 = engine1.snapshot('cmdr');
    db1.close();

    // Reopen WAL database in a fresh engine instance
    const db2 = new WalDatabase(tmpDir);
    const engine2 = createWvwEngine({ walDb: db2, nowFn: () => now, randomFn: () => 0.1 });
    const snap2 = engine2.snapshot('cmdr');

    assert.equal(snap2.sector.id, 'crucible');
    assert.equal(snap2.assignmentMode, 'auto-balanced');
    assert.equal(snap2.skirmish.assignmentMode, 'auto-balanced');
    assert.equal(snap2.skirmish.id, snap1.skirmish.id);
    assert.deepEqual(snap2.scores, snap1.scores);
    assert.equal(snap2.objectives.length, 5);
    assert.equal(snap2.factions.length, 2);
    assert.equal(snap2.rewardTrack.length, 10);
    assert.equal(snap2.rewardTrack[0].claimed, true);
    assert.equal(snap2.pilot.faction, 'obsidian');
    assert.equal(snap2.pilot.warfrontXp, 325);
    assert.deepEqual(snap2.pilot.claimedTiers, [1]);

    const south = snap2.objectives.find(o => o.id === 'south_citadel');
    assert.equal(south.ownerFaction, 'obsidian');
    assert.equal(south.fortification, 1); // Convoy arrived during the 60s tick
    assert.equal(south.claimedByGuild, undefined);

    // Advance past weekly skirmish end to verify rollover unlocks team assignment
    now = snap2.skirmish.endsAt + 1000;
    const rollover = engine2.tick(now);
    assert.equal(rollover.rolledOver, true);
    assert.equal(rollover.completedSkirmish.winnerFaction, 'obsidian');

    // Pilot can now be auto-assigned to Solaris in the new weekly skirmish
    const newWeekAssign = engine2.assignBalancedTeam('cmdr', { solaris: 0, obsidian: 1 });
    assert.equal(newWeekAssign.ok, true);
    assert.equal(newWeekAssign.faction.id, 'solaris');

    db2.close();
  } finally {
    fs.rmSync(tmpDir, { recursive: true, force: true });
  }
});
