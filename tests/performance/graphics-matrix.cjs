// Actual preset/render/UI checks against disposable players, never production saves.
const fs = require('fs'),
  path = require('path'),
  assert = require('node:assert/strict'),
  { spawn } = require('child_process');
const { launchBrowser, browserExecutable } = require('./test-support/browser.cjs');
const out = path.resolve(__dirname, '../test-results/graphics-matrix');
fs.mkdirSync(out, { recursive: true });
const configs = [
  { name: 'low', preset: 'low', quality: 'low', scale: 0.7, aa: false, dynRes: true, fpsCap: 60 },
  { name: 'medium', preset: 'medium', quality: 'medium', scale: 0.9, aa: false, dynRes: true, fpsCap: 0 },
  { name: 'high', preset: 'high', quality: 'high', scale: 1, aa: true, dynRes: false, fpsCap: 0 },
  { name: 'ultra-custom', preset: 'custom', quality: 'high', scale: 1.5, aa: true, dynRes: false, fpsCap: 0 },
];
const players = {};
for (let i = 0; i < configs.length; i++) {
  configs[i].token = String(i + 1).repeat(48);
  configs[i].havenToken = String(i + 5).repeat(48);
  players[configs[i].token] = {
    callsign: 'Graphics' + i,
    named: true,
    picked: true,
    tutDone: true,
    tutOffer: false,
    lo: { hull: 'fighter' },
    owned: { hull: ['fighter'], wep: ['laser'], shd: ['adaptive'] },
    fitMoved: 1,
    vault: { plate: 2 },
    loc: { s: 'hub', p: [0, 600, 2100] },
  };
  players[configs[i].havenToken] = {
    ...players[configs[i].token],
    callsign: 'Clouds' + i,
    fit: { tool: 'rig1' },
    loc: { s: 'haven', p: [240, 282, -1225] },
  };
}
const db = path.join(out, 'players.json');
fs.writeFileSync(db, JSON.stringify({ players }));
const server = spawn(process.execPath, ['server.js'], {
  cwd: __dirname,
  windowsHide: true,
  env: {
    ...process.env,
    HOST: '127.0.0.1',
    PORT: '8200',
    ADMIN_PORT: '8201',
    QUB3_DATA: db,
    QUB3_LEDGER: path.join(out, 'ledger.jsonl'),
    QUB3_TEST: '1',
    QUB3_ACCOUNTS: 'off',
    STUB_OPEN: '1',
    PIRATES: '0',
    RIM_HUNTERS: '0',
  },
});
let log = '',
  browser;
const errors = [],
  rows = [],
  sleep = ms => new Promise(r => setTimeout(r, ms));
