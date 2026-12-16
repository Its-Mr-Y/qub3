'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const { spawnSync } = require('node:child_process');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { isolatedEnvironment } = require('../test-support/environment.cjs');

// Run the actual authority in a disposable child with a deterministic clock.
// Capture native wire frames in memory before socket I/O. No listening ports,
// authentication changes, network services or hooks in the production server.
test('gravity range publishes, engages, protects the gate and recycles reward-free targets', () => {
  const root = path.resolve(__dirname, '..');
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-range-'));
  try {
    fs.mkdirSync(path.join(dir, 'default-data'));
    for (const sub of ['', 'mmo']) {
      fs.mkdirSync(path.join(dir, sub), { recursive: true });
      for (const entry of fs.readdirSync(path.join(root, sub), { withFileTypes: true })) {
        if (!entry.isFile() || entry.name.startsWith('test-')) continue;
        if (!/\.c?js$/.test(entry.name) && entry.name !== 'package.json') continue;
        fs.copyFileSync(path.join(root, sub, entry.name), path.join(dir, sub, entry.name));
      }
    }
    const script = path.join(dir, 'server.js');
    const source = fs.readFileSync(script, 'utf8');
    const startup = source.indexOf('server.listen(PORT, HOST,');
    assert(startup > source.indexOf('class Match'));
    fs.writeFileSync(script, source.slice(0, startup) + '\n(' + exercise.toString() + ')();\nprocess.exit(0);');
    const run = spawnSync(process.execPath, [script], {
      cwd: dir,
      env: {
        ...isolatedEnvironment(process.env, dir),
        NODE_PATH: [path.join(root, 'node_modules'), process.env.NODE_PATH].filter(Boolean).join(path.delimiter),
        QUB3_DATA_DIR: dir,
        QUB3_ALLOW_FRESH: '1',
        QUB3_NATIVE: '1',
      },
      encoding: 'utf8',
      timeout: 45000,
    });
    if (run.error) throw run.error;
    assert.equal(run.status, 0, run.stderr + run.stdout);
    assert.match(run.stdout, /gravity range checks passed/);
  } finally {
    fs.rmSync(dir, { recursive: true, force: true, maxRetries: 3 });
  }
});

