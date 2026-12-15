// Real account and game server, synthetic earned items, Steam earning closed.
const assert = require('node:assert/strict');
const fs = require('node:fs'),
  path = require('node:path'),
  crypto = require('node:crypto');
const { spawn } = require('node:child_process');
const { once } = require('node:events');
const { setTimeout: delay } = require('node:timers/promises');
const WebSocket = require('ws');
const { launchBrowser, browserExecutable } = require('./test-support/browser.cjs');
const out = path.join(__dirname, 'test-results', 'cosmetics'),
  base = 'http://127.0.0.1:8422';
fs.mkdirSync(out, { recursive: true });
const db = { players: {}, accounts: {}, sessions: {} },
  cookies = {};
for (const user of ['Pilot', 'Observer']) {
  const pilot = crypto.randomBytes(24).toString('hex'),
    session = crypto.randomBytes(32).toString('base64url');
  cookies[user] = session;
  db.players[pilot] = {
    callsign: user,
    named: true,
    picked: true,
    tutDone: true,
    owned: { hull: ['fighter', 'frigate'] },
    skillLiveries: user === 'Pilot' ? ['skill-mining'] : [],
    skills: user === 'Pilot' ? { mining: 1e8 } : {},
    lo: { hull: 'fighter', paint: 2, trim: 1 },
  };
  db.accounts[user] = {
    id: user,
    user,
    pilot,
    named: true,
    tester: 'shared',
    testerLiveries: user === 'Pilot' ? ['flight-recorder', 'event-horizon'] : [],
  };
  db.sessions[crypto.createHash('sha256').update(session).digest('hex')] = { a: user, exp: Date.now() + 864e5 };
}
const file = path.join(out, 'qub3.json');
fs.writeFileSync(file, JSON.stringify(db));
const server = spawn(process.execPath, ['server.js'], {
  cwd: __dirname,
  windowsHide: true,
  env: {
    ...process.env,
    HOST: '127.0.0.1',
    PORT: '8422',
    ADMIN_PORT: '8423',
    QUB3_TEST: '1',
    QUB3_ACCOUNTS: 'on',
    QUB3_PLAY_PASS: 'fixture',
    QUB3_DATA: file,
    QUB3_LEDGER: path.join(out, 'ledger.jsonl'),
    QUB3_STEAM_PLAYTEST_APP_ID: '',
  },
});
let log = '',
  browser,
  observer;
