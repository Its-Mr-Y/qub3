// Run via test-support/run.cjs --suite=greenhouse-browser (isolated WebGL fixture).
'use strict';
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const net = require('node:net');
const { once } = require('node:events');
const { spawn } = require('node:child_process');
const { launchBrowser, fixtureGraphics } = require('./test-support/browser.cjs');
const { isolatedEnvironment } = require('./test-support/environment.cjs');
const T = require('three');
const S = require('./shared.js')(T);
async function getPort() {
  const p = net.createServer();
  p.listen(0, '127.0.0.1');
  await once(p, 'listening');
  const n = p.address().port;
  await new Promise(r => p.close(r));
  return String(n);
}
async function run() {
  const dir = path.join(__dirname, 'test-results', 'orbit-browser');
  const env = {
    ...isolatedEnvironment(process.env, dir),
    QUB3_ACCOUNTS: 'off',
    STUB_OPEN: '1',
    QUB3_DL: path.join(dir, 'downloads'),
    PORT: await getPort(),
    STEAM_KEY: '',
    REQUIRE_STEAM: '',
    PIRATES: '0',
    RIM_HUNTERS: '0',
  };
  do {
    env.ADMIN_PORT = await getPort();
  } while (env.PORT === env.ADMIN_PORT);
  for (const out of [path.dirname(env.QUB3_DATA), env.QUB3_DL]) fs.mkdirSync(out, { recursive: true });
  const token = 'b'.repeat(48);
  fs.writeFileSync(
    env.QUB3_DATA,
    JSON.stringify({
      players: {
        [token]: {
          callsign: 'BrowserOrbit',
          named: true,
          picked: true,
          tutDone: true,
          owned: { hull: ['fighter'] },
          lo: { hull: 'fighter', wep: 'laser', wep2: 'laser', shd: 'refractor' },
        },
      },
    }),
  );
  for (const name of ['native', 'mac'])
    fs.writeFileSync(path.join(env.QUB3_DL, name + '-latest.yml'), 'version: v33.4\ncommit: bbbbbbbbbb\n');
  const epoch = Date.now() - 450000;
  fs.writeFileSync(path.join(path.dirname(env.QUB3_DATA), 'greenhouse-orbit-v1.epoch'), `${epoch}\n`);
  const server = spawn(process.execPath, ['server.js'], { cwd: __dirname, env, windowsHide: true });
  let log = '',
    browser;
  server.stdout.on('data', b => (log += b));
  server.stderr.on('data', b => (log += b));
  try {
    const deadline = Date.now() + 15000;
    while (!log.includes('QUB3 server on') && Date.now() < deadline) await new Promise(r => setTimeout(r, 50));
    assert.match(log, /QUB3 server on/);
    browser = await launchBrowser({ headless: true });
    const page = await browser.newPage({ viewport: { width: 1060, height: 800 } });
    const errors = [],
      hellos = [],
      matchFrames = [];
    page.on('pageerror', e => errors.push(e.message));
    page.on('websocket', ws => {
      ws.on('framesent', ({ payload }) => {
        const m = JSON.parse(payload);
        if (m.t === 'hello') hellos.push(m);
      });
      ws.on('framereceived', ({ payload }) => {
        const m = JSON.parse(payload);
        if (m.t === 'match') matchFrames.push(m);
      });
    });
    await page.addInitScript(
      ({ token, set }) => {
        localStorage.setItem('qub3_tok', JSON.stringify(token));
        localStorage.setItem('qub3_me', JSON.stringify({ set }));
        // A flight test does not need native pointer lock, even in a headless browser.
        HTMLElement.prototype.requestPointerLock = () => Promise.resolve();
        const real = CanvasRenderingContext2D.prototype.fillText;
        window.orbitLabels = { nav: '', radar: 0 };
        CanvasRenderingContext2D.prototype.fillText = function (label, ...opts) {
          if (typeof label === 'string' && label.includes('Gate to Greenhouse')) window.orbitLabels.nav = label;
          if (label === 'G') window.orbitLabels.radar++;
          return real.call(this, label, ...opts);
        };
      },
      { token, set: fixtureGraphics({ preset: 'low', quality: 'low', scale: 0.5, aa: false, fpsCap: 30 }) },
    );
    await page.goto(`http://127.0.0.1:${env.PORT}/play`);
    const ready = () =>
      page.waitForFunction(() => window.__q3?.gardenGateMesh && window.__q3.G.state === 'match', null, {
        timeout: 60000,
      });
    await ready();
    await page.waitForFunction(() => window.orbitLabels.radar > 0 && window.orbitLabels.nav.includes('Greenhouse'));
    async function sample() {
      const report = await page.evaluate(() => {
        const q = window.__q3,
          root = q.gardenGateMesh;
        const marker = q.gateMarker({ to: 'greenhouse' }, new THREE.Vector3());
        return {
          p: root.position.toArray(),
          marker: marker.toArray(),
          time: Date.now(),
          yaw: root.rotation.y,
          geometry: root.children.map(mesh => mesh.geometry?.uuid),
          labels: window.orbitLabels,
        };
      });
      const expected = new T.Vector3();
      const yaw = S.greenhouseOrbit(epoch, report.time, expected);
      assert.ok(expected.distanceTo(new T.Vector3(...report.p)) < 12, JSON.stringify({ expected, report }));
      assert.ok(Math.abs(yaw - report.yaw) < 0.007);
      assert.deepEqual(report.p, report.marker);
      return report;
    }
    const a = await sample();
    await page.waitForTimeout(1100);
    const b = await sample();
    assert.deepEqual(a.geometry, b.geometry, 'moving assembly keeps original mesh instances');
    assert.notDeepEqual(a.p, b.p);
    await page.evaluate(() => window.__q3.N.ws.close());
    await page.waitForFunction(() => window.__q3?.N.ok === false);
    await ready();
    const c = await sample();
    assert.equal(matchFrames.length, 2);
    assert.deepEqual(
      hellos.map(h => h.capabilities),
      [['greenhouse-orbit'], ['greenhouse-orbit']],
    );
    assert.deepEqual(
      matchFrames.map(m => m.gateOrbit.epoch),
      [epoch, epoch],
    );
    assert.deepEqual(errors, []);
    assert.doesNotMatch(log, /handler error|match step error/);
    console.log(
      'Headless browser PASS: in-flight label + radar, mesh/marker equality, motion without rebuild, reconnect at same epoch.',
    );
    console.log(JSON.stringify({ before: a.p, after: b.p, reconnect: c.p, label: c.labels.nav, stamp: epoch }));
  } finally {
    if (browser) await browser.close();
    if (server.exitCode === null) {
      const closed = once(server, 'exit');
      server.kill();
      await closed;
    }
    fs.writeFileSync(path.join(dir, 'server.log'), log);
  }
}
run().catch(error => {
  console.error(error);
  process.exitCode = 1;
});
