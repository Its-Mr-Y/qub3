// Local fixtures only: no production data, authentication changes, or email.
const fs = require('fs'),
  path = require('path'),
  assert = require('assert/strict'),
  { spawn, spawnSync } = require('child_process'),
  WS = require('ws');
const { launchBrowser, browserExecutable } = require('./test-support/browser.cjs');
const out = path.join(__dirname, 'test-results', 'first-session');
fs.mkdirSync(out, { recursive: true });
const db = path.join(out, 'players.json'),
  base = 'http://127.0.0.1:8174',
  clients = [],
  errors = [];
const players = {};
for (let i = 1; i <= 8; i++)
  players[i.toString(16).repeat(48)] = {
    callsign: 'Review' + i,
    named: true,
    tutDone: false,
    rating: 1100,
    w: 0,
    l: 0,
    d: 0,
    kills: 0,
    deaths: 0,
    matches: 0,
    credits: 0,
    owned: { hull: ['fighter'], wep: ['laser'], shd: ['adaptive'] },
    lo: { hull: 'fighter' },
    vault: i === 8 ? { ferrite: 10 } : {},
    skills: {},
  };
fs.writeFileSync(db, JSON.stringify({ players }));
assert.equal(spawnSync(process.execPath, ['build.cjs', '--debug'], { cwd: __dirname }).status, 0);
const server = spawn(process.execPath, ['server.js'], {
  cwd: __dirname,
  windowsHide: true,
  env: {
    ...process.env,
    HOST: '127.0.0.1',
    PORT: '8174',
    ADMIN_PORT: '8175',
    QUB3_DATA: db,
    QUB3_LEDGER: path.join(out, 'ledger.jsonl'),
    QUB3_TEST: '1',
    QUB3_ACCOUNTS: 'off',
    STUB_OPEN: '1',
    LOBBY_MS: '600',
    LOADOUT_TIME: '1',
    PIRATES: '0',
    RIM_HUNTERS: '0',
    QUB3_SMTP_USER: '',
    QUB3_SMTP_PASS: '',
  },
});
let logs = '',
  browser;
