'use strict';

const { describe, it } = require('node:test');
const assert = require('node:assert/strict');

const galaxy = require('./galaxy');
const roles = require('./roles');
const social = require('./social-hub');

describe('Update 5 — Expanded Galaxy Graph & 3D Star Map (mmo/galaxy.js)', () => {
  it('defines all 7 sectors with valid 3D coordinates and symmetric gate links', () => {
    const expectedIds = ['hub', 'haven', 'drift', 'rim', 'foundry', 'abyss', 'reach'];
    assert.deepEqual(galaxy.SECTOR_IDS, expectedIds);
    assert.equal(galaxy.listSectors().length, 7);

    for (const sector of galaxy.listSectors()) {
      assert.equal(typeof sector.coords.x, 'number');
      assert.equal(typeof sector.coords.y, 'number');
      assert.equal(typeof sector.coords.z, 'number');
      assert.ok(sector.security >= 0 && sector.security <= 1);
      assert.ok(sector.gates.length >= 2, `${sector.id} should have at least 2 gates`);

      // Verify bidirectional gate symmetry
      for (const neighborId of sector.gates) {
        assert.ok(galaxy.areLinked(neighborId, sector.id), `Gate ${sector.id} -> ${neighborId} must be symmetric`);
      }
    }
  });

  it('configures the 3 new frontier sectors with expected links and properties', () => {
    const foundry = galaxy.getSector('foundry');
    assert.equal(foundry.name, 'The Foundry');
    assert.deepEqual(foundry.gates.slice().sort(), ['drift', 'rim']);
    assert.ok(foundry.resources.includes('pyrene'));
    assert.ok(foundry.resources.includes('qubite'));

    const abyss = galaxy.getSector('abyss');
    assert.equal(abyss.name, 'Velvet Abyss');
    assert.deepEqual(abyss.gates.slice().sort(), ['drift', 'haven']);
    assert.equal(abyss.safe, true);
    assert.ok(abyss.fishingRarityBonus > 1);

    const reach = galaxy.getSector('reach');
    assert.equal(reach.name, 'Shattered Reach');
    assert.deepEqual(reach.gates.slice().sort(), ['drift', 'rim']);
    assert.equal(reach.pvp, true);
    assert.ok(reach.salvageYieldMultiplier > 1);
  });

  it('computes BFS shortest paths and respects avoidPvp routing constraints', () => {
    const same = galaxy.findRoute('hub', 'hub');
    assert.equal(same.ok, true);
    assert.equal(same.hops, 0);
    assert.deepEqual(same.path, ['hub']);

    const toFoundry = galaxy.findRoute('hub', 'foundry');
    assert.equal(toFoundry.ok, true);
    assert.equal(toFoundry.hops, 2);
    assert.equal(toFoundry.path[0], 'hub');
    assert.equal(toFoundry.path[2], 'foundry');
    assert.ok(toFoundry.totalDistance > 0);

    const safeToFoundry = galaxy.findRoute('hub', 'foundry', { avoidPvp: true });
    assert.equal(safeToFoundry.ok, true);
    assert.deepEqual(safeToFoundry.path, ['hub', 'drift', 'foundry']);
    assert.equal(safeToFoundry.crossesPvp, false);

    const safeToReach = galaxy.findRoute('hub', 'reach', { avoidPvp: true });
    assert.equal(safeToReach.ok, false);
    assert.equal(safeToReach.error, 'no_safe_route');

    const havenToReach = galaxy.findRoute('haven', 'reach');
    assert.equal(havenToReach.ok, true);
    assert.equal(havenToReach.hops, 3);
    assert.equal(havenToReach.crossesPvp, true);

    const unknown = galaxy.findRoute('hub', 'nowhere');
    assert.equal(unknown.ok, false);
    assert.equal(unknown.error, 'unknown_destination');
  });

  it('produces a Unity 3D starMapSnapshot with pilot counts, events, and deduplicated edges', () => {
    const snap = galaxy.starMapSnapshot({ hub: 14, foundry: 5, abyss: 3, reach: 2 }, [
      { id: 'ev1', sector: 'foundry', type: 'ore_surge', title: 'Pyrene Surge', endsAt: 999999 },
      { id: 'ev2', sector: 'reach', type: 'derelict', title: 'Carrier Hulk' },
      { id: 'ev3', sector: 'nonexistent', type: 'ignored' },
    ]);

    assert.equal(snap.nodes.length, 7);
    assert.equal(snap.totals.sectors, 7);
    assert.equal(snap.totals.totalPilots, 24);
    assert.equal(snap.totals.activeEventCount, 2);

    const foundryNode = snap.nodes.find(n => n.id === 'foundry');
    assert.equal(foundryNode.pilots, 5);
    assert.equal(foundryNode.events.length, 1);
    assert.equal(foundryNode.events[0].title, 'Pyrene Surge');

    // Undirected edge count across 7-node graph:
    // hub-haven, hub-drift, hub-rim, haven-abyss, drift-abyss, drift-foundry, drift-reach, rim-foundry, rim-reach = 9
    assert.equal(snap.edges.length, 9);
  });
});

