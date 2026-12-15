// Exercise the production client against an isolated local server and player database.
const fs = require('fs'),
  path = require('path'),
  assert = require('node:assert/strict'),
  { spawn } = require('child_process');
const { launchBrowser, browserExecutable, fixtureGraphics } = require('./test-support/browser.cjs');
const out = path.resolve(__dirname, '../test-results'),
  db = path.join(out, 'hub-startup.json');
fs.mkdirSync(out, { recursive: true });
const cases = [
  { name: 'optional tutorial', tutDone: false, tutOffer: false },
  { name: 'veteran offer', tutDone: true, tutOffer: true },
  { name: 'returning pilot', tutDone: true, tutOffer: false },
  { name: 'first pilot name', tutDone: false, tutOffer: false, named: false },
];
const players = Object.fromEntries(
  cases.map((c, i) => {
    c.token = String(i + 1).repeat(48);
    return [
      c.token,
      {
        callsign: 'HubPilot' + i,
        named: true,
        picked: true,
        owned: { hull: ['fighter'] },
        lo: { hull: 'fighter', wep: 'laser', wep2: 'laser', shd: 'refractor' },
        rating: 1000,
        w: 0,
        l: 0,
        d: 0,
        matches: 0,
        credits: 0,
        up: {},
        cargo: {},
        vault: {},
        fit: {},
        skills: {},
        fitMoved: 1,
        ...c,
      },
    ];
  }),
);
fs.writeFileSync(db, JSON.stringify({ players, bots: null, steam: {}, bans: {} }));
const server = spawn(process.execPath, ['server.js'], {
  cwd: __dirname,
  windowsHide: true,
  env: {
    ...process.env,
    HOST: '127.0.0.1',
    PORT: '8112',
    ADMIN_PORT: '8113',
    QUB3_DATA: db,
    QUB3_LEDGER: path.join(out, 'hub-startup-ledger.jsonl'),
    QUB3_ACCOUNTS: 'off',
    STUB_OPEN: '1',
    QUB3_TEST: '0',
    PIRATES: '0',
    RIM_HUNTERS: '0',
  },
});
let log = '',
  browser;
server.stdout.on('data', d => (log += d));
server.stderr.on('data', d => (log += d));
const sleep = ms => new Promise(r => setTimeout(r, ms));
(async () => {
  for (let i = 0; i < 100 && !log.includes('QUB3 server on'); i++) await sleep(100);
  assert.ok(log.includes('QUB3 server on'), 'local server starts');
  browser = await launchBrowser({
    headless: true,
    executablePath: browserExecutable,
    args: ['--enable-webgl', '--ignore-gpu-blocklist'],
  });
  for (const [i, c] of cases.entries()) {
    const context = await browser.newContext({ viewport: { width: 1440, height: 900 } }),
      page = await context.newPage(),
      errors = [];
    let mode = null,
      state = null;
    page.on('pageerror', e => errors.push(e.message));
    page.on('websocket', ws =>
      ws.on('framereceived', ({ payload }) => {
        const m = JSON.parse(payload);
        if (m.t === 'match') mode = m.mode;
        if (m.t === 'm') state = m;
      }),
    );
    await page.addInitScript(
      ({ token, graphics }) => {
        localStorage.setItem('qub3_tok', JSON.stringify(token));
        localStorage.setItem('qub3_me', JSON.stringify({ picked: false, set: graphics }));
      },
      { token: c.token, graphics: fixtureGraphics({ preset: 'low', quality: 'low', scale: 1, aa: false, fpsCap: 60 }) },
    );
    await page.goto('http://127.0.0.1:8112/play');
    if (c.named === false) {
      await page.waitForSelector('#pname.on', { timeout: 60000 });
      assert.equal(mode, null);
      assert.equal(await page.locator('.screen.on').count(), 0);
      await page.locator('#pnin').fill('FirstPilot');
      await page.locator('#pnin').press('Enter');
    }
    await page.waitForSelector('#hud.on', { timeout: 60000 });
    assert.equal(mode, 'hub', c.name + ' enters Hub without a menu click');
    assert.equal(await page.locator('.screen.on').count(), 0);
    assert.equal(await page.evaluate(() => typeof window.__q3), 'undefined');
    if (i === 0) {
      await page.waitForFunction(() => document.querySelector('#center').textContent.includes('Esc for menu'));
      await page.screenshot({ path: path.join(out, 'hub-startup-flight.png') });
      assert.ok(state, 'server reported starting position');
      const before = state;
      const moved = () => state.p.some((v, j) => Math.abs(v - before.p[j]) > 1);
      await page.keyboard.down('w');
      // The server advances this ship by client input commands. A software
      // renderer can take longer to produce one second of those inputs.
      const deadline = Date.now() + (process.env.QUB3_SOFTWARE_WEBGL === '1' ? 30000 : 5000);
      while ((!moved() || state.thr <= 0) && state.ack - before.ack < 60 && Date.now() < deadline) await sleep(50);
      const motion = {
        throttle: state.thr,
        moved: moved(),
        from: before.p,
        to: state.p,
        steps: state.ack - before.ack,
      };
      await page.keyboard.up('w');
      assert.ok(motion.throttle > 0, 'flight input works immediately: ' + JSON.stringify(motion));
      assert.ok(motion.moved, 'ship moves: ' + JSON.stringify(motion));
    }
    await page.keyboard.press('Escape');
    await page.waitForSelector('#menu.on.ov');
    const workshop = page.locator('#menu [data-go="station"]');
    assert.equal(await workshop.isVisible(), true);
    assert.equal(await workshop.isDisabled(), true);
    assert.equal(await workshop.locator('small').isVisible(), true);
    assert.equal(await page.locator('#dock-services-hint').isVisible(), true);
    await page.keyboard.press('Escape');
    await page.waitForFunction(() => !document.querySelector('.screen.on'));
    assert.deepEqual(errors, []);
    console.log('PASS ' + c.name + ': automatic Hub entry, Esc menu, dock guidance, resume');
    await context.close();
  }
  assert.ok(!log.includes('match step error'));
  console.log('ALL HUB STARTUP CHECKS PASS');
})()
  .catch(e => {
    console.error(e);
    process.exitCode = 1;
  })
  .finally(async () => {
    if (browser) await browser.close();
    server.kill();
    fs.writeFileSync(path.join(out, 'hub-startup-server.log'), log);
  });
