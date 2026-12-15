const fs = require('fs'),
  path = require('path'),
  assert = require('node:assert/strict'),
  { spawn } = require('child_process');
const { launchBrowser, browserExecutable, fixtureGraphics } = require('./test-support/browser.cjs');
const software = process.env.QUB3_SOFTWARE_WEBGL === '1';
const out = path.resolve(__dirname, '../test-results'),
  db = path.join(out, 'living-world.json'),
  tokens = ['a'.repeat(48), 'b'.repeat(48)];
const base = n => ({
  callsign: n,
  named: true,
  picked: true,
  tutDone: false,
  tutOffer: false,
  owned: { hull: ['fighter'] },
  lo: { hull: 'fighter', wep: 'laser', wep2: 'laser', shd: 'refractor' },
  rating: 1000,
  w: 0,
  l: 0,
  d: 0,
  matches: 0,
  credits: 0,
  up: {},
  cargo: { ferrite: 10 },
  vault: {},
  fit: {},
  skills: { salvage: 1000000 },
  fitMoved: 1,
});
fs.writeFileSync(
  db,
  JSON.stringify({
    players: Object.fromEntries(
      tokens.map((t, i) => [
        t,
        {
          ...base(i ? 'Visitor' : 'Reco'),
          cosmetics: i ? [] : ['frog', 'bee', 'strawberry', 'carrot', 'eggplant', 'pea-pod'],
        },
      ]),
    ),
    bots: null,
    steam: {},
    bans: {},
  }),
);
const server = spawn(process.execPath, ['server.js'], {
  cwd: __dirname,
  windowsHide: true,
  env: {
    ...process.env,
    HOST: '127.0.0.1',
    PORT: '8118',
    ADMIN_PORT: '8119',
    QUB3_DATA: db,
    QUB3_LEDGER: path.join(out, 'living-world-ledger.jsonl'),
    QUB3_ACCOUNTS: 'off',
    STUB_OPEN: '1',
    QUB3_TEST: '1',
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
async function pilot(token) {
  const page = await browser.newPage({
    viewport: { width: 1440, height: 1000 },
    deviceScaleFactor: software ? 0.5 : 1,
  });
  page.on('pageerror', e => errors.push(e.stack));
  await page.addInitScript(
    ({ token: t, graphics }) => {
      localStorage.setItem('qub3_tok', JSON.stringify(t));
      localStorage.setItem(
        'qub3_me',
        JSON.stringify({
          set: graphics,
        }),
      );
    },
    {
      token,
      graphics: fixtureGraphics({
        quality: 'high',
        preset: 'high',
        scale: 1,
        aa: true,
        bgMute: false,
        visuals: !software,
        music: 0,
        fpsCap: 60,
      }),
    },
  );
  await page.goto('http://127.0.0.1:8118/play');
  await page.waitForFunction(() => window.__q3?.G.state === 'match', null, { timeout: 60000 });
  await page.evaluate(() => {
    __q3.P.thr = 0;
  });
  return page;
}
async function tp(page, p) {
  await page.evaluate(p => {
    const q = __q3;
    q.G.engineOff = false;
    q.P.engineOff = false;
    q.G.gearDown = false;
    q.P.gearDown = false;
    q.P.thr = 0;
    q.send({ t: 'tp', p, q: [0, 0, 0, 1] });
  }, p);
  await sleep(400);
}
(async () => {
  for (let i = 0; i < 100 && !log.includes('QUB3 server on'); i++) await sleep(100);
  browser = await launchBrowser({
    headless: true,
    executablePath: browserExecutable,
    args: ['--enable-webgl', '--ignore-gpu-blocklist', '--autoplay-policy=no-user-gesture-required'],
  });
  const a = await pilot(tokens[0]),
    b = await pilot(tokens[1]);
  assert.deepEqual(
    await a.evaluate(() =>
      __q3.G.ships
        .filter(s => s.npcKind)
        .map(s => s.npcKind)
        .sort(),
    ),
    ['civilian', 'civilian', 'civilian', 'civilian', 'civilian', 'civilian', 'guardian'],
  );
  const before = await a.evaluate(() => __q3.G.ships.find(s => s.capital).pos.toArray());
  await sleep(1200);
  assert.ok(
    await a.evaluate(p => __q3.G.ships.find(s => s.capital).pos.distanceTo(new THREE.Vector3(...p)) > 5, before),
  );
  console.log('PASS shared guardian and six moving civilian ships');
  await require('./dock-pilot.cjs').parkBrowser(a);
  await require('./dock-pilot.cjs').parkBrowser(b, 1);
  await b.evaluate(() => __q3.send({ t: 'lo', lo: { ...__q3.me.lo, skin: 'frog' } }));
  await sleep(300);
  assert.equal(await b.evaluate(() => __q3.me.lo.skin), '');
  await b.evaluate(() => __q3.show('hangar'));
  await b.locator('[data-htab="cosmetics"]').click();
  assert.equal(await b.locator('#garden-options').isVisible(), false);
  await b.keyboard.press('Escape');
  await a.evaluate(() => __q3.show('hangar'));
  await a.locator('[data-htab="cosmetics"]').click();
  await a.locator('[data-g="skin"][data-k="frog"]').click();
  await a.waitForFunction(() => __q3.P.lo.skin === 'frog');
  await b.waitForFunction(() => __q3.G.ships.some(s => s.name === 'Reco' && s.lo.skin === 'frog'));
  // The visitor has observed the remote skin. Release its renderer before the landing and boss checks.
  await b.close();
  await a.keyboard.press('Escape');
  await a.keyboard.press('Escape');
  await a.waitForFunction(() => !document.querySelector('.screen.on') && !__q3.G.released);
  for (const skin of ['frog', 'bee', 'strawberry', 'carrot', 'eggplant', 'pea-pod']) {
    await a.evaluate(skin => __q3.send({ t: 'lo', lo: { ...__q3.me.lo, skin } }), skin);
    await a.waitForFunction(skin => __q3.P.lo.skin === skin, skin);
    await a.waitForFunction(() => __q3.P.park > 0 && __q3.P.mesh.userData.gear.visible);
    await a.waitForFunction(() => Math.abs(__q3.P.pos.y - QUB3.landingHeight(__q3.P.lo)) < 0.04);
    await a.evaluate(() => {
      __q3.view = { p: [9, 7, 552], at: [0, 4, 540] };
      document.querySelector('#hud').style.opacity = 0;
      document.querySelector('#hud2d').style.opacity = 0;
    });
    await a.screenshot({ path: path.join(out, 'living-' + skin + '.png') });
  }
  console.log('PASS all six Reco designs equip and render remotely; unauthorized equip rejected; landing feet deploy');
  await a.evaluate(() => {
    __q3.view = null;
    __q3.me.set.cockpit = true;
    document.querySelector('#hud').style.opacity = 1;
    document.querySelector('#hud2d').style.opacity = 1;
  });
  await sleep(2200);
  await a.screenshot({ path: path.join(out, 'living-cockpit.png') });
  await a.setViewportSize({ width: 390, height: 844 });
  await sleep(300);
  await a.screenshot({ path: path.join(out, 'living-cockpit-mobile.png') });
  await a.setViewportSize({ width: 1440, height: 1000 });
  console.log(
    'Render counters',
    await a.evaluate(() => ({
      calls: __q3.R.info.render.calls,
      triangles: __q3.R.info.render.triangles,
      geometries: __q3.R.info.memory.geometries,
      textures: __q3.R.info.memory.textures,
    })),
  );
  await a.evaluate(() => {
    __q3.me.set.cockpit = false;
    __q3.G.engineOff = false;
    __q3.P.engineOff = false;
  });
  await tp(a, [-2122, 160, 1225]);
  await a.waitForFunction(() => __q3.G.rimWarn);
  const warning = await a.evaluate(() => __q3.G.rimWarn.lines.join(' '));
  assert.match(warning, /drop the entire hold/);
  assert.match(warning, /Hub with your fitted modules/);
  await a.evaluate(() => __q3.send({ t: 'rimok' }));
  await a.waitForFunction(() => __q3.G.sector === 'rim');
  await a.waitForFunction(() => __q3.G.ships.some(s => s.npcKind === 'dreadnought'));
  assert.equal(await a.evaluate(() => __q3.G.ships.filter(s => s.npcKind === 'dreadnought').length), 1);
  const boss = await a.evaluate(() => __q3.G.ships.find(s => s.capital).pos.toArray());
  await tp(a, [boss[0], boss[1] + 130, boss[2] + 470]);
  await a.evaluate(() => {
    const b = __q3.G.ships.find(s => s.capital);
    __q3.view = {
      p: b.pos
        .clone()
        .add(new THREE.Vector3(340, 160, 430))
        .toArray(),
      at: b.pos.toArray(),
    };
  });
  await sleep(400);
  await a.screenshot({ path: path.join(out, 'living-black-crown.png') });
  await a.evaluate(() => {
    __q3.view = null;
    __q3.G.engineOff = true;
    const b = __q3.G.ships.find(s => s.capital),
      p = __q3.P;
    const q = new THREE.Quaternion().setFromRotationMatrix(
      new THREE.Matrix4().lookAt(p.pos, b.pos, new THREE.Vector3(0, 1, 0)),
    );
    __q3.send({ t: 'tp', p: p.pos.toArray(), q: q.toArray() });
  });
  await a.evaluate(() => {
    __q3.K.Mouse0 = true;
  });
  await a.waitForFunction(() => __q3.G.ships.find(s => s.capital).sh < 5900, null, { timeout: 12000 });
  await a.evaluate(() => {
    __q3.K.Mouse0 = false;
  });
  // QoL deliberately prevents the boss from targeting a powered-down ship.
  await a.waitForFunction(() => __q3.P.engineOff);
  await a.waitForTimeout(300);
  assert.equal(await a.evaluate(() => __q3.G.ships.find(s => s.capital).tgt?.id === __q3.P.id), false);
  await a.evaluate(() => {
    __q3.G.engineOff = false;
  });
  await a.waitForFunction(() => !__q3.P.engineOff);
  await a.waitForFunction(() => __q3.P.sh < 400);
  console.log('PASS actual player fire damages capital shields and the boss returns fire');
  const xp = await a.evaluate(() => __q3.me.skills.piloting);
  await a.evaluate(() => __q3.send({ t: 'worldtest', action: 'defeat' }));
  await a.waitForFunction(() => !__q3.G.ships.find(s => s.capital).alive);
  await a.waitForFunction(() => [...__q3.G.wrecks.values()].some(w => w.n === 78));
  await a.waitForFunction(xp => __q3.me.skills.piloting === xp + 600, xp);
  await a.evaluate(() => __q3.send({ t: 'worldtest', action: 'defeat' }));
  await sleep(400);
  assert.equal(await a.evaluate(() => [...__q3.G.wrecks.values()].filter(w => w.n === 78).length), 1);
  assert.equal(await a.evaluate(() => __q3.me.skills.piloting), xp + 600);
  const wreck = await a.evaluate(() => {
    const w = [...__q3.G.wrecks.values()].find(w => w.n === 78);
    return { id: w.id, p: w.p.toArray() };
  });
  await tp(a, [wreck.p[0], wreck.p[1] + 10, wreck.p[2]]);
  await a.evaluate(id => __q3.send({ t: 'hack', id }), wreck.id);
  await a.waitForFunction(() => __q3.G.hack);
  const loot = await a.evaluate(() => __q3.G.hack.stacks);
  assert.deepEqual(Object.fromEntries(loot), { hcore: 2, prism: 2, core: 8, qubite: 40, lattice: 6, circuitry: 20 });
  await a.evaluate(() => {
    const h = __q3.G.hack;
    __q3.send({ t: 'hackdone', clicks: h.pz.rot.map(r => (4 - r) % 4) });
  });
  await a.waitForFunction(() => __q3.me.cargo.prism === 2 && __q3.me.cargo.hcore === 2);
  await a.evaluate(() => __q3.send({ t: 'worldtest', action: 'respawn' }));
  await a.waitForFunction(() => __q3.G.ships.find(s => s.capital).alive);
  assert.equal(await a.evaluate(() => __q3.G.ships.filter(s => s.capital).length), 1);
  assert.deepEqual(errors, []);
  assert.ok(!log.includes('match step error'));
  console.log('PASS capital death, single loot drop/XP award, hacking recovery, and unique boss respawn');
})()
  .catch(e => {
    console.error(e);
    console.error(errors);
    process.exitCode = 1;
  })
  .finally(async () => {
    if (browser) await browser.close();
    server.kill();
    fs.writeFileSync(path.join(out, 'living-world-server.log'), log);
  });
