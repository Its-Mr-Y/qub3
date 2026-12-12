#!/usr/bin/env node
// Disposable authoritative recovery checks. Server launch is explicitly opt-in and coordinator-serialized.
'use strict';
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const net = require('node:net');
const crypto = require('node:crypto');
const { spawn, spawnSync } = require('node:child_process');
const { createRequire } = require('node:module');

const ECONOMIC = new Set([
  'starter',
  'buy',
  'upgrade',
  'lo',
  'mount',
  'craft',
  'fit',
  'sell',
  'refine',
  'postOrder',
  'workshopItem',
  'equipLivery',
  'project',
  'license',
]);
const STABLE = [
  'credits',
  'vault',
  'skills',
  'fit',
  'bait',
  'flog',
  'tradeSeq',
  'lo',
  'up',
  'owned',
  'mounts',
  'rating',
  'w',
  'l',
  'd',
  'kills',
  'deaths',
  'matches',
  'solo',
  'cosmetics',
  'finishes',
];
const clone = value => JSON.parse(JSON.stringify(value));
const delay = ms => new Promise(resolve => setTimeout(resolve, ms));

function options(argv) {
  const result = { source: path.resolve(__dirname, '../..'), run: false };
  for (let i = 0; i < argv.length; i++) {
    const arg = argv[i];
    if (arg === '--run-disposable') result.run = true;
    else if (arg === '--help') result.help = true;
    else if (['--source', '--draft-dir', '--report'].includes(arg)) {
      assert.ok(argv[i + 1] && !argv[i + 1].startsWith('--'), 'Missing value for ' + arg);
      result[{ '--source': 'source', '--draft-dir': 'draft', '--report': 'report' }[arg]] = path.resolve(argv[++i]);
    } else throw Error('Unknown option: ' + arg);
  }
  return result;
}

function stageSource(opts, stage) {
  fs.mkdirSync(stage);
  // Copy source only, NEVER a checkout's data, credentials, .env, logs, accounts or sessions.
  for (const entry of fs.readdirSync(opts.source, { withFileTypes: true }))
    if (entry.isFile() && (/\.(?:c?js)$/.test(entry.name) || entry.name === 'package.json'))
      fs.copyFileSync(path.join(opts.source, entry.name), path.join(stage, entry.name));
  fs.mkdirSync(path.join(stage, 'public'));
  fs.copyFileSync(path.join(opts.source, 'public/index.html'), path.join(stage, 'public/index.html'));
  fs.cpSync(path.join(opts.source, 'test-support'), path.join(stage, 'test-support'), { recursive: true });
  fs.symlinkSync(
    path.join(opts.source, 'node_modules'),
    path.join(stage, 'node_modules'),
    process.platform === 'win32' ? 'junction' : 'dir',
  );
  if (opts.draft) {
    // Draft changes are never applied to either checkout. Require both files to avoid accidental partial drafts.
    for (const name of ['server.js', 'native-protocol.cjs']) {
      assert.ok(fs.statSync(path.join(opts.draft, name)).isFile(), 'Missing draft ' + name);
      fs.copyFileSync(path.join(opts.draft, name), path.join(stage, name));
    }
  }
  for (const name of ['server.js', 'native-protocol.cjs']) {
    const checked = spawnSync(process.execPath, ['--check', path.join(stage, name)], { encoding: 'utf8' });
    assert.equal(checked.status, 0, name + ': ' + checked.stderr);
  }
  return Object.fromEntries(
    [
      'server.js',
      'native-protocol.cjs',
      'shared.js',
      'store.js',
      'accounts.js',
      'progression.js',
      'milestones.js',
      'hub-whale.js',
    ].map(name => [
      name,
      crypto
        .createHash('sha256')
        .update(fs.readFileSync(path.join(stage, name)))
        .digest('hex'),
    ]),
  );
}

async function freePort() {
  const listener = net.createServer();
  await new Promise((resolve, reject) => listener.once('error', reject).listen(0, '127.0.0.1', resolve));
  const port = listener.address().port;
  await new Promise(resolve => listener.close(resolve));
  return port;
}