describe('Update 6 — Co-op Ship Roles, Fleet Synergy & T2 Hulls (mmo/roles.js)', () => {
  it('defines all 3 Tier-2 hulls with Workshop recipes and craft validation', () => {
    for (const id of ['valkyrie_logi', 'spectre_recon', 'titan_barge']) {
      const hull = roles.getT2Hull(id);
      assert.ok(hull, `Missing T2 hull ${id}`);
      assert.equal(hull.tier, 2);
      assert.ok(hull.stats.hp > 0 && hull.stats.sh > 0);
      assert.ok(hull.recipe.credits > 0);
      assert.ok(Object.keys(hull.recipe.materials).length >= 4);
    }

    const failCheck = roles.canCraftT2Hull('titan_barge', { plate: 10 }, 500, 10);
    assert.equal(failCheck.ok, false);
    assert.ok(failCheck.missing.some(m => m.startsWith('engLevel:')));
    assert.ok(failCheck.missing.some(m => m.startsWith('credits:')));

    const passCheck = roles.canCraftT2Hull(
      'titan_barge',
      { plate: 100, lens: 30, charge: 20, lattice: 5, core: 2 },
      20000,
      35,
    );
    assert.equal(passCheck.ok, true);
    assert.deepEqual(passCheck.missing, []);
  });

  it('computes non-stacking Fleet Mining Link auras for nearby allies only', () => {
    const ships = [
      {
        id: 'barge1',
        fleetId: 'alpha',
        hull: 'titan_barge',
        pos: { x: 0, y: 0, z: 0 },
        modules: ['fleet_mining_link'],
        hp: 1450,
      },
      {
        id: 'barge2',
        fleetId: 'alpha',
        hull: 'titan_barge',
        pos: { x: 20, y: 0, z: 0 },
        modules: ['fleet_mining_link'],
        hp: 1450,
      },
      // Ally within extended Titan Barge aura radius (300 + 80 = 380)
      { id: 'minerNear', fleetId: 'alpha', hull: 'fighter', pos: { x: 350, y: 0, z: 0 }, modules: [], hp: 700 },
      // Ally outside range (> 380)
      { id: 'minerFar', fleetId: 'alpha', hull: 'fighter', pos: { x: 500, y: 0, z: 0 }, modules: [], hp: 700 },
      // Enemy ship right next to barge
      { id: 'raider', fleetId: 'pirates', hull: 'fighter', pos: { x: 10, y: 0, z: 0 }, modules: [], hp: 700 },
    ];

    const auras = roles.computeFleetAuras(ships);

    // Near ally receives +20% mining and +20% fishing (non-stacking even with 2 barges)
    assert.equal(auras.minerNear.miningBonus, 0.2);
    assert.equal(auras.minerNear.fishingBonus, 0.2);
    assert.equal(auras.minerNear.miningMult, 1.2);
    assert.equal(auras.minerNear.fishingMult, 1.2);
    assert.equal(auras.minerNear.sources.length, 2);

    // Far ally and enemy get no aura
    assert.equal(auras.minerFar.miningMult, 1);
    assert.equal(auras.raider.miningMult, 1);
    assert.equal(auras.raider.fishingMult, 1);
  });

  it('applies Valkyrie Logistics shield & hull beams with role bonuses and without mutating inputs', () => {
    const logi = {
      id: 'p_logi',
      fleetId: 'alpha',
      hull: 'valkyrie_logi',
      pos: { x: 0, y: 0, z: 0 },
      hp: 1050,
      energy: 100,
    };
    const ally = {
      id: 'p_ally',
      fleetId: 'alpha',
      hull: 'fighter',
      pos: { x: 300, y: 0, z: 0 }, // > base 260, but within Valkyrie 260 * 1.3 = 338
      hp: 500,
      maxHp: 700,
      sh: 200,
      maxSh: 450,
    };

    const shRes = roles.applySupportBeam(logi, ally, 'shield_transfer', 2);
    assert.equal(shRes.ok, true);
    // 48 * 1.35 * 2 = 129.6 shield restored
    assert.equal(shRes.shieldRestored, 129.6);
    assert.equal(shRes.targetShieldAfter, 329.6);
    // Energy cost: 18 * (1 - 0.2) * 2 = 28.8
    assert.equal(shRes.energyCost, 28.8);
    assert.equal(shRes.sourceEnergyAfter, 71.2);
    // Inputs must remain unmutated
    assert.equal(ally.sh, 200);
    assert.equal(logi.energy, 100);

    // Hull nanite beam within Valkyrie 240 * 1.3 = 312
    const hpRes = roles.applySupportBeam(logi, ally, 'hull_nanite_beam', 1);
    assert.equal(hpRes.ok, true);
    // 42 * 1.35 * 1 = 56.7
    assert.equal(hpRes.hullRestored, 56.7);
    assert.equal(hpRes.targetHullAfter, 556.7);

    // Rejects healing an enemy
    const enemy = {
      id: 'p_enemy',
      fleetId: 'beta',
      pos: { x: 50, y: 0, z: 0 },
      hp: 300,
      maxHp: 700,
      sh: 100,
      maxSh: 400,
    };
    const badHeal = roles.applySupportBeam(logi, enemy, 'shield_transfer', 1);
    assert.equal(badHeal.ok, false);
    assert.equal(badHeal.reason, 'target_not_ally');
  });

  it('applies Target Painter debuff (+20% base, +25% on Spectre Recon) to enemies only', () => {
    const standard = { id: 'p1', fleetId: 'alpha', hull: 'fighter', pos: { x: 0, y: 0, z: 0 }, hp: 700, energy: 80 };
    const spectre = {
      id: 'p2',
      fleetId: 'alpha',
      hull: 'spectre_recon',
      pos: { x: 0, y: 0, z: 0 },
      hp: 620,
      energy: 80,
    };
    const enemy = { id: 'e1', fleetId: 'pirates', hull: 'lancer', pos: { x: 200, y: 0, z: 0 }, hp: 820 };

    const basePaint = roles.applySupportBeam(standard, enemy, 'target_painter', 1);
    assert.equal(basePaint.ok, true);
    assert.equal(basePaint.incomingDamageMult, 1.2);
    assert.equal(basePaint.debuffApplied.incomingDamageBonus, 0.2);

    const spectrePaint = roles.applySupportBeam(spectre, enemy, 'target_painter', 1);
    assert.equal(spectrePaint.ok, true);
    assert.equal(spectrePaint.incomingDamageMult, 1.25);
    assert.equal(spectrePaint.debuffApplied.incomingDamageBonus, 0.25);

    const friendlyPaint = roles.applySupportBeam(spectre, standard, 'target_painter', 1);
    assert.equal(friendlyPaint.ok, false);
    assert.equal(friendlyPaint.reason, 'target_is_ally');
  });
});

