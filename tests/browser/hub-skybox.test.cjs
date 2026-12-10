// Real authentication/media routes and renderer, with synthetic local account data only.
const fs = require('node:fs'),
  path = require('node:path'),
  crypto = require('node:crypto');
const assert = require('node:assert/strict');
const { spawn } = require('node:child_process');
const { launchBrowser, browserExecutable } = require('./test-support/browser.cjs');
const out = path.join(__dirname, 'test-results', 'hub-skybox');
fs.mkdirSync(out, { recursive: true });
const base = 'http://127.0.0.1:8400',
  cookie = crypto.randomBytes(32).toString('base64url');
const token = 'a'.repeat(48),
  now = Date.now();
fs.writeFileSync(
  path.join(out, 'testers.json'),
  JSON.stringify({ testers: [{ id: 'skytester', label: 'Sky fixture' }] }),
);
fs.writeFileSync(
  path.join(out, 'qub3.json'),
  JSON.stringify({
    players: { [token]: { callsign: 'SkyFixture', named: true, tutDone: true, lo: { hull: 'fighter' }, skills: {} } },
    accounts: { sky: { id: 'sky', user: 'skyfixture', pilot: token, named: true, tester: 'skytester' } },
    users: { skyfixture: 'sky' },
    sessions: { [crypto.createHash('sha256').update(cookie).digest('hex')]: { a: 'sky', exp: now + 864e5, at: now } },
  }),
);
const server = spawn(process.execPath, ['server.js'], {
  cwd: __dirname,
  windowsHide: true,
  env: {
    ...process.env,
    HOST: '127.0.0.1',
    PORT: '8400',
    ADMIN_PORT: '8401',
    QUB3_ACCOUNTS: 'on',
    QUB3_TEST: '0',
    QUB3_DATA: path.join(out, 'qub3.json'),
    QUB3_LEDGER: path.join(out, 'ledger.jsonl'),
    QUB3_SMTP_HOST: '',
    QUB3_SMTP_USER: '',
    QUB3_SMTP_PASS: '',
  },
});
let log = '',
  browser;
server.stdout.on('data', d => (log += d));
server.stderr.on('data', d => (log += d));
const errors = [],
  warnings = [];
const assets = {
  'qub3testskybox3-v1.jpg': 'fd92bddc0086184784e4db87769ff7e4528334e62f808b306f7fddc1153f3ead',
  'qub3-starbox-v1.png': '75a2cef1271139dfabc51c6accfc9c210a65ac93c10eb85147e271dc62b13d25',
};
(async () => {
  for (let i = 0; i < 150 && !log.includes('QUB3 server on'); i++) {
    assert.equal(server.exitCode, null, log);
    await new Promise(r => setTimeout(r, 100));
  }
  assert.match(log, /QUB3 server on/);
  assert.equal((await fetch(base + '/play/', { redirect: 'manual' })).status, 302);
  for (const [name, hash] of Object.entries(assets)) {
    const response = await fetch(base + '/media/' + name);
    assert.equal(response.status, 200);
    assert.match(response.headers.get('content-type'), /^image\//);
    assert.equal(
      crypto
        .createHash('sha256')
        .update(Buffer.from(await response.arrayBuffer()))
        .digest('hex'),
      hash,
    );
  }
  browser = await launchBrowser({
    headless: true,
    executablePath: browserExecutable,
    args: ['--enable-webgl', '--ignore-gpu-blocklist'],
  });
  const context = await browser.newContext({ viewport: { width: 1280, height: 800 } });
  context.setDefaultTimeout(30000);
  await context.addInitScript(() =>
    localStorage.setItem('qub3_me', JSON.stringify({ picked: true, set: { quality: 'low', fpsCap: 60, music: 0 } })),
  );
  await context.addCookies([{ name: 'qub3_sess', value: cookie, url: base, httpOnly: true, sameSite: 'Lax' }]);
  const page = await context.newPage();
  page.on('pageerror', e => errors.push(e.message));
  page.on('console', m => {
    if (m.type() === 'warning') warnings.push(m.text());
  });
  await page.goto(base + '/play/');
  await page.waitForSelector('#hud.on', { timeout: 60000 });
  await page.waitForFunction(
    () =>
      __q3.scene.background?.image?.width > 0 &&
      __q3.scene.getObjectByName('Hub rotating starbox')?.material.uniforms.starMap.value?.image?.width > 0,
  );
  assert.equal(await page.evaluate(() => __q3.G.sector), 'hub');
  const skySize = await page.evaluate(() => ({
    width: __q3.scene.background.image.width,
    height: __q3.scene.background.image.height,
  }));
  assert.deepEqual(skySize, { width: 3413, height: 2048 }, 'panorama GPU allocation stays bounded');
  const initialAngle = await page.evaluate(
    () => __q3.scene.getObjectByName('Hub rotating starbox').material.uniforms.angle.value,
  );
  await page.waitForFunction(
    angle => __q3.scene.getObjectByName('Hub rotating starbox').material.uniforms.angle.value !== angle,
    initialAngle,
  );
  for (const enhanced of [false, true]) {
    await page.evaluate(enabled => __q3.setVisualMode(enabled, false), enhanced);
    for (const sector of ['haven', 'drift', 'rim', 'hub']) {
      const state = await page.evaluate(name => {
        __q3.sectorLook(name);
        const stars = __q3.scene.getObjectByName('Hub rotating starbox');
        return { background: !!__q3.scene.background, stars: stars.visible, enhanced: __q3.VIS.active };
      }, sector);
      assert.deepEqual(state, { background: sector === 'hub', stars: sector === 'hub', enhanced });
    }
    await page.screenshot({ path: path.join(out, enhanced ? 'hub-enhanced.png' : 'hub-original.png') });
  }
  assert.deepEqual(errors, []);
  assert.equal(
    warnings.some(w => /skybox could not load|starbox could not load/i.test(w)),
    false,
  );

  // Missing media must retain a usable procedural sky rather than leave the background empty.
  await page.close();
  const fallback = await context.newPage();
  fallback.on('pageerror', e => errors.push(e.message));
  await fallback.route('**/media/qub3*', route => route.fulfill({ status: 404, body: 'fixture missing image' }));
  await fallback.goto(base + '/play/');
  await fallback.waitForSelector('#hud.on', { timeout: 60000 });
  const fallbackState = await fallback.evaluate(() => {
    __q3.sectorLook('hub');
    return {
      background: __q3.scene.background,
      stars: __q3.scene.getObjectByName('Hub rotating starbox').visible,
      procedural: __q3.scene.children.some(
        o => o.visible && (o.material === __q3.VIS_SKY_BASE || o.material === __q3.VIS_SKY),
      ),
    };
  });
  assert.equal(fallbackState.background, null);
  assert.equal(fallbackState.stars, false);
  assert.equal(fallbackState.procedural, true);
  // Read the rendered canvas as well: the fallback must still render without an exception.
  assert.ok(await fallback.locator('canvas').count());
  assert.deepEqual(errors, []);
  console.log(
    'PASS real media hashes/authentication, Hub panorama and rotating stars, both graphics modes, sector isolation and missing-image fallback',
  );
  fs.writeFileSync(path.join(out, 'result.json'), JSON.stringify({ passed: true, assets, errors, warnings }, null, 2));
})()
  .catch(e => {
    console.error(e);
    process.exitCode = 1;
  })
  .finally(async () => {
    if (browser) await browser.close();
    if (server.exitCode === null) {
      const ended = new Promise(r => server.once('exit', r));
      server.kill();
      await ended;
    }
    fs.writeFileSync(path.join(out, 'server.log'), log);
  });
