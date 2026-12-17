const fs = require('fs'),
  path = require('path'),
  assert = require('node:assert/strict'),
  { spawn } = require('child_process');
const { launchBrowser, browserExecutable, fixtureGraphics } = require('./test-support/browser.cjs');
const { ringPoint, clearBerthAngle } = require('./dock-pilot.cjs');
const out = path.resolve(__dirname, '../test-results'),
  db = path.join(out, 'landing-gear.json'),
  tokens = ['a'.repeat(48), 'b'.repeat(48)];
const base = n => ({
  callsign: n,
  named: true,
  picked: true,
  tutDone: false,
  tutOffer: false,
  owned: { hull: ['fighter'] },
  lo: { hull: 'fighter', wep: 'laser', wep2: 'laser', shd: 'refractor', gearPaint: n === 'QuietPilot0' ? 3 : -1 },
  rating: 1000,
  w: 0,
  l: 0,
  d: 0,
  matches: 0,
  credits: 0,
  up: {},
  cargo: { ferrite: 10 },
  vault: {},
  fit: {},
  skills: {},
  fitMoved: 1,
});
fs.writeFileSync(
  db,
  JSON.stringify({
    players: Object.fromEntries(tokens.map((t, i) => [t, base('QuietPilot' + i)])),
    bots: null,
    steam: {},
    bans: {},
  }),
);
const server = spawn(process.execPath, ['server.js'], {
  cwd: __dirname,
  windowsHide: true,
  env: {
    ...process.env,
    HOST: '127.0.0.1',
    PORT: '8116',
    ADMIN_PORT: '8117',
    QUB3_DATA: db,
    QUB3_LEDGER: path.join(out, 'landing-gear-ledger.jsonl'),
    QUB3_ACCOUNTS: 'off',
    STUB_OPEN: '1',
    QUB3_TEST: '1',
    PIRATES: '0',
    RIM_HUNTERS: '0',
  },
});
let log = '',
  browser;
server.stdout.on('data', d => (log += d));
server.stderr.on('data', d => (log += d));
const sleep = ms => new Promise(r => setTimeout(r, ms)),
  errors = [];
