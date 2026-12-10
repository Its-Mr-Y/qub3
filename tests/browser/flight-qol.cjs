// Real client/server input and reconciliation; fixture pilots only, no test commands.
const fs = require('node:fs'),
  path = require('node:path'),
  assert = require('node:assert/strict'),
  { spawn } = require('node:child_process');
const { launchBrowser, browserExecutable } = require('./test-support/browser.cjs');
const software = process.env.QUB3_SOFTWARE_WEBGL === '1';
const out = path.resolve(__dirname, '../test-results/flight-qol');
fs.mkdirSync(out, { recursive: true });
const tokens = ['c'.repeat(48), 'e'.repeat(48)],
  players = {};
tokens.forEach(
  (token, i) =>
    (players[token] = {
      callsign: 'FlightQoL' + i,
      named: true,
      picked: true,
      tutDone: true,
      tutOffer: false,
      lo: { hull: 'fighter' },
      owned: { hull: ['fighter'] },
      fitMoved: 1,
      loc: { s: i ? 'haven' : 'hub', p: i ? [0, 1800, 0] : [0, 1400, 1000] },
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
    PORT: '8366',
    ADMIN_PORT: '8367',
    QUB3_DATA: db,
    QUB3_LEDGER: path.join(out, 'ledger.jsonl'),
    QUB3_TEST: '0',
    QUB3_ACCOUNTS: 'off',
    STUB_OPEN: '1',
    PIRATES: '0',
    RIM_HUNTERS: '0',
  },
});
let browser,
  log = '';
const checks = [],
  errors = [],
  sent = [],
  states = [];
