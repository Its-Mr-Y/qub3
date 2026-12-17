'use strict';

// node --test mmo/test-greenhouse-loopback.cjs. Real server, guest protocol and disposable saves.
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
const pass = 'local-greenhouse-test';
const Cookie = 'q3play=' + createHmac('sha256', pass).update('qub3-play-v1').digest('hex').slice(0, 40);
const A = 'a1'.repeat(24),
  B = 'b2'.repeat(24);
const water = 'gas_h2o';
const epoch = Date.UTC(2026, 11, 16, 12);

function profile(callsign, vault) {
  return {
    callsign,
    vault,
    fit: { tool: 'scoop1' },
    fitMoved: 1,
    lo: { hull: 'fighter' },
    credits: 1000,
    rating: 1100,
    matches: 1,
    kills: 0,
    deaths: 0,
    w: 1,
    l: 0,
    d: 0,
    created: epoch - 86400000,
  };
}

async function freePort() {
  const listener = net.createServer().listen(0, host);
  await once(listener, 'listening');
  const { port } = listener.address();
  listener.close();
  await once(listener, 'close');
  return port;
}

async function until(check, label, timeout = 7000) {
  const end = Date.now() + timeout;
  do {
    const value = check();
    if (value) return value;
    await sleep(15);
  } while (Date.now() < end);
  assert.fail(`Timed out waiting for ${label}`);
}

// Run in the child only. Keep real physics/timers; advance wall time only between boots.
// Seed Bio's random stream independently of background NPCs. Park-Miller's first two
// draws are small enough for a rare find and the first eligible beginner species.
function boot() {
  const start = Number(process.argv[2]);
  Date.now = () => start + Math.floor(performance.now());
  require(process.argv[1]);
  const random = Math.random;
  let seed = 1407677000;
  Math.random = () => {
    if (!new Error().stack.includes('handleBioAction')) return random();
    seed = (seed * 16807) % 2147483647;
    return seed / 2147483647;
  };
}

