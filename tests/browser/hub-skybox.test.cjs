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
const paintings = {
  'hub': 'qub3-skybox-4-b9d05f58.jpg',
  'haven': 'qub3-skybox-1-starless-d0aab598.jpg',
  'drift': 'qub3-skybox-3-unsmooth-315aa31f.jpg',
  'rim': 'qub3-skybox-5-starless-5722bc71.jpg',
};
const assets = {
  'qub3-skybox-4-b9d05f58.jpg': '6e8099b127ddc34ce76bbadaa3d78d43daeefc4b75e35097afccf0869c069e3f',
  'qub3-skybox-1-starless-d0aab598.jpg': '642c8e69b3da84c890c8c9112eae6f8c3e7e3c737aedc2f01e72fffb97f56fb4',
  'qub3-skybox-3-unsmooth-315aa31f.jpg': 'd2532edb7d2ffd0019ac0cbe639bc142ad7d2af520507f84bb9696ec345f33f7',
  'qub3-skybox-5-starless-5722bc71.jpg': '39697fceb76ae49de02e3ef675710dcc15d56377bfec2e788456d6bd47d1ed2d',
  'qub3-starbox-v1.png': '75a2cef1271139dfabc51c6accfc9c210a65ac93c10eb85147e271dc62b13d25',
};
(async () => {
  for (let i = 0; i < 150 && !log.includes('QUB3 server on'); i++) {
    assert.equal(server.exitCode, null, log);
    await new Promise(r => setTimeout(r, 100));
  }
  assert.match(log, /QUB3 server on/);
  // The localhost renderer fixture is public; real account auth still gates its WebSocket.
  assert.equal((await fetch(base + '/play/', { redirect: 'manual' })).status, 200);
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
      __q3.scene.getObjectByName('Rotating starbox')?.material.uniforms.starMap.value?.image?.width > 0,
  );
  assert.equal(await page.evaluate(() => __q3.G.sector), 'hub');
  const skySize = await page.evaluate(() => ({
    width: __q3.scene.background.image.width,
    height: __q3.scene.background.image.height,
  }));
  assert.deepEqual(
    skySize,
    { width: Math.round((4096 * 2048) / 2458), height: 2048 },
    'panorama GPU allocation stays bounded',
  );
  const initialAngle = await page.evaluate(
    () => __q3.scene.getObjectByName('Rotating starbox').material.uniforms.angle.value,
  );
  await page.waitForFunction(
    angle => __q3.scene.getObjectByName('Rotating starbox').material.uniforms.angle.value !== angle,
    initialAngle,
  );
  for (const enhanced of [false, true]) {
    await page.evaluate(enabled => __q3.setVisualMode(enabled, false), enhanced);
    for (const sector of ['haven', 'drift', 'rim', null, 'hub']) {
      await page.evaluate(name => __q3.sectorLook(name), sector);
      await page.waitForFunction(file => __q3.scene.background?.name === file, paintings[sector || 'hub']);
      const state = await page.evaluate(() => ({
        stars: __q3.scene.getObjectByName('Rotating starbox').visible,
        height: __q3.scene.background.image.height,
        enhanced: __q3.VIS.active,
      }));
      assert.deepEqual(state, { stars: true, height: 2048, enhanced });
      if (sector && enhanced) await page.screenshot({ path: path.join(out, sector + '.png') });
    }
  }
  assert.deepEqual(errors, []);
  assert.equal(
    warnings.some(w => /panorama could not load|starbox could not load/i.test(w)),
    false,
  );

  // A missing painting leaves only the independently loaded star layer.
  await page.close();
  const fallback = await context.newPage();
  fallback.on('pageerror', e => errors.push(e.message));
  await fallback.route('**/media/*.jpg', route => route.fulfill({ status: 404, body: 'missing' }));
  await fallback.goto(base + '/play/');
  await fallback.waitForSelector('#hud.on', { timeout: 60000 });
  await fallback.waitForFunction(() => __q3.scene.getObjectByName('Rotating starbox').visible);
  assert.equal(await fallback.evaluate(() => __q3.scene.background), null);
  assert.ok(await fallback.locator('canvas').count());
  assert.deepEqual(errors, []);
  console.log(
    'PASS real media hashes/authentication, four painted panoramas and rotating stars, both graphics modes, sector isolation and missing-image fallback',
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
