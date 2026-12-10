// Deterministic render comparisons in the runner's disposable source fixture.
const fs = require('node:fs'),
  path = require('node:path'),
  assert = require('node:assert/strict'),
  { spawn } = require('node:child_process');
const { launchBrowser, browserExecutable } = require('./test-support/browser.cjs');
const revision = require('three').REVISION;
const out = path.resolve(__dirname, '../test-results/three-r' + revision);
fs.mkdirSync(out, { recursive: true });
const server = spawn(process.execPath, ['server.js'], {
  cwd: __dirname,
  windowsHide: true,
  env: {
    ...process.env,
    HOST: '127.0.0.1',
    PORT: '8198',
    ADMIN_PORT: '8199',
    QUB3_DATA: path.join(out, 'players.json'),
    QUB3_LEDGER: path.join(out, 'ledger.jsonl'),
    QUB3_ACCOUNTS: 'off',
    STUB_OPEN: '1',
    PIRATES: '0',
    RIM_HUNTERS: '0',
  },
});
let browser,
  log = '';
const errors = [],
  results = [];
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
    for (const quality of ['high', 'low']) {
      const page = await browser.newPage({ viewport: { width: 960, height: 600 } });
      page.on('pageerror', e => errors.push(e.message));
      page.on('console', m => {
        if (m.type() === 'error' || (/THREE/.test(m.text()) && m.type() === 'warning'))
          errors.push(m.text() + ' ' + m.location().url);
      });
      await page.addInitScript(quality => {
        let seed = 123456;
        Math.random = () => {
          seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0;
          return seed / 4294967296;
        };
        // Freeze animation, network and time-dependent effects; render the actual game world manually.
        window.requestAnimationFrame = () => 0;
        localStorage.setItem(
          'qub3_me',
          JSON.stringify({
            set: { preset: quality, quality, scale: 1, aa: quality === 'high', dynRes: false, music: 0 },
          }),
        );
      }, quality);
      await page.route('**/favicon.ico', route => route.fulfill({ status: 204, body: '' }));
      await page.route('**/download/QUB3-win-x64.zip', route => route.fulfill({ status: 200, body: '' }));
      // This suite uses the auth stub, which deliberately has no media routes.
      // Render the tracked assets; hub-skybox separately checks real HTTP serving.
      for (const asset of ['qub3testskybox3-v1.jpg', 'qub3-starbox-v1.png'])
        await page.route('**/media/' + asset, route =>
          route.fulfill({ path: path.join(__dirname, 'public/media', asset) }),
        );
      await page.goto('http://127.0.0.1:8198/play');
      await page.waitForFunction(() => window.__q3?.R, null, { polling: 100, timeout: 30000 });
      assert.equal(await page.evaluate(() => THREE.REVISION), revision);
      for (const [name, position, target] of [
        ['arena', [130, 95, 170], [0, 0, 0]],
        ['hub', [1800, 1000, 1800], [0, 0, 0]],
        ['haven', [240, 282, -1225], [0, 0, 0]],
        ['drift', [500, 300, 650], [0, 0, 0]],
        ['rim', [500, 300, 650], [0, 0, 0]],
        ['ships', [0, 30, 65], [0, 0, 0]],
        ['garden', [0, 24, 48], [0, 0, 0]],
      ]) {
        const result = await page.evaluate(
          ({ name, position, target }) => {
            const q = __q3;
            q.N.ws?.close();
            const gallery = name === 'ships' || name === 'garden';
            let scene = q.scene;
            if (gallery) {
              q.sectorLook(null);
              scene = new THREE.Scene();
              scene.background = new THREE.Color(0x080d18);
              q.scene.children.filter(o => o.isLight).forEach(o => scene.add(o.clone()));
              const items = name === 'ships' ? Object.keys(QUB3.HULLS) : QUB3.SKINS;
              items.forEach((item, i) => {
                const lo = QUB3.cleanLo(name === 'ships' ? { hull: item } : { hull: 'fighter', skin: item }),
                  ship = q.buildShip(lo, 0x3ee8d2);
                ship.position.set(
                  ((i % 4) - 1.5) * 14,
                  0,
                  (Math.floor(i / 4) - (Math.ceil(items.length / 4) - 1) / 2) * 16,
                );
                ship.rotation.y = 0.55;
                ship.userData.gear.visible = true;
                ship.userData.gear.scale.y = 1;
                scene.add(ship);
              });
            } else if (name !== 'arena') {
              q.G.sector = name;
              q.buildHaven(name, [], []);
            }
            q.cam.position.fromArray(position);
            q.cam.lookAt(...target);
            q.cam.aspect = 960 / 600;
            q.cam.updateProjectionMatrix();
            if (!gallery) for (let i = 0; i < 150; i++) q.rockTick();
            q.R.setPixelRatio(1);
            q.R.setSize(960, 600, false);
            q.R.render(scene, q.cam);
            return {
              image: q.R.domElement.toDataURL(),
              calls: q.R.info.render.calls,
              triangles: q.R.info.render.triangles,
              revision: THREE.REVISION,
            };
          },
          { name, position, target },
        );
        assert.ok(result.calls > 0 && result.triangles > 0, name + ' draws geometry');
        fs.writeFileSync(
          path.join(out, name + '-' + quality + '.png'),
          Buffer.from(result.image.split(',')[1], 'base64'),
        );
        delete result.image;
        results.push({ name, quality, ...result });
      }
      await page.close();
    }
    const unsupported = await browser.newPage();
    await unsupported.addInitScript(() => {
      const getContext = HTMLCanvasElement.prototype.getContext;
      HTMLCanvasElement.prototype.getContext = function (kind, ...args) {
        return /^webgl/.test(kind) ? null : getContext.call(this, kind, ...args);
      };
    });
    await unsupported.route('**/download/QUB3-win-x64.zip', route => route.fulfill({ status: 200, body: '' }));
    await unsupported.goto('http://127.0.0.1:8198/play');
    await unsupported.waitForFunction(() => document.body.textContent.includes('3D graphics require WebGL 2'), null, {
      timeout: 30000,
    });
    assert.equal(await unsupported.evaluate(() => __q3.R), null);
    await unsupported.close();
    assert.deepEqual(errors, []);
    assert.doesNotMatch(log, /handler error|match step error/);
    console.log(JSON.stringify({ passed: true, revision, results }, null, 2));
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
      JSON.stringify({ passed: !process.exitCode, revision, errors, results }, null, 2),
    );
    fs.writeFileSync(path.join(out, 'server.log'), log);
  }
})();