for (const pipe of [server.stdout, server.stderr]) pipe.on('data', d => (log += d));
(async () => {
  for (let i = 0; i < 150 && !log.includes('QUB3 server on'); i++) {
    assert.equal(server.exitCode, null, log);
    await delay(100);
  }
  browser = await launchBrowser({
    headless: true,
    executablePath: browserExecutable,
    args: ['--enable-webgl', '--ignore-gpu-blocklist'],
  });
  const ctx = await browser.newContext({ viewport: { width: 1320, height: 900 } });
  await ctx.addCookies([{ name: 'qub3_sess', value: cookies.Pilot, url: base }]);
  const page = await ctx.newPage(),
    errors = [];
  page.on('console', msg => {
    if (/THREE.WebGLProgram: Shader Error/i.test(msg.text())) errors.push(msg.text());
  });
  page.on('pageerror', e => errors.push(e.message));
  await page.goto(base + '/play/');
  await page.waitForFunction(() => window.__q3?.P?.alive);
  const openHangar = async () => {
    await require('./dock-pilot.cjs').parkBrowser(page);
    await page.evaluate(() => __q3.show('hangar'));
    await page.locator('[data-htab=cosmetics]').click();
  };
  await openHangar();
  await page.evaluate(() => __q3.send({ t: 'equipLivery', id: 'skill-fishing' }));
  await page.waitForFunction(() => /own/i.test(document.querySelector('#livery-status').textContent));
  assert.equal(await page.evaluate(() => __q3.P.livery), '');
  const fittings = await page.evaluate(() => {
    const { me, buildShip, N } = __q3;
    let checked = 0;
    for (const hull of Object.keys(QUB3.HULLS)) {
      const lo = { ...me.lo, hull };
      const base = buildShip(lo, '#3ee8d2', 1);
      for (const { id } of N.liveryCatalog) {
        const dressed = buildShip(lo, '#3ee8d2', 1, id);
        if (
          !dressed.userData.liveryMaterial ||
          dressed.children[0].geometry.attributes.position !== base.children[0].geometry.attributes.position ||
          dressed.children[1].geometry !== base.children[1].geometry
        )
          throw Error('Fitting mismatch ' + hull + ' ' + id);
        dressed.userData.eng.material.dispose();
        checked++;
      }
      base.userData.eng.material.dispose();
    }
    return checked;
  });
  assert.equal(fittings, 192);
  const choice = page.locator('#livery-choice'),
    apply = page.locator('#livery-apply');
  const images = [];
  for (const id of [
    '',
    'flight-recorder',
    'sounding-line',
    'redshift',
    'night-survey',
    'skill-mining',
    'skill-fishing',
    'skill-salvage',
    'skill-engineering',
    'skill-hacking',
    'skill-hauling',
    'skill-piloting',
    'event-horizon',
  ]) {
    await choice.selectOption(id);
    images.push(await page.locator('#livery-preview').evaluate(el => el.toDataURL()));
    assert.equal(await page.evaluate(() => __q3.P.livery), '');
    if (id === 'night-survey' || id === 'skill-fishing') assert.equal(await apply.isDisabled(), true);
  }
  assert.equal(new Set(images).size, 13, 'every livery has a distinct ship preview');
  await page.locator('#livery-rotate').click();
  assert.notEqual(await page.locator('#livery-preview').evaluate(el => el.toDataURL()), images.at(-1));
  await apply.click();
  await page.waitForFunction(() => __q3.P.livery === 'event-horizon' && !!__q3.P.mesh.userData.liveryMaterial);
  await page.locator('#hangar .panel').screenshot({ path: path.join(out, 'cosmetics-hangar.png') });

  observer = new WebSocket('ws://127.0.0.1:8422/ws', { headers: { cookie: 'qub3_sess=' + cookies.Observer } });
  let seen,
    removed = false;
  observer.on('message', bytes => {
    const m = JSON.parse(bytes);
    if (m.t === 'welcome') observer.send(JSON.stringify({ t: 'sector' }));
    if (m.ships && Array.isArray(m.ships)) seen = m.ships.find(s => s.name === 'Pilot') || seen;
    if (m.t === 'e')
      for (const e of m.e) {
        if (e[0] === 'add' && e[1].name === 'Pilot') seen = e[1];
        if (e[0] === 'livery' && e[1] === seen?.id && e[2] === '') removed = true;
      }
  });
  await once(observer, 'open');
  observer.send(JSON.stringify({ t: 'hello' }));
  for (let i = 0; i < 100 && !seen; i++) await delay(50);
  assert.equal(seen?.livery, 'event-horizon', 'a joining pilot sees the worn finish');
  await page.locator('[data-htab=ship]').click();
  await page.locator('[data-g=hull][data-k=frigate]').click();
  await page.waitForFunction(() => __q3.P.lo.hull === 'frigate' && !!__q3.P.mesh.userData.liveryMaterial);
  await page.reload();
  await page.waitForFunction(() => window.__q3?.P?.alive && __q3.P.livery === 'event-horizon');
  await openHangar();
  assert.equal(await choice.inputValue(), 'event-horizon');
  await choice.selectOption('');
  await apply.click();
  await page.waitForFunction(() => __q3.P.livery === '' && !__q3.P.mesh.userData.liveryMaterial);
  for (let i = 0; i < 100 && !removed; i++) await delay(50);
  assert.ok(removed, 'other pilots see a live change to the saved finish');
  assert.deepEqual(await page.evaluate(() => [__q3.me.lo.paint, __q3.me.lo.trim]), [2, 1]);
  await choice.selectOption('skill-mining');
  await apply.click();
  await page.waitForFunction(() => __q3.P.livery === 'skill-mining');
  await page.reload();
  await page.waitForFunction(() => window.__q3?.P?.alive && __q3.P.livery === 'skill-mining');
  await page.evaluate(() => __q3.send({ t: 'equipLivery', id: '' }));
  await page.waitForFunction(() => /dock/i.test(document.querySelector('#livery-status').textContent));
  assert.equal(await page.evaluate(() => __q3.P.livery), 'skill-mining');
  await openHangar();
  await choice.selectOption('');
  await apply.click();
  await page.waitForFunction(() => __q3.P.livery === '');
  assert.deepEqual(errors, []);
  console.log(
    'PASS twelve distinct previews, locked preview, rotation, equip, multiplayer roster, hull change, reconnect and restore',
  );
})()
  .catch(e => {
    console.error(e);
    process.exitCode = 1;
  })
  .finally(async () => {
    observer?.terminate();
    if (browser) await browser.close();
    if (server.exitCode === null) {
      const exit = once(server, 'exit');
      server.kill();
      await exit;
    }
  });
