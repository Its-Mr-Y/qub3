// Isolated integration/browser fixture; never reads production accounts or sends real mail.
const fs = require('fs'),
  path = require('path'),
  crypto = require('crypto'),
  assert = require('assert/strict'),
  { spawn } = require('child_process');
const { launchBrowser, browserExecutable } = require('./test-support/browser.cjs');
const out = path.join(__dirname, 'test-results');
fs.mkdirSync(out, { recursive: true });
const dir = fs.mkdtempSync(path.join(out, 'browser-')),
  base = 'http://127.0.0.1:8106',
  now = Date.now(),
  DB = { players: {}, accounts: {}, sessions: {}, users: {} },
  cookie = crypto.randomBytes(32).toString('base64url');
const labels = ['Astra', 'Moss', 'Orbit', 'tester-99'];
const registry = {
  testers: labels.map((label, i) => ({ id: i === 0 ? 't1' : i === 1 ? 't2' : 'fixture' + i, label })),
};
for (let i = 0; i < 3; i++) {
  const token = String(i + 1).repeat(48),
    id = 'account' + i,
    user = i === 0 ? 'mr_y-old' : i === 1 ? 'tester' : 'orbit';
  DB.accounts[id] = {
    id,
    user,
    tester: registry.testers[i].id,
    testerLabel: labels[i],
    pilot: token,
    named: true,
    created: now - 7 * 864e5,
    lastLogin: now - 3600e3,
  };
  DB.users[user] = id;
  DB.players[token] = {
    callsign: ['Starling', 'Mosswing', 'Orbit'][i],
    rating: 1248 + i * 110,
    w: 7 + i,
    l: 3,
    d: 0,
    matches: 10 + i,
    kills: 38 + i * 9,
    deaths: 16,
    credits: 24800 - i * 3200,
    playSec: 18720 - i * 2400,
    skills: {
      mining: 4000,
      salvage: 2000,
      engineering: 1300,
      hauling: 800,
      hacking: 300,
      piloting: 5000,
      fishing: 900,
    },
    flog: {},
    tutDone: true,
    named: true,
    lo: { hull: 'fighter' },
    created: now - 7 * 864e5,
  };
}
DB.players['9'.repeat(48)] = { ...DB.players['1'.repeat(48)], callsign: 'Mr_Y', playSec: 12345 };
DB.accounts.legacy = { ...DB.accounts.account0, id: 'legacy', user: 'legacy', disabled: true, pilot: '9'.repeat(48) };
DB.accounts.orphan = {
  id: 'orphan',
  user: 'historical',
  tester: 'removed',
  testerLabel: 'Former tester',
  disabled: true,
};
DB.sessions[crypto.createHash('sha256').update(cookie).digest('hex')] = { a: 'account0', exp: now + 864e5, at: now };
fs.writeFileSync(path.join(dir, 'qub3.json'), JSON.stringify(DB));
fs.writeFileSync(path.join(dir, 'testers.json'), JSON.stringify(registry));
fs.writeFileSync(
  path.join(dir, 'tester-sessions.jsonl'),
  registry.testers
    .slice(0, 3)
    .map((t, i) =>
      JSON.stringify({
        id: t.id,
        label: t.label,
        acct: DB.accounts['account' + i].user,
        pid: crypto
          .createHash('sha256')
          .update(String(i + 1).repeat(48))
          .digest('hex')
          .slice(0, 12),
        pilot: DB.players[String(i + 1).repeat(48)].callsign,
        start: new Date(now - 7200e3).toISOString(),
        end: new Date(now - 3600e3).toISOString(),
        secs: 3600,
      }),
    )
    .join('\n') + '\n',
);
let logs = '',
  browser;
