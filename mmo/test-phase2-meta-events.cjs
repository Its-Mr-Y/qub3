'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');

const { META_STAGES, META_SECTOR_IDS, META_DEFINITIONS, scaleTarget, createMetaDirector } = require('./meta-events.js');

test('META_DEFINITIONS defines bespoke 3-stage metas and bosses for all 6 gates', () => {
  assert.deepEqual(META_SECTOR_IDS, ['haven', 'abyss', 'drift', 'foundry', 'reach', 'rim']);

  const expected = [
    {
      sectorId: 'haven',
      min: 1,
      max: 10,
      name: 'Solaris Relay Defense',
      bossId: 'sunspear',
      bossName: 'Corsair Frigate "Sunspear"',
      uniqueDrop: 'prismatic_qubite_matrix',
      relicEligible: false,
    },
    {
      sectorId: 'abyss',
      min: 10,
      max: 20,
      name: 'Biolume Bloom Convergence',
      bossId: 'leviathan',
      bossName: 'Abyssal Broodmother Leviathan',
      uniqueDrop: 'velvet_leviathan_reel',
      relicEligible: false,
    },
    {
      sectorId: 'drift',
      min: 20,
      max: 30,
      name: 'Scavenger Armada Siege',
      bossId: 'scrap_maw',
      bossName: 'Ironclad Scrap-Barge "Maw"',
      uniqueDrop: null,
      relicEligible: false,
    },
    {
      sectorId: 'foundry',
      min: 30,
      max: 40,
      name: 'Crucible Smelter Meltdown',
      bossId: 'hephaestus',
      bossName: 'Molten Dredger "Hephaestus"',
      uniqueDrop: 'foundry_slag_core',
      relicEligible: false,
    },
    {
      sectorId: 'reach',
      min: 40,
      max: 50,
      name: 'Phantom Fleet Awakening',
      bossId: 'spectral_wraith',
      bossName: 'Spectral Carrier "Wraith"',
      uniqueDrop: 'ghost_of_reach',
      relicEligible: false,
    },
    {
      sectorId: 'rim',
      min: 50,
      max: 60,
      name: 'Sovereign Eclipse',
      bossId: 'crimson_sovereign',
      bossName: 'Crimson Sovereign Dreadnought',
      uniqueDrop: 'sovereigns_lance',
      relicEligible: true,
    },
  ];

  for (const exp of expected) {
    const def = META_DEFINITIONS[exp.sectorId];
    assert.ok(def, `Missing definition for ${exp.sectorId}`);
    assert.equal(def.name, exp.name);
    assert.equal(def.levelBand.min, exp.min);
    assert.equal(def.levelBand.max, exp.max);
    assert.equal(def.bossId, exp.bossId);
    assert.equal(def.boss.bossId, exp.bossId);
    assert.equal(def.bossName, exp.bossName);
    assert.equal(def.boss.name, exp.bossName);
    assert.equal(def.uniqueDrop, exp.uniqueDrop);
    assert.equal(def.boss.uniqueDrop, exp.uniqueDrop);
    assert.equal(def.relicEligible, exp.relicEligible);
    assert.equal(def.boss.relicEligible, exp.relicEligible);
    assert.ok(def.stages[1] && def.stages[1].baseTarget > 0);
    assert.ok(def.stages[2] && def.stages[2].baseTarget > 0);
    assert.ok(def.stages[3]);
    assert.ok(def.boss.baseHp > 0);
    assert.ok(def.boss.pos && typeof def.boss.pos.x === 'number');
  }
});

test('scaleTarget follows Math.round(base * (1 + 0.55 * Math.max(0, n - 1)))', () => {
  assert.equal(scaleTarget(100, 0), 100);
  assert.equal(scaleTarget(100, 1), 100);
  assert.equal(scaleTarget(100, 2), 155);
  assert.equal(scaleTarget(100, 3), 210);
  assert.equal(scaleTarget(100, 5), 320);
  assert.equal(scaleTarget(25000, 4), Math.round(25000 * (1 + 0.55 * 3)));
  assert.equal(scaleTarget(0, 5), 0);
  assert.equal(scaleTarget(-50, 3), 0);
});

