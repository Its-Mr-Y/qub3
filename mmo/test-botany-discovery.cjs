'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const { spawnSync } = require('node:child_process');
const { isolatedEnvironment } = require('../test-support/environment.cjs');

// As in the gravity range tests, run the actual authority without listening. Replace only
// discovery calls in Match: measure attempts (including misses), independently of tuning.
test('world seed discovery: provenance, extraction, shared exhaustion and catch decisions', () => {
  const root = path.resolve(__dirname, '..');
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-discovery-'));
  try {
    for (const sub of ['default-data', 'mmo']) fs.mkdirSync(path.join(dir, sub));
    for (const sub of ['', 'mmo']) {
      for (const name of fs.readdirSync(path.join(root, sub))) {
        if (/^test-/.test(name) || !/\.c?js$|^package\.json$/.test(name)) continue;
        fs.copyFileSync(path.join(root, sub, name), path.join(dir, sub, name));
      }
    }
    const script = path.join(dir, 'server.js');
    const source = fs.readFileSync(script, 'utf8');
    const startup = source.indexOf('server.listen(PORT, HOST,');
    assert(startup > source.indexOf('class Match'));
    const code = source
      .slice(0, startup)
      .replace(/class Match \{[\s\S]*?\n}/, body => body.replaceAll('discoverSeed(', 'rollProbe('));
    fs.writeFileSync(script, `${code}\nlet rollProbe; (${exercise.toString()})();\nprocess.exit(0);`);
    const run = spawnSync(process.execPath, [script], {
      cwd: dir,
      env: {
        ...isolatedEnvironment(process.env, dir),
        NODE_PATH: [path.join(root, 'node_modules'), process.env.NODE_PATH].filter(Boolean).join(path.delimiter),
        QUB3_DATA_DIR: dir,
        QUB3_ALLOW_FRESH: '1',
        QUB3_NATIVE: '1',
        HAVEN_REGROW: '1800',
      },
      encoding: 'utf8',
      timeout: 45000,
    });
    if (run.error) throw run.error;
    assert.equal(run.status, 0, run.stderr + run.stdout);
    assert.match(run.stdout, /discovery and private admission checks passed/);
  } finally {
    fs.rmSync(dir, { recursive: true, force: true, maxRetries: 3 });
  }
});

