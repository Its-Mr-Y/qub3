// Real keyboard/mouse flight, read-only steering telemetry, no test commands or inventory fixtures.
const fs = require('fs'),
  path = require('path'),
  assert = require('node:assert/strict'),
  { spawn } = require('child_process');
const { launchBrowser, browserExecutable, fixtureGraphics } = require('./test-support/browser.cjs');
const software = process.env.QUB3_SOFTWARE_WEBGL === '1';
const out = path.resolve(__dirname, '../test-results/hub-first-flight');
fs.mkdirSync(out, { recursive: true });
const server = spawn(process.execPath, ['server.js'], {
  cwd: __dirname,
  windowsHide: true,
  env: {
    ...process.env,
    HOST: '127.0.0.1',
    PORT: '8196',
    ADMIN_PORT: '8197',
    QUB3_DATA: path.join(out, 'players.json'),
    QUB3_LEDGER: path.join(out, 'ledger.jsonl'),
    QUB3_TEST: '0',
    QUB3_ACCOUNTS: 'off',
    STUB_OPEN: '1',
  },
});
let log = '',
  browser;
const errors = [],
  checks = [],
  samples = [];
server.stdout.on('data', d => (log += d));
server.stderr.on('data', d => (log += d));
const sleep = ms => new Promise(r => setTimeout(r, ms));
(async () => {
  try {
    for (let i = 0; i < 100 && !log.includes('QUB3 server on'); i++) await sleep(100);
    assert.match(log, /QUB3 server on/);
    browser = await launchBrowser({
      headless: true,
      executablePath: browserExecutable,
      args: ['--enable-webgl', '--ignore-gpu-blocklist'],
    });
    const context = await browser.newContext({
      viewport: { width: 1600, height: 1000 },
      deviceScaleFactor: software ? 0.5 : 1,
    });
    await context.addInitScript(
      graphics => {
        // Exercise unlocked steering only; never capture the host pointer.
        Element.prototype.requestPointerLock = () => Promise.reject(new Error('Pointer lock disabled in fixture'));
        localStorage.setItem('qub3_me', JSON.stringify({ set: graphics }));
      },
      fixtureGraphics({ quality: 'low', fpsCap: 60, music: 0, visuals: !software }),
    );
    const page = await context.newPage();
    page.on('pageerror', e => errors.push(e.message));
    let mode, initial;
    page.on('websocket', ws =>
      ws.on('framereceived', ({ payload }) => {
        const m = JSON.parse(payload);
        if (m.t === 'match') {
          mode = m.mode;
          if (!initial) initial = m.ships.find(s => s.id === m.you);
        }
        if (m.t === 'm') samples.push({ sector: mode, ack: m.ack, be: m.be, thr: m.thr, p: m.p, v: m.v });
      }),
    );
    await page.goto('http://127.0.0.1:8196/play');
    await page.locator('#pnin').fill('StillStart');
    await page.locator('#pnform button').click();
    await page.locator('#hud.on').waitFor();
    await page.waitForTimeout(500);
    const start = await page.evaluate(() => __q3.P.pos.toArray());
    await page.waitForTimeout(4500);
    assert.equal(initial.thr, 0);
    assert.deepEqual(initial.v, [0, 0, 0]);
    const idle = await page.evaluate(() => ({
      p: __q3.P.pos.toArray(),
      v: __q3.P.vel.length(),
      thr: __q3.P.thr,
      route: __q3.havenGuidance(),
    }));
    assert.ok(Math.hypot(...idle.p.map((v, i) => v - start[i])) < 0.1);
    assert.equal(idle.thr, 0);
    assert.ok(idle.v < 0.01);
    // sectorSpot('hub', 'menu') now starts beyond z=-900, so havenGuidance
    // correctly skips the obsolete near-station legs and targets the gate.
    assert.ok(initial.p[2] < -900, 'Fresh pilot spawns on the outer gate approach');
    assert.equal(idle.route.step, 3);
    assert.deepEqual(
      await page.evaluate(() => __q3.havenGuidance().p.toArray()),
      await page.evaluate(() => QUB3.SECTORS.hub.gates.find(g => g.to === 'haven').p),
    );
    assert.match(await page.locator('#journeyhud').innerText(), /green Haven route/);
    assert.equal(await page.locator('#vbo').innerText(), '∞');
    checks.push('Fresh pilot remains stationary for five seconds on server and client with quest and route visible');
    await page.screenshot({ path: path.join(out, 'stationary-route.png') });
    // Sample each actual cockpit shadow update while this pilot flies the full Hub-to-Haven route.
    await page.evaluate(() => {
      const totals = (window.__routeShadows = { hub: { updates: 0, missing: 0 }, haven: { updates: 0, missing: 0 } });
      let last = -1;
      function record() {
        const q = __q3,
          sector = totals[q.G.sector];
        if (sector && q.COCK.visible && q.P?.alive && q.P.vel.length() > 5 && q.VIS_SHADOW.updates !== last) {
          last = q.VIS_SHADOW.updates;
          const hull = q.P.mesh.userData.visualShip.body;
          const casting = q.VIS_SHADOW.casters.some(
            mesh =>
              mesh.geometry === hull &&
              mesh.castShadow &&
              mesh.layers.test(q.sun.shadow.camera.layers) &&
              !mesh.layers.test(q.cam.layers),
          );
          sector.updates++;
          if (q.VIS_SHADOW.sector !== q.G.sector || !q.sun.castShadow || !casting) sector.missing++;
        }
        requestAnimationFrame(record);
      }
      requestAnimationFrame(record);
    });
    await page.keyboard.press('KeyV');
    await page.waitForTimeout(250);
    assert.equal(await page.evaluate(() => __q3.cockpitReadouts().route.step), 3);
    assert.equal(await page.evaluate(() => __q3.cockpitReadouts().hubBoost), true);
    await page.screenshot({ path: path.join(out, 'cockpit-route.png') });
    let mx = 800,
      my = 500;
    await page.keyboard.down('KeyX');
    await page.mouse.move(mx, my);
    await page.keyboard.up('KeyX');
    await page.keyboard.down('ShiftLeft');
    const began = Date.now(),
      visited = new Set();
    const routeDeadline = began + (software ? 180000 : 100000);
    while (Date.now() < routeDeadline) {
      const s = await page.evaluate(() => {
        const q = __q3,
          p = q.P,
          r = q.havenGuidance();
        if (!r) return { sector: q.G.sector };
        const v = r.p.clone().sub(p.pos).applyQuaternion(p.q.clone().invert());
        return {
          sector: q.G.sector,
          step: r.step,
          distance: r.distance,
          thr: p.thr,
          x: Math.atan2(v.x, -v.z),
          y: Math.atan2(v.y, Math.hypot(v.x, v.z)),
          cur: { ...q.G.cur },
          hp: p.hp,
        };
      });
      if (s.sector !== 'hub') break;
      visited.add(s.step);
      const nx = Math.max(-0.85, Math.min(0.85, s.x * 1.1)),
        ny = Math.max(-0.85, Math.min(0.85, -s.y * 1.1));
      await page.mouse.move((mx += nx * 300 - s.cur.x), (my += ny * 300 - s.cur.y));
      const desired = Math.hypot(s.x, s.y) > 0.3 ? 0 : 1,
        diff = Math.round((desired - s.thr) * 10);
      if (diff) await page.mouse.wheel(0, -Math.sign(diff) * 100);
      await page.waitForTimeout(100);
    }
    await page.keyboard.up('ShiftLeft');
    await page.keyboard.down('KeyX');
    await page.waitForFunction(() => __q3.G.sector === 'haven', null, { timeout: 3000 });
    assert.deepEqual([...visited].sort(), [3]);
    assert.equal(await page.evaluate(() => __q3.havenGuidance()), null);
    assert.equal(await page.evaluate(() => __q3.cockpitReadouts().hubBoost), false);
    assert.ok(samples.filter(s => s.sector === 'hub').every(s => s.be === 1));
    assert.equal(await page.evaluate(() => __q3.P.hp), 700);
    checks.push(
      'Current fresh-spawn gate approach flown with real controls; no damage; Hub boost never depleted; guide and unlimited indicator clear in Haven',
    );
    await page.waitForTimeout(250);
    await page.screenshot({ path: path.join(out, 'haven-arrival.png') });
    // After the gate, normal consumption is visible in authoritative snapshots again.
    await page.waitForFunction(() => __q3.P.alive && !__q3.G.released && __q3.G.cd <= 0);
    const startBoost = await page.evaluate(() => __q3.N.seq);
    await page.keyboard.up('KeyX');
    await page.keyboard.down('KeyW');
    await page.keyboard.down('ShiftLeft');
    // The original 1.8 seconds at 60 Hz is 108 flight inputs. A slow renderer
    // can take longer to send them; use the server's acknowledgement as the clock.
    function boostDrained() {
      return samples.some(s => s.sector === 'haven' && s.ack > startBoost && s.be < 0.8);
    }
    const boostDeadline = Date.now() + 30000;
    while (!boostDrained() && Date.now() < boostDeadline) {
      const last = samples.at(-1);
      if (last?.sector === 'haven' && last.ack >= startBoost + 108) break;
      await sleep(50);
    }
    await page.keyboard.up('KeyW');
    await page.keyboard.up('ShiftLeft');
    await page.keyboard.down('KeyX');
    assert.ok(
      boostDrained(),
      'Haven boost should drain below 80%: ' + JSON.stringify({ startBoost, last: samples.at(-1) }),
    );
    checks.push('Boost energy drains normally outside the Hub');
    const shadows = await page.evaluate(() => __routeShadows);
    for (const sector of ['hub', 'haven']) {
      assert.ok(shadows[sector].updates >= 3, sector + ' cockpit shadow samples');
      assert.equal(shadows[sector].missing, 0, sector + ' cockpit shadows across gate');
    }
    checks.push({ flightShadowsAcrossGate: shadows });
    assert.deepEqual(errors, []);
    assert.doesNotMatch(log, /handler error|match step error/);
    console.log(JSON.stringify({ checks, flightSeconds: (Date.now() - began) / 1000 }, null, 2));
  } catch (e) {
    console.error(e);
    process.exitCode = 1;
  } finally {
    if (browser) await browser.close();
    if (server.exitCode === null) {
      const ended = new Promise(r => server.once('exit', r));
      server.kill();
      await ended;
    }
    fs.writeFileSync(
      path.join(out, 'result.json'),
      JSON.stringify({ passed: !process.exitCode, checks, errors }, null, 2),
    );
    fs.writeFileSync(path.join(out, 'server.log'), log);
  }
})();