const env = {
  ...process.env,
  HOST: '127.0.0.1',
  PORT: '8106',
  ADMIN_PORT: '8107',
  QUB3_DATA: path.join(dir, 'qub3.json'),
  QUB3_LEDGER: path.join(dir, 'ledger.jsonl'),
  QUB3_MONITOR_USERS: 'mr_y-old',
  QUB3_SMTP_USER: '',
  QUB3_SMTP_PASS: '',
};
const server = spawn(process.execPath, ['server.js'], { cwd: __dirname, env, windowsHide: true });
server.stdout.on('data', x => (logs += x));
server.stderr.on('data', x => (logs += x));
const sleep = ms => new Promise(r => setTimeout(r, ms));
(async () => {
  for (let i = 0; i < 150 && !logs.includes('QUB3 server on'); i++) {
    if (server.exitCode !== null) throw Error(logs);
    await sleep(100);
  }
  assert.match(logs, /QUB3 server on/);
  assert.equal((await fetch(base + '/api/monitor')).status, 401);
  browser = await launchBrowser({
    headless: true,
    executablePath: browserExecutable,
    args: ['--enable-webgl', '--ignore-gpu-blocklist'],
  });
  const context = await browser.newContext({ viewport: { width: 1512, height: 1050 } });
  await context.addCookies([{ name: 'qub3_sess', value: cookie, url: base, httpOnly: true, sameSite: 'Lax' }]);
  const page = await context.newPage(),
    errors = [];
  page.on('pageerror', e => errors.push(e.message));
  await page.goto(base + '/monitor');
  await page.waitForSelector('[data-tester]');
  assert.equal(await page.locator('[data-tester]').count(), 3);
  assert.doesNotMatch(await page.locator('#roster').innerText(), /tester-99|Former tester/);
  const initial = await (await context.request.get(base + '/api/monitor')).json();
  assert.equal(initial.summary.testers, 4, 'the registered count still includes the unassigned code');
  assert.equal(initial.testers.find(t => t.label === 'Former tester').registered, false);
  assert.equal(initial.testers.find(t => t.label === 'tester-99').registered, true);
  assert.equal(
    await page.locator('#metrics .metric').filter({ hasText: 'Pending Signups' }).locator('small').innerText(),
    '4 approved testers',
  );
  assert.equal(await page.locator('#status').isVisible(), false);
  await page.screenshot({ path: path.join(out, 'dashboard-desktop.png'), fullPage: true });
  await page.locator('#search').fill('Moss');
  assert.equal(await page.locator('[data-tester]').count(), 1);
  assert.match(await page.locator('#detail').innerText(), /Mosswing/);
  await page.locator('#search').fill('');
  const download = page.waitForEvent('download');
  await page.locator('#export').click();
  assert.match((await download).suggestedFilename(), /^qub3-unity-testers-/);
  await page.setViewportSize({ width: 390, height: 844 });
  await page.screenshot({ path: path.join(out, 'dashboard-mobile.png'), fullPage: true });
  assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
  await page.setViewportSize({ width: 1512, height: 1050 });
  await page.goto(base + '/play/');
  await page.waitForSelector('#hud.on', { timeout: 60000 });
  await page.keyboard.press('Escape');
  await page.waitForSelector('#opensuggestion');
  await page.waitForFunction(() => document.querySelector('#net').textContent.includes('Online'), { timeout: 60000 });
  await page.screenshot({ path: path.join(out, 'game-menu.png') });
  await page.locator('#opensuggestion').click();
  await page.locator('#suggesttext').fill('Test fixture: please add a fish aquarium to the Hub.');
  await page.keyboard.type(' Space and shortcuts work here.');
  assert.equal(await page.locator('#suggestiondialog').evaluate(d => d.open), true);
  await page.screenshot({ path: path.join(out, 'suggestion-dialog.png') });
  await page.locator('#suggestsend').click();
  await page.waitForFunction(() => document.querySelector('#suggeststatus').textContent.includes('queued'));
  assert.equal(await page.locator('#suggesttext').inputValue(), '');
  await page.locator('#suggesttext').fill('Second suggestion, too soon.');
  await page.locator('#suggestsend').click();
  await page.waitForFunction(() => document.querySelector('#suggeststatus').textContent.includes('wait a minute'));
  assert.equal(await page.locator('#suggesttext').inputValue(), 'Second suggestion, too soon.');
  await page.keyboard.press('Escape');
  assert.equal(await page.locator('#suggestiondialog').evaluate(d => d.open), false);
  await page.setViewportSize({ width: 390, height: 844 });
  assert.equal(await page.locator('#opensuggestion').isVisible(), true);
  await page.locator('#opensuggestion').click();
  await page.screenshot({ path: path.join(out, 'suggestion-mobile.png') });
  assert.ok(await page.locator('#suggestsend').isVisible());
  await page.goto(base + '/monitor');
  await page.locator('[data-view="suggestions"]').click();
  await page.waitForSelector('.message');
  assert.match(await page.locator('#feedback').innerText(), /Test fixture: please add a fish aquarium/);
  const adminPost = async (url, body) => {
    const r = await fetch('http://127.0.0.1:8107' + url, {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify(body),
    });
    return { status: r.status, j: await r.json() };
  };
  assert.equal((await adminPost('/pilot/rename', { who: 'Orbit', to: 'Starling' })).status, 409);
  assert.equal((await adminPost('/pilot/rename', { who: 'Orbit', to: '<script>' })).status, 400);
  const renamed = await adminPost('/pilot/rename', { who: 'Orbit', to: 'Reco' });
  assert.equal(renamed.status, 200);
  assert.equal(renamed.j.pilot.name, 'Reco');
  assert.equal(renamed.j.pilot.rating, 1468);
  const originalPid = crypto.createHash('sha256').update('9'.repeat(48)).digest('hex').slice(0, 12);
  assert.equal(
    (await adminPost('/accounts/transfer', { from: 'legacy', to: 'tester', expectedPid: 'wrong' })).status,
    409,
  );
  assert.equal(
    (await adminPost('/accounts/transfer', { from: 'mr_y-old', to: 'tester', expectedPid: originalPid })).status,
    409,
  );
  const moved = await adminPost('/accounts/transfer', { from: 'legacy', to: 'tester', expectedPid: originalPid });
  assert.equal(moved.status, 200);
  assert.equal(moved.j.pilot.name, 'Mr_Y');
  assert.equal(moved.j.retainedPilot.name, 'Mosswing');
  const after = await (await context.request.get(base + '/api/monitor')).json(),
    target = after.testers.find(t => t.id === 't2');
  assert.ok(target.pilots.some(p => p.name === 'Mr_Y' && p.playSec === 12345 && p.user === 'tester'));
  assert.deepEqual(errors, []);
  console.log(
    'PASS safe pilot rename/transfer, full server authentication, dashboard/search/export, mobile layout, game input isolation, suggestion persistence, rate limit and feedback inbox. No browser errors.',
  );
  fs.writeFileSync(path.join(out, 'browser-result.txt'), 'PASS: integration and browser checks; fixture data only.\n');
})()
  .catch(e => {
    console.error(e);
    process.exitCode = 1;
  })
  .finally(async () => {
    if (browser) await browser.close();
    server.kill();
    fs.writeFileSync(path.join(out, 'browser-server.log'), logs);
  });