async function runServer(dir, start, play) {
  const [port, admin] = await Promise.all([freePort(), freePort()]);
  assert.notEqual(port, admin);
  const env = {
    ...isolatedEnvironment({}, dir),
    PORT: String(port),
    ADMIN_PORT: String(admin),
    QUB3_DATA_DIR: dir,
    QUB3_DATA: path.join(dir, 'qub3.json'),
    QUB3_LEDGER: path.join(dir, 'ledger.jsonl'),
    QUB3_ACCOUNTS: 'off',
    QUB3_PLAY_PASS: pass,
    QUB3_TEST: '1',
    PIRATES: '0',
  };
  const child = spawn(process.execPath, ['-e', `(${boot})()`, require.resolve('../server.js'), String(start)], {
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
    assert.equal(child.exitCode, null);
    await play(port);
  } catch (err) {
    err.message += `\n${logs}`;
    throw err;
  } finally {
    child.kill('SIGTERM');
    const timer = setTimeout(() => child.kill('SIGKILL'), 5000);
    const [code] = await closed;
    clearTimeout(timer);
    assert.equal(code, 0, logs);
    assert.doesNotMatch(logs, /match step error/);
    if (fs.existsSync(env.QUB3_STORE_VERIFY_LOG)) assert.fail(fs.readFileSync(env.QUB3_STORE_VERIFY_LOG, 'utf8'));
  }
}

class Pilot {
  messages = [];
  seq = 0;

  static async connect(port, token, mode, capabilities = ['greenhouse']) {
    const p = new Pilot();
    p.ws = new WebSocket(`ws://${host}:${port}/ws`, { headers: { Cookie } });
    p.ws.on('message', data => p.messages.push(JSON.parse(data)));
    await once(p.ws, 'open');
    const welcome = await p.request({ t: 'hello', token, capabilities }, 'welcome');
    assert.equal(welcome.token, token);
    await p.travel({ t: 'sector', name: 'hub' }, mode);
    return p;
  }

  async close() {
    this.ws.close();
    await once(this.ws, 'close');
  }

  send(msg) {
    this.ws.send(JSON.stringify(msg));
  }

  wait(type, predicate, from = this.messages.length) {
    return until(
      () => this.messages.slice(from).find(m => m.t === type && predicate(m)),
      `${this.match?.mode || 'login'}: ${type}`,
    );
  }

  request(msg, type, predicate = () => true) {
    const from = this.messages.length;
    this.send(msg);
    return this.wait(type, predicate, from);
  }

  async travel(msg, mode) {
    this.match = await this.request(msg, 'match');
    assert.equal(this.match.mode, mode);
    this.ship = this.match.ships.find(s => s.id === this.match.you);
    assert.ok(this.ship?.alive);
    if (mode === 'greenhouse') assert.deepEqual(this.match.ships, [this.ship]);
    await this.bio('snapshot');
  }

  jump(mode) {
    const gate = S.SECTORS[this.match.mode].gates.find(g => g.to === mode);
    assert.ok(gate, `missing gate to ${mode}`);
    return this.travel({ t: 'tp', p: gate.p }, mode);
  }

  command(action, args = {}) {
    return { t: 'bio', action, mid: this.match.mid, revision: this.state?.revision, ...args };
  }

  async bio(action, args) {
    const reply = await this.request(this.command(action, args), 'bio_state', m => typeof m.ok === 'boolean');
    assert.equal(reply.ok, true, `${action}: ${reply.note}`);
    assert.ok(Number.isSafeInteger(reply.revision), `${action}: missing revision`);
    this.state = reply;
    return reply;
  }

  // A snapshot is a barrier even for stale requests that are silently dropped.
  async reject(msg) {
    const revision = this.state.revision;
    const from = this.messages.length;
    this.send(msg);
    const state = await this.request(this.command('snapshot'), 'bio_state', m => m.ok === true);
    assert.equal(state.revision, revision, `${msg.action} must not mutate state`);
    assert.ok(!this.messages.slice(from).some(m => /slow down/i.test(m.note)), 'not rate limited');
    this.state = state;
  }

  fly(throttle, flags = 0) {
    const c = Array.from({ length: 3 }, () => [++this.seq, 0, 0, 0, 0, 0, throttle, false, flags]);
    this.send({ t: 'in', mid: this.match.mid, sp: this.ship.sp, c });
  }

  async berth() {
    if (!this.ship.park) {
      const [x, y, z] = this.ship.p;
      assert.ok(Math.hypot(x, y, z + 290) < 1, 'inside the approach lane');
      assert.ok(Math.abs(this.ship.q[1]) > 0.99, 'facing +Z');
      const timer = setInterval(() => this.fly(1), 50);
      try {
        const parked = await this.wait('m', m => m.park > 0);
        assert.deepEqual(parked.p, [0, 0, 0]);
        assert.equal(parked.gd, false);
      } finally {
        clearInterval(timer);
      }
    }
    const snap = await this.wait('s', () => true);
    assert.deepEqual(
      snap.s.map(ship => ship[0]),
      [this.match.you],
    );
    assert.equal((await this.bio('snapshot')).greenhouseDocked, true);
  }

  async unload(item, qty) {
    assert.equal(this.match.mode, 'hub');
    assert.equal(this.state.holdStock[item], qty, 'returning through a gate is not unloading');
    const deck = S.hubDiscPos(0, (this.state.now % 86400000) / 1000);
    const from = this.messages.length;
    this.send({ t: 'tp', p: [deck.x + 90, deck.y + 15, deck.z], q: [0, 0, 0, 1] });
    this.fly(0, 256); // normal landing gear
    const cg = await this.wait('cg', m => m.receipt?.items?.[item] === qty, from);
    assert.equal(cg.used, 0);
    assert.equal(cg.cargo[item], 0);
    assert.equal(cg.vault[item], qty);
    await this.bio('snapshot');
    return cg;
  }
}

test('two private greenhouses: scoop, dock, provision, resume, harvest to hold, unload and sell', async t => {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-greenhouse-'));
  t.after(() => fs.rmSync(dir, { recursive: true, force: true }));
  const file = path.join(dir, 'qub3.json');
  const players = { [A]: profile('Sprout', { [water]: 20 }), [B]: profile('Fern', { [water]: 32, seed_glowkelp: 1 }) };
  fs.writeFileSync(file, JSON.stringify({ players }));
  let plant, matureAt, credits, remaining;
  await runServer(dir, epoch, async port => {
    const a = await Pilot.connect(port, A, 'hub');
    assert.ok(
      a.state.species.every(s => !a.state.stock[s.id]),
      'no starter seeds',
    );
    await a.jump('haven');
    const catalog = a.state.species;
    const cloud = S.genGasClouds('haven').find(c => c.id === 1);
    a.send({ t: 'tp', p: cloud.c.toArray() });
    const skim = await a.bio('skim');
    assert.equal(skim.skimmed.gasId, water);
    assert.ok(skim.holdStock[water] > 0);
    const found = catalog.filter(s => skim.holdStock[s.id] > 0);
    assert.equal(found.length, 1, 'rare seed from a successful scoop');
    plant = found[0];
    await a.jump('hub');
    const unload = await a.unload(plant.id, 1);
    assert.equal(unload.vault[water], 20 + skim.holdStock[water]);
    const refill = { itemId: water, qty: Math.ceil(plant.cost[water]) };
    const sow = { seedId: plant.id, idx: 0 };
    await a.reject(a.command('plant', sow));
    a.fly(0);
    await a.wait('m', m => !m.park);
    let b = await Pilot.connect(port, B, 'hub');
    await Promise.all([a.jump('greenhouse'), b.jump('greenhouse')]);
    assert.notEqual(a.match.mid, b.match.mid);
    assert.equal(a.state.greenhouseDocked, false);
    await a.reject(a.command('refill', refill));
    const old = b.match.mid;
    await b.close();
    b = await Pilot.connect(port, B, 'greenhouse');
    assert.notEqual(b.match.mid, old, 'empty private instance retired');
    await Promise.all([a.berth(), b.berth()]);
    assert.equal(a.state.plots.length, 4);
    await a.reject(a.command('refill', { ...refill, mid: b.match.mid }));
    const retry = a.command('refill', refill);
    await a.bio('refill', refill);
    await a.reject(retry);
    assert.equal(a.state.vaultStock[water], unload.vault[water] - refill.qty);
    assert.equal(a.state.reservoir[water], refill.qty);
    const planted = await a.bio('plant', sow);
    assert.equal(planted.plots[0].seedId, plant.id);
    assert.equal(planted.plots[0].ready, false);
    assert.equal(planted.vaultStock[plant.id] ?? 0, 0);
    assert.equal(planted.reservoir[water] || 0, refill.qty - plant.cost[water]);
    assert.ok(planted.plots[0].remSec > 0);
    matureAt = planted.now + (planted.plots[0].remSec + 1) * 1000;
    const other = await b.bio('snapshot');
    assert.ok(other.plots.every(p => p.empty));
    assert.equal(other.vaultStock[water], 32);
    await b.bio('refill', { itemId: water, qty: 10 });
    await b.bio('plant', { seedId: 'seed_glowkelp', idx: 3 });
    assert.equal((await a.bio('snapshot')).plots[3].empty, true);
    await b.close();
    b = await Pilot.connect(port, B, 'hub', []);
    assert.equal(b.state.greenhouseDocked, false);
    assert.equal(b.state.plots[3].seedId, 'seed_glowkelp');
    await b.reject(b.command('buySeed', { seedId: 'seed_glowkelp' }));
    await b.reject(b.command('harvestAll'));
    await Promise.all([a.close(), b.close()]);
  });

  await runServer(dir, matureAt, async port => {
    let a = await Pilot.connect(port, A, 'greenhouse');
    await a.berth();
    assert.equal(a.state.plots[0].ready, true);
    assert.equal(a.state.plots[3].empty, true);
    const harvest = a.command('harvest', { idx: 0 });
    const beforeHarvest = a.messages.length;
    const result = await a.bio('harvest', { idx: 0 });
    const qty = result.holdStock[plant.crop];
    const seeds = result.holdStock[plant.id] || 0;
    assert.ok(qty >= 2 && (seeds === 0 || seeds === 1));
    assert.equal(result.used, qty + seeds);
    assert.ok(result.used <= result.cap);
    assert.equal(result.vaultStock[plant.crop] ?? 0, 0);
    assert.equal(result.plots[0].empty, true);
    const cargo = await a.wait('cg', m => m.cargo[plant.crop] === qty, beforeHarvest);
    assert.equal(cargo.used, result.used);
    assert.equal(cargo.cap, result.cap);
    await a.reject(harvest);
    await a.wait('m', m => m.cargoUnits === result.used);
    await a.close();
    a = await Pilot.connect(port, A, 'greenhouse');
    await a.berth();
    assert.equal(a.state.used, qty + seeds);
    assert.equal(a.state.holdStock[plant.crop], qty);
    const sale = { itemId: plant.crop, qty: 1 };
    await a.reject(a.command('sellCrop', sale));
    await a.travel(a.command('leaveGreenhouse'), 'hub');
    const unload = await a.unload(plant.crop, qty);
    assert.equal(unload.vault[plant.id], seeds);
    const retry = a.command('sellCrop', sale);
    const from = a.messages.length;
    await a.bio('sellCrop', sale);
    credits = unload.credits + plant.price;
    remaining = qty - 1;
    await a.wait('cg', m => m.credits === credits && m.vault[plant.crop] === remaining, from);
    await a.reject(retry);
    assert.equal(a.state.vaultStock[plant.crop], remaining);
    await a.close();
  });
  const saved = JSON.parse(fs.readFileSync(file, 'utf8')).players[A];
  assert.equal(saved.credits, credits);
  assert.equal(saved.vault[plant.crop], remaining);
  assert.equal(saved.cargo[plant.crop], 0);
  assert.notEqual(saved.loc?.s, 'greenhouse');
});