server.stdout.on('data', d => (log += d));
server.stderr.on('data', d => (log += d));
(async () => {
  try {
    for (let i = 0; i < 100 && !log.includes('QUB3 server on'); i++) await new Promise(r => setTimeout(r, 100));
    assert.match(log, /QUB3 server on/);
    browser = await launchBrowser({
      headless: true,
      executablePath: browserExecutable,
      args: ['--enable-webgl', '--ignore-gpu-blocklist'],
    });
    const page = await browser.newPage({ viewport: { width: 1280, height: 720 } });
    page.on('pageerror', e => errors.push(e.message));
    page.on('console', m => {
      if (m.type() === 'error') errors.push(m.text());
    });
    page.on('websocket', ws => {
      ws.on('framesent', ({ payload }) => sent.push(JSON.parse(payload)));
      ws.on('framereceived', ({ payload }) => {
        const m = JSON.parse(payload);
        if (m.t === 'm') states.push({ time: Date.now(), v: m.v, be: m.be, bcd: m.bcd });
      });
    });
    await page.route('**/favicon.ico', r => r.fulfill({ status: 204, body: '' }));
    await page.route('**/download/QUB3-win-x64.zip', r => r.fulfill({ status: 200, body: '' }));
    await page.addInitScript(
      ({ token, software }) => {
        if (!localStorage.getItem('qub3_tok')) {
          localStorage.setItem('qub3_tok', JSON.stringify(token));
          localStorage.setItem(
            'qub3_me',
            JSON.stringify({
              set: {
                quality: 'high',
                fpsCap: 60,
                music: 0,
                master: 0,
                cockpit: true,
                // Keep enhanced graphics and high-quality shadows, including their assertions below.
                ...(software && { preset: 'custom', scale: 0.5, aa: false }),
              },
            }),
          );
        }
        window.testPad = {
          id: 'Standard QoL controller',
          mapping: 'standard',
          connected: false,
          axes: [0, 0, 0, 0],
          buttons: Array.from({ length: 17 }, () => ({ pressed: false, value: 0 })),
        };
        Object.defineProperty(navigator, 'getGamepads', { value: () => (testPad.connected ? [testPad] : []) });
      },
      { token: tokens[0], software },
    );
    await page.goto('http://127.0.0.1:8366/play');
    await page.waitForFunction(() => window.__q3?.P?.alive && __q3.G.sector === 'hub', null, { timeout: 60000 });
    const deck = async () => {
      if (!(await page.locator('#menu').evaluate(e => e.classList.contains('on')))) await page.keyboard.press('Escape');
      await page.locator('#menu.on').waitFor();
    };
    await deck();
    assert.equal(await page.locator('#freecam').isEnabled(), true);
    await page.screenshot({ path: path.join(out, 'flight-deck.png') });
    await page.locator('#freecam').click();
    await page.waitForFunction(() => __q3.G.freecam);
    await page.waitForFunction(() => __q3.P.vel.length() < 0.001);
    const before = await page.evaluate(() => ({
      ship: __q3.P.pos.toArray(),
      cam: __q3.cam.position.toArray(),
      engine: __q3.G.engineOff,
      gear: __q3.G.gearDown,
      cd: __q3.P.cd.slice(),
    }));
    const start = sent.length;
    await page.keyboard.down('KeyW');
    await page.keyboard.down('Space');
    await page.waitForFunction(cam => __q3.cam.position.distanceTo(new THREE.Vector3(...cam)) > 20, before.cam, {
      timeout: 5000,
    });
    await page.keyboard.up('Space');
    await page.keyboard.up('KeyW');
    await page.keyboard.press('KeyC');
    await page.keyboard.press('KeyN');
    await page.keyboard.press('KeyX');
    await page.mouse.move(750, 300);
    await page.mouse.down();
    await page.mouse.move(900, 360, { steps: 10 });
    await page.mouse.up();
    const moved = await page.evaluate(() => ({
      ship: __q3.P.pos.toArray(),
      cam: __q3.cam.position.toArray(),
      engine: __q3.G.engineOff,
      gear: __q3.G.gearDown,
      cd: __q3.P.cd.slice(),
      hullVisible: __q3.P.mesh.visible,
      cockpit: __q3.COCK.visible,
      look: __q3.FREECAM.angles.toArray(),
    }));
    assert.ok(Math.hypot(...moved.cam.map((x, i) => x - before.cam[i])) > 20);
    assert.ok(Math.hypot(...moved.ship.map((x, i) => x - before.ship[i])) < 0.1);
    assert.equal(moved.engine, before.engine);
    assert.equal(moved.gear, before.gear);
    assert.deepEqual(moved.cd, before.cd);
    assert.ok(moved.hullVisible && !moved.cockpit);
    const cmds = sent
      .slice(start)
      .filter(m => m.t === 'in')
      .flatMap(m => m.c);
    assert.ok(cmds.length > 10 && cmds.every(c => c[6] === 0 && !c[7] && c[8] & 64 && !(c[8] & 63)));
    assert.ok(sent.slice(start).every(m => !['hack', 'sector', 'lo'].includes(m.t)));
    checks.push(
      'Freecam moves independently, exposes the ship outside cockpit view, and sends only braking inputs without firing or abilities',
    );
    await page.keyboard.press('F8');
    await page.waitForFunction(() => __q3.VIS.active && __q3.VIS_SHADOW.center.distanceTo(__q3.cam.position) < 1);
    await page.screenshot({ path: path.join(out, 'freecam.png') });
    await page.keyboard.press('Escape');
    await page.waitForFunction(() => !__q3.G.freecam && document.querySelector('#menu.on'));
    assert.equal(await page.locator('#freecam-panel').isHidden(), true);
    await page.locator('#freecam').click();
    await page.evaluate(() => {
      testPad.connected = true;
      testPad.axes = [0.8, -0.8, 0.7, 0];
    });
    await page.waitForFunction(() => document.querySelector('#freecam-controls').textContent.includes('Right stick'));
    assert.equal(await page.evaluate(() => !!__q3.G.freecam), true);
    assert.match(await page.locator('#freecam-controls').textContent(), /Right stick/);
    await page.evaluate(() => {
      testPad.axes = [0, 0, 0, 0];
      testPad.buttons[9] = { pressed: true, value: 1 };
    });
    await page.waitForFunction(() => !__q3.G.freecam);
    await page.evaluate(() => {
      testPad.buttons[9] = { pressed: false, value: 0 };
      testPad.connected = false;
    });
    checks.push('Keyboard Escape and controller Menu exit to the flight deck; controller axes operate the camera');
    await page.locator('#freecam').click();
    await page.locator('#freecam-exit').click();
    await page.waitForFunction(() => !__q3.G.freecam);
    await page.setViewportSize({ width: 390, height: 844 });
    await page.screenshot({ path: path.join(out, 'flight-deck-390.png') });
    await page.locator('#freecam').click();
    await page.screenshot({ path: path.join(out, 'freecam-390.png') });
    const fit = await page
      .locator('#freecam-panel')
      .evaluate(e => ({ width: e.clientWidth, scroll: e.scrollWidth, rect: e.getBoundingClientRect().toJSON() }));
    assert.ok(fit.scroll <= fit.width && fit.rect.right <= 390 && fit.rect.left >= 0);
    await page.evaluate(() => dispatchEvent(new Event('blur')));
    await page.waitForFunction(() => !__q3.G.freecam);
    checks.push('Exit button, focus loss and compact layout work');
    await page.setViewportSize({ width: 1280, height: 720 });
    await page.keyboard.press('Escape');
    await page.keyboard.down('KeyW');
    await page.waitForFunction(() => __q3.P.vel.length() > 60);
    await page.keyboard.up('KeyW');
    await page.waitForFunction(() => __q3.P.vel.length() > 60);
    const speed = await page.evaluate(() => __q3.P.vel.length());
    const brakeAt = states.length;
    await page.keyboard.down('KeyY');
    await page.waitForTimeout(200);
    const slowing = await page.evaluate(() => __q3.P.vel.length());
    assert.ok(slowing > speed * 0.5 && slowing < speed);
    await page.waitForFunction(() => __q3.P.vel.length() === 0, null, { timeout: 4000 });
    // Prediction may stop before the next authoritative snapshot arrives. Keep
    // braking until the server confirms rest, including on software-rendered CI.
    for (let i = 0; i < 80 && !states.slice(brakeAt).some(s => Math.hypot(...s.v) === 0); i++)
      await page.waitForTimeout(50);
    await page.keyboard.up('KeyY');
    await page.waitForTimeout(100);
    const brakeStates = states.slice(brakeAt);
    assert.ok(brakeStates.some(s => Math.hypot(...s.v) > 20 && Math.hypot(...s.v) < speed - 2));
    assert.ok(brakeStates.some(s => Math.hypot(...s.v) === 0));
    checks.push({ braking: { initialSpeed: speed, speedAfter200ms: slowing, authoritativeRest: true } });
    // Reload with a separate Haven pilot to exercise finite boost on the real server.
    await page.evaluate(token => localStorage.setItem('qub3_tok', JSON.stringify(token)), tokens[1]);
    await page.reload();
    await page.waitForFunction(() => window.__q3?.P?.alive && __q3.G.sector === 'haven');
    await page.keyboard.down('KeyW');
    await page.waitForFunction(() => __q3.P.vel.length() > 60);
    await page.keyboard.up('KeyW');
    const boostAt = states.length;
    await page.keyboard.down('ShiftLeft');
    await page.waitForFunction(() => __q3.P.boostCooldown > 0, null, { timeout: software ? 35000 : 7000 });
    await page.screenshot({ path: path.join(out, 'boost-recovery.png') });
    const samples = await page.evaluate(async () => {
      const samples = [];
      for (let i = 0; i < 100; i++) {
        const q = __q3;
        samples.push({
          time: performance.now(),
          cd: q.P.boostCooldown,
          energy: q.P.boostE,
          boost: q.P.boosting,
          error: q.N.err.max,
        });
        await new Promise(r => setTimeout(r, 25));
      }
      return samples;
    });
    // Wait for authoritative samples, not a screenshot/render-dependent wall-clock budget.
    for (let i = 0; i < 100 && states.slice(boostAt).filter(s => s.bcd > 0).length <= 20; i++)
      await page.waitForTimeout(100);
    await page.keyboard.up('ShiftLeft');
    const recovering = samples.filter(s => s.cd > 0.05 && s.cd < 0.75);
    assert.ok(recovering.length > 30 && recovering.every(s => !s.boost));
    assert.ok(samples.some(s => s.cd === 0 && s.boost));
    const serverCooldown = states.slice(boostAt).filter(s => s.bcd > 0);
    assert.ok(serverCooldown.length > 20 && serverCooldown.every(s => s.bcd <= 0.8));
    assert.ok(serverCooldown.some(s => s.be > 0.05));
    checks.push({
      boostRecovery: {
        samples: samples.length,
        recovering: recovering.length,
        serverSamples: serverCooldown.length,
        maxPredictionError: Math.max(...samples.map(s => s.error)),
      },
    });
    await deck();
    await page.locator('#freecam').click();
    await page.evaluate(() => {
      __q3.N.noRetry = true;
      __q3.N.ws.close();
    });
    await page.waitForFunction(() => !__q3.G.freecam && !__q3.N.ok);
    checks.push('Disconnect cleans up the detached camera');
    assert.deepEqual(errors, []);
    assert.doesNotMatch(log, /handler error|match step error/);
    console.log(JSON.stringify({ passed: true, checks }, null, 2));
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
      path.join(out, 'results.json'),
      JSON.stringify({ passed: !process.exitCode, checks, errors }, null, 2),
    );
    fs.writeFileSync(path.join(out, 'server.log'), log);
  }
})();
