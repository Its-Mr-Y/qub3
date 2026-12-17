const fs = require('fs'),
  path = require('path'),
  assert = require('node:assert/strict'),
  { spawn } = require('child_process');
const { launchBrowser, browserExecutable, fixtureGraphics } = require('./test-support/browser.cjs');
const { clearBerthAngle, parkBrowser } = require('./dock-pilot.cjs');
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
      // Exercise unlocked controls only; never capture the host pointer.
      Element.prototype.requestPointerLock = () => Promise.reject(new Error('Pointer lock disabled in fixture'));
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
  await require('./dock-pilot.cjs').departBrowser(page);
  await page.evaluate(p => {
    __q3.send({ t: 'tp', p, q: [0, 0, 0, 1] });
  }, p);
  await page
    .waitForFunction(p => __q3.P.pos.distanceTo(new THREE.Vector3(...p)) < 5, p)
    .catch(async error => {
      console.error('Teleport did not arrive', {
        target: p,
        state: await page.evaluate(() => ({
          p: __q3.P.pos.toArray(),
          v: __q3.P.vel.toArray(),
          sector: __q3.G.sector,
          park: __q3.P.park,
          gear: __q3.P.gearDown,
          rimWarn: __q3.G.rimWarn,
        })),
      });
      throw error;
    });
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
    ['guardian'],
  );
  const before = await a.evaluate(() => __q3.G.ships.find(s => s.capital).pos.toArray());
  await sleep(1200);
  assert.ok(
    await a.evaluate(p => __q3.G.ships.find(s => s.capital).pos.distanceTo(new THREE.Vector3(...p)) > 5, before),
  );
  console.log('PASS shared moving guardian; small Hub ships reserved for real pilots');
  const angle = clearBerthAngle();
  await parkBrowser(a, angle);
  await parkBrowser(b, angle + Math.PI / 6);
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
    // The deck moves vertically while each input eases the hull toward it at
    // 4/s. Its settled height lags the deck by approximately deck velocity / 4,
    // rather than converging to the old stationary ring's absolute Y = 0.
    const parkStep = await a.evaluate(() => __q3.N.seq);
    const landing = await a.waitForFunction(
      step => {
        const { P, N, G } = __q3,
          t = G.hubSeconds,
          height = QUB3.hubDiscPos(0, t).y + QUB3.landingHeight(P.lo) - QUB3.hubDiscVel(0, t).y / 4;
        if (Math.abs(P.pos.y - height) < 0.5 || N.seq >= step + 150)
          return { y: P.pos.y, height, parked: P.park, steps: N.seq - step, hubSeconds: t, clockOffsetMs: N.off };
      },
      parkStep,
      { timeout: software ? 90000 : 30000 },
    );
    const settled = await landing.jsonValue();
    assert.ok(settled.parked > 0 && Math.abs(settled.y - settled.height) < 0.5, JSON.stringify(settled));
    await a.evaluate(() => {
      const p = __q3.P.pos;
      __q3.view = { p: [p.x + 9, p.y + 7, p.z + 12], at: p.toArray() };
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
  });
  // Black Rim is PvE in the current sector table. Only PvP destinations use
  // the cargo-loss confirmation branch in Match.step; Rim now travels directly.
  const rim = await a.evaluate(() => ({
    gate: QUB3.SECTORS.hub.gates.find(g => g.to === 'rim').p,
    pvp: QUB3.SECTORS.rim.pvp,
  }));
  assert.equal(rim.pvp, false, 'Black Rim is a PvE destination');
  await require('./dock-pilot.cjs').departBrowser(a);
  await a.evaluate(p => __q3.send({ t: 'tp', p, q: [0, 0, 0, 1] }), rim.gate);
  await a.waitForFunction(() => __q3.G.sector === 'rim');
  assert.equal(await a.evaluate(() => __q3.G.rimWarn), null, 'PvE Rim does not ask for PvP cargo-loss consent');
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
  // Keep the real beam-damage guarantee: a capital broadphase/compound-box
  // rejection is a runtime failure, not a reason to substitute worldtest damage.
  await a
    .waitForFunction(() => __q3.G.ships.find(s => s.capital).sh < 5900, null, { timeout: 12000 })
    .catch(async error => {
      console.error(
        'Capital fire state',
        JSON.stringify(
          await a.evaluate(() => ({
            player: {
              p: __q3.P.pos.toArray(),
              q: __q3.P.q.toArray(),
              hp: __q3.P.hp,
              sh: __q3.P.sh,
              lo: __q3.P.lo,
              thr: __q3.P.thr,
            },
            boss: __q3.G.ships.filter(s => s.capital).map(s => ({ p: s.pos.toArray(), sh: s.sh, hp: s.hp })),
            released: __q3.G.released,
            mouse: __q3.K.Mouse0,
            cur: __q3.G.cur,
            tool: __q3.G.tool,
            heat: __q3.P.heat,
            fireT: __q3.P.fireT,
            aim: __q3.G.aimDir?.toArray(),
          })),
        ),
      );
      throw error;
    });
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
  const priorWrecks = await a.evaluate(() => [...__q3.G.wrecks.keys()]);
  await a.evaluate(() => __q3.send({ t: 'worldtest', action: 'defeat' }));
  await a.waitForFunction(() => !__q3.G.ships.find(s => s.capital).alive);
  await a.waitForFunction(ids => [...__q3.G.wrecks.keys()].some(id => !ids.includes(id)), priorWrecks);
  await sleep(400); // Receive the canister and any separate floating boss weapon.
  const newWrecks = await a.evaluate(
    ids =>
      [...__q3.G.wrecks.values()]
        .filter(w => !ids.includes(w.id))
        .map(w => ({ id: w.id, n: w.n, p: w.p.toArray(), drop: w.drop, cont: w.cont })),
    priorWrecks,
  );
  const capitalWrecks = newWrecks.filter(w => !w.drop && !w.cont && w.n >= 81 && w.n <= 83);
  assert.equal(capitalWrecks.length, 1, 'One capital death creates exactly one salvage canister');
  const wreck = capitalWrecks[0];
  assert.ok(
    newWrecks.every(w => w.id === wreck.id || (w.drop && w.n === 1)),
    'Any extra entry is a floating weapon drop',
  );
  // The fixed 78-unit capital drop now also includes three guaranteed Rim
  // Void Singularity Cores, plus independently rolled salvageCase/wreckLead.
  assert.ok(wreck.n >= 81 && wreck.n <= 83, 'Capital wreck includes the mandatory Rim drop');
  await a.waitForFunction(xp => __q3.me.skills.piloting === xp + 600, xp);
  await a.evaluate(() => __q3.send({ t: 'worldtest', action: 'defeat' }));
  await sleep(400);
  assert.deepEqual(
    await a.evaluate(
      ids => [...__q3.G.wrecks.keys()].filter(id => !ids.includes(id)).sort((a, b) => a - b),
      priorWrecks,
    ),
    newWrecks.map(w => w.id).sort((a, b) => a - b),
    'Repeating defeat cannot create another canister or weapon drop',
  );
  assert.equal(await a.evaluate(() => __q3.me.skills.piloting), xp + 600);
  await tp(a, [wreck.p[0], wreck.p[1] + 10, wreck.p[2]]);
  await a.evaluate(id => __q3.send({ t: 'hack', id }), wreck.id);
  await a.waitForFunction(() => __q3.G.hack);
  const loot = await a.evaluate(() => __q3.G.hack.stacks);
  const items = Object.fromEntries(loot);
  const guaranteedLoot = { hcore: 2, prism: 2, core: 8, qubite: 40, lattice: 6, circuitry: 20, voidHeart: 3 };
  for (const key of ['salvageCase', 'wreckLead']) {
    if (Object.hasOwn(items, key)) {
      assert.equal(items[key], 1, 'Optional capital drop is a single ' + key);
      delete items[key];
    }
  }
  assert.deepEqual(items, guaranteedLoot, 'All guaranteed stacks present, with no unexpected loot');
  assert.equal(
    loot.reduce((n, [, count]) => n + count, 0),
    wreck.n,
    'Wreck count equals revealed stacks',
  );
  await a.evaluate(() => {
    const h = __q3.G.hack;
    __q3.send({ t: 'hackdone', clicks: h.pz.rot.map(r => (4 - r) % 4) });
  });
  await a.waitForFunction(
    items => Object.entries(items).every(([key, n]) => __q3.me.cargo[key] === n),
    Object.fromEntries(loot),
  );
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