async function pilot(token) {
  const page = await browser.newPage({ viewport: { width: 1440, height: 1000 } });
  page.on('pageerror', e => errors.push(e.stack));
  await page.addInitScript(
    ({ token: t, graphics }) => {
      // Exercise unlocked controls only; never capture the host pointer.
      Element.prototype.requestPointerLock = () => Promise.reject(new Error('Pointer lock disabled in fixture'));
      localStorage.setItem('qub3_tok', JSON.stringify(t));
      localStorage.setItem(
        'qub3_me',
        JSON.stringify({
          set: graphics,
        }),
      );
    },
    {
      token,
      graphics: fixtureGraphics({
        quality: 'high',
        preset: 'high',
        scale: 1,
        aa: true,
        bgMute: false,
        music: 0,
        fpsCap: 60,
      }),
    },
  );
  await page.route('**/play', async route => {
    const response = await route.fetch();
    let html = await response.text();
    if (!html.includes('window.__q3')) {
      const tail = 'requestAnimationFrame(frame);\npreloadSectors(connect);\n';
      assert.ok(html.includes(tail));
      html = html.replace(
        tail,
        tail +
          'window.__q3={toggleEngine,toggleGear,buildShip,BK,BP,refreshBinds,setBind,nearbyEngines,get ENG(){return ENG},G,N,K,me,send,get P(){return P}};',
      );
      assert.ok(html.includes('updFx(dt);\n  camUpdate(dt);'));
      html = html.replace(
        'updFx(dt);\n  camUpdate(dt);',
        'updFx(dt);if(window.__q3&&window.__q3.view){cam.position.fromArray(window.__q3.view.p);cam.lookAt(...window.__q3.view.at)}else camUpdate(dt);',
      );
    }
    await route.fulfill({ response, body: html });
  });
  await page.goto('http://127.0.0.1:8116/play');
  try {
    await page.waitForFunction(() => window.__q3?.G.state === 'match', null, { timeout: 60000 });
  } catch (e) {
    console.log(
      'Pilot state',
      await page.evaluate(() => ({
        state: window.__q3?.G.state,
        connected: window.__q3?.N.ok,
        ws: window.__q3?.N.ws?.readyState,
        body: document.body.innerText.slice(-1200),
      })),
    );
    throw e;
  }
  await page.evaluate(() => {
    __q3.P.thr = 0;
  });
  return page;
}
async function tp(page, p) {
  await page.keyboard.down('x');
  await page.evaluate(p => {
    const q = __q3;
    q.G.engineOff = false;
    q.P.engineOff = false;
    q.P.thr = 0;
    q.send({ t: 'tp', p, q: [0, 0, 0, 1] });
  }, p);
  await page.waitForFunction(p => !__q3.P.engineOff && __q3.P.pos.distanceTo(new THREE.Vector3(...p)) < 5, p);
  await page.keyboard.up('x');
}
(async () => {
  for (let i = 0; i < 100 && !log.includes('QUB3 server on'); i++) await sleep(100);
  browser = await launchBrowser({
    headless: true,
    executablePath: browserExecutable,
    args: [
      '--enable-webgl',
      '--ignore-gpu-blocklist',
      '--autoplay-policy=no-user-gesture-required',
      '--disable-features=LocalNetworkAccessChecks',
    ],
  });
  const a = await pilot(tokens[0]),
    b = await pilot(tokens[1]),
    aid = await a.evaluate(() => __q3.P.id);
  assert.equal(await a.evaluate(() => __q3.BK.gear), 'KeyN');
  await tp(a, [0, 1400, 0]);
  await a.keyboard.press('n');
  await a.waitForFunction(() => __q3.P.gearDown && __q3.P.mesh.userData.gear.scale.y > 0.95);
  await b.waitForFunction(id => {
    const ship = __q3.G.byId.get(id);
    return ship?.gearDown && ship.mesh.userData.gear.children[0].material.color.getHex() === 0xc4313b;
  }, aid);
  assert.equal(await b.evaluate(() => __q3.P.mesh.userData.gear.children[0].material.color.getHex()), 0x8299a6);
  assert.equal(await a.evaluate(() => __q3.P.engineOff), false);
  await a.keyboard.press('y');
  await a.waitForFunction(() => __q3.P.engineOff);
  assert.equal(await a.evaluate(() => __q3.P.gearDown), true);
  await a.keyboard.press('n');
  await a.waitForFunction(() => !__q3.P.gearDown && !__q3.P.mesh.userData.gear.visible);
  await b.waitForFunction(id => !__q3.G.byId.get(id)?.gearDown, aid);
  assert.equal(await a.evaluate(() => __q3.P.engineOff), true);
  console.log('PASS N and Y independently toggle synchronized gear and engines, including outside the Hub');
  await b.close();
  await tp(a, ringPoint(clearBerthAngle()));
  await a.keyboard.press('y');
  await a.waitForFunction(() => __q3.P.engineOff && !__q3.P.gearDown);
  await a.waitForFunction(() => /lower gear/i.test(document.querySelector('#landinghint').textContent));
  const gearUpStep = await a.evaluate(() => __q3.N.seq);
  await a.waitForFunction(step => __q3.N.seq >= step + 30, gearUpStep);
  assert.equal(await a.evaluate(() => __q3.P.park), 0);
  await a.keyboard.press('n');
  await a.waitForFunction(() => __q3.P.park > 0);
  // Landing height converges in 60 Hz physics steps. Give the slow renderer
  // time to produce them while still bounding the simulated settling time.
  const parkStep = await a.evaluate(() => __q3.N.seq);
  const landing = await a.waitForFunction(
    step => {
      const { P, N, G } = __q3,
        t = G.hubSeconds,
        height = QUB3.hubDiscPos(0, t).y + QUB3.landingHeight(P.lo) - QUB3.hubDiscVel(0, t).y / 4;
      if (Math.abs(P.pos.y - height) < 0.5 || N.seq >= step + 150)
        return { y: P.pos.y, height, parked: P.park, steps: N.seq - step, hubSeconds: t, clockOffsetMs: N.off };
    },
    parkStep,
    { timeout: process.env.QUB3_SOFTWARE_WEBGL === '1' ? 90000 : 30000 },
  );
  const settled = await landing.jsonValue();
  await a.waitForFunction(() => !document.querySelector('#landinghint').textContent);
  assert.ok(settled.parked > 0 && Math.abs(settled.y - settled.height) < 0.5, JSON.stringify(settled));
  assert.equal(await a.evaluate(() => __q3.G.gearDown), true);
  await a.evaluate(() => {
    const p = __q3.P.pos;
    __q3.view = { p: [p.x + 8, p.y + 5, p.z + 12], at: p.toArray() };
  });
  await sleep(500);
  await a.screenshot({ path: path.join(out, 'short-landing-gear.png') });
  await a.keyboard.press('y');
  await a.waitForFunction(() => !!__q3.P.park && !__q3.P.engineOff);
  assert.equal(await a.evaluate(() => __q3.P.gearDown), true);
  await a.keyboard.press('n');
  await a.waitForFunction(() => !__q3.P.gearDown);
  await a.waitForFunction(() => !__q3.P.park);
  console.log('PASS gear required to dock, engine restart while docked, and gear-up departure');
  const geometry = await a.evaluate(() => {
    const results = [];
    for (const hull of Object.keys(QUB3.HULLS))
      for (const skin of ['', ...QUB3.SKINS]) {
        const lo = { ...QUB3.DEFLO, hull, skin },
          mesh = __q3.buildShip(lo, 0xffffff),
          r = QUB3.HULLS[hull].r,
          size = mesh.scale.y,
          gear = mesh.userData.gear;
        mesh.children[0].geometry.computeBoundingBox();
        const min = mesh.children[0].geometry.boundingBox.min.y;
        const leg = gear.children[0],
          foot = gear.children[1],
          sole = (foot.position.y - foot.scale.y / 2) * size,
          oldTop = Math.max(-r * 0.75, Math.min(r * 0.2, min * 0.7)),
          oldLength = oldTop + r * 0.94;
        results.push({
          hull,
          skin,
          clearance: QUB3.landingHeight(lo) + min * size,
          contact: sole + QUB3.landingHeight(lo),
          ratio: leg.scale.y / oldLength,
        });
      }
    return results;
  });
  for (const g of geometry) {
    assert.ok(g.clearance > 0, JSON.stringify(g));
    assert.ok(Math.abs(g.contact) < 1e-6, JSON.stringify(g));
    assert.ok(g.ratio < 0.85, JSON.stringify(g));
  }
  console.log(
    'PASS all 112 hull/cosmetic combinations have shorter legs, hull clearance and matching pad contact; length ratios',
    Math.min(...geometry.map(g => g.ratio)),
    Math.max(...geometry.map(g => g.ratio)),
  );
  const bindingsFor = saved =>
    a.evaluate(saved => {
      __q3.me.set.binds = saved;
      __q3.refreshBinds();
      return [__q3.BK.engine, __q3.BK.brake];
    }, saved);
  assert.deepEqual(await bindingsFor({}), ['KeyY', 'KeyX']);
  assert.deepEqual(await bindingsFor({ engine: { k: 'KeyX' } }), ['KeyX', 'KeyY']);
  assert.deepEqual(await bindingsFor({ brake: { k: 'KeyY' } }), ['KeyX', 'KeyY']);
  assert.deepEqual(await bindingsFor({ engine: { k: 'KeyX' }, flare: { k: 'KeyY' } }), ['KeyX', '']);
  assert.deepEqual(await bindingsFor({ engine: { p: null }, brake: { k: '' } }), ['KeyY', '']);
  await a.evaluate(() => {
    __q3.me.set.binds.engine = { k: 'KeyN' };
    __q3.refreshBinds();
  });
  assert.equal(await a.evaluate(() => __q3.BK.engine), 'KeyN');
  assert.equal(await a.evaluate(() => __q3.BK.gear), 'KeyJ');
  await a.evaluate(() => {
    __q3.me.set.binds = {};
    __q3.refreshBinds();
    __q3.setBind('gear', 'k', 'KeyJ');
  });
  assert.equal(await a.evaluate(() => __q3.BK.gear), 'KeyJ');
  await a.keyboard.press('n');
  await sleep(150);
  assert.equal(await a.evaluate(() => __q3.G.gearDown), false);
  await a.keyboard.press('j');
  await a.waitForFunction(() => __q3.P.gearDown);
  await a.evaluate(() => dispatchEvent(new KeyboardEvent('keydown', { code: 'KeyJ', repeat: true })));
  assert.equal(await a.evaluate(() => __q3.G.gearDown), true);
  await a.keyboard.press('Enter');
  await a.locator('#chatin').fill('n j x y');
  assert.equal(await a.evaluate(() => __q3.G.gearDown), true);
  await a.keyboard.press('Escape');
  console.log('PASS custom bindings, occupied N fallback, held-key repeat and typing guards');
  assert.deepEqual(errors, []);
  assert.ok(!log.includes('match step error'));
})()
  .catch(e => {
    console.error(e);
    console.error(errors);
    process.exitCode = 1;
  })
  .finally(async () => {
    if (browser) await browser.close();
    server.kill();
    fs.writeFileSync(path.join(out, 'landing-gear-server.log'), log);
  });
