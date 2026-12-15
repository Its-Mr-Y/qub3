'use strict';

const { describe, it } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');

const { createDb } = require('./db.js');
const {
  INSTANCE_CATALOG,
  ROLES,
  LOCKOUT_TABLE,
  getIsoWeekKey,
  scaleBossHp,
  createInstanceManager,
} = require('./instances.js');

function makeTempDir(prefix) {
  return fs.mkdtempSync(path.join(os.tmpdir(), prefix));
}

describe('Phase 4: Instanced PvE Strikes/Dungeons & Raids', () => {
  it('exports ROLES and complete INSTANCE_CATALOG (3 strikes + 1 flagship raid)', () => {
    assert.deepEqual([...ROLES], ['dps', 'logistics', 'recon', 'barge']);
    assert.equal(LOCKOUT_TABLE, 'instance_lockouts');

    const ids = Object.keys(INSTANCE_CATALOG);
    assert.deepEqual(ids, ['strike_reactor', 'strike_velvet_maw', 'strike_sovereign_vault', 'raid_sovereign_eclipse']);

    const reactor = INSTANCE_CATALOG.strike_reactor;
    assert.equal(reactor.name, 'Reactor Breach');
    assert.equal(reactor.type, 'strike');
    assert.equal(reactor.minLevel, 25);
    assert.equal(reactor.minPlayers, 1);
    assert.equal(reactor.maxPlayers, 5);
    assert.deepEqual(
      reactor.encounters.map(e => e.name),
      ['Cooling Core Defense', 'Core Overlord'],
    );

    const maw = INSTANCE_CATALOG.strike_velvet_maw;
    assert.equal(maw.name, 'Velvet Maw');
    assert.equal(maw.minLevel, 40);
    assert.equal(maw.maxPlayers, 5);
    assert.deepEqual(
      maw.encounters.map(e => e.name),
      ['Biolume Ambush', 'Void Kraken'],
    );

    const vault = INSTANCE_CATALOG.strike_sovereign_vault;
    assert.equal(vault.name, 'Sovereign Vault');
    assert.equal(vault.minLevel, 50);
    assert.equal(vault.maxPlayers, 5);
    assert.deepEqual(
      vault.encounters.map(e => e.name),
      ['Vault Security', 'Laser Gauntlet', 'Warden Construct'],
    );

    const raid = INSTANCE_CATALOG.raid_sovereign_eclipse;
    assert.equal(raid.name, 'Eclipse of the Sovereign');
    assert.equal(raid.type, 'raid');
    assert.equal(raid.minLevel, 55);
    assert.equal(raid.minPlayers, 1);
    assert.equal(raid.maxPlayers, 10);
    assert.equal(raid.weeklyLockout, true);
    assert.equal(raid.guaranteedLootTier, 'ascended');
    assert.deepEqual(
      raid.encounters.map(e => e.name),
      ['Wing 1: Outer Armada', 'Wing 2: Dreadnought Core', 'Wing 3: Emperor Sovereign'],
    );
  });

  it('validates LFG createListing, joinListing capacity/level/duplicate, and leaveListing leader transfer & close', () => {
    let clock = 1_700_000_000_000;
    const mgr = createInstanceManager({ nowFn: () => clock });

    // Unknown catalog & low level & invalid role
    assert.equal(mgr.createListing({ catalogId: 'nope', leaderId: 'p1', leaderLevel: 60 }).error, 'unknown_catalog');
    assert.equal(
      mgr.createListing({ catalogId: 'strike_reactor', leaderId: 'p1', leaderLevel: 24 }).error,
      'level_too_low',
    );
    assert.equal(
      mgr.createListing({ catalogId: 'strike_reactor', leaderId: 'p1', leaderLevel: 30, role: 'tank' }).error,
      'invalid_role',
    );

    // Valid listing
    const created = mgr.createListing({
      catalogId: 'strike_reactor',
      leaderId: 'p1',
      leaderName: 'Vega',
      leaderLevel: 30,
      role: 'dps',
      title: 'Fast Reactor Run',
    });
    assert.equal(created.ok, true);
    assert.equal(created.instance.status, 'forming');
    assert.equal(created.instance.title, 'Fast Reactor Run');
    const instId = created.instance.id;

    // Duplicate & low-level join rejections
    assert.equal(
      mgr.joinListing(instId, { pilotId: 'p1', pilotName: 'Vega', pilotLevel: 30, role: 'dps' }).error,
      'duplicate_member',
    );
    assert.equal(
      mgr.joinListing(instId, { pilotId: 'low', pilotName: 'Rookie', pilotLevel: 10, role: 'recon' }).error,
      'level_too_low',
    );

    // Fill to maxPlayers (5)
    assert.equal(
      mgr.joinListing(instId, { pilotId: 'p2', pilotName: 'Lyra', pilotLevel: 28, role: 'logistics' }).ok,
      true,
    );
    assert.equal(mgr.joinListing(instId, { pilotId: 'p3', pilotName: 'Kael', pilotLevel: 35, role: 'recon' }).ok, true);
    assert.equal(mgr.joinListing(instId, { pilotId: 'p4', pilotName: 'Orin', pilotLevel: 40, role: 'barge' }).ok, true);
    assert.equal(mgr.joinListing(instId, { pilotId: 'p5', pilotName: 'Nyx', pilotLevel: 50, role: 'dps' }).ok, true);

    // 6th pilot rejected
    assert.equal(
      mgr.joinListing(instId, { pilotId: 'p6', pilotName: 'Extra', pilotLevel: 55, role: 'dps' }).error,
      'instance_full',
    );

    // Leader leaves -> leadership transfers to p2
    const left1 = mgr.leaveListing(instId, 'p1');
    assert.equal(left1.ok, true);
    assert.equal(left1.closed, false);
    assert.equal(left1.newLeaderId, 'p2');
    assert.equal(left1.instance.leaderId, 'p2');
    assert.equal(left1.instance.memberCount, 4);

    // Remaining members leave -> closes listing
    mgr.leaveListing(instId, 'p2');
    mgr.leaveListing(instId, 'p3');
    mgr.leaveListing(instId, 'p4');
    const lastLeave = mgr.leaveListing(instId, 'p5');
    assert.equal(lastLeave.ok, true);
    assert.equal(lastLeave.closed, true);
    assert.equal(lastLeave.newLeaderId, null);
    assert.equal(lastLeave.instance.status, 'closed');

    // Closed listing no longer appears in open LFG listings
    const pub = mgr.listPublic('p1');
    assert.equal(pub.listings.length, 0);
    assert.equal(pub.activeInstance, null);
  });

  it('enforces ready check, scales boss HP by party size, transitions boss phases 1/2/3, and clears 3-encounter Strike', () => {
    let clock = Date.UTC(2026, 11, 15, 14, 0, 0);
    const clearEvents = [];
    const mgr = createInstanceManager({
      nowFn: () => clock,
      onClear: payload => clearEvents.push(payload),
    });

    const created = mgr.createListing({
      catalogId: 'strike_sovereign_vault',
      leaderId: 'p1',
      leaderName: 'Alpha',
      leaderLevel: 55,
      role: 'dps',
    });
    const instId = created.instance.id;
    mgr.joinListing(instId, { pilotId: 'p2', pilotName: 'Beta', pilotLevel: 52, role: 'logistics' });
    mgr.joinListing(instId, { pilotId: 'p3', pilotName: 'Gamma', pilotLevel: 58, role: 'recon' });

    // Non-leader cannot start
    assert.equal(mgr.startInstance(instId, 'p2').error, 'not_leader');
    // Unready members block start
    const unreadyStart = mgr.startInstance(instId, 'p1');
    assert.equal(unreadyStart.error, 'members_not_ready');
    assert.deepEqual(unreadyStart.unreadyPilots, ['p2', 'p3']);

    // Ready everyone up
    assert.equal(mgr.setReady(instId, 'p2', true).allReady, false);
    assert.equal(mgr.setReady(instId, 'p3', true).allReady, true);

    const started = mgr.startInstance(instId, 'p1');
    assert.equal(started.ok, true);
    assert.equal(started.instance.status, 'active');
    assert.equal(started.encounter.index, 0);
    assert.equal(started.encounter.name, 'Vault Security');
    assert.equal(started.encounter.phase, 1);

    // Verify player-scaled boss HP for 3 players (18000 * (1 + 2 * 0.45) = 34200)
    const expectedEnc0Hp = scaleBossHp(18000, 3);
    assert.equal(expectedEnc0Hp, 34200);
    assert.equal(started.encounter.maxHp, expectedEnc0Hp);

    // Cannot join active instance
    assert.equal(
      mgr.joinListing(instId, { pilotId: 'p4', pilotName: 'Late', pilotLevel: 60, role: 'dps' }).error,
      'instance_not_forming',
    );

    // Advance time 10s and deal damage across phase thresholds
    clock += 10_000;
    const hit1 = mgr.damageEncounter(instId, 'p1', 12000); // 22200/34200 = 64.9% -> Phase 2
    assert.equal(hit1.ok, true);
    assert.equal(hit1.phase, 2);
    assert.equal(hit1.phaseTransitions.length, 1);
    assert.deepEqual({ from: hit1.phaseTransitions[0].from, to: hit1.phaseTransitions[0].to }, { from: 1, to: 2 });

    clock += 10_000;
    const hit2 = mgr.damageEncounter(instId, 'p2', 12000); // 10200/34200 = 29.8% -> Phase 3
    assert.equal(hit2.phase, 3);
    assert.equal(hit2.phaseTransitions.length, 1);
    assert.deepEqual({ from: hit2.phaseTransitions[0].from, to: hit2.phaseTransitions[0].to }, { from: 2, to: 3 });

    // Defeat Encounter 0 -> advances to Encounter 1 (Laser Gauntlet)
    clock += 5_000;
    const finish0 = mgr.damageEncounter(instId, 'p3', 15000);
    assert.equal(finish0.encounterCleared, true);
    assert.equal(finish0.instanceCompleted, false);
    assert.equal(finish0.appliedDamage, 10200); // capped at remaining HP
    assert.equal(finish0.instance.encounterIndex, 1);
    assert.equal(finish0.instance.encounter.name, 'Laser Gauntlet');
    assert.equal(finish0.instance.encounter.phase, 1);
    assert.equal(clearEvents.length, 0); // Strike fires onClear on final boss

    // One-shot Encounter 1 -> verifies multi-phase jump (1->2->3) and advances to Encounter 2 (Warden Construct)
    clock += 5_000;
    const enc1Hp = finish0.instance.encounter.maxHp;
    const finish1 = mgr.damageEncounter(instId, 'p1', enc1Hp);
    assert.equal(finish1.encounterCleared, true);
    assert.equal(finish1.phase, 3);
    assert.equal(finish1.phaseTransitions.length, 2);
    assert.equal(finish1.instance.encounterIndex, 2);
    assert.equal(finish1.instance.encounter.name, 'Warden Construct');

    // Defeat final Encounter 2 -> completes strike & fires onClear
    clock += 10_000;
    const enc2Hp = finish1.instance.encounter.maxHp;
    mgr.damageEncounter(instId, 'p1', Math.floor(enc2Hp * 0.6));
    const finish2 = mgr.damageEncounter(instId, 'p2', enc2Hp);
    assert.equal(finish2.encounterCleared, true);
    assert.equal(finish2.instanceCompleted, true);
    assert.equal(finish2.instance.status, 'completed');
    assert.equal(clearEvents.length, 1);

    const clear = clearEvents[0];
    assert.equal(clear.catalogId, 'strike_sovereign_vault');
    assert.equal(clear.isFinalClear, true);
    assert.equal(clear.guaranteedLootTier, 'exotic');
    assert.equal(clear.rewards.pilotXp, 5200);
    assert.equal(clear.rewards.credits, 10500);
    assert.equal(clear.rewards.novaTokens, 12);
    assert.equal(clear.contributions[0].pilotId, 'p1');
    assert.ok(clear.contributions[0].dps > 0);
    assert.ok(clear.contributions[0].contributionPct > 50);

    // Pilots released after completion and can create a new listing
    const nextRun = mgr.createListing({
      catalogId: 'strike_velvet_maw',
      leaderId: 'p1',
      leaderName: 'Alpha',
      leaderLevel: 55,
      role: 'dps',
    });
    assert.equal(nextRun.ok, true);
  });

  it('persists weekly Raid wing lockouts in WalDatabase instance_lockouts and resets next ISO week', () => {
    const tmpDir = makeTempDir('qub3-phase4-raid-');
    try {
      // Tuesday Dec 15, 2026 -> ISO week 2026-W51
      let clock = Date.UTC(2026, 11, 15, 18, 0, 0);
      const week1 = getIsoWeekKey(clock);
      assert.equal(week1, '2026-W51');

      const db1 = createDb(tmpDir, { tables: ['instance_lockouts'] });
      const clears = [];
      const mgr1 = createInstanceManager({
        walDb: db1,
        nowFn: () => clock,
        onClear: ev => clears.push(ev),
      });

      const created = mgr1.createListing({
        catalogId: 'raid_sovereign_eclipse',
        leaderId: 'raid_p1',
        leaderName: 'Commander',
        leaderLevel: 60,
        role: 'dps',
      });
      const raidId = created.instance.id;
      mgr1.joinListing(raidId, { pilotId: 'raid_p2', pilotName: 'Healer', pilotLevel: 58, role: 'logistics' });
      mgr1.setReady(raidId, 'raid_p2', true);
      const started = mgr1.startInstance(raidId, 'raid_p1');
      assert.equal(started.ok, true);
      assert.equal(started.encounter.name, 'Wing 1: Outer Armada');

      // Clear Wing 0
      const w0Res = mgr1.damageEncounter(raidId, 'raid_p1', started.encounter.maxHp);
      assert.equal(w0Res.encounterCleared, true);
      assert.equal(w0Res.instanceCompleted, false);
      assert.equal(clears.length, 1);
      assert.equal(clears[0].wingIndex, 0);
      assert.equal(clears[0].guaranteedLootTier, 'ascended');
      assert.equal(clears[0].perPilotRewards.raid_p1.lootEligible, true);
      assert.equal(clears[0].perPilotRewards.raid_p1.guaranteedLootTier, 'ascended');

      // Clear Wing 1 & Wing 2
      const w1Res = mgr1.damageEncounter(raidId, 'raid_p1', w0Res.instance.encounter.maxHp);
      assert.equal(w1Res.encounterCleared, true);
      assert.equal(clears.length, 2);
      assert.equal(clears[1].wingIndex, 1);

      const w2Res = mgr1.damageEncounter(raidId, 'raid_p2', w1Res.instance.encounter.maxHp);
      assert.equal(w2Res.encounterCleared, true);
      assert.equal(w2Res.instanceCompleted, true);
      assert.equal(clears.length, 3);
      assert.equal(clears[2].wingIndex, 2);
      assert.equal(clears[2].isFinalClear, true);

      // Verify persisted rows in walDb instance_lockouts table
      assert.equal(db1.count('instance_lockouts'), 6); // 2 pilots * 3 wings
      db1.close();

      // Reopen WalDatabase from disk to verify crash/restart persistence
      const db2 = createDb(tmpDir, { tables: ['instance_lockouts'] });
      const clears2 = [];
      const mgr2 = createInstanceManager({
        walDb: db2,
        nowFn: () => clock,
        onClear: ev => clears2.push(ev),
      });

      const lockCheck = mgr2.checkLockout('raid_p1', 'raid_sovereign_eclipse', 0, clock);
      assert.equal(lockCheck.locked, true);
      assert.equal(lockCheck.weekKey, '2026-W51');
      assert.equal(lockCheck.clearedAt, clock);

      // listPublic reflects all 3 locked wings for raid_p1
      const pub = mgr2.listPublic('raid_p1');
      assert.equal(pub.catalog.length, 4);
      assert.equal(pub.lockouts.length, 3);
      assert.equal(
        pub.lockouts.every(l => l.locked === true),
        true,
      );

      // Re-running Wing 0 in the same week with a fresh guildmate (raid_p3):
      // raid_p1 is locked out (no duplicate Ascended), raid_p3 gets Ascended + lockout!
      const rerun = mgr2.createListing({
        catalogId: 'raid_sovereign_eclipse',
        leaderId: 'raid_p1',
        leaderName: 'Commander',
        leaderLevel: 60,
        role: 'dps',
      });
      mgr2.joinListing(rerun.instance.id, { pilotId: 'raid_p3', pilotName: 'Fresh', pilotLevel: 56, role: 'recon' });
      mgr2.setReady(rerun.instance.id, 'raid_p3', true);
      const rerunStart = mgr2.startInstance(rerun.instance.id, 'raid_p1');
      mgr2.damageEncounter(rerun.instance.id, 'raid_p1', rerunStart.encounter.maxHp);

      assert.equal(clears2.length, 1);
      assert.equal(clears2[0].perPilotRewards.raid_p1.lockedOut, true);
      assert.equal(clears2[0].perPilotRewards.raid_p1.lootEligible, false);
      assert.equal(clears2[0].perPilotRewards.raid_p1.guaranteedLootTier, null);
      assert.equal(clears2[0].perPilotRewards.raid_p3.lockedOut, false);
      assert.equal(clears2[0].perPilotRewards.raid_p3.lootEligible, true);
      assert.equal(clears2[0].perPilotRewards.raid_p3.guaranteedLootTier, 'ascended');

      // Advance clock 7 days -> ISO week 2026-W52 -> lockouts reset
      const nextWeekClock = clock + 7 * 24 * 60 * 60 * 1000;
      const nextWeekLock = mgr2.checkLockout('raid_p1', 'raid_sovereign_eclipse', 0, nextWeekClock);
      assert.equal(nextWeekLock.weekKey, '2026-W52');
      assert.equal(nextWeekLock.locked, false);

      db2.close();
    } finally {
      fs.rmSync(tmpDir, { recursive: true, force: true });
    }
  });

  it('auto-registers instance_lockouts table on default WalDatabase and supports 10-player Raid capacity', () => {
    const tmpDir = makeTempDir('qub3-phase4-defaultdb-');
    try {
      const db = createDb(tmpDir); // default tables only
      const mgr = createInstanceManager({ walDb: db });

      const created = mgr.createListing({
        catalogId: 'raid_sovereign_eclipse',
        leaderId: 'p0',
        leaderName: 'Pilot0',
        leaderLevel: 60,
        role: 'dps',
      });
      assert.equal(created.ok, true);

      for (let i = 1; i < 10; i += 1) {
        const res = mgr.joinListing(created.instance.id, {
          pilotId: `p${i}`,
          pilotName: `Pilot${i}`,
          pilotLevel: 55,
          role: ROLES[i % ROLES.length],
        });
        assert.equal(res.ok, true);
        mgr.setReady(created.instance.id, `p${i}`, true);
      }

      // 11th pilot rejected
      assert.equal(
        mgr.joinListing(created.instance.id, { pilotId: 'p10', pilotName: 'Overflow', pilotLevel: 60, role: 'dps' })
          .error,
        'instance_full',
      );

      const started = mgr.startInstance(created.instance.id, 'p0');
      assert.equal(started.ok, true);
      assert.equal(started.encounter.maxHp, scaleBossHp(45000, 10));

      // Clear Wing 0 -> writes to auto-registered instance_lockouts without throwing
      mgr.damageEncounter(created.instance.id, 'p0', started.encounter.maxHp);
      assert.equal(mgr.checkLockout('p0', 'raid_sovereign_eclipse', 0).locked, true);
      assert.equal(db.count('instance_lockouts'), 10);

      db.close();
    } finally {
      fs.rmSync(tmpDir, { recursive: true, force: true });
    }
  });

  it('exposes damageBoss alias, getActiveInstanceForPilot, and 3D boss metadata (bossName, bossHull, escorts)', () => {
    let clock = Date.UTC(2026, 11, 15, 20, 0, 0);
    const mgr = createInstanceManager({ nowFn: () => clock });
    const created = mgr.createListing({
      catalogId: 'strike_reactor',
      leaderId: 'pilot_3d',
      leaderName: 'Valkyrie',
      leaderLevel: 35,
      role: 'dps',
    });
    assert.equal(created.ok, true);
    const instId = created.instance.id;
    assert.equal(mgr.getActiveInstanceForPilot('pilot_3d').id, instId);

    const started = mgr.startInstance(instId, 'pilot_3d');
    assert.equal(started.ok, true);
    assert.equal(started.encounter.bossName, 'Cooling Core Sentinel');
    assert.equal(started.encounter.bossHull, 'furnace');
    assert.equal(started.encounter.escorts, 2);
    assert.equal(started.encounter.bossHp, started.encounter.maxHp);

    // damageBoss alias clears encounter 0 and advances to Core Overlord
    const r1 = mgr.damageBoss(instId, 'pilot_3d', started.encounter.maxHp);
    assert.equal(r1.ok, true);
    assert.equal(r1.encounterCleared, true);
    assert.equal(r1.instanceCompleted, false);
    assert.equal(r1.instance.encounter.bossName, 'Core Overlord');
    assert.equal(r1.instance.encounter.bossHull, 'dreadnought');

    // Clear final boss -> pilot released from active instance
    const r2 = mgr.damageBoss(instId, 'pilot_3d', r1.instance.encounter.maxHp);
    assert.equal(r2.ok, true);
    assert.equal(r2.instanceCompleted, true);
    assert.equal(mgr.getActiveInstanceForPilot('pilot_3d'), null);
  });
});
