// Run through test-support/run.cjs --suite=direct-salvage; no browser or native UI is launched.
'use strict';
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { spawnSync } = require('node:child_process');
const test = require('node:test');
const { isolatedEnvironment } = require('./test-support/environment.cjs');

if (process.argv[2] === '--fixture') {
  // Swap only the startup listeners in the staged copy. The production tick,
  // exception handler, Match, WebSocket handlers and store all run as written.
  const file = path.join(__dirname, 'server.js');
  const source = fs.readFileSync(file, 'utf8');
  const listener = 'server.listen(PORT, HOST,';
  const at = source.indexOf(listener);
  assert.ok(at > source.indexOf('// ---------- loop') && at === source.lastIndexOf(listener));
  require('node:vm').runInThisContext(
    `(function(require, __dirname) {
    ${source.slice(0, at)}
    (${exercise})(S, T, DB, DATA, conns, matches, sector, newPilot, pidOf, store, server).then(
      () => process.exit(0), e => { console.error(e.stack); process.exit(1); }
    );
  })`,
    { filename: file },
  )(require, __dirname);
} else {
  test('NPC kill tick keeps the client in sector and accounts for salvage and overflow', () => {
    const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-direct-salvage-'));
    try {
      const result = spawnSync(process.execPath, [__filename, '--fixture'], {
        env: {
          ...isolatedEnvironment(process.env, dir),
          STEAM_KEY: '',
          REQUIRE_STEAM: '',
          QUB3_ACCOUNTS: 'on',
          QUB3_PLAY_PASS: 'disposable-salvage-invite',
          QUB3_MIN_CLIENT_VERSION: 'v33.3',
          QUB3_NATIVE: '1',
          QUB3_TEST: '1',
          PIRATES: '0',
          RIM_HUNTERS: '0',
        },
        encoding: 'utf8',
        timeout: 30000,
        windowsHide: true,
      });
      if (result.error) throw result.error;
      const output = result.stdout + result.stderr;
      console.log(output.trim());
      assert.equal(result.status, 0, 'see fixture output');
      assert.doesNotMatch(output, /match step error|handler error/);
    } finally {
      fs.rmSync(dir, { recursive: true, force: true });
    }
  });
}

