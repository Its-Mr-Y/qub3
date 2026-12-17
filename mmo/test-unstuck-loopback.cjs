'use strict';

// node --test mmo/test-unstuck-loopback.cjs. Real server, disposable guest save.
const test = require('node:test');
const assert = require('node:assert/strict');
const { spawn } = require('node:child_process');
const { createHmac } = require('node:crypto');
const { once } = require('node:events');
const fs = require('node:fs');
const net = require('node:net');
const os = require('node:os');
const path = require('node:path');
const { setTimeout: sleep } = require('node:timers/promises');
const WebSocket = require('ws');
const S = require('../shared.js')(require('three'));
const NATIVE = require('../native-protocol.cjs');
const { isolatedEnvironment } = require('../test-support/environment.cjs');

const host = '127.0.0.1';
const token = 'e4'.repeat(24);
const pass = 'local-unstuck-test';
const cookie = 'q3play=' + createHmac('sha256', pass).update('qub3-play-v1').digest('hex').slice(0, 40);
const cargoItem = 'gas_h2o';

async function freePort() {
  const listener = net.createServer().listen(0, host);
  await once(listener, 'listening');
  const { port } = listener.address();
  listener.close();
  await once(listener, 'close');
  return port;
}

async function until(check, label, timeout = 10000) {
  const end = Date.now() + timeout;
  do {
    const value = check();
    if (value) return value;
    await sleep(15);
  } while (Date.now() < end);
  assert.fail(`Timed out waiting for ${label}`);
}

class Pilot {
  messages = [];
  seq = 0;

  static async connect(port) {
    const p = new Pilot();
    p.ws = new WebSocket(`ws://${host}:${port}/ws`, { headers: { Cookie: cookie } });
    p.ws.on('message', data => p.messages.push(JSON.parse(data)));
    await once(p.ws, 'open');
    await p.request({ t: 'hello', token, capabilities: ['greenhouse'] }, 'welcome');
    await p.travel({ t: 'sector', name: 'hub' }, 'hub');
    return p;
  }

  send(msg) {
    this.ws.send(JSON.stringify(msg));
  }

  wait(type, predicate = () => true, from = this.messages.length) {
    return until(() => this.messages.slice(from).find(m => m.t === type && predicate(m)), type);
  }

  request(msg, type, predicate = () => true) {
    const from = this.messages.length;
    this.send(msg);
    return this.wait(type, predicate, from);
  }

  async travel(msg, mode) {
    this.match = await this.request(msg, 'match', m => m.mode === mode);
    this.ship = this.match.ships.find(s => s.id === this.match.you);
    assert.ok(this.ship?.alive);
  }

  async move(p) {
    const from = this.messages.length;
    this.send({ t: 'tp', p }); // test server only
    return this.wait('m', m => Array.isArray(m.p) && m.p.every((n, i) => Math.abs(n - p[i]) < 1), from);
  }

  async unstuck(mid = this.match.mid) {
    return this.request({ t: 'unstuck', mid }, 'note', m => m.unstuck === true);
  }

  async bio() {
    const state = await this.request(
      { t: 'bio', action: 'snapshot', mid: this.match.mid },
      'bio_state',
      m => typeof m.ok === 'boolean',
    );
    assert.equal(state.ok, true, state.note);
    return state;
  }

  fly(throttle) {
    const c = Array.from({ length: 3 }, () => [++this.seq, 0, 0, 0, 0, 0, throttle, false, 0]);
    this.send({ t: 'in', mid: this.match.mid, sp: this.ship.sp, c });
  }

  async dockGreenhouse() {
    const gate = S.SECTORS.hub.gates.find(g => g.to === 'greenhouse');
    await this.travel({ t: 'tp', p: gate.p }, 'greenhouse'); // test server only
    const from = this.messages.length;
    const timer = setInterval(() => this.fly(1), 50);
    try {
      await this.wait('bio_state', m => m.greenhouseDocked === true, from);
    } finally {
      clearInterval(timer);
    }
    assert.equal((await this.bio()).greenhouseDocked, true);
  }

  async close() {
    this.ws.close();
    await once(this.ws, 'close');
  }
}

