// Two synthetic pilots, real input protocol and renderer; no production data.
const fs = require('node:fs'),
  path = require('node:path'),
  assert = require('node:assert/strict'),
  { spawn } = require('node:child_process'),
  WS = require('ws');
const { launchBrowser, browserExecutable } = require('./test-support/browser.cjs');
const out = path.resolve(__dirname, '../test-results/pulse-beam');
fs.mkdirSync(out, { recursive: true });
const tokens = ['9'.repeat(48), 'b'.repeat(48)],
  players = {};
tokens.forEach(
  (t, i) =>
    (players[t] = {
      callsign: 'BeamFixture' + i,
      named: true,
      picked: true,
      tutDone: true,
      tutOffer: false,
      fitMoved: 1,
      lo: { hull: 'fighter', wep: 'laser', wep2: 'laser' },
      owned: { hull: ['fighter'] },
    }),
);
const db = path.join(out, 'players.json');
fs.writeFileSync(db, JSON.stringify({ players }));
const server = spawn(process.execPath, ['server.js'], {
  cwd: __dirname,
  windowsHide: true,
  env: {
    ...process.env,
    HOST: '127.0.0.1',
    PORT: '8370',
    ADMIN_PORT: '8371',
    QUB3_DATA: db,
    QUB3_LEDGER: path.join(out, 'ledger.jsonl'),
    QUB3_TEST: '1',
    QUB3_ACCOUNTS: 'off',
    STUB_OPEN: '1',
    PIRATES: '0',
    RIM_HUNTERS: '0',
  },
});
let browser,
  peer,
  timer,
  log = '',
  info,
  seq = 0,
  fire = false,
  off = true;
const errors = [],
  events = [];