server.stdout.on('data', x => (logs += x));
server.stderr.on('data', x => (logs += x));
const sleep = ms => new Promise(r => setTimeout(r, ms));
async function until(fn, label, ms = 10000) {
  const start = Date.now();
  while (Date.now() - start < ms) {
    if (fn()) return;
    await sleep(30);
  }
  throw Error('Timed out: ' + label);
}
const pass = s => console.log('PASS ' + s);
async function pilot(i) {
  const p = { msgs: [], last: {}, ws: new WS(base.replace('http', 'ws') + '/ws') };
  clients.push(p);
  p.send = o => p.ws.send(JSON.stringify(o));
  p.ws.on('message', d => {
    const m = JSON.parse(d);
    p.msgs.push(m);
    p.last[m.t] = m;
  });
  await new Promise(r => p.ws.once('open', r));
  p.send({ t: 'hello', token: i.toString(16).repeat(48) });
  await until(() => p.last.welcome, 'welcome');
  return p;
}
async function leave(p) {
  delete p.last.left;
  p.send({ t: 'leave' });
  await until(() => p.last.left, 'leave');
  return p.last.left.prof;
}
async function queued(p) {
  delete p.last.match;
  p.send({ t: 'queue', mode: 'tdm' });
}
async function pageFor(i) {
  const c = await browser.newContext({ viewport: { width: 1440, height: 1000 } });
  if (i)
    await c.addInitScript(t => {
      localStorage.setItem('qub3_tok', JSON.stringify(t));
      localStorage.setItem('qub3_me', JSON.stringify({ picked: true }));
    }, i.toString(16).repeat(48));
  const p = await c.newPage();
  p.on('pageerror', e => errors.push(e.message));
  await p.goto(base + '/play');
  await p.waitForFunction(() => window.__q3?.N.ok, { timeout: 60000 });
  return { c, p };
}
(async () => {
  await until(() => logs.includes('QUB3 server on'), 'server');
  const a = await pilot(1);
  a.send({ t: 'sector' });
  await until(() => a.last.match?.mode === 'hub', 'optional lesson sector access');
  await leave(a);
  a.send({ t: 'practice' });
  await until(() => a.last.match?.practice && a.last.match?.mode === 'tdm', 'optional lesson practice access');
  await leave(a);
  pass('new named pilots can explore and practice without completing the lesson');
  await queued(a);
  await until(() => a.last.match, 'solo queue');
  assert.equal(a.last.match.practice, true);
  assert.equal(a.last.match.skirmish, true);
  let prof = await leave(a);
  assert.equal(prof.rating, 1100);
  assert.equal(prof.matches, 0);
  pass('solo queue becomes unranked and leaving changes no rating or ranked history');
  const b = await pilot(2),
    c = await pilot(3),
    d = await pilot(4);
  await Promise.all([a, b, c, d].map(queued));
  await until(() => [a, b, c, d].every(p => p.last.match), 'four-pilot queue');
  assert.equal(a.last.match.practice, false);
  const split = [0, 1].map(t => a.last.match.ships.filter(s => s.human && s.team === t).length);
  assert.deepEqual(split, [2, 2]);
  prof = await leave(a);
  assert.ok(prof.rating < 1100);
  assert.equal(prof.matches, 1);
  await Promise.all([b, c, d].map(leave));
  pass('two humans on each team enable rating, and a rated forfeit still counts');
  a.send({ t: 'pcreate' });
  await until(() => a.last.party?.code, 'party code');
  for (const p of [b, c]) p.send({ t: 'pjoin', code: a.last.party.code });
  await until(() => a.last.party.members.length === 3, 'party members');
  for (const p of [a, b, c]) delete p.last.match;
  a.send({ t: 'queue' });
  await until(() => a.last.match, 'party queue');
  assert.equal(a.last.match.practice, true);
  assert.equal(
    a.last.match.ships.filter(s => s.human && s.team === a.last.match.ships.find(x => x.id === a.last.match.you).team)
      .length,
    3,
  );
  await Promise.all([a, b, c].map(leave));
  for (const p of [a, b, c]) p.send({ t: 'pleave' });
  pass('a large party facing only bots cannot create a rated match');
  for (const p of clients) p.ws.close();
  browser = await launchBrowser({
    headless: true,
    executablePath: browserExecutable,
    args: ['--enable-webgl', '--ignore-gpu-blocklist'],
  });
  const fresh = await pageFor();
  await fresh.p.locator('#pnin').waitFor({ state: 'visible' });
  await fresh.p.locator('#pnin').fill('FirstFlight');
  await fresh.p.locator('#pnform button').click();
  await fresh.p.waitForFunction(() => !document.querySelector('#tutorial').disabled);
  assert.equal(await fresh.p.locator('#haven').isEnabled(), true);
  assert.equal(await fresh.p.locator('#arenamenu').evaluate(e => e.open), false);
  await fresh.p.screenshot({ path: path.join(out, 'menu-desktop.png') });
  await fresh.p.locator('#tutorial').click();
  await fresh.p.waitForFunction(() => __q3.G.tut?.i === 0);
  await fresh.p.waitForTimeout(4200);
  let state = await fresh.p.evaluate(() => ({
    hp: __q3.P.hp,
    sh: __q3.P.sh,
    speed: __q3.P.vel.length(),
    thr: __q3.P.thr,
    locks: __q3.G.lockedBy.length,
  }));
  assert.equal(state.hp, 700);
  assert.equal(state.sh, 450);
  assert.ok(state.speed < 0.1);
  assert.equal(state.thr, 0);
  assert.equal(state.locks, 0);
  await fresh.p.evaluate(() => __q3.send({ t: 'tp', hurt: 100000 }));
  await fresh.p.waitForTimeout(300);
  assert.equal(await fresh.p.evaluate(() => __q3.P.hp), 700);
  await fresh.p.screenshot({ path: path.join(out, 'lesson-at-rest.png') });
  pass('lesson starts stationary; passive drones do not lock; server rejects damage');
  await fresh.p.evaluate(() => (__q3.K.KeyW = true));
  await fresh.p.waitForFunction(() => __q3.G.tut.i === 1, { timeout: 10000 });
  await fresh.p.evaluate(() => {
    __q3.K.KeyW = false;
    __q3.K.KeyX = true;
  });
  await fresh.p.waitForFunction(() => __q3.G.tut.i === 2);
  await fresh.p.evaluate(() => {
    __q3.K.KeyX = false;
    __q3.K.Mouse0 = true;
  });
  await fresh.p.waitForFunction(() => __q3.G.tut.i === 3, null, { timeout: 45000 });
  await fresh.p.evaluate(() => (__q3.K.Mouse0 = false));
  // A real key captures the mouse, as it does in normal play. The old test never
  // acquired pointer lock and therefore missed the unclickable completion panel.
  await fresh.p.keyboard.press('KeyX');
  await fresh.p.waitForFunction(() => document.pointerLockElement !== null);
  await fresh.p.keyboard.press('KeyC');
  await fresh.p.waitForFunction(() => __q3.G.tut.i === 4);
  await fresh.p.waitForTimeout(150);
  assert.equal(await fresh.p.evaluate(() => __q3.G.released), true, 'completion must release flight controls');
  assert.equal(await fresh.p.evaluate(() => document.pointerLockElement), null, 'completion must free the cursor');
  assert.equal(
    await fresh.p.locator('#pause').evaluate(e => e.classList.contains('on')),
    false,
    'unlock must not cover completion with pause',
  );
  assert.equal(await fresh.p.evaluate(() => document.activeElement.id), 'tutdone');
  await fresh.p.mouse.move(1100, 700);
  await fresh.p.keyboard.press('KeyW');
  await fresh.p.keyboard.press('Escape');
  await fresh.p.mouse.click(1100, 700);
  assert.deepEqual(
    await fresh.p.evaluate(() => ({
      released: __q3.G.released,
      cur: __q3.G.cur,
      locked: !!document.pointerLockElement,
    })),
    { released: true, cur: { x: 0, y: 0 }, locked: false },
  );
  await fresh.p.locator('#tutdone').focus();
  await fresh.p.keyboard.press('Tab');
  assert.equal(await fresh.p.evaluate(() => document.activeElement.id), 'tutskip');
  await fresh.p.keyboard.press('Shift+Tab');
  assert.equal(await fresh.p.evaluate(() => document.activeElement.id), 'tutdone');
  await fresh.p.screenshot({ path: path.join(out, 'lesson-complete.png') });
  await fresh.p.locator('#tutdone').click();
  await fresh.p.waitForFunction(() => __q3.G.sector === 'hub');
  assert.equal(await fresh.p.evaluate(() => __q3.me.tutDone), true);
  await fresh.p.keyboard.press('KeyX');
  await fresh.p.waitForFunction(() => !!document.pointerLockElement);
  pass(
    'all five lesson steps; locked-mouse completion releases controls, supports keyboard focus and real button click, and restores Hub flight',
  );
  await fresh.c.close();
  const station = await pageFor(8),
    p = station.p;
  await p.waitForFunction(() => !document.querySelector('#haven').disabled);
  await p.locator('#haven').click();
  await p.waitForFunction(() => __q3.G.sector === 'hub');
  await p.keyboard.press('Escape');
  await p.locator('[data-go="station"]').click();
  await p.locator('[data-stab="refine"]').click();
  await p.locator('[data-refine="plate"][data-n="2"]').click();
  await p.waitForFunction(() => __q3.me.vault.plate === 2);
  await p.locator('[data-stab="craft"]').click();
  await p.screenshot({ path: path.join(out, 'station-craft.png') });
  await p.locator('[data-craft="rig1"]').click();
  await p.waitForFunction(() => __q3.me.vault.rig1 === 1);
  assert.equal(await p.evaluate(() => __q3.me.vault.plate), 0);
  await p.locator('[data-stab="equip"]').click();
  await p.locator('[data-fit="tool"]').selectOption('rig1');
  await p.waitForFunction(() => __q3.me.fit.tool === 'rig1');
  await p.screenshot({ path: path.join(out, 'station-equip.png') });
  pass('first outing converts 10 ore into an equipped rig through the real station UI');
  await p.locator('[data-stab="equip"]').focus();
  await p.keyboard.press('ArrowRight');
  assert.equal(await p.locator('[data-stab="sell"]').getAttribute('aria-selected'), 'true');
  await p.setViewportSize({ width: 390, height: 844 });
  await p.locator('[data-stab="craft"]').click();
  await p.screenshot({ path: path.join(out, 'station-mobile.png') });
  assert.ok(await p.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
  await p.locator('#station [data-go="menu"]').click();
  await p.screenshot({ path: path.join(out, 'menu-mobile.png') });
  await p.locator('#opensuggestion').click();
  assert.equal(await p.locator('#suggestiondialog').evaluate(e => e.open), true);
  await p.locator('#suggesttext').fill('Fixture only: keyboard controls do not consume feedback.');
  assert.match(await p.locator('#suggesttext').inputValue(), /keyboard/);
  await p.locator('#suggestclose').click();
  pass('station keyboard tabs, narrow layout and feedback dialog work');
  await p.setViewportSize({ width: 1440, height: 1000 });
  await p.locator('#arenamenu summary').click();
  await p.locator('#practice').click();
  await p.waitForFunction(() => __q3.G.mode === 'tdm');
  await p.waitForTimeout(7000);
  await p.screenshot({ path: path.join(out, 'combat-hud.png') });
  await station.c.close();
  assert.deepEqual(errors, []);
  assert.doesNotMatch(logs, /match step error|handler error/);
  pass('no browser or server runtime errors');
  fs.writeFileSync(path.join(out, 'result.json'), JSON.stringify({ passed: true, errors }, null, 2));
})()
  .catch(e => {
    console.error(e);
    process.exitCode = 1;
  })
  .finally(async () => {
    for (const p of clients) if (p.ws.readyState === 1) p.ws.close();
    if (browser) await browser.close();
    server.kill();
    fs.writeFileSync(path.join(out, 'server.log'), logs);
    spawnSync(process.execPath, ['build.cjs'], { cwd: __dirname });
  });
