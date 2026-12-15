// Run only through test-support/run.cjs: disposable server, profiles and player saves.
const fs = require('node:fs'),
  path = require('node:path'),
  assert = require('node:assert/strict'),
  { spawn } = require('node:child_process');
const { launchBrowser, browserExecutable } = require('./test-support/browser.cjs');
const out = path.resolve(__dirname, '../test-results/webgpu');
fs.mkdirSync(out, { recursive: true });
const token = '7'.repeat(48),
  db = path.join(out, 'players.json');
fs.writeFileSync(
  db,
  JSON.stringify({
    players: {
      [token]: {
        callsign: 'RendererReview',
        named: true,
        picked: true,
        tutDone: true,
        tutOffer: false,
        lo: { hull: 'fighter' },
        owned: { hull: ['fighter'] },
        fitMoved: 1,
        loc: { s: 'hub', p: [0, 600, 2100] },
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
    PORT: '8198',
    ADMIN_PORT: '8199',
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
const launchArgs = ['--enable-webgl', '--disable-frame-rate-limit', '--disable-gpu-vsync'];
async function open(mode, patch, failModule = false) {
  const page = await browser.newPage({ viewport: { width: 1440, height: 900 }, deviceScaleFactor: 1 });
  page.on('pageerror', e => errors.push({ mode, message: e.message }));
  page.on('console', m => {
    if (m.type() === 'error') errors.push({ mode, message: m.text() });
    else if (m.type() === 'warning') warnings.push({ mode, message: m.text() });
  });
  await page.addInitScript(
    ({ token }) => {
      let seed = 123456;
      Math.random = () => {
        seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0;
        return seed / 4294967296;
      };
      window.__nativeRAF = window.requestAnimationFrame.bind(window);
      window.__pauseFrames = false;
      window.requestAnimationFrame = f =>
        window.__nativeRAF(t => {
          if (!window.__pauseFrames || f.name !== 'frame') f(t);
        });
      localStorage.setItem('qub3_tok', JSON.stringify(token));
      localStorage.setItem(
        'qub3_me',
        JSON.stringify({
          set: {
            preset: 'high',
            quality: 'high',
            scale: 1,
            aa: true,
            dynRes: false,
            fpsCap: 0,
            music: 0,
            master: 0,
            bgMute: false,
          },
        }),
      );
    },
    { token },
  );
  if (patch) await page.addInitScript(patch);
  if (failModule)
    await page.route('**/three.webgpu.js', r =>
      r.fulfill({ contentType: 'text/javascript', body: 'throw new Error("Injected module failure")' }),
    );
  await page.route('**/favicon.ico', r => r.fulfill({ status: 204, body: '' }));
  await page.route('**/download/QUB3-win-x64.zip', r => r.fulfill({ status: 200, body: '' }));
  await page.goto('http://127.0.0.1:8198/play' + (mode ? '?renderer=' + mode : ''));
  await page.waitForFunction(() => window.__q3?.P?.alive, null, { timeout: 60000 });
  return page;
}
async function prepare(page, scenario) {
  return page.evaluate(async scenario => {
    const q = __q3,
      T = THREE;
    window.__pauseFrames = true;
    await new Promise(r => setTimeout(r, 60));
    if (!window.__benchScene) {
      q.N.noRetry = true;
      if (q.N.ws) {
        q.N.ws.onclose = null;
        q.N.ws.onmessage = null;
        q.N.ws.close();
      }
      q.G.released = true;
      window.__benchScene = q.scene;
    }
    // Exclude live server ships, whose spawn positions and arrivals vary between samples.
    q.G.state = 'match';
    q.G.t = 0;
    q.N.ping = 0;
    q.P.vpos.set(0, 600, 2100);
    q.P.pos.copy(q.P.vpos);
    q.P.vq.identity();
    q.P.q.identity();
    q.P.vel.set(0, 0, 0);
    q.P.thr = 0;
    document.querySelector('#landinghint').textContent = '';
    q.G.engineOff = q.G.gearDown = q.P.engineOff = q.P.gearDown = false;
    q.P.park = 0;
    q.cam.fov = 70;
    q.cam.updateProjectionMatrix();
    for (const s of q.G.ships) {
      s.mesh.visible = false;
      s.trail.l.visible = false;
      s.shimmer.visible = false;
    }
    let seed = 98765;
    Math.random = () => {
      seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0;
      return seed / 4294967296;
    };
    q.me.set.cockpit = false;
    q.camUpdate(0);
    q.parts.count = q.bolts.count = 0;
    if (window.__stressGroup) q.scene.remove(window.__stressGroup);
    q.G.sector = scenario === 'haven' ? 'haven' : 'hub';
    q.buildHaven(q.G.sector, [], []);
    q.cam.position.set(...(scenario === 'haven' ? [240, 282, -1225] : [1400, 650, 1600]));
    q.cam.lookAt(0, 200, 0);
    for (let i = 0; i < 200; i++) q.rockTick();
    if (scenario === 'cockpit') {
      q.G.state = 'match';
      q.me.set.cockpit = true;
      q.P.vpos.set(0, 600, 2100);
      q.P.pos.copy(q.P.vpos);
      q.P.vq.identity();
      q.P.q.identity();
      q.camUpdate(1);
      q.cockpitInstruments();
    }
    if (scenario === 'combat-stress') {
      const group = (window.__stressGroup = new T.Group());
      q.scene.add(group);
      for (let i = 0; i < 30; i++) {
        const m = q.buildShip(
          QUB3.cleanLo({ hull: Object.keys(QUB3.HULLS)[i % Object.keys(QUB3.HULLS).length] }),
          i % 2 ? 0xff5a4c : 0x3ee8d2,
        );
        m.position.set(((i % 6) - 2.5) * 24, 200 + Math.floor(i / 6) * 20, 0);
        group.add(m);
      }
      const d = new T.Object3D(),
        c = new T.Color();
      for (const [mesh, count] of [
        [q.parts, 1600],
        [q.bolts, 1200],
      ]) {
        mesh.count = count;
        for (let i = 0; i < count; i++) {
          d.position.set(Math.sin(i * 2.4) * 130, 200 + Math.cos(i * 1.7) * 90, Math.sin(i * 0.7) * 100);
          d.scale.set(1, 1, mesh === q.bolts ? 9 : 1);
          d.updateMatrix();
          mesh.setMatrixAt(i, d.matrix);
          mesh.setColorAt(i, c.setHex(i % 2 ? 0xff5a4c : 0x3ee8d2));
        }
        mesh.instanceMatrix.needsUpdate = true;
        mesh.instanceColor.needsUpdate = true;
      }
      q.cam.position.set(260, 340, 350);
      q.cam.lookAt(0, 230, 0);
    }
    q.R.setPixelRatio(1);
    q.R.setSize(1440, 900, false);
    q.cam.aspect = 1440 / 900;
    q.cam.updateProjectionMatrix();
    // Match livingFrame's 10 Hz instrument refresh; repainting every uncapped draw
    // would benchmark hundreds of texture uploads per second that the game never does.
    let nextInstruments = 0;
    window.__benchDraw = () => {
      if (q.R.isWebGPURenderer) q.R.info.reset();
      if (scenario === 'cockpit' && performance.now() >= nextInstruments) {
        q.cockpitInstruments();
        nextInstruments = performance.now() + 100;
      }
      if (scenario === 'combat-stress') {
        q.parts.instanceMatrix.needsUpdate = true;
        q.bolts.instanceMatrix.needsUpdate = true;
      }
      q.R.render(q.scene, q.cam);
    };
    if (q.R.isWebGPURenderer) await q.R.compileAsync(q.scene, q.cam);
    else q.R.compile(q.scene, q.cam);
    window.__benchDraw();
    return {
      ...q.RENDERER,
      revision: T.REVISION,
      buffer: [q.R.domElement.width, q.R.domElement.height],
      fov: q.cam.fov,
      samples: q.R.isWebGPURenderer ? q.R.samples : q.R.getContext().getParameter(q.R.getContext().SAMPLES),
    };
  }, scenario);
}
async function sample(page, duration) {
  return page.evaluate(async duration => {
    const q = __q3,
      intervals = [],
      cpu = [];
    let last, start;
    await new Promise(resolve => {
      function step(t) {
        if (start === undefined) start = t;
        if (last !== undefined) intervals.push(t - last);
        last = t;
        const a = performance.now();
        window.__benchDraw();
        cpu.push(performance.now() - a);
        if (t - start < duration) window.__nativeRAF(step);
        else resolve();
      }
      window.__nativeRAF(step);
    });
    const stats = a => {
      a = a.slice().sort((a, b) => a - b);
      const at = p => +a[Math.min(a.length - 1, Math.floor(a.length * p))].toFixed(3);
      return { p50: at(0.5), p95: at(0.95), p99: at(0.99) };
    };
    const ri = q.R.info.render;
    return {
      frames: intervals.length,
      fps: +((1000 * intervals.length) / intervals.reduce((a, b) => a + b, 0)).toFixed(1),
      intervalMs: stats(intervals),
      submitCpuMs: stats(cpu),
      drawCalls: ri.drawCalls ?? ri.calls,
      triangles: ri.triangles,
    };
  }, duration);
}
(async () => {
  try {
    for (let i = 0; i < 100 && !log.includes('QUB3 server on'); i++) await sleep(100);
    assert.match(log, /QUB3 server on/);
    browser = await launchBrowser({ headless: true, executablePath: browserExecutable, args: launchArgs });
    const session = await browser.newBrowserCDPSession();
    hardware = await session.send('SystemInfo.getInfo');
    hardware.browser = await browser.version();
    hardware.launchArgs = launchArgs;
    fs.writeFileSync(path.join(out, 'hardware.json'), JSON.stringify(hardware, null, 2));
    // Exercise real gameplay initialization and backend selection before timing frozen scenes.
    for (const mode of ['', 'webgpu', 'webgpu-webgl']) {
      const page = await open(mode);
      const status = await page.evaluate(() => __q3.RENDERER);
      assert.equal(
        status.active,
        mode === '' ? 'webgl' : mode === 'webgpu-webgl' ? 'webgl2-fallback' : 'webgpu',
        'Actual backend must match the benchmark label',
      );
      await page.keyboard.down('KeyX');
      await page.keyboard.press('KeyV');
      await page.locator('#hud.cockpit').waitFor();
      await page.keyboard.press('KeyN');
      await page.waitForFunction(() => __q3.cockpitReadouts().gearDown);
      await page.keyboard.press('KeyY');
      await page.waitForFunction(() => __q3.cockpitReadouts().engineOff);
      await page.setViewportSize({ width: 1280, height: 720 });
      await sleep(300);
      assert.equal(await page.evaluate(() => __q3.R.domElement.width), 1280);
      await page.screenshot({ path: path.join(out, (mode || 'webgl') + '-live-cockpit.png') });
      checks.push({ mode: mode || 'default', status, gameplay: 'flight, cockpit, gear, engine, resize' });
      await page.close();
    }
    // Missing API must use and identify the new renderer's WebGL 2 fallback.
    const fallback = await open('webgpu', () =>
      Object.defineProperty(navigator, 'gpu', { value: undefined, configurable: true }),
    );
    assert.equal(await fallback.evaluate(() => __q3.RENDERER.active), 'webgl2-fallback');
    checks.push('Missing WebGPU API falls back to WebGL 2');
    await fallback.close();
    // The library handles adapter rejection through its WebGL 2 fallback.
    const failed = await open('webgpu', () =>
      Object.defineProperty(navigator, 'gpu', {
        value: {
          requestAdapter: async () => {
            throw Error('Injected adapter failure');
          },
        },
        configurable: true,
      }),
    );
    assert.equal(await failed.evaluate(() => __q3.RENDERER.active), 'webgl2-fallback');
    checks.push('Rejected adapter initialization recovers with WebGL 2 fallback');
    await failed.close();
    const moduleFailure = await open('webgpu', null, true);
    assert.equal(await moduleFailure.evaluate(() => __q3.RENDERER.active), 'webgl');
    checks.push('Failed module import recovers with original WebGL');
    await moduleFailure.close();
    for (let round = 0; round < 3; round++)
      for (const mode of round % 2 ? ['webgpu', 'webgl'] : ['webgl', 'webgpu']) {
        const page = await open(mode);
        for (const scenario of ['hub', 'haven', 'cockpit', 'combat-stress']) {
          const backend = await prepare(page, scenario);
          assert.equal(backend.active, mode);
          await sample(page, 1200);
          const result = await sample(page, 4000);
          assert.ok(result.frames > 20 && result.drawCalls > 0 && result.triangles > 0);
          rows.push({ round, mode, scenario, backend, ...result });
          console.log(JSON.stringify(rows.at(-1)));
          if (round === 0) {
            const png = await page.evaluate(() => {
              window.__benchDraw();
              return __q3.R.domElement.toDataURL();
            });
            fs.writeFileSync(path.join(out, mode + '-' + scenario + '.png'), Buffer.from(png.split(',')[1], 'base64'));
          }
        }
        await page.close();
      }
    for (const scenario of ['hub', 'haven', 'cockpit', 'combat-stress']) {
      const samples = rows.filter(r => r.scenario === scenario),
        triangles = samples.map(r => r.triangles),
        draws = samples.map(r => r.drawCalls);
      assert.ok(
        Math.max(...triangles) - Math.min(...triangles) <= 2,
        scenario + ' must submit the same geometry across backends and rounds',
      );
      assert.ok(
        Math.max(...draws) - Math.min(...draws) <= 1,
        scenario + ' must submit the same draws (allowing one backend output pass)',
      );
    }
    assert.deepEqual(errors, []);
    assert.doesNotMatch(log, /handler error|match step error/);
    checks.push('Three alternating-order rounds completed on actual requested backends');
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
            "1440x900 high, AA on, DPR 1, dynamic resolution off. Frozen game scenes, render-loop throughput (not GPU timer or full gameplay FPS). Combat is 30 ships + 1200 bolts + 1600 particles, synthetic stress. Cockpit includes the game's 10 Hz instrument canvas updates. 1.2s warmup + 4s sample, three alternating-order rounds. Headless Chrome with frame/vsync limits disabled; one local GPU only.",
          checks,
          rows,
          errors,
          warnings,
        },
        null,
        2,
      ),
    );
    fs.writeFileSync(path.join(out, 'server.log'), log);
  }
})();