async function run(opts) {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-sector-recovery-'));
  const stage = path.join(root, 'source');
  const report = {
    kind: 'disposable-sector-recovery',
    synthetic: true,
    node: process.version,
    runnerHash: crypto.createHash('sha256').update(fs.readFileSync(__filename)).digest('hex'),
    serverLaunched: false,
    status: 'failed',
    checks: [],
    // These are fixtures of existing browser-only QUB3_TEST controls, not newly exposed native controls.
    deathFixture: 'Browser same-pilot tp/hurt invokes original damage/kill; native 1.3 reconnect verifies outcome.',
    gaps: [
      'No Unity/client reconnect or automatic transaction replay acceptance.',
      'No native-command-induced death or killed-while-ghost combat acceptance.',
      'Ghost timeout uses source-supported GHOST_T=4 seconds, not the default 60-second soak.',
    ],
  };
  let server = null,
    log = '',
    base = '',
    env,
    WebSocket,
    S,
    N,
    pristine;
  const sockets = new Set();
  const sent = [];
  let actorId = 0;
  let stopping = false,
    cancelled = false,
    saveDelay = 1500;
  const pass = (name, details) => {
    report.checks.push({ name, status: 'passed', ...(details ? { details } : {}) });
    console.log('PASS ' + name);
  };
  const data = path.join(root, 'data/qub3.json');
  const ledger = path.join(root, 'data/ledger.jsonl');
  const wait = async (fn, label, ms = 10000) => {
    const end = Date.now() + ms;
    while (Date.now() < end) {
      assert.equal(cancelled, false, 'Recovery run cancelled');
      if (server && server.exitCode !== null && !stopping)
        throw Error('Fixture server exited (' + server.exitCode + ') while ' + label + ': ' + log.slice(-1200));
      const value = fn();
      if (value) return value;
      await delay(20);
    }
    throw Error('Timed out: ' + label + '; fixture log tail: ' + log.slice(-1200));
  };
  async function disconnect(actor) {
    if (actor.ws.readyState === 3) return;
    const closed = new Promise(resolve => actor.ws.once('close', resolve));
    actor.ws.terminate();
    await closed;
    sockets.delete(actor);
    // Let the server process its close event; this is not a reconnect/transaction retry loop.
    await delay(180);
  }
  async function stop() {
    stopping = true;
    for (const actor of [...sockets]) await disconnect(actor);
    if (server) {
      const child = server;
      if (child.exitCode === null && child.signalCode === null) {
        const exited = new Promise(resolve => child.once('exit', resolve));
        child.kill('SIGTERM');
        const timer = setTimeout(() => child.kill('SIGKILL'), 8000);
        await exited;
        clearTimeout(timer);
      }
      assert.equal(child.signalCode === 'SIGKILL', false, 'Fixture server required forced shutdown');
      assert.equal(child.exitCode, 0, 'Fixture server must flush and stop successfully');
      server = null;
    }
    stopping = false;
    if (env && fs.existsSync(env.QUB3_STORE_VERIFY_LOG)) {
      const findings = fs.readFileSync(env.QUB3_STORE_VERIFY_LOG, 'utf8').trim();
      assert.equal(findings, '', 'store.js missed-save findings: ' + findings);
    }
  }
  async function start() {
    assert.equal(cancelled, false, 'Recovery run cancelled before server start');
    assert.equal(server, null);
    env.PORT = String(await freePort());
    do {
      env.ADMIN_PORT = String(await freePort());
    } while (env.PORT === env.ADMIN_PORT);
    base = 'http://127.0.0.1:' + env.PORT;
    log = '';
    server = spawn(process.execPath, ['server.js'], { cwd: stage, env, stdio: ['ignore', 'pipe', 'pipe'] });
    server.on('error', error => {
      log += '\n' + error.message;
    });
    server.stdout.on('data', value => {
      log += value;
    });
    server.stderr.on('data', value => {
      log += value;
    });
    report.serverLaunched = true;
    await wait(() => log.includes('QUB3 server on'), 'disposable server readiness', 25000);
  }
  async function account(op) {
    const response = await fetch(base + '/api/account/' + op, {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify({
        user: 'recoveryfixture',
        name: 'Recovery Fixture',
        pass: 'fixture-recovery-password',
        invite: env.QUB3_PLAY_PASS,
      }),
      signal: AbortSignal.timeout(10000),
    });
    assert.equal(response.status, 200, op + ' failed: ' + (await response.text()));
    const cookie = response.headers.get('set-cookie')?.split(';')[0];
    assert.ok(cookie, 'Account fixture must return session cookie');
    return cookie;
  }
  function stored() {
    const db = JSON.parse(fs.readFileSync(data, 'utf8'));
    const pilots = Object.values(db.players);
    assert.equal(pilots.length, 1, 'Only the account-created synthetic pilot is allowed');
    assert.equal(pilots[0].callsign, 'Recovery Fixture');
    return pilots[0];
  }
  async function connect(cookie, minor = 3) {
    const ws = new WebSocket(base.replace('http:', 'ws:') + '/ws', { headers: { cookie } });
    const actor = { ws, id: ++actorId, minor, messages: [] };
    sockets.add(actor);
    ws.on('error', error => {
      actor.error = error;
    });
    ws.on('message', bytes => {
      const message = JSON.parse(bytes);
      // Geometry payloads are large and irrelevant to inventory; keep identity/end frames, not voxel copies.
      if (message.t !== 'nw' || message.begin || message.end) actor.messages.push(message);
    });
    actor.send = message => {
      // No generic pending request queue, reconnect callback, retry, or economic replay exists here.
      assert.ok(!ECONOMIC.has(message.t), 'Recovery runner MUST NOT replay economic request ' + message.t);
      assert.ok(
        ['hello', 'sector', 'leave', 'ping'].includes(message.t) || (minor === null && message.t === 'tp'),
        'Unexpected recovery operation ' + message.t,
      );
      assert.equal(ws.readyState, 1, 'No enqueue while disconnected');
      sent.push({ actor: actor.id, minor, type: message.t });
      ws.send(JSON.stringify(message));
    };
    await wait(() => ws.readyState === 1 || actor.error, 'socket open');
    if (actor.error) throw actor.error;
    actor.send({ t: 'hello', ...(minor === null ? {} : { protocol: { name: N.NAME, major: 1, minor } }) });
    actor.welcome = await wait(() => actor.messages.find(m => ['welcome', 'refused'].includes(m.t)), 'welcome');
    assert.equal(actor.welcome.t, 'welcome', 'Account fixture was refused');
    assert.equal(actor.welcome.token, null);
    if (minor !== null) {
      assert.equal(actor.welcome.protocol.minor, minor, 'No silent native version downgrade');
      assert.equal(actor.welcome.protocol.features.includes('sector-travel'), minor === 3);
    } else assert.equal(actor.welcome.protocol, undefined, 'Legacy browser wire shape remains unchanged');
    return actor;
  }
  async function enter(actor, expectedMode) {
    const at = actor.messages.length;
    actor.send({ t: 'sector', s: 'hub' }); // The server, never this client field, chooses saved location.
    const match = await wait(() => actor.messages.slice(at).find(m => m.t === 'match'), 'match ' + expectedMode);
    assert.equal(match.mode, expectedMode);
    if (actor.minor !== null) {
      const begin = await wait(() => actor.messages.slice(at).find(m => m.t === 'nw' && m.begin), 'world begin');
      const end = await wait(() => actor.messages.slice(at).find(m => m.t === 'nw' && m.end), 'world end');
      assert.equal(begin.mid, match.mid);
      assert.equal(end.mid, match.mid);
      if (actor.minor === 3) {
        assert.equal(begin.mode, expectedMode);
        assert.equal(begin.sector, expectedMode);
      }
    }
    await wait(() => actor.messages.slice(at).find(m => m.t === 'cg'), 'initial authoritative cargo');
    return match;
  }
  function assertStable(profile, expected, label) {
    for (const key of STABLE) assert.deepEqual(profile[key], expected[key], label + ': ' + key);
    // pubProf adds complete/done presentation fields; compare stored project progression independently.
    for (const key of ['v', 'selected', 'count', 'claim'])
      assert.deepEqual(profile.project[key], expected.project[key], label + ': project.' + key);
  }
  function assertCargo(profile, expected, label) {
    assert.deepEqual(profile.cargo, expected.cargo, label + ': exact cargo');
  }
  function own(match) {
    const ship = match.ships.find(s => s.id === match.you);
    assert.ok(ship && ship.alive, 'Own authoritative ship must be alive');
    return ship;
  }
  function near(actual, expected, tolerance = 0.06) {
    assert.ok(
      Math.hypot(...actual.map((v, i) => v - expected[i])) < tolerance,
      'Saved location moved: ' + JSON.stringify({ actual, expected, tolerance }),
    );
  }
  const entries = () =>
    fs.existsSync(ledger) ? fs.readFileSync(ledger, 'utf8').trim().split('\n').filter(Boolean).map(JSON.parse) : [];
  let expectedPid;
  function identity(actor) {
    expectedPid ||= actor.welcome.pid;
    assert.equal(actor.welcome.pid, expectedPid, 'Account must retain its pilot');
  }
  // A new independent scenario is seeded from the ORIGINAL account-created DB, never observed test readback.
  // All writes occur while our own server is stopped. No scenario can "repair" a failed outcome.
  async function fixture(mode) {
    await stop();
    const db = clone(pristine);
    const pilot = Object.values(db.players)[0];
    pilot.loc = { s: mode, p: [0, S.SECTORS[mode].size - 300, 100] };
    pilot.credits = 4321;
    pilot.tradeSeq = 17;
    pilot.project.selected = 'collector';
    pilot.project.count.crafted = 1;
    for (const key of Object.keys(pilot.skills)) pilot.skills[key] = S.XP_AT[3];
    assert.ok(S.PROJECTS.collector, 'Fixture project must exist in original source');
    pilot.fitMoved = 1;
    pilot.fit.util = 'armor1';
    pilot.fit.tool = 'rig1';
    pilot.bait = { item: 'prismBait', n: 3 };
    for (const key of S.VAULT_KEYS) {
      pilot.cargo[key] = 0;
      pilot.vault[key] = 0;
    }
    Object.assign(pilot.cargo, { ferrite: 13, pyrene: 5, armor1: 1, prismBait: 2, rim_hushkite: 1 });
    Object.assign(pilot.vault, { ferrite: 31, armor1: 4, haven_crumbpod: 2 });
    pilot.flog = { haven_crumbpod: 7 };
    for (const key of ['ferrite', 'pyrene', 'armor1', 'prismBait', 'rim_hushkite', 'haven_crumbpod'])
      assert.ok(S.VAULT_KEYS.includes(key), 'Fixture item is not in original source catalog: ' + key);
    assert.ok(S.CRAFT.armor1 && S.CRAFT.rig1 && S.BAITS.prismBait, 'Source fixture fitting/bait precondition');
    assert.ok(
      S.fitsSlot(S.CRAFT.armor1, 'util') && S.fitsSlot(S.CRAFT.rig1, 'tool'),
      'Fixture uses actual source fitting slots',
    );
    assert.ok(S.BAIT_CAP >= pilot.bait.n, 'Fixture loaded bait is within source capacity');
    fs.writeFileSync(data, JSON.stringify(db));
    fs.rmSync(ledger, { force: true });
    const expected = clone(pilot);
    await start();
    return { expected, cookie: await account('login') };
  }

  const signalHandler = () => {
    // Only this runner's child is signalled; never discover/kill processes by name or port.
    cancelled = true;
    server?.kill('SIGTERM');
    process.exitCode = 130;
  };
  process.on('SIGINT', signalHandler);
  process.on('SIGTERM', signalHandler);
  try {
    report.sourceHashes = stageSource(opts, stage);
    const fromStage = createRequire(path.join(stage, 'server.js'));
    N = fromStage('./native-protocol.cjs');
    S = fromStage('./shared.js')(fromStage('three'));
    WebSocket = fromStage('ws');
    const protocol = N.negotiate({ name: N.NAME, major: 1, minor: 3 }, true).protocol;
    assert.ok(
      protocol && protocol.minor === 3 && protocol.features.includes('sector-travel'),
      'Source lacks reviewed native 1.3 sector-travel. Stage the protocol draft explicitly; do not accept 1.2 fallback.',
    );
    assert.equal(
      N.negotiate({ name: N.NAME, major: 1, minor: 2 }, true).protocol.features.includes('sector-travel'),
      false,
    );
    assert.equal(N.inputMask(protocol), 64 | 128 | 512 | 256, 'Combat/mining/fishing remain masked');
    for (const op of ['tp', 'worldtest', 'hack', 'fishKeep']) assert.equal(N.allows(protocol, op), false);
    pass('Source negotiation, old capability boundary, and unsupported-input mask');
    if (!opts.run) {
      report.status = 'stage-checked-not-run';
      console.log('STAGE CHECK ONLY: no server launched. Coordinator must authorize --run-disposable.');
      return report;
    }
    const { isolatedEnvironment } = fromStage('./test-support/environment.cjs');
    saveDelay = fromStage('./store.js').SAVE_DELAY_MS;
    env = {
      ...isolatedEnvironment(process.env, root),
      HOST: '127.0.0.1',
      QUB3_DATA: data,
      QUB3_LEDGER: ledger,
      QUB3_ALLOW_FRESH: '1',
      QUB3_ACCOUNTS: 'on',
      QUB3_NATIVE: '1',
      QUB3_TEST: '1',
      QUB3_PLAY_PASS: 'recovery-disposable-only',
      GHOST_T: '4',
      PIRATES: '0',
      RIM_HUNTERS: '0',
      LAG_MS: '0',
      STEAM_KEY: '',
      STEAM_API: '',
      STEAM_APP: '',
      STEAM_PUBLISHER: '',
      REQUIRE_STEAM: '',
    };
    report.fixture = { loopbackOnly: true, ghostSeconds: 4, browserDeathHook: true, economicRequestsSent: 0 };
    await start();
    await account('signup');
    await stop();
    pristine = JSON.parse(fs.readFileSync(data, 'utf8'));
    assert.equal(Object.keys(pristine.players).length, 1);

    for (const mode of ['haven', 'drift', 'rim']) {
      const { expected, cookie } = await fixture(mode);
      const old = await connect(cookie, 2);
      identity(old);
      assertStable(old.welcome.prof, expected, mode + ' pre-denial');
      assertCargo(old.welcome.prof, expected, mode + ' pre-denial');
      for (const requested of ['hub', mode]) {
        const at = old.messages.length;
        old.send({ t: 'sector', s: requested });
        await wait(
          () => old.messages.slice(at).find(m => m.t === 'note' && /outside the Hub/.test(m.msg)),
          '1.2 outside-Hub refusal',
        );
        await delay(200);
        assert.ok(!old.messages.slice(at).some(m => m.t === 'match'), '1.2 must not enter/move outside pilot');
      }
      await stop();
      assert.deepEqual(stored().loc, expected.loc, '1.2 rejection must NOT rewrite saved location');
      assertStable(stored(), expected, mode + ' persisted denial');
      assertCargo(stored(), expected, mode + ' persisted denial');
      await start(); // Deliberately no re-seed: prove denied location survived process restart.
      const current = await connect(await account('login'));
      identity(current);
      assertStable(current.welcome.prof, expected, mode + ' 1.3 welcome');
      assertCargo(current.welcome.prof, expected, mode + ' 1.3 welcome');
      const match = await enter(current, mode);
      near(own(match).p, expected.loc.p);
      pass('1.2 refuses ' + mode + ' without moving pilot; 1.3 resumes persisted location after restart');
    }

    for (const mode of ['hub', 'haven', 'drift', 'rim']) {
      const { expected, cookie } = await fixture(mode);
      let actor = await connect(cookie);
      identity(actor);
      const before = await enter(actor, mode);
      await disconnect(actor);
      actor = await connect(cookie);
      identity(actor);
      const sentBeforeRefusal = sent.length;
      assert.throws(() => actor.send({ t: 'refine', r: 'plate', n: 1 }), /MUST NOT replay economic request/);
      assert.equal(sent.length, sentBeforeRefusal, 'Refused economic request must never reach the wire or a queue');
      assertStable(actor.welcome.prof, expected, mode + ' reconnect');
      assertCargo(actor.welcome.prof, expected, mode + ' reconnect');
      const nextMode = S.SECTORS[mode].pve ? mode : 'hub';
      const after = await enter(actor, nextMode);
      if (mode === 'rim') {
        assert.equal(after.mid, before.mid);
        assert.equal(after.you, before.you, 'Black Rim reclaims the same live ghost ship');
      } else
        assert.ok(
          after.mid !== before.mid || after.you !== before.you,
          'Non-Rim disconnect creates a new ship identity',
        );
      if (mode === 'drift') near(own(after).p, own(before).p);
      pass('Native 1.3 ' + mode + ' disconnect returns to ' + nextMode + ' with exact stored inventory/progression');
    }

    {
      const { expected, cookie } = await fixture('rim');
      let actor = await connect(cookie);
      const first = await enter(actor, 'rim');
      let at = actor.messages.length;
      actor.send({ t: 'leave' });
      const left = await wait(() => actor.messages.slice(at).find(m => m.t === 'left'), 'menu leave');
      assertCargo(left.prof, expected, 'Rim menu leave');
      assertStable(left.prof, expected, 'Rim menu leave');
      const reclaimed = await enter(actor, 'rim');
      assert.equal(reclaimed.you, first.you, 'Menu leave must leave a reclaimable ghost');
      await disconnect(actor);
      const old = await connect(cookie, 2);
      at = old.messages.length;
      old.send({ t: 'sector', s: 'hub' });
      await wait(
        () => old.messages.slice(at).find(m => m.t === 'note' && /outside the Hub/.test(m.msg)),
        'old client while ghost',
      );
      assert.ok(!old.messages.slice(at).some(m => m.t === 'match'));
      await disconnect(old);
      actor = await connect(cookie);
      const restored = await enter(actor, 'rim');
      assert.equal(restored.you, first.you, 'Rejected old client must not consume/move existing ghost');
      assertCargo(actor.welcome.prof, expected, 'ghost reclaim after old-client refusal');
      pass('Rim menu leave/reclaim and 1.2 rejection do not consume a live ghost');
      await disconnect(actor);
      await wait(() => log.includes('ship left space'), 'source-configured ghost expiry', 10000);
      await delay(saveDelay + 150); // Actual store.js debounce; compare expiry location without writing it.
      const expiredLocation = clone(stored().loc);
      assert.equal(expiredLocation.s, 'rim');
      assert.ok(Array.isArray(expiredLocation.p));
      assertCargo(stored(), expected, 'ghost expiry');
      actor = await connect(cookie);
      const fresh = await enter(actor, 'rim');
      assert.notEqual(fresh.you, first.you, 'Expired ghost must not be reclaimed');
      near(own(fresh).p, expiredLocation.p);
      assertStable(actor.welcome.prof, expected, 'ghost expiry new ship');
      assertCargo(actor.welcome.prof, expected, 'ghost expiry new ship');
      assert.equal(entries().filter(e => e.k === 'drop').length, 0, 'Alive ghost expiry is not a death/cargo drop');
      pass('Alive Rim ghost expiry preserves cargo and resumes last drifted location in a new ship');
    }

    for (const mode of ['drift', 'rim']) {
      const { expected, cookie } = await fixture(mode);
      let native = await connect(cookie);
      await enter(native, mode);
      await disconnect(native);
      // Fixture-only switch: browser is allowed its EXISTING QUB3_TEST self-damage hook; native is not.
      // This executes actual original damage/kill/dropCargo, not a copied loss calculation or save overwrite.
      const browser = await connect(cookie, null);
      const match = await enter(browser, mode);
      await delay(Math.ceil(own(match).prot * 1000) + 250);
      const at = browser.messages.length;
      browser.send({ t: 'tp', hurt: 1e9 });
      await wait(
        () => browser.messages.slice(at).some(m => m.t === 'e' && m.e.some(e => e[0] === 'k' && e[2] === match.you)),
        'actual source death event',
      );
      const home = await wait(
        () => browser.messages.slice(at).find(m => m.t === 'match' && m.mode === 'hub'),
        'death returns to Hub',
        15000,
      );
      own(home);
      const deathNote = await wait(
        () =>
          browser.messages
            .slice(at)
            .find(
              m =>
                m.t === 'note' &&
                (mode === 'rim' ? /lost in Black Rim/.test(m.msg) : /destroyed in The Drift/.test(m.msg)),
            ),
        'source death note',
      );
      await disconnect(browser);
      native = await connect(cookie);
      identity(native);
      assertStable(native.welcome.prof, expected, mode + ' death');
      const loss = {
        dropped: { ferrite: 13, pyrene: 5, armor1: 1, prismBait: 2, rim_hushkite: 1 },
        kept: { armor1: 1, rig1: 1, prismBait: 3 },
      };
      if (mode === 'drift') {
        assertCargo(native.welcome.prof, expected, 'Drift death MUST preserve entire hold');
        assert.equal(native.welcome.prof.lastRimLoss, null);
        assert.equal(entries().filter(e => e.k === 'drop').length, 0);
      } else {
        const empty = Object.fromEntries(S.VAULT_KEYS.map(key => [key, 0]));
        assert.deepEqual(native.welcome.prof.cargo, empty, 'Rim death MUST lose all loose cargo');
        assert.deepEqual(native.welcome.prof.lastRimLoss, loss, 'Spare vs fitted modules; loose vs loaded bait');
        assert.deepEqual(deathNote.loss, loss, 'Loss receipt belongs to the victim');
      }
      await enter(native, 'hub');
      await stop();
      assertStable(stored(), expected, mode + ' persisted death');
      assert.equal(stored().loc, undefined, 'Death/recovery must not retain stale outside-Hub location');
      const drops = entries().filter(e => e.k === 'drop');
      if (mode === 'rim') {
        assert.equal(drops.length, 1, 'One source drop, no replay/double loss');
        assert.deepEqual(drops[0].cargo, Object.fromEntries(Object.entries(loss.dropped).map(([k, n]) => [k, -n])));
        assert.equal(drops[0].fit, undefined, 'Fitted items are not debited');
        assert.deepEqual(stored().lastRimLoss, loss);
        assert.ok(Object.values(stored().cargo).every(n => n === 0));
      } else {
        assertCargo(stored(), expected, 'Drift persisted death');
        assert.equal(drops.length, 0, 'Drift death must not create even a delayed drop ledger entry');
      }
      pass(
        mode +
          ' source death + native 1.3 recovery: ' +
          (mode === 'rim' ? 'loose hold lost, fit/bait/vault/progression kept' : 'entire hold preserved'),
      );
    }
    assert.ok(
      sent.every(m => !ECONOMIC.has(m.type)),
      'No queued/retried/replayed economic request',
    );
    report.outboundOperations = sent;
    pass('Recovery transport rejects economic requests; no automatic request replay or offline enqueue');
    report.status = 'passed';
    return report;
  } catch (error) {
    report.error = error.message;
    throw error;
  } finally {
    try {
      await stop();
    } catch (error) {
      report.status = 'failed';
      report.cleanupError = error.message;
      process.exitCode = 1;
    }
    process.removeListener('SIGINT', signalHandler);
    process.removeListener('SIGTERM', signalHandler);
    try {
      if (opts.report) fs.writeFileSync(opts.report, JSON.stringify(report, null, 2) + '\n');
    } finally {
      fs.rmSync(root, { recursive: true, force: true });
    }
  }
}

if (require.main === module) {
  let opts;
  try {
    opts = options(process.argv.slice(2));
  } catch (error) {
    console.error(error.message);
    process.exitCode = 1;
  }
  if (opts?.help)
    console.log(`Usage: node native/tools/sector-recovery-check.cjs [--source CHECKOUT] [--draft-dir DIR] [--report FILE] [--run-disposable]
Default: stage/syntax/capability check ONLY, never starts server.
--draft-dir: overlay server.js + native-protocol.cjs in an OS temporary stage only.
--run-disposable: coordinator-authorized serial slot; creates isolated account/data, starts loopback child server, runs real wire checks, removes its own fixture.
Never connects to an existing server, reads player saves, or sends economic requests.
Death setup uses original browser-only QUB3_TEST self-damage, not native combat acceptance.`);
  else if (opts)
    run(opts).catch(error => {
      console.error(error.stack);
      process.exitCode = 1;
    });
}
module.exports = { options, run };
