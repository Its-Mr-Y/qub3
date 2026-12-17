// Local cockpit rendering and input regression; no real player saves.
const fs = require('node:fs'),
  path = require('node:path'),
  assert = require('node:assert/strict'),
  { spawn } = require('node:child_process');
const { launchBrowser, browserExecutable, fixtureGraphics } = require('./test-support/browser.cjs');
const out = path.resolve(__dirname, '../test-results/cockpit');
fs.mkdirSync(out, { recursive: true });
// This second pilot is a rendering fixture only, separate from the earned playthrough.
const visualToken = 'c'.repeat(48);
fs.writeFileSync(
  path.join(out, 'players.json'),
  JSON.stringify({
    players: {
      [visualToken]: {
        callsign: 'GasVisual',
        named: true,
        picked: true,
        fitMoved: 1,
        fit: { tool: 'rig1' },
        loc: { s: 'haven', p: [240, 282, -1225] },
      },
    },
  }),
);
const server = spawn(process.execPath, ['server.js'], {
  cwd: __dirname,
  windowsHide: true,
  env: {
    ...process.env,
    HOST: '127.0.0.1',
    PORT: '8192',
    ADMIN_PORT: '8193',
    QUB3_DATA: path.join(out, 'players.json'),
    QUB3_LEDGER: path.join(out, 'ledger.jsonl'),
    QUB3_ACCOUNTS: 'off',
    STUB_OPEN: '1',
    QUB3_TEST: '0',
  },
});
let browser,
  log = '';
const errors = [],
  checks = [];
