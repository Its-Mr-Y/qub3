const fs = require('fs'),
  path = require('path'),
  assert = require('assert/strict'),
  { spawn } = require('child_process');
const { launchBrowser, browserExecutable } = require('./test-support/browser.cjs');
const out = path.join(__dirname, 'test-results', 'first-session'),
  db = path.join(out, 'production-db.json');
fs.mkdirSync(out, { recursive: true });
fs.writeFileSync(db, JSON.stringify({ players: {} }));
const html = fs.readFileSync(path.join(__dirname, 'public/index.html'), 'utf8');
assert.ok(!html.includes('window.__q3'));
const server = spawn(process.execPath, ['server.js'], {
  cwd: __dirname,
  windowsHide: true,
  env: {
    ...process.env,
    HOST: '127.0.0.1',
    PORT: '8176',
    ADMIN_PORT: '8177',
    QUB3_DATA: db,
    QUB3_LEDGER: path.join(out, 'production-ledger.jsonl'),
    QUB3_ACCOUNTS: 'off',
    STUB_OPEN: '1',
    QUB3_TEST: '0',
    QUB3_SMTP_USER: '',
    QUB3_SMTP_PASS: '',
  },
});
let log = '',
  browser;
server.stdout.on('data', d => (log += d));
server.stderr.on('data', d => (log += d));
(async () => {
  for (let i = 0; i < 100 && !log.includes('QUB3 server on'); i++) await new Promise(r => setTimeout(r, 100));
  assert.match(log, /QUB3 server on/);
  browser = await launchBrowser({ headless: true, executablePath: browserExecutable });
  const p = await browser.newPage({ viewport: { width: 1440, height: 1000 } }),
    errors = [];
  p.on('pageerror', e => errors.push(e.message));
  await p.goto('http://127.0.0.1:8176/play');
  await p.locator('#pnin').fill('ProductionCheck');
  await p.locator('#pnform button').click();
  await p.waitForFunction(() => !document.querySelector('#haven').disabled);
  assert.equal(await p.evaluate(() => typeof window.__q3), 'undefined');
  await p.locator('[data-go="station"]').click();
  await p.locator('[data-stab="craft"]').click();
  assert.equal(await p.locator('[data-craft="rig1"]').isDisabled(), true);
  assert.match(await p.locator('#stnote').innerText(), /Hub/);
  for (const cat of ['weapons', 'modules', 'components', 'tools']) {
    await p.locator('[data-cfilter="' + cat + '"]').click();
    assert.ok((await p.locator('#stcraft .opt').count()) > 0);
  }
  await p.locator('#station [data-go="menu"]').click();
  await p.locator('#haven').click();
  await p.locator('#hud.on').waitFor();
  await p.keyboard.press('Escape');
  await p.locator('[data-go="station"]').click();
  await p.locator('[data-stab="equip"]').click();
  assert.equal(await p.locator('[data-fit="tool"]').isDisabled(), false);
  await p.screenshot({ path: path.join(out, 'production-station.png') });
  assert.deepEqual(errors, []);
  assert.doesNotMatch(log, /handler error|match step error/);
  console.log(
    'PASS exact production HTML, no debug hooks, optional exploration, every recipe category, station location restrictions, no runtime errors',
  );
  fs.writeFileSync(
    path.join(out, 'production-result.json'),
    JSON.stringify({ passed: true, build: /const BUILD='([^']+)'/.exec(html)[1], errors }, null, 2),
  );
})()
  .catch(e => {
    console.error(e);
    process.exitCode = 1;
  })
  .finally(async () => {
    if (browser) await browser.close();
    server.kill();
    fs.writeFileSync(path.join(out, 'production-server.log'), log);
  });
