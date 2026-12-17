'use strict';

// node --test mmo/test-greenhouse-exit.cjs. Real server, guest protocol, disposable saves.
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
const { isolatedEnvironment } = require('../test-support/environment.cjs');

const host = '127.0.0.1';
const token = 'd3'.repeat(24);
const pass = 'local-greenhouse-exit-test';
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
    p.match = await p.request({ t: 'sector', name: 'hub' }, 'match');
    await p.bio('snapshot');
    return p;
  }

  request(msg, type, predicate = () => true) {
    const from = this.messages.length;
    this.ws.send(JSON.stringify(msg));
    return until(() => this.messages.slice(from).find(m => m.t === type && predicate(m)), type);
  }

  command(action) {
    return { t: 'bio', action, mid: this.match.mid, revision: this.state?.revision };
  }

  async bio(action) {
    const state = await this.request(this.command(action), 'bio_state', m => typeof m.ok === 'boolean');
    assert.equal(state.ok, true, `${action}: ${state.note}`);
    this.state = state;
    return state;
  }

  fly(throttle) {
    const c = Array.from({ length: 3 }, () => [++this.seq, 0, 0, 0, 0, 0, throttle, false, 0]);
    this.ws.send(JSON.stringify({ t: 'in', mid: this.match.mid, sp: this.ship.sp, c }));
  }

  async enterGreenhouse() {
    const gate = S.SECTORS.hub.gates.find(g => g.to === 'greenhouse');
    this.match = await this.request({ t: 'tp', p: gate.p }, 'match', m => m.mode === 'greenhouse');
    this.ship = this.match.ships.find(s => s.id === this.match.you);
    assert.ok(this.ship?.alive);
    const from = this.messages.length;
    const timer = setInterval(() => this.fly(1), 50);
    try {
      await until(
        () => this.messages.slice(from).find(m => m.t === 'bio_state' && m.greenhouseDocked === true),
        'greenhouse berth',
      );
    } finally {
      clearInterval(timer);
    }
    assert.equal((await this.bio('snapshot')).greenhouseDocked, true);
  }

  async close() {
    this.ws.close();
    await once(this.ws, 'close');
  }
}

test('greenhouse departure returns a docked pilot to Hub with cargo intact', async t => {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-greenhouse-exit-'));
  t.after(() => fs.rmSync(dir, { recursive: true, force: true }));
  const data = path.join(dir, 'qub3.json');
  fs.writeFileSync(
    data,
    JSON.stringify({
      players: {
        [token]: {
          callsign: 'Departure',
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
  };
  const child = spawn(process.execPath, [require.resolve('../server.js')], {
    cwd: dir,
    env,
    stdio: ['ignore', 'pipe', 'pipe'],
  });
  let logs = '';
  for (const stream of [child.stdout, child.stderr]) stream.on('data', data => (logs += data));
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
      await pilot.enterGreenhouse();
      assert.equal(pilot.state.holdStock[cargoItem], 3);
      // Ordinary input near the berth stays docked; the explicit departure action
      // is what lets the pilot leave without dropping the harvest or gas hold.
      pilot.fly(0);
      await sleep(300);
      assert.equal((await pilot.bio('snapshot')).greenhouseDocked, true);
      // Growth can advance the bio revision after the last visible snapshot.
      // Departure must still work because it does not spend or change stock.
      pilot.match = await pilot.request(
        { ...pilot.command('leaveGreenhouse'), revision: -1 },
        'match',
        m => m.mode === 'hub',
      );
      assert.equal((await pilot.bio('snapshot')).holdStock[cargoItem], 3);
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
  assert.equal(JSON.parse(fs.readFileSync(data, 'utf8')).players[token].cargo[cargoItem], 3);
});