test('Unstuck scopes recovery, preserves cargo, and returns a trapped Greenhouse ship', async t => {
  const native = NATIVE.negotiate({ name: NATIVE.NAME, major: NATIVE.MAJOR, minor: 13 }, true).protocol;
  const old = NATIVE.negotiate({ name: NATIVE.NAME, major: NATIVE.MAJOR, minor: 2 }, true).protocol;
  assert.equal(NATIVE.allows(native, 'unstuck'), true);
  assert.equal(NATIVE.allows(old, 'unstuck'), false);

  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-unstuck-'));
  t.after(() => fs.rmSync(dir, { recursive: true, force: true }));
  const data = path.join(dir, 'qub3.json');
  fs.writeFileSync(
    data,
    JSON.stringify({
      players: {
        [token]: {
          callsign: 'Recovery',
          vault: {},
          cargo: { [cargoItem]: 3 },
          fit: {},
          lo: { hull: 'fighter' },
          credits: 1000,
          rating: 1100,
          matches: 1,
          kills: 0,
          deaths: 0,
          w: 1,
          l: 0,
          d: 0,
        },
      },
    }),
  );
  const [port, admin] = await Promise.all([freePort(), freePort()]);
  assert.notEqual(port, admin);
  const env = {
    ...isolatedEnvironment({}, dir),
    PORT: String(port),
    ADMIN_PORT: String(admin),
    QUB3_DATA_DIR: dir,
    QUB3_DATA: data,
    QUB3_LEDGER: path.join(dir, 'ledger.jsonl'),
    QUB3_ACCOUNTS: 'off',
    QUB3_PLAY_PASS: pass,
    QUB3_TEST: '1',
    PIRATES: '0',
    RIM_HUNTERS: '0',
  };
  const child = spawn(process.execPath, [require.resolve('../server.js')], {
    cwd: dir,
    env,
    stdio: ['ignore', 'pipe', 'pipe'],
  });
  let logs = '';
  for (const stream of [child.stdout, child.stderr]) stream.on('data', chunk => (logs += chunk));
  const closed = once(child, 'close');
  try {
    await until(
      () => child.exitCode !== null || logs.includes(`QUB3 server on ${host}:${port}`),
      'server start',
      30000,
    );
    assert.equal(child.exitCode, null, logs);
    const pilot = await Pilot.connect(port);
    try {
      const stranded = [0, 500, -1000];
      await pilot.move(stranded);
      const refused = await pilot.unstuck(pilot.match.mid + 1);
      assert.match(refused.msg, /current, living ship/);
      const stillThere = await pilot.wait('m', m => Array.isArray(m.p));
      assert.ok(Math.abs(stillThere.p[2] - stranded[2]) < 1);

      const from = pilot.messages.length;
      const moved = await pilot.unstuck();
      assert.match(moved.msg, /Cargo and ship condition are unchanged/);
      assert.equal(moved.mid, pilot.match.mid);
      await pilot.wait('e', m => m.e.some(e => e[0] === 'tp' && e[1] === pilot.match.you), from);
      const recovered = await pilot.wait(
        'm',
        m => Array.isArray(m.p) && Math.abs(m.p[0]) < 1 && Math.abs(m.p[1] - 260) < 1 && Math.abs(m.p[2] + 1480) < 1,
        from,
      );
      assert.ok(recovered.p.every(Number.isFinite));
      assert.equal((await pilot.bio()).holdStock[cargoItem], 3);

      const cooled = await pilot.unstuck();
      assert.match(cooled.msg, /ready in .* seconds/);
      await pilot.dockGreenhouse();
      const greenhouseMid = pilot.match.mid;
      const leaving = pilot.messages.length;
      pilot.send({ t: 'unstuck', mid: greenhouseMid });
      const returnNote = await pilot.wait('note', m => m.unstuck === true, leaving);
      assert.match(returnNote.msg, /Returning to the Hub/);
      assert.equal(returnNote.mid, greenhouseMid);
      pilot.match = await pilot.wait('match', m => m.mode === 'hub', leaving);
      assert.notEqual(pilot.match.mid, greenhouseMid);
      assert.equal((await pilot.bio()).holdStock[cargoItem], 3);

      const rimGate = S.SECTORS.hub.gates.find(g => g.to === 'rim');
      await pilot.travel({ t: 'tp', p: rimGate.p }, 'rim'); // test server only
      const blocked = await pilot.unstuck();
      assert.match(blocked.msg, /unavailable in PvP and Warfront sectors/);
    } finally {
      await pilot.close();
    }
  } catch (err) {
    err.message += `\n${logs}`;
    throw err;
  } finally {
    child.kill('SIGTERM');
    const timer = setTimeout(() => child.kill('SIGKILL'), 5000);
    const [code, signal] = await closed;
    clearTimeout(timer);
    assert.ok(code === 0 || signal === 'SIGTERM', logs);
    if (fs.existsSync(env.QUB3_STORE_VERIFY_LOG)) assert.fail(fs.readFileSync(env.QUB3_STORE_VERIFY_LOG, 'utf8'));
  }
  const saved = JSON.parse(fs.readFileSync(data, 'utf8')).players[token];
  assert.equal(saved.cargo[cargoItem], 3);
  assert.ok(Number.isSafeInteger(saved.unstuckAtMs) && saved.unstuckAtMs > 0);
});