server.stdout.on('data', d => (log += d));
server.stderr.on('data', d => (log += d));
const sleep = ms => new Promise(r => setTimeout(r, ms));
async function until(fn, label) {
  for (let i = 0; i < 200; i++) {
    if (fn()) return;
    await sleep(50);
  }
  throw Error('Timed out: ' + label);
}
(async () => {
  try {
    await until(() => log.includes('QUB3 server on'), 'server');
    browser = await launchBrowser({
      headless: true,
      executablePath: browserExecutable,
      args: ['--enable-webgl', '--ignore-gpu-blocklist'],
    });
    const page = await browser.newPage({ viewport: { width: 1280, height: 800 } });
    page.on('pageerror', e => errors.push(e.message));
    page.on('websocket', ws =>
      ws.on('framereceived', ({ payload }) => {
        const m = JSON.parse(payload);
        if (m.t === 'e') events.push(...m.e);
      }),
    );
    await page.addInitScript(token => {
      // Exercise real mouse firing without capturing the host pointer.
      Element.prototype.requestPointerLock = () => {};
      localStorage.setItem('qub3_tok', JSON.stringify(token));
      localStorage.setItem(
        'qub3_me',
        JSON.stringify({
          picked: true,
          set: { quality: 'low', preset: 'low', scale: 0.7, aa: false, fpsCap: 60, master: 0, music: 0 },
        }),
      );
    }, tokens[0]);
    await page.goto('http://127.0.0.1:8370/play');
    await page.waitForFunction(() => window.__q3?.P?.alive && __q3.G.sector === 'hub', null, { timeout: 60000 });
    // Black Rim is PvE. Enter the real auto-balanced PvP warfront without changing combat rules.
    await page.evaluate(() => __q3.send({ t: 'wvw', op: 'enter' }));
    await page.waitForFunction(() => __q3.G.sector === 'crucible' && __q3.P.alive);
    peer = new WS('ws://127.0.0.1:8370/ws');
    peer.on('open', () => peer.send(JSON.stringify({ t: 'hello', token: tokens[1] })));
    peer.on('message', d => {
      const m = JSON.parse(d);
      if (m.t === 'welcome') peer.send(JSON.stringify({ t: 'wvw', op: 'enter' }));
      if (m.t === 'match') info = { id: m.you, sp: m.ships.find(s => s.id === m.you).sp };
    });
    await until(() => info, 'peer');
    const send = m => peer.send(JSON.stringify(m));
    send({ t: 'tp', p: [0, 1800, 0], q: [0, 1, 0, 0] });
    timer = setInterval(
      () =>
        send({
          t: 'in',
          sp: info.sp,
          c: [[++seq, 0, 0, 0, 0, 0, 0, false, 64 | (off ? 128 : 0) | (fire ? 1 : 0), 0, 0, 0, 1]],
        }),
      1000 / 60,
    );
    await page.evaluate(() => {
      const q = __q3;
      q.send({ t: 'tp', p: [0, 1800, 120], q: [0, 0, 0, 1] });
      q.P.thr = 0;
      q.G.tool = false;
      q.show(null);
      q.G.released = false;
      q.me.set.cockpit = false;
    });
    await page.waitForFunction(id => __q3.G.byId.get(id)?.engineOff, info.id);
    await page.waitForFunction(id => !__q3.G.byId.get(id)?.prot, info.id);
    // Reconciliation during the protection window may restore the arrival
    // throttle. Stop both pilots before testing a stationary, separated shot.
    await page.evaluate(() => {
      __q3.G.engineOff = true;
    });
    await page.waitForFunction(() => __q3.P.engineOff);
    send({ t: 'tp', p: [0, 1800, 0], q: [0, 1, 0, 0] });
    await page.evaluate(() => __q3.send({ t: 'tp', p: [0, 1800, 120], q: [0, 0, 0, 1] }));
    await page.waitForFunction(
      id => Math.abs(__q3.P.pos.z - 120) < 1 && Math.abs(__q3.G.byId.get(id).pos.z) < 1,
      info.id,
    );
    const before = await page.evaluate(id => {
      const q = __q3;
      q.pickTarget(q.P);
      if (q.P.tgt) throw Error('Engine-off target acquired');
      const s = q.G.byId.get(id);
      return {
        id: q.P.id,
        hp: s.hp + s.sh,
        shooter: { p: q.P.pos.toArray(), q: q.P.q.toArray(), team: q.P.team },
        target: { p: s.pos.toArray(), team: s.team, prot: s.prot },
      };
    }, info.id);
    assert.notEqual(before.shooter.team, before.target.team, 'normal warfront entry assigns opposing teams');
    await page.mouse.move(640, 400);
    await page.mouse.down();
    await page.waitForFunction(() => __q3.BEAMS.has(__q3.P.id * 2));
    await page.screenshot({ path: path.join(out, 'predicted-beam.png') });
    await sleep(350);
    await page.mouse.up();
    fs.writeFileSync(
      path.join(out, 'aim-diagnostic.json'),
      JSON.stringify(
        {
          before,
          events,
          after: await page.evaluate(id => {
            const q = __q3,
              s = q.G.byId.get(id);
            return {
              shooter: q.P.pos.toArray(),
              target: s.pos.toArray(),
              hp: s.hp + s.sh,
              beam: [...q.BEAMS.values()].map(b => ({ len: b.len, hit: b.hit })),
            };
          }, info.id),
        },
        null,
        2,
      ),
    );
    await page.waitForFunction(
      ({ id, hp }) => {
        const s = __q3.G.byId.get(id);
        return s.hp + s.sh < hp;
      },
      { id: info.id, hp: before.hp },
    );
    await page.waitForFunction(() => !__q3.BEAMS.has(__q3.P.id * 2));
    assert.ok(events.some(e => e[0] === 'bz' && e[1] === before.id && e[7] === info.id));
    assert.ok(!events.some(e => e[0] === 'f' && e[1] === before.id));
    off = false;
    fire = true;
    await page.waitForFunction(id => __q3.BEAMS.has(id * 2), info.id);
    await page.screenshot({ path: path.join(out, 'remote-beam.png') });
    fire = false;
    await page.waitForFunction(id => !__q3.BEAMS.has(id * 2), info.id);
    const blocker = await page.evaluate(() => {
      const q = __q3,
        o = new THREE.Vector3(0, 10000, 0),
        d = new THREE.Vector3(0, 0, -1),
        p = o.clone().addScaledVector(d, 20);
      const item = { team: 1 - q.P.team, hp: 100, m: { position: p } };
      const id = -991;
      q.G.tur ||= new Map();
      q.G.tur.set(id, item);
      try {
        return q.beamTrace(q.P, 0, o, d).t;
      } finally {
        q.G.tur.delete(id);
      }
    });
    assert.ok(blocker < 20 && blocker > 0);
    assert.deepEqual(errors, []);
    assert.doesNotMatch(log, /handler error|match step error/);
    const result = {
      passed: true,
      checks: [
        'predicted beam renders',
        'manual beam damages engine-off pilot without locking',
        'laser sends beam events instead of bolts',
        'remote beam renders and expires',
        'prediction stops at turret',
      ],
      errors,
    };
    fs.writeFileSync(path.join(out, 'results.json'), JSON.stringify(result, null, 2));
    console.log(JSON.stringify(result));
  } finally {
    if (timer) clearInterval(timer);
    if (peer) peer.terminate();
    if (browser) await browser.close();
    if (server.exitCode === null) {
      const done = new Promise(r => server.once('exit', r));
      server.kill();
      await done;
    }
    fs.writeFileSync(path.join(out, 'server.log'), log);
  }
})().catch(e => {
  console.error(e);
  process.exitCode = 1;
});
