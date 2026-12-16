// API and production-browser checks with isolated players and deliberately high-ranked bots.
const fs = require('fs'),
  path = require('path'),
  assert = require('node:assert/strict'),
  crypto = require('crypto'),
  { spawn } = require('child_process');
const { launchBrowser, browserExecutable } = require('./test-support/browser.cjs');
const S = require('./shared')(require('three')),
  out = path.resolve(__dirname, '../test-results'),
  db = path.join(out, 'leaderboards.json');
fs.mkdirSync(out, { recursive: true });
const legacyKeys = ['mining', 'salvage', 'engineering', 'hauling', 'hacking', 'piloting', 'fishing'],
  keys = [...legacyKeys, 'botany', 'skimming', 'cooking'],
  tokens = ['a', 'b', 'c', 'd'].map(x => x.repeat(48)),
  pid = t => crypto.createHash('sha256').update(t).digest('hex').slice(0, 12);
const base = name => ({
  callsign: name,
  named: true,
  picked: true,
  tutDone: false,
  tutOffer: false,
  owned: { hull: ['fighter'] },
  lo: { hull: 'fighter', wep: 'laser', wep2: 'laser', shd: 'refractor' },
  rating: 1200,
  w: 2,
  l: 1,
  d: 0,
  matches: 3,
  kills: 6,
  deaths: 2,
  credits: 0,
  up: {},
  cargo: {},
  vault: {},
  fit: {},
  skills: {},
  fitMoved: 1,
});
const players = Object.fromEntries(
  tokens.map((t, i) => [
    t,
    {
      ...base(['Alpha', 'Bravo', 'Charlie', 'NoProgress'][i]),
      matches: i === 3 ? 0 : 3,
      rating: 1400 - i * 100,
      solo: { rating: [1100, 1500, 1300, 9000][i], matches: i === 3 ? 0 : 4, w: 2, l: 1, d: 1, kills: 8, deaths: 4 },
      skills: Object.fromEntries(
        keys.map((k, j) => [k, j === 4 || i === 3 ? 0 : (i === 2 ? 2 : i + 1) * 1000 + j * 0.5]),
      ),
    },
  ]),
);
const bots = S.NAMES.map(name => ({
  name,
  rating: 99999,
  w: 999,
  l: 0,
  skills: Object.fromEntries(keys.map(k => [k, 999999])),
  solo: { rating: 99999, matches: 999 },
}));
fs.writeFileSync(db, JSON.stringify({ players, bots, steam: {}, bans: {} }));
const server = spawn(process.execPath, ['server.js'], {
  cwd: __dirname,
  windowsHide: true,
  env: {
    ...process.env,
    HOST: '127.0.0.1',
    PORT: '8114',
    ADMIN_PORT: '8115',
    QUB3_DATA: db,
    QUB3_LEDGER: path.join(out, 'leaderboards-ledger.jsonl'),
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
  assert.ok(log.includes('QUB3 server on'));
  const response = await fetch('http://127.0.0.1:8114/api/ladder'),
    data = await response.json();
  assert.equal(response.status, 200);
  assert.equal(response.headers.get('cache-control'), 'no-store');
  assert.deepEqual(data.bots, []);
  assert.deepEqual(Object.keys(data.skills), keys);
  assert.deepEqual(
    data.players.map(p => p.name),
    ['Alpha', 'Bravo', 'Charlie'],
  );
  assert.deepEqual(
    data.solo.map(p => p.name),
    ['Bravo', 'Charlie', 'Alpha'],
  );
  assert.equal(data.solo[0].draws, 1);
  for (const k of keys) {
    const expected = tokens
      .filter(t => players[t].skills[k] > 0)
      .sort((a, b) => players[b].skills[k] - players[a].skills[k] || pid(a).localeCompare(pid(b)));
    assert.deepEqual(
      data.skills[k].map(p => p.pid),
      expected.map(pid),
    );
    for (const p of data.skills[k]) assert.equal(p.level, S.levelOf(p.xp));
  }
  assert.ok(!JSON.stringify(data).includes(tokens[0]), 'raw player tokens are never exposed');
  console.log(
    'PASS API: all skills, XP sorting and stable ties, levels, separate 1v1 rating, no zero-progress entries or bots',
  );
  browser = await launchBrowser({
    headless: true,
    executablePath: browserExecutable,
    args: ['--enable-webgl', '--ignore-gpu-blocklist'],
  });
  const page = await browser.newPage({ viewport: { width: 1440, height: 1000 } }),
    errors = [];
  page.on('pageerror', e => errors.push(e.message));
  await page.addInitScript(token => {
    localStorage.setItem('qub3_tok', JSON.stringify(token));
    localStorage.setItem(
      'qub3_me',
      JSON.stringify({ set: { preset: 'low', quality: 'low', scale: 1, aa: false, fpsCap: 60 } }),
    );
  }, tokens[0]);
  await page.goto('http://127.0.0.1:8114/play');
  await page.waitForSelector('#hud.on', { timeout: 60000 });
  await page.keyboard.press('Escape');
  await page.locator('.mnav [data-go="board"]').click();
  await page.waitForSelector('#ladder tr.me');
  assert.equal(await page.locator('[data-board]').count(), 9);
  for (const kind of ['team', 'solo', ...legacyKeys]) {
    await page.locator('[data-board="' + kind + '"]').click();
    assert.equal(await page.locator('[data-board="' + kind + '"]').getAttribute('aria-pressed'), 'true');
    const expected = kind === 'team' ? data.players : kind === 'solo' ? data.solo : data.skills[kind];
    if (expected.length) {
      assert.equal(await page.locator('#ladder tr').count(), expected.length);
      assert.equal(
        await page.locator('#ladder tr:first-child td:nth-child(2)').innerText(),
        expected[0].name + (expected[0].pid === pid(tokens[0]) ? 'You' : ''),
      );
      assert.equal(await page.locator('#ladder tr.me').count(), 1);
    } else assert.match(await page.locator('#ladder').innerText(), /No pilots have earned XP/);
    if (kind === 'solo') assert.match(await page.locator('#ladderhead').innerText(), /W–L–D/);
  }
  await page.screenshot({ path: path.join(out, 'leaderboards-desktop.png') });
  await page.setViewportSize({ width: 390, height: 844 });
  await page.screenshot({ path: path.join(out, 'leaderboards-mobile.png') });
  assert.ok(
    await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth),
    'no horizontal page overflow',
  );
  await page.keyboard.press('Escape');
  await page.locator('.mnav [data-go="board"]').click();
  await page.locator('[data-board="solo"]').click();
  assert.match(await page.locator('#boardtitle').innerText(), /Ranked 1v1/i);
  await page.route('**/api/ladder', route => route.fulfill({ status: 503, body: 'unavailable' }));
  await page.keyboard.press('Escape');
  await page.locator('.mnav [data-go="board"]').click();
  await page.waitForFunction(() => document.querySelector('#boardnote').textContent.includes('Refresh failed'));
  assert.equal(await page.locator('#ladder tr').count(), 3);
  assert.equal(await page.evaluate(() => typeof window.__q3), 'undefined');
  assert.deepEqual(errors, []);
  assert.ok(!log.includes('match step error'));
  console.log(
    'PASS browser: all nine boards, current pilot, empty state, 1v1 category, mobile layout and failed-refresh fallback',
  );
})()
  .catch(e => {
    console.error(e);
    process.exitCode = 1;
  })
  .finally(async () => {
    if (browser) await browser.close();
    server.kill();
    fs.writeFileSync(path.join(out, 'leaderboards-server.log'), log);
  });