function exercise() {
  const assert = require('node:assert/strict');
  Math.random = S.rng(324);
  let now = Date.UTC(2026, 0, 1);
  Date.now = () => now;
  const attempts = [];
  const expect = (...sources) => assert.deepEqual(attempts.splice(0), sources);
  const cap = s => S.cargoCap(s.lo.hull, s.human.prof.skills.hauling, s.human.prof.fit, s.mount);
  rollProbe = (s, source) => {
    attempts.push(source);
    const p = s.human.prof;
    if (cargoUsed(p) >= cap(s)) return null;
    p.cargo.seed_glowkelp++;
    return 'seed_glowkelp';
  };
  function pilot(match, name, plotted = false) {
    const tok = newPilot(name, { hull: 'fighter', wep: 'laser', wep2: 'laser' });
    const prof = DB.players[tok];
    prof.named = true;
    ensureProgression(prof);
    ensureHealing(prof);
    prof.wreckTrip = plotted;
    const c = {
      tok,
      greenhouse: true,
      prof,
      ws: {
        readyState: 1,
        send: text => {
          const m = JSON.parse(text);
          if (m.t === 'cg') c.sync = m;
        },
      },
    };
    match.enter(c, 'hub');
    return c.ship;
  }
  const synced = s => {
    const p = s.human.prof;
    assert(p.cargo.seed_glowkelp > 0);
    assert.equal(s.human.sync.cargo.seed_glowkelp, p.cargo.seed_glowkelp);
    assert.equal(s.cargoUnits, cargoUsed(p));
  };
  const m = sector('haven'),
    s = pilot(m, 'Miner One'),
    other = pilot(m, 'Miner Two'),
    p = s.human.prof;
  // v32.5 packed field digest and core indices captured at the generator's actual core branch.
  const packed = crypto.createHash('sha256'),
    cores = crypto.createHash('sha256');
  for (const a of m.field) {
    packed.update(a.vox);
    for (let i = 0; i < a.n; i++) {
      const k = 4 * i;
      if (a.coreRadiusSq > 0 && a.vox[k] ** 2 + a.vox[k + 1] ** 2 + a.vox[k + 2] ** 2 <= a.coreRadiusSq)
        cores.update(`${a.id}:${i};`);
    }
  }
  assert.equal(packed.digest('hex'), 'eaac6652b9ab72aa4bd43f569b75ae8b828eb5b9552700b08b63bf2a516e9120');
  assert.equal(cores.digest('hex'), 'e3b13c9614d10422edbdc23d7728ae312cff501984cfe7d6739b7efa5416b719');
  // Real ray: ferrite at Z=8..6, Lumen seam at 5..4, Pyrene core starts at 3.
  const rock = m.field[75],
    dir = new T.Vector3(0, 0, -1);
  const cut = (who = s) => {
    who.pos.copy(rock.c).addScaledVector(dir, -rock.r0 - 8);
    m.mine(who, dir);
  };
  const mass = () => S.gravityMass(rock, m.mined.get(rock.id), m.sector).mass;
  const initial = mass();
  p.skills.mining = S.XP_AT[10];
  for (let i = 0; i < 6; i++) cut(); // sixth cut denied on level
  assert.equal(m.mined.get(75).size, 5);
  assert.equal(p.cargo.lumen, 2);
  p.skills.mining = other.human.prof.skills.mining = S.XP_AT[40];
  p.cargo.ferrite += cap(s) - cargoUsed(p);
  cut(); // full
  p.cargo.ferrite = 3;
  expect();
  cut();
  assert.equal(p.cargo.pyrene, 1);
  expect('core');
  synced(s);
  now += 10000;
  cut(other);
  now += HAVEN_REGROW * 1000 - 5000;
  m.regrow(6);
  assert.equal(m.mined.get(75).size, 1);
  for (let i = 0; i < 6; i++) cut();
  expect(); // even the original core cube regrowing is not a new rock
  now += HAVEN_REGROW * 1000 + 1000;
  m.regrow(6);
  assert.equal(mass(), initial);
  for (let i = 0; i < 6; i++) cut();
  expect('core');

  const hack = (who, w, fail = false) => {
    const match = who.human.match;
    who.pos.copy(w.p);
    match.hackStart(who, w.id);
    const answer = who.hack.pz.rot.map(n => (4 - n) % 4);
    match.hackEnd(who, fail ? null : answer);
    match.hackEnd(who, answer); // duplicate reply
  };
  m.kill(m.addPirate());
  const wreck = m.wrecks.at(-1);
  hack(s, wreck, true);
  p.cargo.ferrite += cap(s) - cargoUsed(p);
  hack(s, wreck); // solved but no transfer
  expect();
  p.cargo.ferrite--;
  hack(s, wreck); // one unit, no room for a seed
  expect('wreck');
  hack(other, wreck);
  expect();
  m.dropCargo(s, null);
  hack(other, m.wrecks.at(-1)); // even an ownerless PvP drop is ineligible
  expect();
  const hunter = m.addHunter();
  hunter.carry = { ferrite: 2 };
  m.kill(hunter);
  const mixed = m.wrecks.at(-1);
  for (const key of Object.keys(mixed.fieldItems)) delete mixed.items[key]; // fresh portion destroyed
  hack(s, mixed);
  expect();
  const drift = sector('drift'),
    explorer = pilot(drift, 'Explorer', true);
  hack(explorer, drift.wrecks.at(-1));
  expect('wreck');
  synced(explorer);
  const derelict = drift.conts.find(w => drift.hulks.some(h => h.spots.some(pos => pos.equals(w.p))));
  hack(explorer, derelict);
  expect('wreck');
  drift.t = derelict.respawn + 1;
  drift.sectorStep(TICK);
  hack(explorer, derelict);
  expect('wreck');
  hack(explorer, drift.conts.at(-1)); // unrelated floating cache
  expect();

  const fish = (id, result = 1, site = null) => {
    s.fish = { id, b: s.pos.clone(), site };
    m.fishDone(s, result);
    m.fishDone(s, result);
  };
  const common = 'haven_crumbpod';
  fish(common, -1);
  fish(Object.keys(S.FISH).find(id => S.FISH[id].r === 'junk'));
  p.cargo.ferrite += cap(s) - cargoUsed(p);
  fish(common);
  expect();
  p.cargo.ferrite = 0;
  fish(common);
  expect('fish');
  synced(s);
  s.pos.set(0, 0, 0);
  s.fb.fish = { range: 100 };
  const site = { aim: [0, 0, 12], pocket: [0, 0, 15] };
  fish('haven_peachskip', 1, site);
  m.peachDecision(s, s.peachOffer.tag, true);
  assert.equal(p.cargo.haven_peachskip, 0);
  fish('haven_peachskip', 1, site);
  const tag = s.peachOffer.tag;
  m.peachDecision(s, tag + 1, false);
  expect();
  m.peachDecision(s, tag, false);
  m.peachDecision(s, tag, false);
  expect('fish');
  synced(s);
  const haven = sector('quarry');
  const beginner = pilot(haven, 'Beginner');
  assert.equal(haven.conts.length, 6);
  for (const derelict of haven.conts) {
    assert.equal(derelict.kind, 'wreck');
    assert.ok(haven.field.every(rock => rock.c.distanceTo(derelict.p) > rock.r0 + S.HACK_R));
  }
  const introduction = haven.conts[0],
    originalId = introduction.id;
  hack(beginner, introduction);
  expect('wreck');
  synced(beginner);
  assert.ok(!haven.lootable(originalId));
  haven.t = introduction.respawn + 1;
  haven.sectorStep(TICK);
  assert.ok(!haven.lootable(originalId));
  hack(beginner, introduction);
  expect('wreck');

  const lab = sector('gravlab'),
    trainee = pilot(lab, 'Trainee');
  // Even if a practice rock has a core, practice edits cannot award anything.
  const practice = lab.field[0];
  practice.coreRadiusSq = Infinity;
  trainee.pos.copy(practice.c).addScaledVector(dir, -practice.r0 - 8);
  lab.mine(trainee, dir);
  assert.equal(lab.mined.get(practice.id).size, 1);
  hack(trainee, lab.wrecks[0]);
  lab.kill(lab.ships.find(b => b.rangeHome));
  assert.equal(lab.wrecks.length, 2);
  expect();
  // No registration, visitor access or broadcast by shared sector name.
  const hub = sector('hub');
  const cabin = pilot(hub, 'Solo'),
    owner = cabin.human;
  const visitor = pilot(hub, 'Visitor').human;
  assert.throws(() => sector('greenhouse'));
  assert.throws(() => new Match([owner, visitor], { mode: 'greenhouse' }));
  hub.jump(cabin, 'greenhouse');
  const home = owner.match;
  assert.equal(home.sector, 'greenhouse');
  home.enter(visitor, 'hub');
  home.sendStart(visitor);
  home.leave(visitor, 'disconnect');
  assert.equal(visitor.match, hub);
  assert.deepEqual(home.ships, [owner.ship]);
  assert.ok(!dockedInGarden(visitor));
  assert.equal(SECT.greenhouse, undefined);
  const messages = [];
  const forged = {
    ...visitor,
    match: home,
    ship: owner.ship,
    tok: owner.tok,
    ws: { readyState: 1, send: data => messages.push(data) },
  };
  home.sendStart(forged);
  sendBio(forged);
  home.berth({ ...owner.ship, human: forged });
  assert.deepEqual(messages, []);
  assert.ok(!owner.ship.park);
  assert.ok(matches.has(home.id));
  home.leave(owner, 'disconnect');
  assert.ok(!matches.has(home.id));
  assert.ok(!home.ships.length);
  home.enter(owner, 'resume');
  assert.equal(owner.match, null);
  console.log('discovery and private admission checks passed');
}