test('full 3-stage progression with dynamic scaling, boss phases, and medal/loot settlement', () => {
  let clock = 1_000_000;
  const phaseEvents = [];
  const bossSpawns = [];
  const completions = [];

  const director = createMetaDirector({
    nowFn: () => clock,
    onPhaseChange: e => phaseEvents.push(e),
    onBossSpawn: e => bossSpawns.push(e),
    onComplete: e => completions.push(e),
  });

  // Start Haven meta (small-group Stage 1 baseTarget = 60)
  const startRes = director.startMeta('haven', clock);
  assert.equal(startRes.ok, true);
  assert.equal(startRes.stage, META_STAGES.ASSAULT);
  assert.equal(startRes.snapshot.target, 60);

  // Pilot 1 contributes 35 (1 participant -> target stays 60)
  const c1 = director.recordContribution('haven', 'p1', 'Nova', 35, 'combat');
  assert.equal(c1.ok, true);
  assert.equal(c1.stage, META_STAGES.ASSAULT);
  assert.equal(c1.target, 60);
  assert.equal(c1.progress, 35);

  // Pilot 2 joins with 25 -> 2 participants scales target to scaleTarget(60, 2) = 93
  const c2 = director.recordContribution('haven', 'p2', 'Vega', 25, 'combat');
  assert.equal(c2.ok, true);
  assert.equal(c2.stage, META_STAGES.ASSAULT);
  assert.equal(c2.target, 93);
  assert.equal(c2.progress, 60);

  // Pilot 1 finishes Stage 1 (+33 -> 93/93) -> auto-transitions to Stage 2
  const c3 = director.recordContribution('haven', 'p1', 'Nova', 33, 'combat');
  assert.equal(c3.ok, true);
  assert.equal(c3.transitionedTo, META_STAGES.CONVERGENCE);
  assert.equal(c3.stage, META_STAGES.CONVERGENCE);
  assert.equal(c3.target, scaleTarget(90, 2)); // 140

  // Complete Stage 2 -> auto-transitions to Stage 3 World Boss with scaled HP
  const c4 = director.recordContribution('haven', 'p1', 'Nova', 140, 'delivery');
  assert.equal(c4.ok, true);
  assert.equal(c4.transitionedTo, META_STAGES.BOSS);
  assert.equal(c4.stage, META_STAGES.BOSS);

  assert.equal(bossSpawns.length, 1);
  const expectedBossHp = scaleTarget(META_DEFINITIONS.haven.boss.baseHp, 2); // 24800
  assert.equal(bossSpawns[0].boss.id, 'sunspear');
  assert.equal(bossSpawns[0].boss.maxHp, expectedBossHp);
  assert.equal(bossSpawns[0].boss.hp, expectedBossHp);
  assert.equal(bossSpawns[0].boss.phase, 1);
  assert.equal(bossSpawns[0].boss.shieldActive, false);
  assert.equal(bossSpawns[0].boss.enraged, false);

  // Pilot 3 joins during boss fight with small damage -> boss dynamically scales up to 3 participants
  const expectedBossHp3 = scaleTarget(META_DEFINITIONS.haven.boss.baseHp, 3); // 33600
  const d0 = director.damageBoss('haven', 'p3', 'Rook', 500);
  assert.equal(d0.ok, true);
  assert.equal(d0.bossMaxHp, expectedBossHp3);
  assert.equal(d0.bossPhase, 1);
  assert.equal(d0.shieldActive, false);

  // Pilot 2 pushes boss to <= 60% HP -> Phase 2 shield + escort surge
  const dmgToPhase2 = Math.ceil(expectedBossHp3 * 0.4);
  const d1 = director.damageBoss('haven', 'p2', 'Vega', dmgToPhase2);
  assert.equal(d1.ok, true);
  assert.equal(d1.bossPhase, 2);
  assert.equal(d1.shieldActive, true);
  assert.equal(d1.enraged, false);
  assert.equal(d1.phaseTransitions.length, 1);
  assert.equal(d1.phaseTransitions[0].escortSurge, true);

  // Pilot 1 pushes boss to <= 25% HP -> Phase 3 Enrage
  const dmgToPhase3 = Math.ceil(expectedBossHp3 * 0.36);
  const d2 = director.damageBoss('haven', 'p1', 'Nova', dmgToPhase3);
  assert.equal(d2.ok, true);
  assert.equal(d2.bossPhase, 3);
  assert.equal(d2.shieldActive, false);
  assert.equal(d2.enraged, true);
  assert.equal(d2.phaseTransitions.length, 1);
  assert.equal(d2.phaseTransitions[0].reason, 'boss_phase_3_enrage');

  // Finish off boss -> settles Bronze/Silver/Gold medals via onComplete
  const remaining = d2.bossHp;
  clock += 30_000;
  const d3 = director.damageBoss('haven', 'p1', 'Nova', remaining + 1000);
  assert.equal(d3.ok, true);
  assert.equal(d3.defeated, true);
  assert.equal(d3.damageApplied, remaining);
  assert.equal(d3.bossHp, 0);
  assert.equal(d3.snapshot.stage, META_STAGES.COOLDOWN);
  assert.equal(d3.snapshot.boss, null);
  assert.equal(d3.snapshot.lastOutcome, 'victory');
  assert.equal(d3.snapshot.completionCount, 1);

  assert.equal(completions.length, 1);
  const comp = completions[0];
  assert.equal(comp.sectorId, 'haven');
  assert.equal(comp.bossId, 'sunspear');
  assert.equal(comp.uniqueDrop, 'prismatic_qubite_matrix');
  assert.equal(comp.relicEligible, false);
  assert.equal(comp.participantCount, 3);

  const byPilot = Object.fromEntries(comp.settlements.map(s => [s.pilotId, s]));
  // p1 had high contributions + huge damage -> Gold
  assert.equal(byPilot.p1.medal, 'gold');
  assert.equal(byPilot.p1.xp, META_DEFINITIONS.haven.rewards.gold.xp);
  assert.equal(byPilot.p1.credits, META_DEFINITIONS.haven.rewards.gold.credits);
  assert.equal(byPilot.p1.novaTokens, META_DEFINITIONS.haven.rewards.gold.novaTokens);
  assert.ok(byPilot.p1.lootDrops.some(d => d.kind === 'unique_chance' && d.itemId === 'prismatic_qubite_matrix'));
  assert.ok(!byPilot.p1.lootDrops.some(d => d.kind === 'relic_chance'));

  // p2 had 40 contrib + 15500 damage (1550 score) -> Gold, p3 had 500 damage (50 score) -> Bronze
  assert.equal(byPilot.p3.medal, 'bronze');
  assert.equal(byPilot.p3.xp, META_DEFINITIONS.haven.rewards.bronze.xp);

  // Verify participants Map is stored on internal state
  assert.ok(director.getState('haven').participants instanceof Map);
  assert.ok(phaseEvents.length >= 6);
});