describe('Update 8 — Living Social Hub 2.0 (mmo/social-hub.js)', () => {
  it('executes atomic two-sided player trades with lock + confirm', () => {
    const tm = social.createTradeManager();
    const accounts = {
      alice: { credits: 5000, inventory: { qubite: 10, plate: 20 } },
      bob: { credits: 1200, inventory: { core: 3 } },
    };

    const opened = tm.proposeTrade('alice', 'bob', 1000);
    assert.equal(opened.ok, true);
    const tid = opened.trade.id;

    // Duplicate active trade blocked
    assert.equal(tm.proposeTrade('alice', 'charlie').ok, false);

    assert.equal(tm.setOffer(tid, 'alice', { credits: 1000, items: { qubite: 10 } }).ok, true);
    assert.equal(tm.setOffer(tid, 'bob', { credits: 0, items: { core: 2 } }).ok, true);

    // Cannot confirm before both lock
    const earlyConfirm = tm.confirmTrade(tid, 'alice', accounts);
    assert.equal(earlyConfirm.ok, false);
    assert.equal(earlyConfirm.error, 'both_must_lock_first');

    assert.equal(tm.toggleLock(tid, 'alice').locked, true);
    assert.equal(tm.toggleLock(tid, 'bob').locked, true);

    const c1 = tm.confirmTrade(tid, 'alice', accounts);
    assert.equal(c1.ok, true);
    assert.equal(c1.executed, false);
    assert.equal(c1.waitingFor, 'bob');

    const c2 = tm.confirmTrade(tid, 'bob', accounts);
    assert.equal(c2.ok, true);
    assert.equal(c2.executed, true);
    assert.equal(c2.trade.status, 'completed');

    // Verify exact atomic swap & zero-quantity key cleanup
    assert.equal(accounts.alice.credits, 4000);
    assert.equal(accounts.bob.credits, 2200);
    assert.equal(accounts.alice.inventory.qubite, undefined);
    assert.equal(accounts.alice.inventory.core, 2);
    assert.equal(accounts.alice.inventory.plate, 20);
    assert.equal(accounts.bob.inventory.qubite, 10);
    assert.equal(accounts.bob.inventory.core, 1);

    // Pilots released after completion
    assert.equal(tm.getPilotTrade('alice'), null);
    assert.equal(tm.getPilotTrade('bob'), null);
  });

  it('enforces anti-scam unlock-on-offer-change when either pilot alters their offer', () => {
    const tm = social.createTradeManager();
    const accounts = {
      alice: { credits: 3000, inventory: { qubite: 5 } },
      bob: { credits: 3000, inventory: { core: 2 } },
    };

    const { trade } = tm.proposeTrade('alice', 'bob');
    tm.setOffer(trade.id, 'alice', { credits: 2000, items: {} });
    tm.setOffer(trade.id, 'bob', { credits: 0, items: { core: 2 } });

    tm.toggleLock(trade.id, 'alice');
    tm.toggleLock(trade.id, 'bob');
    // Alice confirms first
    const c1 = tm.confirmTrade(trade.id, 'alice', accounts);
    assert.equal(c1.ok, true);
    assert.equal(c1.executed, false);

    // Bob tries a last-second swap from 2 cores to 0 cores!
    const altered = tm.setOffer(trade.id, 'bob', { credits: 0, items: {} });
    assert.equal(altered.ok, true);
    assert.equal(altered.trade.sides.alice.locked, false);
    assert.equal(altered.trade.sides.alice.confirmed, false);
    assert.equal(altered.trade.sides.bob.locked, false);
    assert.equal(altered.trade.sides.bob.confirmed, false);

    // Bob attempting to immediately confirm must fail!
    const exploitAttempt = tm.confirmTrade(trade.id, 'bob', accounts);
    assert.equal(exploitAttempt.ok, false);
    assert.equal(exploitAttempt.error, 'both_must_lock_first');
    assert.equal(accounts.alice.credits, 3000);
  });

  it('rolls back cleanly with zero mutations if assets become insufficient before execution', () => {
    const tm = social.createTradeManager();
    const accounts = {
      alice: { credits: 500, inventory: {} },
      bob: { credits: 100, inventory: { core: 1 } },
    };

    const { trade } = tm.proposeTrade('alice', 'bob');
    tm.setOffer(trade.id, 'alice', { credits: 1000, items: {} }); // more than alice has
    tm.setOffer(trade.id, 'bob', { credits: 0, items: { core: 1 } });
    tm.toggleLock(trade.id, 'alice');
    tm.toggleLock(trade.id, 'bob');
    tm.confirmTrade(trade.id, 'alice', accounts);

    const res = tm.confirmTrade(trade.id, 'bob', accounts);
    assert.equal(res.ok, false);
    assert.equal(res.error, 'insufficient_assets');
    assert.equal(accounts.alice.credits, 500);
    assert.equal(accounts.bob.inventory.core, 1);

    const cancel = tm.cancelTrade(trade.id, 'alice', 'changed_mind');
    assert.equal(cancel.ok, true);
    assert.equal(cancel.trade.status, 'cancelled');
    assert.equal(tm.getPilotTrade('alice'), null);
  });

  it('builds safe Pilot Profile Inspection cards without leaking private fields', () => {
    const card = social.buildInspectCard(
      {
        id: 'p_42',
        callsign: 'Nova',
        passwordHash: 'SECRET_HASH',
        email: 'nova@example.com',
        hull: 'valkyrie_logi',
        hullTier: 2,
        role: 'logistics',
        sector: 'foundry',
        modules: ['shield_transfer', 'hull_nanite_beam'],
        skills: { mining: 30, salvage: 12, combat: 40, engineering: 38, fishing: 15, hauling: 25 },
        stats: { kills: 18, deaths: 4, minedCubes: 1240, fishCaught: 42, playHours: 19.44 },
      },
      'qub',
      [{ id: 'boon_ore', name: 'Guild Ore Surge', effect: '+10% mining yield', expiresAt: 555555 }],
    );

    assert.equal(card.displayName, '[QUB] Nova');
    assert.equal(card.guildTag, 'QUB');
    assert.equal(card.skills.totalLevel, 160);
    assert.equal(card.stats.kdr, 4.5);
    assert.equal(card.activeBoons.length, 1);
    assert.equal(card.activeBoons[0].name, 'Guild Ore Surge');
    assert.equal('passwordHash' in card, false);
    assert.equal('email' in card, false);
  });

  it('routes multi-channel chat with scope isolation, rate limiting, and bounded history', () => {
    const chat = social.createChatRouter({ historyLimit: 3 });
    assert.deepEqual(chat.channels, ['global', 'sector', 'guild', 'trade', 'party']);

    // Scoped channel requires scopeId
    const missingScope = chat.sendMessage({
      channel: 'sector',
      senderId: 'alice',
      senderName: 'Alice',
      text: 'Hello?',
      now: 1000,
    });
    assert.equal(missingScope.ok, false);
    assert.equal(missingScope.error, 'scope_required');

    // Sector isolation
    assert.equal(
      chat.sendMessage({
        channel: 'sector',
        scopeId: 'foundry',
        senderId: 'alice',
        senderName: 'Alice',
        text: 'Pyrene here',
        now: 1000,
      }).ok,
      true,
    );
    assert.equal(
      chat.sendMessage({
        channel: 'sector',
        scopeId: 'abyss',
        senderId: 'bob',
        senderName: 'Bob',
        text: 'Cloud koi!',
        now: 1000,
      }).ok,
      true,
    );
    assert.equal(chat.getHistory('sector', 'foundry').length, 1);
    assert.equal(chat.getHistory('sector', 'abyss').length, 1);
    assert.equal(chat.getHistory('sector', 'foundry')[0].text, 'Pyrene here');

    // Trade channel strict rate limiting (minIntervalMs = 5000, maxPerWindow = 2 / 20s)
    const t1 = chat.sendMessage({
      channel: 'trade',
      senderId: 'alice',
      senderName: 'Alice',
      text: 'WTS Qubite x10',
      now: 10000,
    });
    assert.equal(t1.ok, true);
    const tTooFast = chat.sendMessage({
      channel: 'trade',
      senderId: 'alice',
      senderName: 'Alice',
      text: 'WTS Qubite x10 again',
      now: 11000,
    });
    assert.equal(tTooFast.ok, false);
    assert.equal(tTooFast.error, 'rate_limited');
    assert.equal(tTooFast.retryAfterMs, 4000);

    // Party channel history ring-buffer cap (historyLimit = 3)
    for (let i = 1; i <= 5; i++) {
      const r = chat.sendMessage({
        channel: 'party',
        scopeId: 'wing_1',
        senderId: 'alice',
        senderName: 'Alice',
        text: `Ping ${i}`,
        now: 20000 + i * 1000,
      });
      assert.equal(r.ok, true);
    }
    const partyHist = chat.getHistory('party', 'wing_1');
    assert.equal(partyHist.length, 3);
    assert.deepEqual(
      partyHist.map(m => m.text),
      ['Ping 3', 'Ping 4', 'Ping 5'],
    );
  });
});
