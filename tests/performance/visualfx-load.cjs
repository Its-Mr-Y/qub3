// Canonical runner only: actual game visuals, synthetic saves, loopback server.
const fs = require('node:fs'),
  path = require('node:path'),
  assert = require('node:assert/strict'),
  { spawn } = require('node:child_process');
const { launchBrowser, browserExecutable } = require('./test-support/browser.cjs');
const out = path.resolve(__dirname, '../test-results/visualfx-load');
fs.mkdirSync(out, { recursive: true });
const token = '6'.repeat(48),
  db = path.join(out, 'players.json');
fs.writeFileSync(
  db,
  JSON.stringify({
    players: {
      [token]: {
        callsign: 'VisualReview',
        named: true,
        picked: true,
        tutDone: true,
        tutOffer: false,
        lo: { hull: 'fighter' },
        owned: { hull: ['fighter'] },
        fitMoved: 1,
        loc: { s: 'hub', p: [0, 70, 540] },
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
    PORT: '8282',
    ADMIN_PORT: '8283',
    QUB3_DATA: db,
    QUB3_LEDGER: path.join(out, 'ledger.jsonl'),
    QUB3_ACCOUNTS: 'off',
    STUB_OPEN: '1',
    PIRATES: '0',
    RIM_HUNTERS: '0',
  },
});
let browser,
  log = '',
  hardware;
const rows = [],
  checks = [],
  errors = [],
  warnings = [];
server.stdout.on('data', d => (log += d));
server.stderr.on('data', d => (log += d));
const sleep = ms => new Promise(r => setTimeout(r, ms));
async function snapshot(page, name) {
  const data = await page.evaluate(() => {
    __q3.visualRender();
    return __q3.R.domElement.toDataURL();
  });
  fs.writeFileSync(path.join(out, name + '.png'), Buffer.from(data.split(',')[1], 'base64'));
}
async function compareRestored(page, scenario) {
  const files = ['before', 'restored'].map(mode => fs.readFileSync(path.join(out, scenario + '-' + mode + '.png')));
  if (files[0].equals(files[1])) return { scenario, exact: true, maxChannelDifference: 0 };
  // Repainting canvas text can round a few antialiased pixels by one byte.
  const result = await page.evaluate(
    async sources => {
      const images = await Promise.all(
        sources.map(
          src =>
            new Promise(resolve => {
              const i = new Image();
              i.onload = () => resolve(i);
              i.src = src;
            }),
        ),
      );
      const pixels = images.map(i => {
        const c = document.createElement('canvas');
        c.width = i.width;
        c.height = i.height;
        const x = c.getContext('2d');
        x.drawImage(i, 0, 0);
        return x.getImageData(0, 0, c.width, c.height).data;
      });
      let max = 0,
        count = 0;
      for (let i = 0; i < pixels[0].length; i++) {
        const d = Math.abs(pixels[0][i] - pixels[1][i]);
        if (d) count++;
        max = Math.max(max, d);
      }
      return { maxChannelDifference: max, changedChannels: count };
    },
    files.map(b => 'data:image/png;base64,' + b.toString('base64')),
  );
  assert.ok(result.maxChannelDifference <= 1, scenario + ' restoration differs: ' + JSON.stringify(result));
  return { scenario, exact: false, ...result };
}
async function sample(page, duration) {
  return page.evaluate(async duration => {
    const q = __q3,
      intervals = [],
      cpu = [];
    let start,
      last,
      nextInstruments = 0;
    await new Promise(resolve => {
      function tick(t) {
        if (start === undefined) start = t;
        if (last !== undefined) intervals.push(t - last);
        last = t;
        const a = performance.now();
        if (q.me.set.cockpit && t >= nextInstruments) {
          q.cockpitInstruments();
          nextInstruments = t + 100;
        }
        q.visualRender();
        cpu.push(performance.now() - a);
        if (t - start < duration) window.__nativeRAF(tick);
        else resolve();
      }
      window.__nativeRAF(tick);
    });
    const stats = a => {
      a = a.slice().sort((a, b) => a - b);
      return {
        p50: a[Math.floor(a.length * 0.5)],
        p95: a[Math.floor(a.length * 0.95)],
        p99: a[Math.floor(a.length * 0.99)],
      };
    };
    return {
      fps: (1000 * intervals.length) / intervals.reduce((a, b) => a + b, 0),
      frames: intervals.length,
      intervalMs: stats(intervals),
      cpuMs: stats(cpu),
      calls: q.R.info.render.calls,
      triangles: q.R.info.render.triangles,
      shadowPad: q.VIS.shadowPad,
      buffer: [q.R.domElement.width, q.R.domElement.height],
    };
  }, duration);
}
(async () => {
  try {
    for (let i = 0; i < 100 && !log.includes('QUB3 server on'); i++) await sleep(100);
    assert.match(log, /QUB3 server on/);
    browser = await launchBrowser({
      headless: true,
      executablePath: browserExecutable,
      args: ['--enable-webgl', '--disable-frame-rate-limit', '--disable-gpu-vsync'],
    });
    const session = await browser.newBrowserCDPSession();
    hardware = await session.send('SystemInfo.getInfo');
    hardware.browser = await browser.version();
    const page = await browser.newPage({ viewport: { width: 1440, height: 900 }, deviceScaleFactor: 1 });
    page.on('pageerror', e => errors.push(e.message));
    page.on('console', m => {
      if (m.type() === 'error') errors.push(m.text());
      if (m.type() === 'warning') warnings.push(m.text());
    });
    await page.addInitScript(token => {
      let seed = 123456;
      Math.random = () => {
        seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0;
        return seed / 4294967296;
      };
      window.__nativeRAF = requestAnimationFrame.bind(window);
      window.__pauseFrames = false;
      window.requestAnimationFrame = f =>
        __nativeRAF(t => {
          if (!__pauseFrames || f.name !== 'frame') f(t);
        });
      localStorage.setItem('qub3_tok', JSON.stringify(token));
      localStorage.setItem(
        'qub3_me',
        JSON.stringify({
          set: { preset: 'high', quality: 'high', scale: 1, aa: true, dynRes: false, fpsCap: 0, master: 0, music: 0 },
        }),
      );
    }, token);
    await page.route('**/favicon.ico', r => r.fulfill({ status: 204, body: '' }));
    await page.route('**/download/QUB3-win-x64.zip', r => r.fulfill({ status: 200, body: '' }));
    await page.goto('http://127.0.0.1:8282/play');
    await page.waitForFunction(() => window.__q3?.P?.alive, null, { timeout: 60000 });
    assert.equal(await page.evaluate(() => __q3.RENDERER.active), 'webgl');
    assert.equal(await page.evaluate(() => __q3.VIS.active), true);
    await page.keyboard.press('F8');
    assert.equal(await page.evaluate(() => __q3.VIS.active), true);
    checks.push('Enhanced graphics default on; F8 does not toggle graphics');
    await page.evaluate(() => document.querySelector('#opensettings').click());
    await page.locator('[data-tab=video]').click();
    await page.locator('[data-visuals]').check();
    assert.equal(await page.evaluate(() => __q3.VIS.active), true);
    await page.screenshot({ path: path.join(out, 'settings.png') });
    await page.locator('[data-visuals]').uncheck();
    await page.locator('#setclose').click();
    checks.push('Video settings toggle works');
    await page.evaluate(() => document.querySelector('#opensettings').click());
    await page.locator('[data-tab=video]').click();
    await page.locator('[data-visuals]').check();
    for (const key of ['materials', 'bloom', 'shadows', 'combat', 'atmosphere', 'detail']) {
      const input = page.locator('[data-visual-feature=' + key + ']');
      await input.uncheck();
      assert.equal(await page.evaluate(key => __q3.VIS.features[key], key), false);
      await input.check();
    }
    await page.locator('[data-visuals]').uncheck();
    await page.locator('#setclose').click();
    checks.push('All six feature switches work independently');
    await page.evaluate(async () => {
      const q = __q3;
      __pauseFrames = true;
      await new Promise(r => setTimeout(r, 80));
      const stars = q.scene.getObjectByName('Hub rotating starbox');
      if (stars) {
        stars.onBeforeRender();
        const angle = stars.material.uniforms.angle.value;
        await new Promise(r => setTimeout(r, 30));
        stars.onBeforeRender();
        if (stars.material.uniforms.angle.value === angle) throw Error('Star rotation stopped');
        stars.onBeforeRender = () => {
          stars.material.uniforms.angle.value = 0.5;
        };
        stars.onBeforeRender();
      }
      q.N.noRetry = true;
      q.N.ws.onclose = null;
      q.N.ws.onmessage = null;
      q.N.ws.close();
      q.G.state = 'match';
      q.G.sector = 'hub';
      q.G.t = 0;
      q.G.released = true;
      q.N.ping = 0;
      for (const s of q.G.ships) {
        s.mesh.visible = false;
        s.trail.l.visible = false;
        s.shimmer.visible = false;
      }
      q.preview.visible = false;
      q.buildHaven('hub', [], []);
      q.P.pos.set(0, 12, 540);
      q.P.vpos.copy(q.P.pos);
      q.P.vel.set(0, 0, 0);
      q.P.vq.identity();
      q.P.q.identity();
      q.P.thr = 0;
      q.cam.fov = 55;
      q.cam.aspect = 1440 / 900;
      q.cam.updateProjectionMatrix();
      q.R.setPixelRatio(1);
      q.R.setSize(1440, 900, false);
      const ships = new THREE.Group();
      window.__reviewShips = ships;
      q.scene.add(ships);
      for (const [hull, x, z] of [
        ['fighter', 0, 540],
        ['frigate', 28, 560],
        ['interceptor', -24, 560],
      ]) {
        if (!QUB3.HULLS[hull]) continue;
        const lo = QUB3.cleanLo({ hull }),
          ship = q.buildShip(lo, 0x3ee8d2);
        ship.position.set(x, 1 + QUB3.landingHeight(lo), z);
        ship.rotation.y = 0.45;
        ship.userData.gear.visible = true;
        ship.userData.gear.scale.y = 1;
        ships.add(ship);
      }
    });
    await page.evaluate(() => {
      const q = __q3;
      window.__fxPilot = {
        ...q.P,
        id: -777,
        mesh: __reviewShips.children[0],
        alive: true,
        hid: false,
        ckT: 0,
        engineOff: true,
        thr: 0.8,
        boosting: false,
        sh: 100,
      };
      q.G.ships.push(__fxPilot);
    });

    await page.evaluate(() => {
      const q = __q3;
      __reviewShips.clear();
      q.G.ships = q.G.ships.filter(s => s.id !== -777);
      q.G.sector = 'hub';
      q.G.t = 60;
      q.cam.position.set(35, 42, 620);
      q.cam.lookAt(0, 10, 550);
      q.P.pos.copy(q.cam.position);
      for (let i = 0; i < 30; i++) {
        const lo = QUB3.cleanLo({ hull: i % 3 ? 'fighter' : 'frigate' }),
          mesh = q.buildShip(lo, 0x3ee8d2);
        mesh.position.set(((i % 6) - 2.5) * 13, 12 + Math.floor(i / 6) * 2, 515 + Math.floor(i / 6) * 17);
        mesh.rotation.y = 0.2;
        __reviewShips.add(mesh);
        q.G.ships.push({
          ...q.P,
          id: -1000 - i,
          lo,
          mesh,
          alive: true,
          hid: false,
          ckT: 0,
          engineOff: false,
          thr: 1,
          boosting: true,
          sh: 100,
        });
      }
    });
    for (let round = 0; round < 3; round++)
      for (const mode of round % 2 ? ['after', 'before'] : ['before', 'after']) {
        await page.evaluate(mode => {
          const q = __q3;
          q.setVisualMode(mode === 'after', false);
          if (mode === 'after') {
            q.G.t = 59.8;
            for (const s of q.G.ships.filter(s => s.id <= -1000).slice(0, 6))
              q.visualImpact(s, s.mesh.position.clone().add(new THREE.Vector3(3, 2, 4)));
            q.G.t = 60;
          }
        }, mode);
        await sample(page, 800);
        const result = await sample(page, 2000);
        rows.push({ scenario: '30-ships-6-impacts', round, mode, ...result });
        console.log(JSON.stringify(rows.at(-1)));
        if (round === 0) await snapshot(page, 'fleet-' + mode);
      }
    checks.push('Thirty boosted ships and six concurrent shield ripples render in alternating before/after samples');
    await page.close();
    const low = await browser.newPage({ viewport: { width: 1280, height: 720 } });
    low.on('pageerror', e => errors.push(e.message));
    low.on('console', m => {
      if (m.type() === 'error') errors.push(m.text());
      if (m.type() === 'warning') warnings.push(m.text());
    });
    await low.addInitScript(token => {
      window.__nativeRAF = requestAnimationFrame.bind(window);
      window.__pauseFrames = false;
      window.requestAnimationFrame = f =>
        __nativeRAF(t => {
          if (!__pauseFrames || f.name !== 'frame') f(t);
        });
      localStorage.setItem('qub3_tok', JSON.stringify(token));
      localStorage.setItem(
        'qub3_me',
        JSON.stringify({
          set: { preset: 'low', quality: 'low', scale: 0.7, aa: false, dynRes: false, fpsCap: 60, master: 0, music: 0 },
        }),
      );
    }, token);
    await low.route('**/favicon.ico', r => r.fulfill({ status: 204, body: '' }));
    await low.route('**/download/QUB3-win-x64.zip', r => r.fulfill({ status: 200, body: '' }));
    await low.goto('http://127.0.0.1:8282/play?visuals=after');
    await low.waitForFunction(() => window.__q3?.P?.alive, null, { timeout: 60000 });
    await low.evaluate(async () => {
      __pauseFrames = true;
      await new Promise(r => setTimeout(r, 80));
      const q = __q3;
      q.N.noRetry = true;
      q.N.ws.onclose = null;
      q.N.ws.onmessage = null;
      q.N.ws.close();
      q.G.sector = 'haven';
      q.buildHaven('haven', [], []);
      q.P.pos.set(240, 282, -1225);
      q.P.vpos.copy(q.P.pos);
      q.cam.position.copy(q.P.pos);
      q.cam.lookAt(0, 0, 0);
      for (let i = 0; i < 200; i++) q.rockTick();
      q.visualRender();
    });
    const lowCheck = await low.evaluate(() => ({
      backend: __q3.RENDERER.active,
      active: __q3.VIS.active,
      buffer: [__q3.R.domElement.width, __q3.R.domElement.height],
      samples: __q3.VIS.pipe.base.samples,
    }));
    assert.deepEqual(lowCheck, {
      backend: 'webgl',
      active: true,
      buffer: [Math.floor(1280 * 0.7), Math.floor(720 * 0.7)],
      samples: 0,
    });
    await snapshot(low, 'low-after');
    checks.push({ lowPreset: lowCheck });
    await low.evaluate(() => __q3.setVisualMode(false));
    assert.equal(await low.evaluate(() => __q3.VIS.active), false);
    checks.push('Low quality, 70% render scale and AA off compile and render; BEFORE still works');
    assert.deepEqual(errors, []);
    assert.deepEqual(warnings, []);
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
          method:
            'Single RTX-class desktop, headless Chrome, 1440x900 high quality, AA on, scale 1, dynamic resolution off, browser/game frame caps disabled. Frozen game scenes; cockpit instruments update at 10 Hz. 0.8s warmup, 2s samples, 3 alternating-order rounds. Renderer throughput and submission CPU time, not full gameplay FPS or GPU timers.',
          checks,
          rows,
          errors,
          warnings,
        },
        null,
        2,
      ),
    );
    fs.writeFileSync(path.join(out, 'hardware.json'), JSON.stringify(hardware, null, 2));
    fs.writeFileSync(path.join(out, 'server.log'), log);
  }
})();
