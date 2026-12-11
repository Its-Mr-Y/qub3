// Fixed local rendering fixtures plus real settings and original cockpit regression.
const fs = require('fs'),
  path = require('path'),
  assert = require('node:assert/strict'),
  { spawn } = require('child_process'),
  { launchBrowser, browserExecutable } = require('./test-support/browser.cjs');
const out = path.resolve(__dirname, '../test-results/docking-review');
fs.mkdirSync(out, { recursive: true });
const token = 'b'.repeat(48),
  db = path.join(out, 'players.json');
fs.writeFileSync(
  db,
  JSON.stringify({
    players: {
      [token]: {
        callsign: 'DockReview',
        named: true,
        picked: true,
        tutDone: true,
        tutOffer: false,
        fitMoved: 1,
        lo: { hull: 'fighter' },
        owned: { hull: ['fighter'] },
        loc: { s: 'hub', p: [0, 100, 850] },
        cargo: { ferrite: 10 },
      },
    },
  }),
);
let browser,
  log = '',
  errors = [],
  checks = [];
const server = spawn(process.execPath, ['server.js'], {
  cwd: __dirname,
  windowsHide: true,
  env: {
    ...process.env,
    HOST: '127.0.0.1',
    PORT: '8354',
    ADMIN_PORT: '8355',
    QUB3_DATA: db,
    QUB3_LEDGER: path.join(out, 'ledger.jsonl'),
    QUB3_ACCOUNTS: 'off',
    STUB_OPEN: '1',
    QUB3_TEST: '0',
    PIRATES: '0',
    RIM_HUNTERS: '0',
  },
});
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
    const page = await browser.newPage({ viewport: { width: 1280, height: 720 } });
    page.on('pageerror', e => errors.push(e.message));
    await page.addInitScript(t => {
      localStorage.setItem('qub3_tok', JSON.stringify(t));
      localStorage.setItem(
        'qub3_me',
        JSON.stringify({ set: { preset: 'high', quality: 'high', fpsCap: 60, music: 0, cockpitContrast: true } }),
      );
    }, token);
    await page.goto('http://127.0.0.1:8354/play');
    await page.waitForFunction(() => window.__q3?.P?.alive);
    await page.keyboard.down('KeyX');
    await page.waitForTimeout(600);
    await page.keyboard.up('KeyX');
    const guidance = await page.evaluate(() => __q3.dockingGuidance());
    assert.equal(guidance.phase, 'approach');
    assert.ok(Math.abs(Math.hypot(guidance.p[0], guidance.p[2]) - 540) < 1e-6);
    checks.push('Loaded returning pilot gets a ring approach');
    await page.evaluate(() => {
      __q3.view = { p: [180, 140, 900], at: [0, 25, 540] };
      __q3.setVisualMode(true);
    });
    await page.waitForTimeout(1800);
    await page.waitForFunction(() => !document.querySelector('#center').textContent, null, { timeout: 15000 });
    await page.screenshot({ path: path.join(out, 'approach.png') });
    await page.keyboard.press('Escape');
    await page.locator('#opensettings').click();
    await page.locator('[data-tab="video"]').click();
    await page.locator('[data-set="cockpit"]').check();
    await page.locator('[data-set="cockpitContrast"]').uncheck();
    await page.locator('#setclose').click();
    await page.locator('#haven').click();
    await page.evaluate(() => delete __q3.view);
    await page.waitForFunction(
      () => __q3.cockpitScreens[0].canvas.getContext('2d').getImageData(80, 80, 1, 1).data[3] < 220,
    );
    await page.evaluate(() => {
      __q3.scene.background = new THREE.Color('#ffffff');
      __q3.scene.getObjectByName('Rotating starbox').visible = false;
    });
    await page.waitForTimeout(500);
    await page.screenshot({ path: path.join(out, 'cockpit-light-panels.png') });
    const originalAlpha = await page.evaluate(() =>
      __q3.cockpitScreens.map(s => s.canvas.getContext('2d').getImageData(80, 80, 1, 1).data[3]),
    );
    await page.evaluate(() => {
      __q3.me.set.cockpitContrast = true;
      __q3.cockpitInstruments();
    });
    await page.waitForTimeout(500);
    const strongAlpha = await page.evaluate(() =>
      __q3.cockpitScreens.map(s => s.canvas.getContext('2d').getImageData(80, 80, 1, 1).data[3]),
    );
    assert.ok(strongAlpha.every((a, i) => a > originalAlpha[i] && a < 255));
    await page.screenshot({ path: path.join(out, 'cockpit-high-contrast.png') });
    checks.push('High-contrast panels remain translucent and resist a white-background glare fixture');
    const stages = await page.evaluate(() => {
      const q = __q3,
        p = q.P,
        old = {
          orientation: p.q.clone(),
          pos: p.pos.clone(),
          vel: p.vel.clone(),
          gear: q.G.gearDown,
          off: q.G.engineOff,
        };
      p.q.identity();
      const cases = [];
      for (const c of [
        { y: 100, z: 850, v: 0, gear: false, off: false, expected: 'approach' },
        { y: 55, z: 540, v: 0, gear: true, off: false, expected: 'descend' },
        { y: 20, z: 540, v: 40, gear: true, off: false, expected: 'brake' },
        { y: 20, z: 540, v: 0, gear: true, off: false, expected: 'settling' },
        { y: 20, z: 540, v: 40, gear: true, off: true, expected: 'brake' },
      ]) {
        p.pos.set(0, c.y, c.z);
        p.vel.set(0, 0, c.v);
        q.G.gearDown = c.gear;
        q.G.engineOff = c.off;
        const d = q.dockingGuidance();
        cases.push({ expected: c.expected, actual: d.phase, hint: d.hint });
      }
      p.q.copy(old.orientation);
      p.pos.copy(old.pos);
      p.vel.copy(old.vel);
      q.G.gearDown = old.gear;
      q.G.engineOff = old.off;
      return cases;
    });
    assert.ok(stages.every(s => s.actual === s.expected));
    checks.push('Approach, descent, excessive speed and powered landing instructions agree with flight state');
    const overflow = await page.evaluate(() => {
      const q = __q3,
        issues = [],
        restore = [];
      for (const s of q.cockpitScreens) {
        const c = s.canvas.getContext('2d'),
          fill = c.fillText;
        restore.push(() => (c.fillText = fill));
        c.fillText = function (t, x, y, ...a) {
          if (x + this.measureText(t).width > s.canvas.width + 2 || y > s.canvas.height + 2)
            issues.push({ panel: s.id, text: t });
          return fill.call(this, t, x, y, ...a);
        };
      }
      q.cockpitInstruments();
      restore.forEach(f => f());
      return issues;
    });
    assert.deepEqual(overflow, []);
    checks.push('Docking instructions fit cockpit canvases at handheld-sized viewport');
    assert.deepEqual(errors, []);
    assert.doesNotMatch(log, /handler error|match step error/);
  } catch (e) {
    console.error(e);
    process.exitCode = 1;
  } finally {
    if (browser) await browser.close();
    if (server.exitCode === null) {
      const end = new Promise(r => server.once('exit', r));
      server.kill();
      await end;
    }
    fs.writeFileSync(
      path.join(out, 'results.json'),
      JSON.stringify({ passed: !process.exitCode, checks, errors }, null, 2),
    );
    fs.writeFileSync(path.join(out, 'server.log'), log);
    console.log(JSON.stringify({ checks, errors }));
  }
})();
