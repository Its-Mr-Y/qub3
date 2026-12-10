const fs = require('fs'),
  path = require('path'),
  assert = require('node:assert/strict'),
  { spawn } = require('child_process');
const { launchBrowser, browserExecutable } = require('./test-support/browser.cjs');
const out = path.join(__dirname, 'test-results', 'social-browser'),
  db = path.join(out, 'players.json');
fs.mkdirSync(out, { recursive: true });
const token = i => String(i).repeat(48),
  players = {};
for (const i of [1, 2])
  players[token(i)] = {
    callsign: 'Browser' + i,
    named: true,
    tutDone: true,
    credits: 0,
    rating: 1100,
    owned: { hull: ['fighter'], wep: ['laser'], shd: ['adaptive'] },
    lo: { hull: 'fighter' },
    project: { count: i === 1 ? { arena: 2 } : {} },
  };
fs.writeFileSync(db, JSON.stringify({ players }));
const html = fs.readFileSync(path.join(__dirname, 'public/index.html'), 'utf8');
assert.ok(!html.includes('window.__q3'));
let browser,
  log = '',
  pages = [];
const server = spawn(process.execPath, ['server.js'], {
  cwd: __dirname,
  windowsHide: true,
  env: {
    ...process.env,
    HOST: '127.0.0.1',
    PORT: '8182',
    ADMIN_PORT: '8183',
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
server.stdout.on('data', d => (log += d));
server.stderr.on('data', d => (log += d));
const pass = s => console.log('PASS ' + s),
  errors = [];
async function page(i) {
  const context = await browser.newContext({ viewport: { width: 1440, height: 1000 } });
  await context.addInitScript(t => {
    localStorage.setItem('qub3_tok', JSON.stringify(t));
    localStorage.setItem('qub3_me', JSON.stringify({ picked: true }));
  }, token(i));
  const p = await context.newPage();
  pages.push(p);
  p.on('pageerror', e => errors.push(e.message));
  await p.goto('http://127.0.0.1:8182/play');
  await p.locator('#hud.on').waitFor();
  await p.keyboard.press('Escape');
  await p.locator('#menu.on').waitFor();
  return p;
}
async function menu(p) {
  if (await p.locator('#menu').evaluate(e => e.classList.contains('on'))) return;
  await p.keyboard.press('Escape');
  await p.locator('#menu.on').waitFor();
}
(async () => {
  for (let i = 0; i < 120 && !log.includes('QUB3 server on'); i++) await new Promise(r => setTimeout(r, 100));
  assert.match(log, /QUB3 server on/);
  browser = await launchBrowser({ headless: true, executablePath: browserExecutable });
  const a = await page(1),
    b = await page(2);
  await a.locator('#projectmenu summary').click();
  await a.locator('[data-project="collector"]').click();
  await a.waitForFunction(
    () => document.querySelector('[data-project="collector"]').getAttribute('aria-pressed') === 'true',
  );
  await a.locator('[data-license="interceptor"]').click();
  await a.waitForFunction(() => document.querySelector('#projectpanel').textContent.includes('License earned'));
  await a.locator('[data-go="hangar"]').click();
  await a.locator('[data-trial="frigate"]').click();
  await a.waitForFunction(() => document.querySelector('#goal').textContent.includes('SHIP TRIAL'));
  await a.waitForTimeout(4500);
  await a.keyboard.press('Escape');
  await a.locator('#forfeit').click();
  await a.locator('#hud.on').waitFor();
  await menu(a);
  await a.locator('[data-go="hangar"]').click();
  assert.ok(await a.locator('[data-g="hull"][data-k="interceptor"]').count());
  assert.equal(await a.locator('[data-g="hull"][data-k="frigate"]').count(), 0);
  await a.screenshot({ path: path.join(out, 'ship-trials.png') });
  await a.locator('#hangar [data-go="menu"]').click();
  pass('project pinning, license choice and two-click trial; trial hull remains locked afterward');
  await a.locator('#duelmenu summary').click();
  await a.locator('[data-duel]').waitFor();
  await a.locator('[data-duel]').click();
  await b.locator('#duelaccept').waitFor();
  await b.screenshot({ path: path.join(out, 'duel-invitation.png') });
  await b.locator('#duelaccept').click();
  await a.waitForFunction(() => document.querySelector('#goal').textContent.includes('HUB DUEL'));
  await b.waitForFunction(() => document.querySelector('#goal').textContent.includes('HUB DUEL'));
  await a.waitForTimeout(4500);
  await a.keyboard.press('Escape');
  await a.locator('#forfeit').click();
  await b.locator('#results.on').waitFor();
  assert.match(await b.locator('#resp').innerText(), /Hub duel: no rating change/);
  assert.match(await b.locator('#resp').innerText(), /\+0 credits/);
  await b.locator('#again').click();
  await b.locator('#hud.on').waitFor();
  await a.locator('#again').click();
  await a.locator('#hud.on').waitFor();
  await menu(a);
  await b.waitForTimeout(600);
  await menu(b);
  pass('two browsers challenge, accept, concede and return to the Hub');
  await a.locator('#solomenu summary').click();
  await a.locator('#soloqueue').click();
  await a.waitForFunction(() => document.querySelector('#solostatus').textContent.includes('Waiting for a human'));
  await a.screenshot({ path: path.join(out, 'solo-queue.png') });
  await b.locator('#solomenu summary').click();
  await b.locator('#soloqueue').click();
  await a.waitForFunction(() => document.querySelector('#goal').textContent.includes('RANKED 1v1'));
  await a.waitForTimeout(4500);
  await a.keyboard.press('Escape');
  await a.locator('#forfeit').click();
  await b.locator('#results.on').waitFor();
  assert.match(await b.locator('#resp').innerText(), /1v1/);
  await b.screenshot({ path: path.join(out, 'solo-result.png') });
  await b.locator('#results [data-go="menu"]').click();
  await b.waitForTimeout(600);
  await menu(b);
  if (!(await b.locator('#solomenu').evaluate(e => e.open))) await b.locator('#solomenu summary').click();
  await b.locator('#soloboard').click();
  await b.waitForFunction(() => document.querySelector('#boardnote').textContent.includes('1v1'));
  assert.match(await b.locator('#ladder').innerText(), /Browser2/);
  await b.locator('#board [data-go="menu"]').click();
  if (!(await b.locator('#arenamenu').evaluate(e => e.open))) await b.locator('#arenamenu summary').click();
  await b.locator('[data-go="board"]').click();
  await b.waitForFunction(() => document.querySelector('#boardnote').textContent.includes('team arena'));
  assert.doesNotMatch(await b.locator('#ladder').innerText(), /Browser2/);
  pass('solo queue, forfeit results and separate human-only leaderboard in production browser');
  await b.locator('#board [data-go="menu"]').click();
  await b.setViewportSize({ width: 390, height: 844 });
  await b.locator('#projectmenu summary').click();
  await b.screenshot({ path: path.join(out, 'projects-mobile.png') });
  assert.ok(await b.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
  await b.locator('#opensuggestion').click();
  assert.equal(await b.locator('#suggestiondialog').evaluate(e => e.open), true);
  await b.locator('#suggestclose').click();
  await b.keyboard.press('Escape');
  await b.waitForTimeout(300);
  assert.equal(await b.locator('#menu').evaluate(e => e.classList.contains('on')), false);
  pass('mobile projects, feedback and Escape resume');
  assert.deepEqual(errors, []);
  assert.doesNotMatch(log, /handler error|match step error/);
  fs.writeFileSync(
    path.join(out, 'result.json'),
    JSON.stringify({ passed: true, build: /const BUILD='([^']+)'/.exec(html)[1], errors }, null, 2),
  );
})()
  .catch(async e => {
    console.error(e);
    for (let i = 0; i < pages.length; i++)
      await pages[i].screenshot({ path: path.join(out, 'failure-' + i + '.png') }).catch(() => {});
    process.exitCode = 1;
  })
  .finally(async () => {
    if (browser) await browser.close();
    server.kill();
    fs.writeFileSync(path.join(out, 'server.log'), log);
  });