test('Silver medal tier, drift null uniqueDrop, and rim relicEligible loot drop specs', () => {
  const completions = [];
  const director = createMetaDirector({
    nowFn: () => 500_000,
    onComplete: c => completions.push(c),
  });

  // Drift: uniqueDrop is null, relicEligible is false
  director.startMeta('drift', 500_000);
  director.recordContribution('drift', 'solo', 'Drifter', 90, 'combat');
  director.recordContribution('drift', 'solo', 'Drifter', 130, 'salvage');
  // Single massive hit defeats boss and traverses both Phase 2 and Phase 3
  const driftKill = director.damageBoss('drift', 'solo', 'Drifter', 999_999);
  assert.equal(driftKill.ok, true);
  assert.equal(driftKill.defeated, true);
  assert.equal(driftKill.phaseTransitions.length, 2);
  const driftLoot = completions[0].settlements[0].lootDrops;
  assert.ok(driftLoot.some(d => d.kind === 'gear'));
  assert.ok(!driftLoot.some(d => d.kind === 'unique_chance'));
  assert.ok(!driftLoot.some(d => d.kind === 'relic_chance'));

  // Rim: uniqueDrop is 'sovereigns_lance', relicEligible is true
  director.startMeta('rim', 500_000);
  director.recordContribution('rim', 'goldPilot', 'Ace', 145, 'combat');
  director.recordContribution('rim', 'goldPilot', 'Ace', 215, 'convergence');
  // silverPilot deals 25,000 dmg -> 2500 score (between silver 1600 and gold 4000)
  director.damageBoss('rim', 'silverPilot', 'Lancer', 25_000);
  // goldPilot finishes the remaining HP
  const rimSnap = director.sectorSnapshot('rim');
  director.damageBoss('rim', 'goldPilot', 'Ace', rimSnap.boss.hp);

  const rimComp = completions[1];
  assert.equal(rimComp.relicEligible, true);
  assert.equal(rimComp.uniqueDrop, 'sovereigns_lance');
  const byPilot = Object.fromEntries(rimComp.settlements.map(s => [s.pilotId, s]));
  assert.equal(byPilot.silverPilot.medal, 'silver');
  assert.equal(byPilot.goldPilot.medal, 'gold');
  assert.ok(byPilot.goldPilot.lootDrops.some(d => d.kind === 'unique_chance' && d.itemId === 'sovereigns_lance'));
  assert.ok(byPilot.goldPilot.lootDrops.some(d => d.kind === 'relic_chance' && d.eligible === true && d.chance > 0));
});