server.stdout.on('data', d => (log += d));
server.stderr.on('data', d => (log += d));
async function sample(page, label) {
  return page.evaluate(async label => {
    const q = __q3,
      intervals = [],
      old = q.R.render;
    let last;
    q.R.render = function (...args) {
      const now = performance.now();
      if (last) intervals.push(now - last);
      last = now;
      return old.apply(this, args);
    };
    try {
      await new Promise(r => setTimeout(r, 6000));
    } finally {
      q.R.render = old;
    }
    intervals.sort((a, b) => a - b);
    const gl = q.R.getContext(),
      ext = gl.getExtension('WEBGL_debug_renderer_info');
    return {
      label,
      samples: intervals.length,
      meanFps: 1000 / (intervals.reduce((a, b) => a + b, 0) / intervals.length),
      p95FrameMs: intervals[Math.floor(intervals.length * 0.95)],
      drawingBuffer: [gl.drawingBufferWidth, gl.drawingBufferHeight],
      aa: gl.getContextAttributes().antialias,
      renderer: ext ? gl.getParameter(ext.UNMASKED_RENDERER_WEBGL) : gl.getParameter(gl.RENDERER),
      calls: q.R.info.render.calls,
      triangles: q.R.info.render.triangles,
      position: q.P.pos.toArray(),
      revision: THREE.REVISION,
      settings: { ...q.me.set },
    };
  }, label);
}
(async () => {
  try {
    for (let i = 0; i < 100 && !log.includes('QUB3 server on'); i++) await sleep(100);
    assert.match(log, /QUB3 server on/);
    browser = await launchBrowser({
      headless: true,
      executablePath: browserExecutable,
      args: ['--enable-webgl', '--ignore-gpu-blocklist'],
    });
    for (const config of configs) {
      const context = await browser.newContext({ viewport: { width: 1440, height: 900 }, deviceScaleFactor: 1 });
      await context.addInitScript(c => {
        if (!localStorage.getItem('qub3_tok')) {
          localStorage.setItem('qub3_tok', JSON.stringify(c.token));
          localStorage.setItem('qub3_me', JSON.stringify({ set: { ...c, music: 0, master: 0 } }));
        }
      }, config);
      const page = await context.newPage();
      page.on('pageerror', e => errors.push({ setting: config.name, error: e.message }));
      page.on('console', m => {
        if (m.type() === 'error' && /THREE|WebGL|shader/i.test(m.text()))
          errors.push({ setting: config.name, error: m.text() });
      });
      await page.route('**/download/QUB3-win-x64.zip', r => r.fulfill({ status: 200, body: '' }));
      const started = Date.now();
      await page.goto('http://127.0.0.1:8200/play');
      await page.waitForFunction(() => window.__q3?.P?.alive);
      const startupMs = Date.now() - started;
      await page.evaluate(() => (__q3.view = { p: [1400, 650, 1600], at: [0, 200, 0] }));
      await page.waitForTimeout(2500);
      const hub = await sample(page, 'Hub overview');
      assert.equal(hub.revision, '187');
      assert.equal(hub.aa, config.aa);
      assert.equal(hub.settings.scale, config.scale);
      assert.equal(hub.settings.quality, config.quality);
      assert.ok(hub.samples > 20 && hub.calls > 10 && hub.triangles > 1000);
      if (!config.dynRes) assert.deepEqual(hub.drawingBuffer, [1440 * config.scale, 900 * config.scale]);
      await page.screenshot({ path: path.join(out, config.name + '-hub.png') });
      await page.keyboard.down('KeyW');
      await page.waitForTimeout(500);
      await page.keyboard.up('KeyW');
      await page.waitForTimeout(1200);
      const moved = await page.evaluate(() => __q3.P.pos.toArray());
      assert.ok(Math.hypot(...moved.map((n, i) => n - hub.position[i])) > 10);
      await page.keyboard.press('KeyY');
      await page.waitForFunction(() => __q3.P.engineOff);
      await page.keyboard.press('KeyN');
      await page.waitForFunction(() => __q3.P.gearDown);
      await page.keyboard.press('KeyY');
      await page.waitForFunction(() => !__q3.P.engineOff);
      await page.keyboard.press('KeyN');
      await page.waitForFunction(() => !__q3.P.gearDown);
      await page.keyboard.down('KeyX');
      await page.keyboard.press('Escape');
      await page.screenshot({ path: path.join(out, config.name + '-esc-menu.png') });
      assert.equal(await page.locator('#enginebutton,#enginemenu').count(), 0);
      await page.locator('#opensettings').click();
      await page.locator('[data-tab="video"]').click();
      assert.equal(await page.locator('[data-preset]').inputValue(), config.preset);
      assert.equal(await page.locator('[data-set="scale"]').inputValue(), String(config.scale));
      await page.screenshot({ path: path.join(out, config.name + '-settings.png') });
      await page.locator('#setclose').click();
      await require('./dock-pilot.cjs').parkBrowser(page);
      await page.locator('[data-go="station"]').click();
      await page.waitForFunction(
        () =>
          [...document.querySelectorAll('#stcraft .equipmentart img')].length === 2 &&
          [...document.querySelectorAll('#stcraft .equipmentart img')].every(i => i.complete && i.naturalWidth > 0),
      );
      await page.locator('[data-craft="rig1"]').click();
      await page.waitForFunction(() => __q3.me.vault.rig1 === 1);
      await page.locator('[data-equip="rig1"]').click();
      await page.waitForFunction(() => __q3.me.fit.tool === 'rig1');
      await page.screenshot({ path: path.join(out, config.name + '-workshop.png') });
      await page.keyboard.press('Escape');
      await page.locator('#menu [data-go="skills"]').click();
      assert.equal(await page.locator('#sklist [data-skill]').count(), 7);
      await page.locator('#sklist [data-skill="fishing"]').click();
      assert.equal(await page.locator('#skdetail .fl').count(), 36);
      await page.screenshot({ path: path.join(out, config.name + '-skills.png') });
      await page.keyboard.press('Escape');
      await page.locator('#haven').click();
      await page.keyboard.up('KeyX');
      await page.evaluate(() => {
        delete __q3.view;
        __q3.me.set.cockpit = true;
      });
      await page.waitForFunction(() => document.querySelector('#hud').classList.contains('cockpit'));
      await page.waitForTimeout(1800);
      const cockpit = await sample(page, 'Cockpit');
      assert.equal(await page.evaluate(() => __q3.cockpitScreens.length), 5);
      await page.screenshot({ path: path.join(out, config.name + '-cockpit.png') });
      await page.evaluate(token => {
        localStorage.setItem('qub3_tok', JSON.stringify(token));
        localStorage.setItem('qub3_me', JSON.stringify({ ...__q3.me, set: { ...__q3.me.set, cockpit: true } }));
      }, config.havenToken);
      await page.reload();
      await page.waitForFunction(() => window.__q3?.G.sector === 'haven');
      await page.waitForTimeout(2000);
      const haven = await sample(page, 'Haven flight');
      await page.screenshot({ path: path.join(out, config.name + '-haven.png') });
      const row = {
        name: config.name,
        startupMs,
        hub,
        cockpit,
        haven,
        checks: {
          movement: true,
          engine: true,
          gear: true,
          settings: true,
          art: true,
          craft: true,
          equip: true,
          skills: true,
          fishingCollection: true,
        },
      };
      rows.push(row);
      console.log(
        'PASS ' + config.name,
        JSON.stringify({
          hubFps: hub.meanFps,
          cockpitFps: cockpit.meanFps,
          havenFps: haven.meanFps,
          buffer: hub.drawingBuffer,
        }),
      );
      await context.close();
    }
    assert.deepEqual(errors, []);
    assert.doesNotMatch(log, /handler error|match step error/);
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
      JSON.stringify(
        {
          passed: !process.exitCode,
          note: 'Local headless Chrome at 1440x900; Ultra is maximum custom settings, not a named preset. Frame pacing is not GPU time or a physical low-end-device benchmark.',
          rows,
          errors,
        },
        null,
        2,
      ),
    );
    fs.writeFileSync(path.join(out, 'server.log'), log);
  }
})();
