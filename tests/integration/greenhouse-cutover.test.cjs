// Disposable loopback server; exercises real admission, state and travel.
'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const path = require('node:path');
const fs = require('node:fs');
const net = require('node:net');
const os = require('node:os');
const { once } = require('node:events');
const { spawn } = require('node:child_process');
const WebSocket = require('ws');
const T = require('three');
const root = fs.existsSync(path.join(__dirname, 'server.js')) ? __dirname : path.resolve(__dirname, '../..');
const S = require(path.join(root, 'shared.js'))(T);
const { isolatedEnvironment } = require(path.join(root, 'test-support/environment.cjs'));
const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));

async function port() {
  const probe = net.createServer();
  probe.listen(0, '127.0.0.1');
  await once(probe, 'listening');
  const value = probe.address().port;
  await new Promise(resolve => probe.close(resolve));
  return value;
}

const old = {
  t: 'hello',
  clientVersion: 'v33.3',
  protocol: { name: 'qub3-native', major: 1, minor: 13, capabilities: ['greenhouse'] },
};
const current = {
  ...old,
  clientVersion: 'v33.4',
  protocol: { ...old.protocol, capabilities: ['greenhouse', 'greenhouse-orbit'] },
};
const browser = { t: 'hello', capabilities: ['greenhouse-orbit'] };

