// Exercise the production client with real keyboard events and isolated local data.
const fs = require('fs'),
  path = require('path'),
  assert = require('assert/strict'),
  { spawn } = require('child_process');
const { launchBrowser, browserExecutable } = require('./test-support/browser.cjs');
const out = path.join(__dirname, 'test-results', 'escape-menu');
fs.mkdirSync(out, { recursive: true });
const db = path.join(out, 'players.json');
fs.writeFileSync(db, JSON.stringify({ players: {} }));
const server = spawn(process.execPath, ['server.js'], {
  cwd: __dirname,
  windowsHide: true,
  env: {
    ...process.env,
    HOST: '127.0.0.1',
    PORT: '8178',
    ADMIN_PORT: '8179',
    QUB3_DATA: db,
    QUB3_LEDGER: path.join(out, 'ledger.jsonl'),
    QUB3_ACCOUNTS: 'off',
    STUB_OPEN: '1',
    QUB3_TEST: '0',
    LOADOUT_TIME: '1',
    QUB3_SMTP_USER: '',
    QUB3_SMTP_PASS: '',
  },
});
let log = '',
  browser;
server.stdout.on('data', d => (log += d));
server.stderr.on('data', d => (log += d));
(async () => {
  for (let i = 0; i < 120 && !log.includes('QUB3 server on'); i++) await new Promise(r => setTimeout(r, 100));
  assert.match(log, /QUB3 server on/);
  browser = await launchBrowser({ headless: true, executablePath: browserExecutable });
  const p = await browser.newPage({ viewport: { width: 1440, height: 1000 } }),
    errors = [];
  p.on('pageerror', e => errors.push(e.message));
  await p.addInitScript(() => {
    window.captureRequests = 0;
    const original = Element.prototype.requestPointerLock;
    Element.prototype.requestPointerLock = function (...args) {
      window.captureRequests++;
      return original.apply(this, args);
    };
  });
  await p.goto('http://127.0.0.1:8178/play');
  await p.locator('#pnin').fill('EscapeCheck');
  await p.locator('#pnform button').click();
  await p.waitForFunction(() => !document.querySelector('#haven').disabled);
  await p.locator('#haven').click();
  await p.locator('#hud.on').waitFor();
  const on = id => p.locator('#' + id).evaluate(e => e.classList.contains('on'));
  const resumeEsc = async id => {
    const before = await p.evaluate(() => captureRequests);
    await p.keyboard.down('Escape');
    await p.keyboard.down('Escape');
    await p.waitForTimeout(250);
    assert.equal(await on(id), false, 'held Escape must leave the overlay closed');
    assert.equal(await p.evaluate(() => captureRequests), before, 'Escape must not request pointer lock');
    await p.keyboard.up('Escape');
    await p.waitForTimeout(250);
    assert.equal(await on(id), false, 'overlay must stay closed after keyup');
  };
  await p.keyboard.press('Escape');
  assert.equal(await on('menu'), true);
  await resumeEsc('menu');
  await p.keyboard.press('KeyW');
  await p.waitForFunction(() => !!document.pointerLockElement);
  await p.waitForTimeout(100);
  await p.keyboard.press('KeyY');
  // Programmatic release exercises the same browser pointerlockchange path as native Escape.
  await p.evaluate(() => document.exitPointerLock());
  await p.locator('#menu.on').waitFor();
  await resumeEsc('menu');
  await p.keyboard.press('Escape');
  await p.locator('[data-go="station"]').click();
  await p.keyboard.press('Escape');
  assert.equal(await on('station'), false);
  assert.equal(await on('menu'), true);
  await resumeEsc('menu');
  await p.keyboard.press('Escape');
  await p.locator('#haven').click();
  await p.waitForFunction(() => !!document.pointerLockElement);
  await p.waitForTimeout(100);
  assert.equal(await on('menu'), false);
  await p.evaluate(() => document.exitPointerLock());
  await p.locator('#menu.on').waitFor();
  await p.locator('#opensettings').click();
  await p.keyboard.press('Escape');
  assert.equal(await on('setov'), false);
  assert.equal(await on('menu'), true);
  await p.locator('#arenamenu summary').click();
  await p.locator('#practice').click();
  await p.waitForTimeout(4500);
  await p.keyboard.press('Escape');
  await p.locator('#pause.on').waitFor();
  await resumeEsc('pause');
  await p.keyboard.press('Escape');
  await p.locator('#pause.on').waitFor();
  await p.locator('#resume').click();
  assert.equal(await on('pause'), false);
  await p.waitForFunction(() => !!document.pointerLockElement);
  await p.waitForTimeout(100);
  assert.deepEqual(errors, []);
  assert.doesNotMatch(log, /handler error|match step error/);
  console.log(
    'PASS Escape resume, held-key repeats, native unlock path, station/settings back navigation, arena pause, mouse capture on flight key and Resume button',
  );
})()
  .catch(e => {
    console.error(e);
    process.exitCode = 1;
  })
  .finally(async () => {
    if (browser) await browser.close();
    server.kill();
    fs.writeFileSync(path.join(out, 'server.log'), log);
  });