function exercise() {
  const assert = require('node:assert/strict');
  Math.random = S.rng(324);
  // The authority timestamps snapshots and rewinds hits with Date.now(). This
  // child runs faster than real time, so advance that clock once per server
  // tick. An input queued below reaches the server one full tick later.
  const epoch = Date.UTC(2026, 0, 1);
  let ticks = 0;
  Date.now = () => epoch + Math.round(ticks * TICK * 1000);
  const lab = new Match([], { mode: 'gravlab' });
  const native = NATIVE.negotiate({ name: 'qub3-native', major: 1, minor: 13 }, true).protocol;
  const messages = [];
  function pilot(name, receive) {
    const tok = newPilot(name, { hull: 'fighter', wep: 'laser', wep2: 'laser' });
    const prof = DB.players[tok];
    prof.named = true;
    ensureProgression(prof);
    ensureHealing(prof);
    prof.cargo.ferrite = 1;
    const c = { tok, prof, native, ws: { readyState: 1, send: receive } };
    lab.enter(c, 'hub');
    return c.ship;
  }
  const me = pilot('Range One', text => messages.push(JSON.parse(text)));
  const ally = pilot('Range Two', () => {});
  const match = messages.find(m => m.t === 'match');
  const events = () => messages.filter(m => m.t === 'e' && m.mid === lab.id).flatMap(m => m.e);
  assert.equal(match.sector, 'gravlab');
  assert.equal(match.gravity, true);
  assert(messages.some(m => m.t === 'nw' && m.mid === match.mid && m.end));
  const targets = match.ships.filter(s => !s.human);
  assert.equal(targets.length, 2);
  assert(targets.every(s => s.alive && s.team !== me.team && s.name.startsWith('[Lv 1] Practice')));
  assert.equal(me.team, ally.team);
  assert.equal(lab.ffa, false);
  assert.equal(lab.conts.length, 0);
  const bots = lab.ships.filter(s => !s.human);
  const [a] = bots;
  assert(bots.every(s => s.skill <= 0.2 && lab.dmulOf(s, 0) <= 0.25 && s.st.hp < me.st.hp));
  const step = () => {
    ticks++;
    lab.step(TICK);
  };
  const advance = seconds => {
    for (let i = 0; i < Math.round(seconds / TICK); i++) step();
  };
  const entrance = me.pos.clone();
  advance(12);
  assert(me.prot <= 0 && lab.rangeSafe(me));
  assert(!events().some(e => e[0] === 'bz' || e[0] === 'f'), 'no firing into entry area');
  const snapshots = messages.filter(m => m.t === 's');
  const snap = snapshots[0];
  assert.equal(snapshots.at(-1).ts, epoch + 12000, 'wire history follows elapsed simulation time');
  assert(
    snapshots.every((s, i) => !i || s.ts > snapshots[i - 1].ts),
    'distinct history samples for rewind',
  );
  for (const b of bots) {
    const limits = snap.s.find(row => row[0] === b.id).at(-1);
    assert.deepEqual(limits, { hp: b.st.hp, sh: b.st.sh, visualHp: b.st.hp });
    assert.equal(targets.find(t => t.id === b.id).st.hp, b.st.hp, 'no visible damage at full health');
  }
  lab.damage(me, { k: 100, hull: true }, a);
  assert.equal(me.hp, me.st.hp, 'gate sanctuary absorbs stray enemy hits');

  me.pos.copy(a.rangeHome);
  me.pos.z -= 100;
  me.vel.set(0, 0, 0);
  lab.damage(me, { k: 100, hull: true }, ally);
  assert.equal(me.hp, me.st.hp, 'allied pilots cannot damage each other');
  advance(7);
  assert(
    events().some(e => e[0] === 'bz' && e[1] === a.id && e[2] === 0),
    'primary weapon fired',
  );
  assert(me.alive && me.lastHit > 0, 'a stationary pilot takes light return fire');

  const initial = structuredClone(me.human.prof);
  const wreckCount = lab.wrecks.length;
  lab.fishCast(me, new T.Vector3(0, 0, 1), { range: 100 });
  assert(!me.fish, 'the range cannot dispense fish, XP or bait benefits');
  ally.pos.copy(me.pos);
  ally.pos.x += 65;
  ally.hp -= 100;
  me.lo.wep2 = 'medbeam';
  lab.fire(me, new T.Vector3(1, 0, 0), 1);
  assert(ally.hp > ally.st.hp - 100, 'healing still works on allies');
  assert.deepEqual(me.human.prof, initial, 'healing in the range awards no XP');
  ally.pos.copy(entrance);
  ally.pos.x += 30;
  for (let seq = 1; a.alive && seq <= 300; seq++) {
    const aim = a.pos.clone().sub(me.pos).normalize();
    me.q.setFromUnitVectors(new T.Vector3(0, 0, -1), aim);
    me.inQ.push([seq, 0, 0, 0, 0, 0, 0, 0, 1, Date.now(), ...aim.toArray(), ...aim.toArray()]);
    step();
  }
  assert(!a.alive && me.ack > 0);
  assert(events().some(e => e[0] === 'k' && e[1] === me.id && e[2] === a.id));
  assert.deepEqual(me.human.prof, initial, 'no persistent progress, cargo changes or hauling credit');
  assert.equal(lab.wrecks.length, wreckCount);
  assert(!messages.some(m => ['pilotXp', 'loot', 'lvl'].includes(m.t)));

  const spawn = a.spawnN;
  me.pos.copy(a.rangeHome);
  advance(13);
  assert(!a.alive, 'hold the spawn while occupied');
  me.pos.copy(entrance);
  advance(2);
  assert(a.alive && a.spawnN === spawn + 1 && a.hp === a.st.hp && a.sh === a.st.sh);
  assert(events().some(e => e[0] === 'sp' && e[1] === a.id && e[9] === a.spawnN));
  assert.deepEqual(
    lab.ships.filter(s => !s.human).map(s => s.id),
    targets.map(s => s.id),
  );
  const haven = sector('haven');
  haven.sectorStep(TICK);
  assert(
    haven.ships.some(s => s.pirate && !s.rangeHome),
    'ordinary PvE still has pirates',
  );
  assert(!sector('hub').ships.some(s => s.rangeHome));
  console.log('gravity range checks passed');
}
