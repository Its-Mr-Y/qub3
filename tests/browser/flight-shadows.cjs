// Run through test-support/run.cjs: real game meshes, isolated data and WebGL.
const fs = require('node:fs'),
  path = require('node:path'),
  assert = require('node:assert/strict'),
  { spawn } = require('node:child_process');
const { launchBrowser, browserExecutable } = require('./test-support/browser.cjs');
const out = path.resolve(__dirname, '../test-results/flight-shadows');
fs.mkdirSync(out, { recursive: true });
const token = 'd'.repeat(48),
  db = path.join(out, 'players.json');
fs.writeFileSync(
  db,
  JSON.stringify({
    players: {
      [token]: {
        callsign: 'ShadowReview',
        named: true,
        picked: true,
        tutDone: true,
        tutOffer: false,
        lo: { hull: 'fighter' },
        owned: { hull: ['fighter'] },
        fitMoved: 1,
        loc: { s: 'haven', p: [0, 1800, 1600] },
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
    PORT: '8364',
    ADMIN_PORT: '8365',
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
  log = '',
  hardware;
const checks = [],
  rows = [],
  errors = [];
server.stdout.on('data', d => (log += d));
server.stderr.on('data', d => (log += d));
async function capture(page, name) {
  const data = await page.evaluate(() => {
    __q3.visualRender();
    return __q3.R.domElement.toDataURL();
  });
  fs.writeFileSync(path.join(out, name + '.png'), Buffer.from(data.split(',')[1], 'base64'));
  return data;
}
async function difference(page, a, b) {
  return page.evaluate(
    async ([a, b]) => {
      const data = await Promise.all(
        [a, b].map(
          src =>
            new Promise(resolve => {
              const im = new Image();
              im.onload = () => {
                const c = document.createElement('canvas');
                c.width = im.width;
                c.height = im.height;
                const x = c.getContext('2d');
                x.drawImage(im, 0, 0);
                resolve(x.getImageData(0, 0, c.width, c.height).data);
              };
              im.src = src;
            }),
        ),
      );
      let darker = 0,
        changed = 0,
        max = 0;
      for (let i = 0; i < data[0].length; i += 4) {
        const d = (data[0][i] + data[0][i + 1] + data[0][i + 2] - data[1][i] - data[1][i + 1] - data[1][i + 2]) / 3;
        if (d > 3) darker++;
        if (Math.abs(d) > 3) changed++;
        max = Math.max(max, Math.abs(d));
      }
      return { darker, changed, max };
    },
    [a, b],
  );
}
async function sample(page, on) {
  return page.evaluate(async on => {
    const q = __q3;
    q.setVisualFeature('shadows', on);
    for (let i = 0; i < 8; i++) q.visualRender();
    const cpu = [],
      intervals = [];
    let last, start;
    const updates = q.VIS_SHADOW.updates;
    await new Promise(resolve => {
      function frame(t) {
        if (start === undefined) start = t;
        if (last !== undefined) intervals.push(t - last);
        last = t;
        const at = performance.now();
        q.visualRender();
        cpu.push(performance.now() - at);
        if (t - start < 1200) __nativeRAF(frame);
        else resolve();
      }
      __nativeRAF(frame);
    });
    const stats = a => {
      a.sort((a, b) => a - b);
      return { p50: a[Math.floor(a.length * 0.5)], p95: a[Math.floor(a.length * 0.95)] };
    };
    return {
      on,
      cpuMs: stats(cpu),
      intervalMs: stats(intervals),
      fps: (intervals.length * 1000) / intervals.reduce((a, b) => a + b, 0),
      updates: q.VIS_SHADOW.updates - updates,
      shadowCalls: q.VIS_SHADOW.calls,
      shadowTriangles: q.VIS_SHADOW.triangles,
      skipped: q.VIS_SHADOW.skipped,
    };
  }, on);
}
(async () => {
  try {
    for (let i = 0; i < 100 && !log.includes('QUB3 server on'); i++) await new Promise(r => setTimeout(r, 100));
    assert.match(log, /QUB3 server on/);
    browser = await launchBrowser({
      headless: true,
      executablePath: browserExecutable,
      args: ['--enable-webgl', '--disable-frame-rate-limit', '--disable-gpu-vsync'],
    });
    const session = await browser.newBrowserCDPSession();
    hardware = await session.send('SystemInfo.getInfo');
    hardware.browser = await browser.version();
    const page = await browser.newPage({ viewport: { width: 1280, height: 720 }, deviceScaleFactor: 1 });
    page.on('pageerror', e => errors.push(e.message));
    page.on('console', m => {
      if (m.type() === 'error') errors.push({ message: m.text(), location: m.location() });
    });
    page.on('response', r => {
      if (r.status() >= 400) console.log('HTTP ' + r.status() + ' ' + r.url());
    });
    await page.addInitScript(token => {
      let seed = 321;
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
          set: { quality: 'high', cockpit: false, scale: 1, aa: true, dynRes: false, fpsCap: 0, master: 0, music: 0 },
        }),
      );
    }, token);
    await page.route('**/favicon.ico', r => r.fulfill({ status: 204, body: '' }));
    await page.route('**/download/QUB3-win-x64.zip', r => r.fulfill({ status: 200, body: '' }));
    await page.goto('http://127.0.0.1:8364/play');
    await page.waitForFunction(() => window.__q3?.P?.alive && __q3.G.sector === 'haven', null, { timeout: 60000 });
    // Exercise the actual networked pilot and draw loop before setting up repeatable pixel comparisons.
    await page.keyboard.down('KeyW');
    await page.keyboard.down('ShiftLeft');
    await page.waitForFunction(() => __q3.P.vel.length() > 25);
    await page.keyboard.up('ShiftLeft');
    await page.keyboard.up('KeyW');
    for (const enhanced of [true, false]) {
      await page.evaluate(enabled => __q3.setVisualMode(enabled, false), enhanced);
      for (const quality of ['low', 'medium', 'high']) {
        await page.evaluate(level => {
          __q3.me.set.quality = level;
        }, quality);
        for (const cockpit of [false, true]) {
          if ((await page.evaluate(() => __q3.me.set.cockpit)) !== cockpit) await page.keyboard.press('KeyV');
          await page.waitForFunction(cockpit => __q3.COCK.visible === cockpit, cockpit);
          const sample = await page.evaluate(async cockpit => {
            const q = __q3,
              start = q.P.pos.clone(),
              previous = start.clone(),
              frames = [];
            let update = q.VIS_SHADOW.updates,
              refreshes = 0;
            const deadline = performance.now() + 5000;
            // Uncapped compositor callbacks can run several times between physics ticks.
            // Inspect each new shadow map for which the pilot has actually changed position.
            while (frames.length < 6 && performance.now() < deadline) {
              await new Promise(requestAnimationFrame);
              if (q.VIS_SHADOW.updates === update) continue;
              update = q.VIS_SHADOW.updates;
              refreshes++;
              if (previous.distanceToSquared(q.P.pos) < 1e-8) continue;
              previous.copy(q.P.pos);
              const body = q.P.mesh.children[0];
              const casters = q.VIS_SHADOW.casters.filter(
                m => m === body || m.geometry === q.P.mesh.userData.visualShip.body,
              );
              frames.push(
                q.sun.castShadow &&
                  casters.some(
                    m =>
                      m.castShadow &&
                      m.layers.test(q.sun.shadow.camera.layers) &&
                      m.layers.test(q.cam.layers) !== cockpit,
                  ) &&
                  q.P.mesh.visible !== cockpit,
              );
            }
            const clearance = Math.min(...q.G.field.map(rock => rock.c.distanceTo(q.P.pos) - rock.r - q.P.r));
            return {
              frames,
              refreshes,
              travel: q.P.pos.distanceTo(start),
              speed: q.P.vel.length(),
              clearance,
              sector: q.G.sector,
            };
          }, cockpit);
          const context = JSON.stringify({ enhanced, quality, cockpit, ...sample });
          assert.equal(sample.sector, 'haven');
          assert.equal(sample.frames.length, 6, context);
          assert.ok(sample.travel > 0 && sample.clearance > 0, context);
          assert.ok(sample.frames.every(Boolean), context);
          checks.push({ movingPilot: { enhanced, quality, cockpit, ...sample } });
        }
      }
    }
    await page.evaluate(async () => {
      const q = __q3;
      __pauseFrames = true;
      await new Promise(r => setTimeout(r, 80));
      q.N.noRetry = true;
      q.N.ws.onclose = null;
      q.N.ws.onmessage = null;
      q.N.ws.close();
      q.G.state = 'match';
      q.G.t = 0;
      q.G.released = true;
      q.me.set.cockpit = false;
      q.COCK.visible = false;
      q.preview.visible = false;
      for (const s of q.G.ships) {
        s.mesh.visible = false;
        s.trail.l.visible = false;
        s.shimmer.visible = false;
      }
      const ship = q.P.mesh;
      window.__shadowShip = ship;
      window.__rockScene = sector => {
        q.G.sector = sector;
        q.buildHaven(sector, [], []);
        const a = q.G.field.filter(a => !a.hulk).sort((a, b) => b.n - a.n)[0];
        window.__shadowRock = a;
        // A real generated rock's upper surface, with a real ship sunward of it.
        let best = -Infinity,
          point;
        for (let i = 0; i < a.n; i++) {
          const j = i * 4,
            x = a.vox[j],
            y = a.vox[j + 1],
            z = a.vox[j + 2];
          const score = y - Math.hypot(x, z) * 0.4;
          if (score > best) {
            best = score;
            point = new THREE.Vector3(x, y + 0.5, z).multiplyScalar(QUB3.AST_V).add(a.c);
          }
        }
        window.__shadowPoint = point;
        ship.visible = true;
        ship.position.copy(point).addScaledVector(q.VIS_SHADOW.direction, 10);
        ship.rotation.set(0.2, 0.4, 0.15);
        q.P.pos.copy(ship.position);
        q.P.vpos.copy(q.P.pos);
        q.cam.position.copy(point).add(new THREE.Vector3(20, 28, 33));
        q.cam.lookAt(point);
        q.cam.fov = 48;
        q.cam.updateProjectionMatrix();
        for (let i = 0; i < 250; i++) q.rockTick();
        q.VIS_SHADOW.last = -Infinity;
      };
      __rockScene('haven');
      q.setVisualMode(true, false);
      q.setVisualFeature('bloom', false);
      q.setVisualFeature('combat', false);
      q.setVisualFeature('atmosphere', false);
    });
    for (const sector of ['haven', 'drift', 'rim']) {
      await page.evaluate(sector => __rockScene(sector), sector);
      await page.evaluate(() => __q3.setVisualFeature('shadows', false));
      const off = await capture(page, sector + '-off');
      await page.evaluate(() => __q3.setVisualFeature('shadows', true));
      const on = await capture(page, sector + '-on');
      const delta = await difference(page, off, on);
      assert.ok(delta.darker > 100, sector + ' visible shadow difference: ' + JSON.stringify(delta));
      const state = await page.evaluate(() => {
        const q = __q3;
        return {
          sun: q.sun.castShadow,
          pad: q.VIS.shadowPad,
          ship: __shadowShip.children[0].castShadow,
          rocks: q.VIS_SHADOW.casters.filter(m => m.userData.visualSurface).length,
          map: q.sun.shadow.map.width,
          center: q.VIS_SHADOW.center.toArray(),
          player: q.P.pos.toArray(),
        };
      });
      assert.ok(state.sun && state.ship && state.rocks > 0);
      assert.equal(state.pad, -1);
      assert.ok(Math.hypot(...state.center.map((n, i) => n - state.player[i])) < 1);
      checks.push({ sector, delta, ...state });
    }
    // Compare the same sunlit rock from inside the real pilot's ship with only its shadow removed.
    for (const enhanced of [false, true]) {
      await page.evaluate(enabled => {
        const q = __q3;
        __rockScene('haven');
        q.setVisualMode(enabled, false);
        q.me.set.cockpit = true;
        q.P.vq.setFromRotationMatrix(new THREE.Matrix4().lookAt(q.P.vpos, __shadowPoint, new THREE.Vector3(0, 1, 0)));
        q.P.mesh.quaternion.copy(q.P.vq);
        q.P.mesh.visible = false;
        q.camUpdate(1);
        q.cockpitInstruments();
        q.P.hid = true;
        q.VIS_SHADOW.last = -Infinity;
      }, enhanced);
      const clear = await capture(page, 'piloted-cockpit-' + enhanced + '-clear');
      await page.evaluate(() => {
        __q3.P.hid = false;
        __q3.VIS_SHADOW.last = -Infinity;
      });
      const shadowed = await capture(page, 'piloted-cockpit-' + enhanced + '-shadow');
      const delta = await difference(page, clear, shadowed);
      assert.ok(
        delta.darker > 30,
        'pilot casts onto visible asteroid in cockpit: ' + JSON.stringify({ enhanced, delta }),
      );
      checks.push({ cockpitAsteroidPixels: { enhanced, ...delta } });
    }
    await page.evaluate(() => {
      const q = __q3;
      q.me.set.cockpit = false;
      q.COCK.visible = false;
      __rockScene('rim');
    });
    // Real asteroid rebuilding must keep shadow participation through mining and LOD.
    const mining = await page.evaluate(() => {
      const q = __q3,
        a = __shadowRock,
        old = new Set([...a.chunks.values()].flatMap(g => g.children)),
        vi = 0;
      q.G.mined.set(a.id, new Set([vi]));
      q.astTouch(a, vi);
      for (let i = 0; i < 80; i++) q.rockTick();
      q.VIS_SHADOW.last = -Infinity;
      q.visualRender();
      const fresh = [...a.chunks.values()]
        .flatMap(g => g.children)
        .filter(m => !old.has(m) && m.material.isMeshLambertMaterial);
      const mined = fresh.length > 0 && fresh.every(m => m.userData.visualSurface && m.receiveShadow);
      q.cam.position.copy(a.c).addScalar(5000);
      q.rockTick();
      q.VIS_SHADOW.last = -Infinity;
      q.visualRender();
      const coarse =
        !a.fine && a.coarse.visible && a.coarse.children.some(m => m.userData.visualSurface && m.receiveShadow);
      q.cam.position.copy(__shadowPoint).add(new THREE.Vector3(20, 28, 33));
      for (let i = 0; i < 250; i++) q.rockTick();
      q.VIS_SHADOW.last = -Infinity;
      q.visualRender();
      return { mined, coarse, fine: a.fine.visible && a.fine.children.some(g => g.children.some(m => m.castShadow)) };
    });
    assert.deepEqual(mining, { mined: true, coarse: true, fine: true });
    checks.push({ mining });
    // Isolate self-shadow pixels on the actual ship from all asteroid receivers.
    await page.evaluate(() => {
      const q = __q3;
      window.__surfaceVisibility = [];
      q.scene.traverse(m => {
        if (m.userData.visualSurface) {
          __surfaceVisibility.push([m, m.visible]);
          m.visible = false;
        }
      });
      q.cam.position.copy(__shadowShip.position).add(new THREE.Vector3(7, 6, 11));
      q.cam.lookAt(__shadowShip.position);
      q.setVisualFeature('shadows', false);
    });
    const shipOff = await capture(page, 'ship-self-off');
    await page.evaluate(() => __q3.setVisualFeature('shadows', true));
    const shipOn = await capture(page, 'ship-self-on');
    const shipDelta = await difference(page, shipOff, shipOn);
    assert.ok(shipDelta.darker > 30, 'ship self-shadow pixels ' + JSON.stringify(shipDelta));
    checks.push({ shipSelfShadow: shipDelta });
    await page.evaluate(() => {
      for (const [m, v] of __surfaceVisibility) m.visible = v;
      __rockScene('haven');
    });
    for (const quality of ['low', 'medium', 'high']) {
      await page.evaluate(quality => {
        __q3.me.set.quality = quality;
        for (let i = 0; i < 150; i++) __q3.rockTick();
      }, quality);
      for (let round = 0; round < 3; round++)
        for (const on of round % 2 ? [true, false] : [false, true])
          rows.push({ quality, round, ...(await sample(page, on)) });
      const budget = await page.evaluate(() => {
        const q = __q3;
        q.setVisualFeature('shadows', true);
        q.visualRender();
        const s = q.VIS_SHADOW,
          c = q.VIS_SHADOW_LEVELS[q.me.set.quality];
        const start = s.updates;
        for (let i = 0; i < 8; i++) q.visualShadow();
        return {
          map: q.sun.shadow.map.width,
          calls: s.calls,
          triangles: s.triangles,
          cfg: c,
          updates: s.updates - start,
        };
      });
      assert.equal(budget.map, budget.cfg.map);
      assert.ok(budget.calls <= budget.cfg.calls && budget.triangles <= budget.cfg.triangles);
      assert.equal(budget.updates, 0);
      checks.push({ quality, budget });
    }
    // Stress: a nearby fleet plus real rocks. Bounds must hold under overload.
    const stress = await page.evaluate(() => {
      const q = __q3,
        group = new THREE.Group();
      q.scene.add(group);
      for (let i = 0; i < 80; i++) {
        const s = q.buildShip(QUB3.cleanLo({ hull: 'fighter' }), 0x3ee8d2);
        s.position.copy(q.P.pos).add(new THREE.Vector3((i % 8) * 7 - 28, Math.floor(i / 8) * 5, 20));
        group.add(s);
      }
      q.me.set.quality = 'low';
      q.VIS_SHADOW.last = -Infinity;
      q.visualRender();
      const s = q.VIS_SHADOW,
        c = q.VIS_SHADOW_LEVELS.low,
        result = { calls: s.calls, triangles: s.triangles, skipped: s.skipped, cfg: c };
      q.scene.remove(group);
      return result;
    });
    assert.ok(stress.skipped > 0 && stress.calls <= stress.cfg.calls && stress.triangles <= stress.cfg.triangles);
    checks.push({ stress });
    const lifecycle = await page.evaluate(() => {
      const q = __q3,
        ship = __shadowShip,
        body = ship.children[0],
        original = body.material;
      body.material = q.MAT_CLOAK;
      q.VIS_SHADOW.last = -Infinity;
      q.visualRender();
      const cloak = body.material === q.MAT_CLOAK && !body.castShadow && !body.receiveShadow;
      body.material = original;
      q.P.pos.add(new THREE.Vector3(2000, 0, 0));
      q.visualRender();
      const jump = q.VIS_SHADOW.center.distanceTo(q.P.pos) < 1;
      const distant = !body.castShadow;
      q.P.pos.copy(ship.position);
      q.G.sector = 'hub';
      q.buildHaven('hub', [], []);
      q.P.pos.set(0, 12, 540);
      ship.position.copy(q.P.pos);
      q.cam.position.set(30, 35, 580);
      q.cam.lookAt(q.P.pos);
      q.visualRender();
      const pad = q.VIS.shadowPad === 0 && q.sun.castShadow;
      q.P.pos.set(0, 500, 2000);
      ship.position.copy(q.P.pos);
      q.visualRender();
      const hubFlight = q.VIS.shadowPad === -1 && q.sun.castShadow && body.castShadow;
      q.G.sector = 'arena';
      q.buildRocks(1234);
      q.P.pos.set(0, 0, 0);
      ship.position.copy(q.P.pos);
      q.visualRender();
      const arena = q.sun.castShadow && q.VIS_SHADOW.sector === 'arena' && body.castShadow;
      q.setVisualFeature('shadows', false);
      q.visualRender();
      const off = !q.sun.castShadow && q.VIS_SHADOW.casters.length === 0 && !body.receiveShadow;
      q.setVisualFeature('shadows', true);
      q.visualRender();
      const reenabled = q.sun.castShadow && body.castShadow;
      q.setVisualMode(false, false);
      q.visualRender();
      const baseline =
        q.R.shadowMap.enabled &&
        q.sun.castShadow &&
        body.receiveShadow &&
        body.geometry === ship.userData.visualShip.body;
      return { cloak, jump, distant, pad, hubFlight, arena, off, reenabled, baseline };
    });
    assert.ok(Object.values(lifecycle).every(Boolean), JSON.stringify(lifecycle));
    checks.push({ lifecycle });
    // Viewport changes and the cockpit overlay still use the same bounded map.
    await page.setViewportSize({ width: 960, height: 600 });
    await page.evaluate(() => {
      const q = __q3;
      q.G.sector = 'hub';
      q.buildHaven('hub', [], []);
      q.P.pos.set(0, 80, 590);
      q.P.vpos.copy(q.P.pos);
      q.setVisualMode(true, false);
      q.me.set.cockpit = true;
      q.camUpdate(1);
      q.cockpitInstruments();
      q.visualRender();
    });
    assert.deepEqual(await page.evaluate(() => [__q3.VIS.pipe.base.width, __q3.VIS.pipe.base.height]), [960, 600]);
    await capture(page, 'cockpit');
    checks.push('Cockpit and resize render without errors');
    assert.deepEqual(errors, []);
    assert.doesNotMatch(log, /handler error|match step error/);
    console.log(JSON.stringify({ passed: true, checks, rows }, null, 2));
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
          checks,
          rows,
          errors,
          note: 'Live moving pilot samples plus shadow-only off/on in frozen real game scenes at 1280x720. Three alternating rounds per quality; CPU submission and uncapped renderer throughput, not full gameplay FPS or physical handheld measurements.',
        },
        null,
        2,
      ),
    );
    fs.writeFileSync(path.join(out, 'hardware.json'), JSON.stringify(hardware, null, 2));
    fs.writeFileSync(path.join(out, 'server.log'), log);
  }
})();