test('server-first, Windows-first, paired feeds, drain, crossing and reconnect', { timeout: 60000 }, async () => {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-local-orbit-'));
  const env = {
    ...isolatedEnvironment(process.env, dir),
    QUB3_ACCOUNTS: 'on',
    QUB3_NATIVE: '1',
    QUB3_TEST: '1',
    QUB3_ALLOW_FRESH: '1',
    QUB3_DL: path.join(dir, 'downloads'),
    QUB3_PLAY_PASS: 'orbit-fixture-only',
    STEAM_KEY: '',
    REQUIRE_STEAM: '',
    PIRATES: '0',
    RIM_HUNTERS: '0',
  };
  const stamp = path.join(path.dirname(env.QUB3_DATA), 'greenhouse-orbit-v1.epoch');
  fs.mkdirSync(env.QUB3_DL);
  const sockets = [];
  let processHandle,
    base,
    log = '';
  function feed(file, version, commit = 'bbbbbbbbbb') {
    const target = path.join(env.QUB3_DL, file + '-latest.yml');
    fs.writeFileSync(`${target}.tmp`, `version: ${version}\ncommit: ${commit}\n`);
    fs.renameSync(`${target}.tmp`, target);
  }
  async function until(fn, label, timeout = 7000) {
    const end = Date.now() + timeout;
    while (Date.now() < end) {
      const v = fn();
      if (v) return v;
      await sleep(12);
    }
    throw Error(`Timed out: ${label}\n${log.slice(-1600)}`);
  }
  async function boot() {
    env.PORT = String(await port());
    do {
      env.ADMIN_PORT = String(await port());
    } while (env.PORT === env.ADMIN_PORT);
    base = `http://127.0.0.1:${env.PORT}`;
    processHandle = spawn(process.execPath, ['server.js'], { cwd: root, env, windowsHide: true });
    processHandle.stdout.on('data', b => (log += b));
    processHandle.stderr.on('data', b => (log += b));
    await until(() => log.includes(`QUB3 server on 127.0.0.1:${env.PORT}`), 'server boot');
  }
  async function stop() {
    if (!processHandle || processHandle.exitCode !== null || processHandle.signalCode !== null) return;
    const done = once(processHandle, 'exit');
    processHandle.kill('SIGTERM');
    await done;
  }
  async function signup(i) {
    const r = await fetch(base + '/api/account/signup', {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify({
        user: `orbitpilot${i}`,
        name: `OrbitPilot${i}`,
        pass: 'local-orbit-fixture',
        invite: env.QUB3_PLAY_PASS,
      }),
    });
    assert.equal(r.status, 200, await r.text());
    return r.headers.get('set-cookie').split(';')[0];
  }
  async function open(cookie, hello, accepted = true) {
    const ws = new WebSocket(base.replace('http', 'ws') + '/ws', { headers: { cookie } });
    sockets.push(ws);
    const frames = [];
    ws.on('message', wire => frames.push(JSON.parse(wire)));
    ws.on('error', () => {});
    await once(ws, 'open');
    const send = m => ws.send(JSON.stringify(m));
    const find = (t, predicate = () => true, after = 0) =>
      until(() => frames.slice(after).find(m => m.t === t && predicate(m)), t);
    send(hello);
    if (accepted) await find('welcome');
    else assert.equal((await find('refused')).kind, 'update');
    return {
      frames,
      send,
      find,
      isClosed: () => ws.readyState === WebSocket.CLOSED,
      close: async () => {
        if (ws.readyState === WebSocket.CLOSED) return;
        const close = once(ws, 'close');
        ws.close();
        await close;
      },
    };
  }
  async function enter(client, kind, after) {
    client.send({ t: 'sector' });
    return world(client, kind, after);
  }
  async function world(client, kind, after) {
    const match = await client.find('match', m => m.mode === kind, after);
    const begin = await client.find('nw', m => m.begin && m.mid === match.mid, after);
    await client.find('nw', m => m.end && m.mid === match.mid, after);
    return { match, begin };
  }
  const v = p => new T.Vector3(...p);
  const gardenGate = begin => begin.gates.find(g => g.to === 'greenhouse');
  const staticGate = [0, 220, 1860];
  function gateAt(meta, ts = meta.ts) {
    const p = v([]);
    S.greenhouseOrbit(meta.epoch, ts, p);
    return p;
  }
  try {
    feed('native', 'v33.3', 'aaaaaaaaaa');
    feed('mac', 'v33.3', 'aaaaaaaaaa');
    await boot();
    const cookies = [];
    for (let i = 0; i < 6; i++) cookies.push(await signup(i));
    const retained = await open(cookies[0], old);
    const oldWorld = await enter(retained, 'hub');
    assert.deepEqual(gardenGate(oldWorld.begin).p, staticGate);
    assert.equal(oldWorld.begin.gateOrbit, undefined);
    const oldBrowser = await open(cookies[1], { t: 'hello' });
    oldBrowser.send({ t: 'sector' });
    assert.equal((await oldBrowser.find('match')).gateOrbit, undefined);
    await open(cookies[2], current, false);

    feed('native', 'v33.4');
    const updated = await open(cookies[2], current);
    const currentWorld = await enter(updated, 'hub');
    assert.equal(currentWorld.begin.gateOrbit, undefined);
    assert.deepEqual(gardenGate(currentWorld.begin).p, staticGate);
    const macWhileSplit = await open(cookies[3], old);
    assert.deepEqual(gardenGate((await enter(macWhileSplit, 'hub')).begin).p, staticGate);
    await sleep(1150);
    assert.ok(!fs.existsSync(stamp));
    console.log(
      'Server-first and Windows-first: both old paths see the original ring; retained Mac reconnect admitted.',
    );

    feed('mac', 'v33.4', 'cccccccccc');
    await sleep(1150);
    assert.ok(!fs.existsSync(stamp));
    feed('mac', 'v33.4');
    await open(cookies[3], old, false);
    const staleBrowser = await open(cookies[4], { t: 'hello' }, false);
    await staleBrowser.close();
    const modernBrowser = await open(cookies[4], browser);
    modernBrowser.send({ t: 'sector' });
    const browserStart = await modernBrowser.find('match');
    assert.equal(browserStart.gateOrbit, undefined);
    await retained.find('note', m => /Greenhouse update/.test(m.msg));
    await oldBrowser.find('note', m => /reload this page/.test(m.msg));
    await retained.close();
    await macWhileSplit.close();
    await sleep(1150);
    assert.ok(!fs.existsSync(stamp), 'connected old browser independently blocks activation');
    assert.ok(!updated.frames.some(m => m.t === 'gateOrbit'));
    await until(() => oldBrowser.isClosed(), 'old browser closes after bounded drain', 8000);
    const schedule = await updated.find('gateOrbit');
    assert.ok(schedule.epoch - schedule.ts > 4000);
    assert.deepEqual(gateAt(schedule).toArray(), staticGate);
    const browserSchedule = await modernBrowser.find('gateOrbit');
    assert.equal(browserSchedule.epoch, schedule.epoch);
    assert.equal(browserSchedule.mid, browserStart.mid);
    const active = await updated.find('gateOrbit', m => m.ts >= m.epoch + 900);
    assert.ok(gateAt(active).distanceTo(v(staticGate)) > 0.1);
    console.log(
      `After drain: scheduled ${schedule.epoch}, then moved to ${gateAt(active)
        .toArray()
        .map(x => x.toFixed(3))}.`,
    );
    await Promise.all([updated.close(), modernBrowser.close()]);
    await stop();
    await boot();
    const restart = await open(cookies[2], current);
    const rejoined = await enter(restart, 'hub');
    const meta = rejoined.begin.gateOrbit;
    assert.equal(meta.epoch, schedule.epoch);
    assert.equal(Number(fs.readFileSync(stamp, 'utf8')), schedule.epoch);
    assert.ok(gateAt(meta).distanceTo(v(gardenGate(rejoined.begin).p)) < 1e-8);
    assert.ok(gateAt(active).distanceTo(gateAt(meta)) < (10 * (meta.ts - active.ts)) / 1000 + 0.001);
    console.log('Restart/reconnect: same durable epoch, same-time world frame and advancing phase.');
    await restart.close();
    await stop();

    // Test both approaches at cruising speed now, without waiting 20 min of real time.
    const cruiseEpoch = Date.now() - 910000;
    fs.writeFileSync(stamp, `${cruiseEpoch}\n`);
    const save = JSON.parse(fs.readFileSync(env.QUB3_DATA, 'utf8'));
    const profile = Object.values(save.players).find(p => p.callsign === 'OrbitPilot2');
    profile.cargo.ferrite = 3;
    // A saved position which was clear before the gate moved under it.
    profile.loc = { s: 'hub', p: gateAt({ epoch: cruiseEpoch, ts: Date.now() }).toArray() };
    const seedId = Object.keys(S.BIO_SEEDS)[0];
    const readyAt = Date.now() + 86400000;
    profile.bio.plots[0] = { seedId, readyAt };
    fs.writeFileSync(env.QUB3_DATA, JSON.stringify(save));
    await boot();
    await open(cookies[5], { t: 'hello' }, false);
    let pilot = await open(cookies[2], current);
    let hub = await enter(pilot, 'hub');
    const safeSpawn = v(hub.match.ships.find(s => s.id === hub.match.you).p);
    assert.ok(safeSpawn.distanceTo(gateAt(hub.begin.gateOrbit).add(new T.Vector3(0, 195, 0))) < 1);
    console.log('Resume near the moving trigger was placed safely above the on-screen entrance.');
    pilot.send({ t: 'tp', p: staticGate });
    await pilot.find('m', m => v(m.p).distanceTo(v(staticGate)) < 1);
    assert.ok(!pilot.frames.some(m => m.t === 'match' && m.mode === 'greenhouse'));
    for (const sign of [-1, 1]) {
      const idx = pilot.frames.length;
      const orb = await pilot.find('gateOrbit', m => m.mid === hub.match.mid, idx);
      const center = gateAt(orb),
        normal = v([center.x, 0, center.z]).normalize();
      // Aim at the predicted point a second ahead, just beyond the near edge.
      const start = center.clone().addScaledVector(normal, sign * 123);
      const aim = gateAt(orb, orb.ts + 1400);
      const q = new T.Quaternion().setFromRotationMatrix(new T.Matrix4().lookAt(start, aim, v([0, 1, 0])));
      pilot.send({ t: 'tp', p: start.toArray(), q: q.toArray() });
      await pilot.find('m', m => v(m.p).distanceTo(start) < 1, idx);
      const sp = hub.match.ships.find(ship => ship.id === hub.match.you).sp;
      let sequence = 0;
      const timer = setInterval(
        () =>
          pilot.send({
            t: 'in',
            mid: hub.match.mid,
            sp,
            c: [
              [++sequence, 0, 0, 0, 0, 0, 1, true, 0],
              [++sequence, 0, 0, 0, 0, 0, 1, true, 0],
            ],
          }),
        32,
      );
      let garden;
      try {
        garden = await world(pilot, 'greenhouse', idx);
      } finally {
        clearInterval(timer);
      }
      assert.equal(garden.begin.gateOrbit, undefined);
      assert.deepEqual(garden.begin.gates, [{ to: 'hub', p: [0, 0, -360] }]);
      assert.ok(
        pilot.frames.slice(idx).some(m => m.t === 'm' && m.ack > 5),
        'piloted input advanced through the ring',
      );
      const berth = pilot.frames.length;
      pilot.send({ t: 'tp', p: [0, 0, 40] });
      await pilot.find('m', m => m.park === 1, berth);
      const bio = await pilot.find('bio_state', m => m.greenhouseDocked === true, berth);
      assert.equal(Object.hasOwn(bio, 'buff'), false, 'native unset buff stays absent');
      assert.equal(bio.used, 3, 'berthing retains the seeded ore');
      assert.equal(bio.plots[0].seedId, seedId);
      if (sign < 0) {
        await pilot.close();
        pilot = await open(cookies[2], current);
        garden = await enter(pilot, 'greenhouse');
        const docked = await pilot.find('bio_state', m => m.greenhouseDocked === true);
        assert.equal(docked.plots[0].seedId, seedId, 'private reconnect retains the crop');
        assert.equal(docked.used, 3);
      }
      const returning = pilot.frames.length;
      pilot.send(
        sign < 0
          ? { t: 'bio', action: 'leaveGreenhouse', mid: garden.match.mid }
          : { t: 'unstuck', mid: garden.match.mid },
      );
      hub = await world(pilot, 'hub', returning);
      const spawn = hub.match.ships.find(s => s.id === hub.match.you).p;
      const returnGate = gateAt(hub.begin.gateOrbit);
      const radial = returnGate.clone().setY(0).normalize();
      const expected = returnGate.clone().addScaledVector(radial, -70);
      assert.ok(v(spawn).distanceTo(expected) < 25, 'Hub return follows the moving gate');
      assert.ok(v(spawn).distanceTo(returnGate) > S.GATE_R, 'return spawn cannot immediately reenter');
      assert.equal((await pilot.find('bio_state', m => !m.greenhouseDocked, returning)).used, 3);
      console.log(
        `Cruising crossing from ${sign < 0 ? 'inner' : 'outer'} approach: entered private room, berthed, used ${sign < 0 ? 'normal Bio' : 'Unstuck'} return beside the moving Hub gate with cargo intact.`,
      );
    }
    assert.doesNotMatch(log, /match step error|handler error|hello error/);
  } finally {
    for (const socket of sockets) socket.terminate();
    await stop();
    fs.rmSync(dir, { recursive: true, force: true });
  }
});
