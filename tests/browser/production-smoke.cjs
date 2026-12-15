// Check the exact release HTML with no debug hook; use only the game's DOM controls.
const fs = require('fs'),
  path = require('path'),
  assert = require('assert/strict'),
  { spawn, spawnSync } = require('child_process');
const { launchBrowser, browserExecutable } = require('./test-support/browser.cjs');
const out = path.resolve(__dirname, '../test-results'),
  db = path.join(out, 'production-smoke.json');
spawnSync(process.execPath, ['fish-test.js', '--seed', db], { cwd: __dirname });
const server = spawn(process.execPath, ['server.js'], {
  cwd: __dirname,
  windowsHide: true,
  env: {
    ...process.env,
    HOST: '127.0.0.1',
    PORT: '8102',
    ADMIN_PORT: '8103',
    QUB3_DATA: db,
    QUB3_LEDGER: path.join(out, 'production-smoke-ledger.jsonl'),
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
const sleep = ms => new Promise(r => setTimeout(r, ms)),
  errors = [];
(async () => {
  for (let i = 0; i < 100 && !log.includes('QUB3 server on'); i++) await sleep(100);
  browser = await launchBrowser({
    headless: true,
    executablePath: browserExecutable,
    args: ['--enable-webgl', '--ignore-gpu-blocklist'],
  });
  const page = await browser.newPage({ viewport: { width: 1440, height: 1000 } });
  page.on('pageerror', e => errors.push(e.stack));
  await page.addInitScript(() => {
    localStorage.setItem('qub3_tok', JSON.stringify('f'.repeat(47) + '1'));
    localStorage.setItem(
      'qub3_me',
      JSON.stringify({ picked: true, set: { preset: 'high', quality: 'high', scale: 1, aa: true, fpsCap: 60 } }),
    );
  });
  await page.goto(
    'http://127.0.0.1:8102/play' +
      (process.argv.includes('--webgpu')
        ? '?renderer=webgpu'
        : process.argv.includes('--visuals')
          ? '?visuals=after'
          : ''),
  );
  await page.waitForFunction(() => !document.querySelector('#haven').disabled, { timeout: 60000 });
  assert.equal(await page.evaluate(() => typeof window.__q3), 'undefined');
  await page.evaluate(() => document.querySelector('#haven').click());
  await page.waitForSelector('#hud.on');
  await page.evaluate(() => document.querySelector('[data-go="station"]').click());
  assert.equal(await page.locator('#station').isVisible(), false);
  await page.keyboard.press('Escape');
  await page.locator('#menu.on').waitFor();
  const hangar = page.locator('#menu [data-go="hangar"]');
  assert.equal(await hangar.isVisible(), true);
  assert.equal(await hangar.isDisabled(), true);
  assert.equal(await page.locator('#dock-services-hint').isVisible(), true);
  await page.evaluate(() => document.querySelector('[data-go="skills"]').click());
  await page.locator('[data-skill="fishing"]').click();
  assert.equal(await page.locator('.flgrid .fl').count(), 36);
  await page.screenshot({ path: path.join(out, 'production-fish-log.png') });
  await page.evaluate(() => document.querySelector('#opensettings').click());
  await page.locator('[data-tab=video]').click();
  assert.match(await page.locator('#setbody').innerText(), /Renderer: WebGL/);
  assert.equal(await page.locator('#setbody a').count(), 0);
  assert.equal(await page.locator('[data-visuals]').isChecked(), true);
  await page.keyboard.press('F8');
  assert.equal(await page.locator('[data-visuals]').isChecked(), true);
  assert.doesNotMatch(await page.locator('#setbody').innerText(), /F8|BEFORE|AFTER|comparison/);
  await page.locator('[data-set=showFps]').check();
  await page.waitForTimeout(1100);
  assert.doesNotMatch(await page.locator('#fps').innerText(), /BEFORE|AFTER/);
  if (process.argv.includes('--visuals')) {
    assert.equal(await page.locator('[data-visuals]').isChecked(), true);
    await page.locator('[data-visuals]').uncheck();
    await page.waitForTimeout(200);
    assert.equal(await page.locator('[data-visuals]').isChecked(), false);
    await page.locator('[data-visuals]').check();
    await page.waitForTimeout(500);
    await page.screenshot({ path: path.join(out, 'production-enhanced.png') });
  }
  assert.deepEqual(errors, []);
  console.log(
    'PASS production client loads, locks airborne station access and all 36 collection entries; no debug hooks or browser errors',
  );
  fs.writeFileSync(path.join(out, 'production-smoke.log'), 'ALL PASS\n');
})()
  .catch(e => {
    console.error(e);
    process.exitCode = 1;
    fs.writeFileSync(path.join(out, 'production-smoke.log'), String(e) + '\n' + errors.join('\n'));
  })
  .finally(async () => {
    if (browser) await browser.close();
    server.kill();
    fs.writeFileSync(path.join(out, 'production-smoke-server.log'), log);
  });