async function exercise(S, T, DB, DATA, conns, matches, sector, newPilot, pidOf, store, server) {
  const assert = require('node:assert/strict');
  const fs = require('node:fs');
  const WS = require('ws');
  async function until(read, label, timeout = 5000) {
    const end = Date.now() + timeout;
    while (Date.now() < end) {
      const value = read();
      if (value) return value;
      await new Promise(resolve => setTimeout(resolve, 10));
    }
    throw Error('Timed out waiting for ' + label);
  }

  await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
  const address = `127.0.0.1:${server.address().port}`;
  const signup = await fetch(`http://${address}/api/account/signup`, {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify({
      user: 'salvagefixture',
      name: 'Salvage Fixture',
      pass: 'disposable-local-fixture',
      invite: process.env.QUB3_PLAY_PASS,
    }),
  });
  assert.equal(signup.status, 200, await signup.text());
  const cookie = signup.headers.get('set-cookie').split(';')[0];
  const messages = [];
  const ws = new WS(`ws://${address}/ws`, { headers: { cookie } });
  let closed = false;
  ws.on('close', () => (closed = true));
  ws.on('message', raw => messages.push(JSON.parse(raw)));
  await new Promise((resolve, reject) => {
    ws.once('open', resolve);
    ws.once('error', reject);
  });
  ws.send(
    JSON.stringify({ t: 'hello', clientVersion: 'v33.3', protocol: { name: 'qub3-native', major: 1, minor: 13 } }),
  );
  const welcome = await until(() => messages.find(m => m.t === 'welcome' || m.t === 'refused'), 'native welcome');
  assert.equal(welcome.t, 'welcome', welcome.msg);
  assert.equal(welcome.protocol.minor, 13);
  const c = [...conns].find(c => c.tok && pidOf(c.tok) === welcome.pid);
  const { tok: token, prof: profile } = c;
  profile.lo.hull = 'interceptor';
  profile.skills.hauling = S.XP_AT[10];
  profile.fit.util = 'cargo1';
  profile.mounts.interceptor = { hold: 'racks', winch: 'center' };
  profile.cargo.ferrite = 113; // interceptor 60 × hauling 1.15 × fit 1.3 × racks 1.3 -> 117
  const haven = sector('haven');
  haven.enter(c, 'hub');
  await until(() => messages.find(m => m.t === 'match' && m.mid === haven.id), 'Haven entry');

  function lethalShot(match, killer, random, carry) {
    const npc = match.addPirate();
    Object.assign(npc, { elite: false, prot: 0, hp: 1, sh: 0, passive: true, carry, lastHit: match.t });
    npc.pos.set(200, 500, 450);
    npc.vel.set(0, 0, 0);
    killer.pos.set(200, 500, 550);
    killer.vel.set(0, 0, 0);
    // Control only the target's kill rolls. The projectile hits via the real Match.step/damage path.
    const kill = match.kill;
    match.kill = function (victim, ...args) {
      if (victim !== npc) return kill.call(this, victim, ...args);
      delete match.kill;
      const orig = Math.random;
      Math.random = () => random;
      try {
        return kill.call(this, victim, ...args);
      } finally {
        Math.random = orig;
      }
    };
    match.projs.push({
      own: killer,
      team: killer.team,
      lo: killer.lo,
      slot: 0,
      p: npc.pos.clone(),
      q: new T.Vector3(),
      v: new T.Vector3(0, 0, -30),
      prox: 1,
      life: 1,
      t0: 0,
      age: 0,
    });
    return npc;
  }

  async function killInHaven(random, carry) {
    const marker = messages.length;
    const npc = lethalShot(haven, c.ship, random, carry);
    const result = await until(
      () =>
        messages
          .slice(marker)
          .find(m => m.t === 'left' || (m.t === 'e' && m.e.some(e => e[0] === 'k' && e[2] === npc.id))),
      'kill event or sector exit',
    );
    // A ping over the same socket distinguishes sector exit from transport disconnect.
    ws.send(JSON.stringify({ t: 'ping', c: npc.id }));
    await until(
      () => messages.slice(marker).some(m => m.t === 'pong' && m.c === npc.id),
      'pong on the original socket',
    );
    assert.equal(closed, false);
    console.log(
      `Haven kill: ${result.t}${result.error === true ? ' (error: true)' : ''}; same socket answered ping; match registered: ${matches.has(haven.id)}; NPC alive: ${npc.alive}`,
    );
    assert.equal(result.t, 'e', 'NPC kill must not eject the pilot');
    assert.equal(result.mid, haven.id);
    await until(
      () => messages.slice(messages.indexOf(result) + 1).some(m => m.t === 'm'),
      'flight snapshot after kill',
    );
    assert.ok(!messages.slice(marker).some(m => m.t === 'left'));
    assert.equal(c.match, haven);
    assert.equal(matches.get(haven.id), haven);
    assert.equal(haven.done, false);
    assert.equal(npc.alive, false);
    return messages.slice(marker);
  }

  const credits = profile.credits;
  const direct = await killInHaven(0.75, { scrap: 6, circuitry: 2 });
  assert.equal(profile.cargo.scrap, 4);
  assert.equal(profile.cargo.circuitry, 0);
  // 8 scrap spilled from the mixed stack (6 cr), plus 2 circuitry (6 cr).
  assert.equal(profile.credits, credits + 12);
  assert.deepEqual(profile.fieldCargo, { scrap: { 'haven/salvage': 2 } });
  assert.equal(profile.skills.piloting, 30);
  assert.equal(profile.skills.salvage, 0);
  assert.equal(haven.wrecks.length, 0);
  assert.ok(direct.some(m => m.t === 'cg' && m.used === 117 && m.cap === 117 && m.credits === credits + 12));
  assert.ok(direct.some(m => m.t === 'pilotXp' && m.source === 'npc' && m.gained === 42));

  profile.cargo.ferrite = 0;
  await killInHaven(0.2, { scrap: 6 });
  const wreck = haven.wrecks.find(w => w.kind === 'wreck');
  assert.ok(wreck?.naturalWreck);
  assert.deepEqual(wreck.items, { scrap: 9, circuitry: 1 });
  assert.deepEqual(wreck.fieldItems, { scrap: 3, circuitry: 1 });
  assert.equal(profile.cargo.scrap, 4, 'no direct cargo on canister roll');
  assert.equal(profile.credits, credits + 12);
  assert.deepEqual(profile.fieldCargo, { scrap: { 'haven/salvage': 2 } });
  assert.equal(profile.skills.piloting, 60);

  const rim = sector('rim');
  // v33.3 configures Rim as PvE. Enable FFA only in this fixture to exercise the retained-ship leave path.
  rim.ffa = true;
  const ghostToken = newPilot('Salvage Ghost', { hull: 'fighter', wep: 'laser', wep2: 'laser' });
  const offline = DB.players[ghostToken];
  offline.named = true;
  offline.cargo.ferrite = 100;
  const offlineCredits = offline.credits;
  // Prime the cache before the ghost enters, then expire it before the delayed save.
  // With verify enabled, an omitted save(token) must be flagged even if the sweep writes the reward.
  store.saveNow();
  const prior = store.stats().writes;
  const departing = { tok: ghostToken, prof: offline, native: c.native, ws: { readyState: WS.CLOSED } };
  rim.enter(departing, 'hub');
  const ghost = departing.ship;
  rim.leave(departing, 'disconnect');
  assert.ok(ghost.ghost > 0 && ghost.tok === ghostToken && !ghost.human);
  // Regular NPC injected into Black Rim to exercise the same reward for an offline source.
  const victim = lethalShot(rim, ghost, 0.75, {});
  await until(() => !victim.alive, 'ghost kill');
  assert.equal(rim.done, false);
  assert.equal(offline.credits, offlineCredits + 4);
  assert.equal(offline.cargo.scrap, 0);
  assert.deepEqual(offline.fieldCargo || {}, {});
  assert.equal(offline.skills.piloting, 30);
  ghost.ghost = 0.001;
  await until(() => !rim.ships.includes(ghost), 'ghost expires before save');
  assert.equal(store.stats().writes, prior);
  await until(() => store.stats().writes > prior, 'scheduled save');
  assert.equal(store.stats().missed, 0, 'the now-absent pilot must be explicitly marked');
  const saved = JSON.parse(fs.readFileSync(DATA, 'utf8')).players;
  assert.equal(saved[ghostToken].credits, offlineCredits + 4);
  assert.equal(saved[ghostToken].cargo.scrap, 0);
  assert.equal(saved[ghostToken].skills.piloting, 30);
  assert.equal(saved[token].cargo.scrap, 4);
  assert.deepEqual(saved[token].fieldCargo, { scrap: { 'haven/salvage': 2 } });
  const pickups = store
    .ledgerLines()
    .map(line => JSON.parse(line))
    .filter(line => line.k === 'pickup');
  assert.equal(pickups.length, 2, 'one entry per direct pickup, none for the canister');
  assert.deepEqual(
    pickups.map(({ pid, from, cargo, cr }) => ({ pid, from, cargo, cr })),
    [
      { pid: pidOf(token), from: 'npc', cargo: { scrap: 4 }, cr: 12 },
      { pid: pidOf(ghostToken), from: 'npc', cargo: undefined, cr: 4 },
    ],
  );
  ws.close();
}