test('tick expires stalled metas, advances cooldowns, and auto-rotates across sectors', () => {
  let clock = 10_000;
  const phaseEvents = [];
  const completions = [];

  const director = createMetaDirector({
    nowFn: () => clock,
    maxConcurrentMetas: 2,
    staggerMs: 60_000,
    onPhaseChange: e => phaseEvents.push(e),
    onComplete: e => completions.push(e),
  });

  // At t=10_000, haven (nextStartAt=10_000) auto-starts
  const t1 = director.tick(clock);
  assert.deepEqual(t1.started, ['haven']);
  assert.equal(t1.activeCount, 1);

  // At t=70_000, abyss auto-starts (hits maxConcurrentMetas=2)
  clock += 60_000;
  const t2 = director.tick(clock);
  assert.deepEqual(t2.started, ['abyss']);
  assert.equal(t2.activeCount, 2);

  // At t=130_000, drift is ready but capped by maxConcurrentMetas=2
  clock += 60_000;
  const t3 = director.tick(clock);
  assert.deepEqual(t3.started, []);
  assert.equal(t3.activeCount, 2);

  // Advance past haven's Stage 1 duration (8 min) -> haven expires into cooldown, drift rotates in
  clock = 10_000 + META_DEFINITIONS.haven.stages[1].durationMs + 1;
  const t4 = director.tick(clock);
  assert.deepEqual(t4.expired, ['haven']);
  assert.equal(director.sectorSnapshot('haven', clock).stage, META_STAGES.COOLDOWN);
  assert.equal(director.sectorSnapshot('haven', clock).lastOutcome, 'expired');
  assert.equal(completions.length, 0); // Expiry does not trigger victory completion
  assert.equal(t4.started.length, 1);
  assert.equal(t4.started[0], 'drift');
  assert.equal(t4.activeCount, 2);

  // Advance past haven's cooldown -> haven returns to Stage 0 Prep
  clock += META_DEFINITIONS.haven.timings.cooldownMs + 1;
  const t5 = director.tick(clock);
  assert.ok(t5.cooldownCleared.includes('haven'));
  assert.equal(director.sectorSnapshot('haven', clock).stage, META_STAGES.PREP);
});

test('sectorSnapshot and globalSnapshot return compact JSON for Unity HUD & M Star Map', () => {
  const director = createMetaDirector({ nowFn: () => 200_000 });
  director.startMeta('foundry', 200_000);
  director.recordContribution('foundry', 'p1', 'Smelter', 55, 'mining');

  assert.equal(director.sectorSnapshot('nonexistent'), null);

  const snap = director.sectorSnapshot('foundry', 205_000);
  assert.equal(snap.sectorId, 'foundry');
  assert.equal(snap.metaName, 'Crucible Smelter Meltdown');
  assert.equal(snap.levelBand, 'Lv 30-40');
  assert.equal(snap.stage, META_STAGES.ASSAULT);
  assert.equal(snap.active, true);
  assert.equal(snap.progress, 55);
  assert.equal(snap.target, 110);
  assert.equal(snap.progressPct, 50);
  assert.equal(snap.participantCount, 1);
  assert.equal(snap.topParticipants.length, 1);
  assert.equal(snap.topParticipants[0].name, 'Smelter');
  assert.equal(snap.uniqueDrop, 'foundry_slag_core');
  assert.equal(snap.relicEligible, false);

  const global = director.globalSnapshot(205_000);
  assert.equal(global.activeCount, 1);
  assert.deepEqual(global.activeSectors, ['foundry']);
  assert.equal(Object.keys(global.sectors).length, 6);

  // Ensure pure JSON round-trip with no Map/undefined issues
  const parsed = JSON.parse(JSON.stringify(global));
  assert.equal(parsed.sectors.foundry.progressPct, 50);
  assert.equal(parsed.sectors.rim.relicEligible, true);
});

test('validates invalid inputs and wrong-stage calls cleanly', () => {
  const director = createMetaDirector({ nowFn: () => 1000 });

  assert.equal(director.startMeta('invalid').ok, false);
  assert.equal(director.recordContribution('haven', 'p1', 'Nova', 10).ok, false); // stage 0
  assert.equal(director.damageBoss('haven', 'p1', 'Nova', 100).ok, false); // no boss

  director.startMeta('haven', 1000);
  assert.equal(director.recordContribution('haven', '', 'Nova', 10).ok, false);
  assert.equal(director.recordContribution('haven', 'p1', 'Nova', 0).ok, false);
  assert.equal(director.recordContribution('haven', 'p1', 'Nova', -5).ok, false);
  assert.equal(director.damageBoss('haven', 'p1', 'Nova', 100).ok, false); // stage 1, not boss
});

test('all 6 sectors guarantee Uncommon+ on all World Boss medals and Rare+ on Gold', () => {
  const rank = { common: 0, uncommon: 1, rare: 2, exotic: 3, ascended: 4, unique: 5 };
  for (const sectorId of META_SECTOR_IDS) {
    const def = META_DEFINITIONS[sectorId];
    assert.ok(rank[def.rewards.bronze.guaranteedRarity] >= rank.uncommon, `${sectorId} bronze must be Uncommon+`);
    assert.ok(rank[def.rewards.silver.guaranteedRarity] >= rank.uncommon, `${sectorId} silver must be Uncommon+`);
    assert.ok(rank[def.rewards.gold.guaranteedRarity] >= rank.rare, `${sectorId} gold must be Rare+`);
  }
});