const software = process.env.QUB3_SOFTWARE_WEBGL === '1';
const contextOptions = { viewport: { width: 1600, height: 1000 }, deviceScaleFactor: software ? 0.5 : 1 };
function passed(check) {
  checks.push(check);
  console.log('PASS ' + check);
}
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
    const context = await browser.newContext(contextOptions);
    await context.addInitScript(
      graphics => localStorage.setItem('qub3_me', JSON.stringify({ set: graphics })),
      fixtureGraphics({ quality: 'high', fpsCap: 60, music: 0 }),
    );
    const page = await context.newPage();
    page.on('pageerror', e => errors.push(e.message));
    await page.goto('http://127.0.0.1:8192/play');
    await page.locator('#pnin').fill('HoloReview');
    await page.locator('#pnform button').click();
    await page.waitForFunction(() => window.__q3?.P?.alive);
    await page.keyboard.down('KeyX');
    await page.waitForTimeout(200);
    await page.keyboard.press('KeyV');
    await page.locator('#hud.cockpit').waitFor();
    await page.waitForTimeout(500);
    let data = await page.evaluate(() => ({
      d: __q3.cockpitReadouts(),
      screens: __q3.cockpitScreens.map(s => ({
        id: s.id,
        transparent: s.mesh.material.transparent,
        alpha: s.canvas.getContext('2d').getImageData(80, 80, 1, 1).data[3],
      })),
    }));
    assert.equal(data.screens.length, 5);
    assert.ok(data.screens.every(s => s.transparent && s.alpha > 0 && s.alpha < 255));
    assert.equal(data.d.quest.title, 'Your first outing: 10 Ferrite');
    for (const selector of ['#journeyhud', '.abil', '.cargo', '#enginebutton'])
      assert.equal(
        await page.locator('#hud ' + selector).isVisible(),
        false,
        selector + ' is replaced by cockpit projection',
      );
    passed('Five transparent projections; quest, abilities, cargo and engine DOM duplicates hidden');
    await page.waitForFunction(() => !document.querySelector('#center').textContent, null, { timeout: 15000 });
    await page.screenshot({ path: path.join(out, 'cockpit-1600.png') });
    const overflow = await page.evaluate(async () => {
      const problems = [],
        restore = [];
      for (const s of __q3.cockpitScreens) {
        const c = s.canvas.getContext('2d'),
          original = c.fillText;
        restore.push(() => (c.fillText = original));
        c.fillText = function (text, x, y, ...args) {
          const m = this.measureText(text);
          if (x < 0 || x + m.width > s.canvas.width + 2 || y > s.canvas.height + 2)
            problems.push({ panel: s.id, text, x, y, width: m.width });
          return original.call(this, text, x, y, ...args);
        };
      }
      await new Promise(r => setTimeout(r, 180));
      restore.forEach(f => f());
      return problems;
    });
    assert.deepEqual(overflow, [], 'projected text stays within its canvas');
    await page.keyboard.press('KeyF');
    await page.waitForFunction(() => __q3.cockpitReadouts().abilities[0].remaining > 0);
    data = await page.evaluate(() => __q3.cockpitReadouts());
    assert.equal(data.abilities[0].key, 'F');
    assert.ok(data.abilities[0].remaining > 0);
    await page.screenshot({ path: path.join(out, 'cockpit-cooldown.png') });
    await page.keyboard.press('KeyN');
    await page.waitForFunction(() => __q3.cockpitReadouts().gearDown);
    await page.keyboard.press('KeyY');
    await page.waitForFunction(() => __q3.cockpitReadouts().engineOff);
    assert.ok(await page.evaluate(() => __q3.cockpitReadouts().gearDown));
    await page.keyboard.press('KeyY');
    passed('Real ability key starts cooldown; gear and engine keys update projected state');
    for (const [width, height, fov, quality] of [
      [1280, 720, 60, 'low'],
      [1920, 1080, 100, 'high'],
      [390, 844, 70, 'low'],
    ]) {
      await page.setViewportSize({ width, height });
      await page.evaluate(
        ({ fov, quality }) => {
          __q3.me.set.fov = fov;
          __q3.me.set.quality = quality;
        },
        { fov, quality },
      );
      await page.waitForTimeout(1400);
      const bounds = await page.evaluate(() =>
        __q3.cockpitScreens.map(s => {
          s.mesh.updateWorldMatrix(true, false);
          return [-1, 1].flatMap(x =>
            [-1, 1].map(y =>
              new THREE.Vector3((x * s.w) / 2, (y * s.h) / 2, 0)
                .applyMatrix4(s.mesh.matrixWorld)
                .project(__q3.cam)
                .toArray(),
            ),
          );
        }),
      );
      assert.ok(
        bounds.flat().every(p => Math.abs(p[0]) <= 1.02 && Math.abs(p[1]) <= 1.02),
        'all panels fit ' + width + ' FOV ' + fov,
      );
      await page.screenshot({ path: path.join(out, 'cockpit-' + width + '-fov' + fov + '.png') });
      console.log('PASS cockpit panel bounds at ' + width + 'x' + height + ' and FOV ' + fov);
    }
    passed('Projection bounds fit 1280/60°, 1920/100°, and 390px viewport');
    await page.setViewportSize({ width: 1600, height: 1000 });
    await page.evaluate(() => (__q3.me.set.fov = 70));
    await page.keyboard.press('KeyV');
    await page.waitForFunction(() => !document.querySelector('#hud').classList.contains('cockpit'));
    assert.equal(await page.locator('#journeyhud').isVisible(), true);
    assert.equal(await page.locator('#hud .abil').isVisible(), true);
    await page.screenshot({ path: path.join(out, 'chase-restored.png') });
    passed('Switching to chase restores quest and ability HUD');
    await page.keyboard.up('KeyX');
    await page.keyboard.press('Escape');
    await page.locator('#opensettings').click();
    await page.locator('[data-bk="flare"]').click();
    await page.locator('[data-bk="flare"].wait').waitFor();
    await page.keyboard.press('KeyB');
    await page.waitForFunction(() => document.querySelector('[data-bk="flare"]')?.textContent?.trim() === 'B');
    await page.locator('#setclose').click();
    await page.keyboard.press('Escape');
    await page.keyboard.down('KeyX');
    await page.keyboard.press('KeyV');
    await page.locator('#hud.cockpit').waitFor();
    assert.equal(await page.evaluate(() => __q3.cockpitReadouts().abilities[0].key), 'B');
    await page.waitForFunction(() => __q3.cockpitReadouts().abilities[0].state === 'READY', null, {
      timeout: software ? 120000 : 22000,
    });
    await page.keyboard.press('KeyB');
    await page.waitForFunction(() => __q3.cockpitReadouts().abilities[0].remaining > 0);
    passed('Settings rebind updates the projection and the real new key fires; cooldown returns to READY');
    await context.close();
    const gasContext = await browser.newContext(contextOptions);
    await gasContext.addInitScript(token => {
      localStorage.setItem('qub3_tok', JSON.stringify(token));
      localStorage.setItem(
        'qub3_me',
        JSON.stringify({ set: { cockpit: true, quality: 'high', fpsCap: 60, music: 0 } }),
      );
    }, visualToken);
    const gasPage = await gasContext.newPage();
    gasPage.on('pageerror', e => errors.push(e.message));
    await gasPage.goto('http://127.0.0.1:8192/play');
    await gasPage.waitForFunction(() => window.__q3?.P?.alive);
    await gasPage.keyboard.down('KeyX');
    await gasPage.waitForFunction(() => __q3.G.sector === 'haven');
    // The arrival banner counts down in rendered simulation time. Keep the
    // high-quality gas scene for the screenshot on software renderers too.
    await gasPage.waitForFunction(() => !document.querySelector('#center').textContent, null, {
      timeout: software ? 90000 : 15000,
    });
    await gasPage.screenshot({ path: path.join(out, 'cockpit-haven-gas.png') });
    assert.match(await gasPage.evaluate(() => __q3.cockpitReadouts().quest.text), /reverse or strafe/);
    passed('Long first-catch objective rendered in a bright Haven gas-cloud fixture');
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
