const fs = require('fs'),
  path = require('path'),
  assert = require('assert/strict'),
  { spawn, spawnSync } = require('child_process');
const { launchBrowser, browserExecutable, fixtureGraphics } = require('./test-support/browser.cjs');
const root = __dirname,
  out = path.resolve(root, '../test-results'),
  db = path.join(out, 'browser.json');
fs.mkdirSync(out, { recursive: true });
spawnSync(process.execPath, ['fish-test.js', '--seed', db], { cwd: root });
let log = '',
  server = spawn(process.execPath, ['server.js'], {
    cwd: root,
    windowsHide: true,
    env: {
      ...process.env,
      HOST: '127.0.0.1',
      PORT: '8102',
      ADMIN_PORT: '8103',
      QUB3_DATA: db,
      QUB3_LEDGER: path.join(out, 'browser-ledger.jsonl'),
      QUB3_TEST: '1',
      QUB3_ACCOUNTS: 'off',
      STUB_OPEN: '1',
      PIRATES: '0',
      RIM_HUNTERS: '0',
    },
  });
server.stdout.on('data', d => (log += d));
server.stderr.on('data', d => (log += d));
const errors = [];
const software = process.env.QUB3_SOFTWARE_WEBGL === '1';
const gasTowObserved = new WeakMap();
let browser;
const sleep = ms => new Promise(r => setTimeout(r, ms));
async function pageFor(token, viewport = { width: 1440, height: 1000 }) {
  const context = await browser.newContext({ viewport });
  await context.addInitScript(
    ({ token, graphics }) => {
      localStorage.setItem('qub3_tok', JSON.stringify(token));
      localStorage.setItem('qub3_me', JSON.stringify({ picked: true, set: graphics }));
    },
    {
      token,
      graphics: fixtureGraphics({
        preset: 'high',
        quality: 'high',
        aa: true,
        scale: 1,
        fpsCap: 60,
        visuals: !software,
      }),
    },
  );
  const page = await context.newPage();
  page.on('pageerror', e => errors.push(e.stack));
  page.on('websocket', ws =>
    ws.on('framereceived', ({ payload }) => {
      const m = JSON.parse(payload);
      if (m.t === 'fs' && m.gas && m.drag) gasTowObserved.set(page, true);
    }),
  );
  await page.goto('http://127.0.0.1:8102/play');
  await page.waitForFunction(() => window.__q3?.N.pid, null, { timeout: 60000 });
  await page.evaluate(() => __q3.send({ t: 'sector' }));
  await page.waitForFunction(
    () => __q3.P && __q3.G.state === 'match' && Number.isFinite(__q3.P.spawnAt) && __q3.G.cd <= 0,
  );
  return page;
}
async function peachskipTracking(angler) {
  await angler.evaluate(() => {
    const q = __q3;
    q.K.Mouse0 = false;
    q.P.thr = 0;
    q.G.cur.x = q.G.cur.y = 0;
    if (!q.G.engineOff) q.toggleEngine();
  });
  await angler.waitForFunction(() => __q3.P.engineOff);
  const habitat = await angler.evaluate(() => {
    const q = __q3,
      T = THREE,
      S = QUB3,
      ship = q.P,
      rocks = q.G.field.concat(q.G.hulks || []);
    const sites = S.peachHabitats(q.G.field, new T.Vector3(...S.SECTORS.haven.gates[0].p));
    if (q.G.peach.sites.length < 2) throw Error('Expected multiple Haven habitats');
    for (const site of sites) {
      const aim = new T.Vector3(...site.aim),
        outward = aim
          .clone()
          .sub(new T.Vector3(...site.pocket))
          .normalize();
      const dir = outward.clone().negate(),
        rot = new T.Quaternion().setFromUnitVectors(new T.Vector3(0, 0, -1), dir);
      const position = aim.clone().addScaledVector(outward, 35);
      const origin = S.fishAnchor(ship, position, rot);
      const body = { pos: position.clone(), r: ship.r, vel: new T.Vector3() };
      S.collide(body, rocks, () => {}, q.G.bound, q.G.mined);
      if (
        body.pos.distanceTo(position) > 0.01 ||
        !S.peachCastSite(
          [site],
          origin,
          dir,
          100,
          rocks,
          q.G.mined,
          q.G.ships.filter(s => s !== ship),
          body,
        )
      )
        continue;
      q.send({ t: 'tp', p: position.toArray(), q: rot.toArray() });
      q.N.pend = [];
      q.N.out = [];
      ship.pos.copy(position);
      ship.vpos.copy(position);
      ship.q.copy(rot);
      ship.vq.copy(rot);
      ship.vel.set(0, 0, 0);
      ship.av.set(0, 0, 0);
      ship.corr.set(0, 0, 0);
      return { rock: site.rock, pocket: site.pocket };
    }
    throw Error('No clear approach to a Haven overhang');
  });
  await angler.waitForFunction(rock => {
    const site = __q3.G.peach.near,
      untilNext = site?.nextPuff - performance.now();
    return (
      site?.rock === rock &&
      !document.querySelector('#fishcard').classList.contains('on') &&
      untilNext > 900 &&
      untilNext < 1200
    );
  }, habitat.rock);
  await angler.screenshot({ path: path.join(out, 'peachskip-overhang.png') });
  await angler.evaluate(() => {
    __q3.K.Mouse0 = true;
  });
  await angler.waitForFunction(() => __q3.G.fish?.tracked && __q3.G.fish.ph === 'wait');
  await angler.evaluate(() => {
    __q3.K.Mouse0 = false;
  });
  await angler.waitForFunction(() => __q3.G.fish?.ph === 'bite');
  await angler.evaluate(() => {
    const q = __q3;
    q.K.Mouse0 = true;
    const reeling = setInterval(() => {
      const f = q.G.fish;
      if (!f) {
        q.K.Mouse0 = false;
        clearInterval(reeling);
      } else if (f.ph === 'reel') {
        if (f.tn > 0.62) q.K.Mouse0 = false;
        else if (f.tn < 0.3) q.K.Mouse0 = true;
      }
    }, 35);
  });
  await angler.waitForFunction(
    () => __q3.G.peach.offer && /Tag and release/.test(document.querySelector('#hackhint').textContent),
    null,
    { timeout: 30000 },
  );
  await angler.screenshot({ path: path.join(out, 'peachskip-tag-offer.png') });
  const carried = await angler.evaluate(() => __q3.me.cargo.haven_peachskip);
  await angler.keyboard.press('h');
  await angler.waitForFunction(() => __q3.G.peach.trail?.creature.parent === __q3.scene);
  await angler.waitForFunction(n => __q3.me.cargo.haven_peachskip === n - 1, carried);
  await angler.evaluate(pocket => __q3.send({ t: 'tp', p: pocket }), habitat.pocket);
  await angler.waitForFunction(
    () =>
      __q3.G.peach.pocket &&
      !__q3.G.peach.trail &&
      /Share pocket/.test(document.querySelector('#hackhint').textContent),
  );
  await angler.screenshot({ path: path.join(out, 'peachskip-ore-pocket.png') });
  await angler.keyboard.press('h');
  await angler.waitForFunction(() => __q3.G.peach.marks.size === 1 && !__q3.G.peach.pocket);
  const visitor = await pageFor('f'.repeat(47) + '1');
  await visitor.evaluate(() => __q3.send({ t: 'tp', p: QUB3.SECTORS.hub.gates.find(gate => gate.to === 'haven').p }));
  await visitor.waitForFunction(() => __q3.G.sector === 'haven' && __q3.G.peach?.marks.size === 1);
  assert.deepEqual(
    await visitor.evaluate(() => [...__q3.G.peach.marks.values()][0].position.toArray()),
    habitat.pocket,
  );
  await visitor.context().close();
  console.log('PASS Haven dust, targeted catch, field controls, tagged creature and shared pocket for a later pilot');
}
(async () => {
  for (let i = 0; i < 100 && !log.includes('QUB3 server on'); i++) await sleep(100);
  browser = await launchBrowser({
    headless: true,
    executablePath: browserExecutable,
    args: ['--enable-webgl', '--ignore-gpu-blocklist'],
  });
  const a = await pageFor('f'.repeat(47) + '1');
  await require('./dock-pilot.cjs').parkBrowser(a);
  await a.evaluate(() => __q3.show('station'));
  await a.screenshot({ path: path.join(out, 'station.png') });
  assert.ok(await a.locator('#stcraft').getByText('Fishing Rig Mk I', { exact: true }).count());
  assert.match(await a.locator('#stfish').innerText(), /Fish pay 65% of reference value\./);
  await a.locator('[data-stab="craft"]').click();
  await a.locator('[data-craft="rig1"]').click();
  await a.waitForFunction(() => __q3.me.vault.rig1 === 1);
  await a.locator('[data-stab="equip"]').click();
  await a.locator('[data-fit="tool"]').selectOption('rig1');
  await a.waitForFunction(() => __q3.me.fit.tool === 'rig1');
  await a.locator('[data-stab="sell"]').click();
  await a.locator('[data-sell="all"]').click();
  await a.locator('#dock-confirm').click();
  // The seeded vault has three 6 cr Crumbpods and two 19 cr Rivetgills.
  await a.waitForFunction(() => __q3.me.credits === 56);
  console.log('PASS browser craft, equip and sell all');
  // This pilot has no further assertions; release its renderer before fishing.
  await a.context().close();
  const b = await pageFor('e'.repeat(47) + '2', software ? { width: 640, height: 480 } : undefined);
  await b.evaluate(() => {
    const q = __q3;
    q.G.tool = true;
    q.G.released = false;
    q.P.thr = 0;
    if (!q.G.engineOff) q.toggleEngine();
  });
  // Drain the old thrust inputs before teleporting: engine shutdown preserves momentum.
  await sleep(300);
  await b.evaluate(
    pos => {
      const q = __q3;
      q.send({ t: 'tp', p: pos, q: [0, 0, 0, 1] });
      q.N.pend = [];
      q.N.out = [];
      q.P.vel.set(0, 0, 0);
      q.P.av.set(0, 0, 0);
      q.P.pos.fromArray(pos);
      q.P.vpos.copy(q.P.pos);
      q.P.q.identity();
      q.P.vq.identity();
    },
    (() => {
      const p = require('./fish-test-spots.cjs')('haven'),
        S = require('./shared')(require('three'));
      p[2] += 100 + S.CRAFT.rig1.fx.fish.range * 0.6;
      return p;
    })(),
  );
  await sleep(300);
  await b
    .waitForFunction(() => __q3.P.engineOff && __q3.P.vel.length() < 0.1, null, { timeout: 5000 })
    .catch(async e => {
      console.log(
        'FISH SETUP',
        await b.evaluate(() => ({
          cd: __q3.G.cd,
          engineOff: __q3.G.engineOff,
          shipEngineOff: __q3.P.engineOff,
          velocity: __q3.P.vel.toArray(),
          throttle: __q3.P.thr,
          pos: __q3.P.pos.toArray(),
        })),
      );
      throw e;
    });
  await b.evaluate(() => {
    __q3.K.Mouse0 = true;
  });
  await b.waitForFunction(() => __q3.G.fish?.ph === 'wait', null, { timeout: 5000, polling: 50 });
  await b.evaluate(() => {
    __q3.K.Mouse0 = false;
  });
  await sleep(1500);
  await b.screenshot({ path: path.join(out, 'fishing-cast.png') });
  const detail = await b.evaluate(() => {
    const q = __q3,
      p = q.P,
      f = p.fl,
      T = THREE;
    const local = f.mount.position.clone().sub(p.vpos).applyQuaternion(p.vq.clone().invert());
    q.view = {
      p: p.vpos
        .clone()
        .add(new T.Vector3(12, -6, 13).applyQuaternion(p.vq))
        .toArray(),
      at: p.vpos
        .clone()
        .add(new T.Vector3(0, -4, -2).applyQuaternion(p.vq))
        .toArray(),
    };
    return { mountY: local.y, links: f.links.count, children: f.bob.children.length };
  });
  console.log('CHAIN DETAIL', JSON.stringify(detail));
  assert.ok(detail.mountY < 0 && detail.links >= 4 && detail.children === 3);
  console.log('PASS belly winch and linked hook', JSON.stringify(detail));
  await sleep(500);
  await b.screenshot({ path: path.join(out, 'chain-detail.png') });
  await b.evaluate(() => {
    __q3.view = null;
  });
  gasTowObserved.set(b, false);
  await b.evaluate(() => {
    if (__q3.G.engineOff) __q3.toggleEngine();
    __q3.P.thr = -0.08;
    // Maintain the fixture's gentle tow through authoritative reconciliation.
    const q = __q3;
    // Respond when the game processes an update so the normal input loop has
    // the full server bite window, even when a software-rendered frame is slow.
    q.fishingTest = { sawBite: false, sawReel: false };
    function steerLine() {
      const fish = q.G.fish;
      if (fish?.ph === 'wait') q.P.thr = -0.08;
      else if (fish?.ph === 'bite') {
        q.fishingTest.sawBite = true;
        q.P.thr = 0;
        q.K.Mouse0 = true;
      } else if (fish?.ph === 'reel') {
        q.fishingTest.sawReel = true;
        q.P.thr = 0;
        if (fish.tn > 0.62) q.K.Mouse0 = false;
        else if (fish.tn < 0.3) q.K.Mouse0 = true;
      } else if (!fish) {
        q.K.Mouse0 = false;
        clearInterval(timer);
        q.N.ws.removeEventListener('message', steerLine);
      }
    }
    const timer = setInterval(steerLine, 20);
    q.N.ws.addEventListener('message', steerLine);
  });
  // Observe every authoritative update; a frame-based poll can miss transient drag.
  for (let n = 0; n < 200 && !gasTowObserved.get(b); n++) await sleep(50);
  assert.ok(gasTowObserved.get(b), 'authoritative line is towing through gas');
  await b
    .waitForFunction(() => __q3.fishingTest.sawBite, null, {
      timeout: software ? 100000 : 25000,
      polling: 50,
    })
    .catch(async error => {
      console.log(
        'BITE STATE',
        await b.evaluate(() => ({
          fish: __q3.G.fish,
          position: __q3.P.pos.toArray(),
          velocity: __q3.P.vel.toArray(),
          throttle: __q3.P.thr,
          engineOff: __q3.P.engineOff,
          pendingInputs: __q3.N.pend.length,
        })),
      );
      throw error;
    });
  await b.waitForFunction(() => __q3.fishingTest.sawReel, null, { timeout: 4000 });
  await b.screenshot({ path: path.join(out, 'fishing-hooked.png') });
  await sleep(2500);
  await b.screenshot({ path: path.join(out, 'fishing-reel.png') });
  await b.waitForFunction(() => document.querySelector('#fishcard').classList.contains('on'), null, { timeout: 60000 });
  await b.screenshot({ path: path.join(out, 'fishing-catch.png') });
  console.log('PASS real browser catch and result card');
  await peachskipTracking(b);
  await b.evaluate(() => {
    __q3.show('skills');
    __q3.G.skillDetail = 'fishing';
    __q3.renderSkills();
  });
  assert.equal(await b.locator('.flgrid .fl').count(), 36);
  if (software) await b.setViewportSize({ width: 1440, height: 1000 });
  await b.screenshot({ path: path.join(out, 'fish-log.png') });
  await b.setViewportSize({ width: 390, height: 844 });
  await b.screenshot({ path: path.join(out, 'fish-log-mobile.png') });
  console.log('PASS fish log desktop and small viewport');
  const collisions = await b.evaluate(() => {
    const q = __q3,
      S = QUB3,
      T = THREE,
      p = q.P,
      oldPos = p.vpos.clone(),
      oldQ = p.vq.clone(),
      oldFish = q.G.fish,
      oldShips = q.G.ships;
    function animate(from, target) {
      p.vpos.copy(from);
      p.vq.identity();
      q.fishLine(p, target);
      const f = p.fl;
      f.age = 2;
      f.started = true;
      f.b.copy(target);
      f.target.copy(target);
      f.bob.position.copy(from);
      q.fishLines(1 / 60);
      const result = f.bob.position.clone();
      q.fishLine(p, null);
      return result;
    }
    try {
      q.G.fish = null;
      q.G.ships = [p];
      const rock = q.G.field.find(a => a.n > 10),
        V = S.AST_V;
      let i = 0;
      for (let j = 1; j < rock.n; j++) if (rock.vox[j * 4] < rock.vox[i * 4]) i = j;
      const cube = new T.Vector3(rock.vox[i * 4] * V, rock.vox[i * 4 + 1] * V, rock.vox[i * 4 + 2] * V).add(rock.c),
        from = cube.clone().add(new T.Vector3(-20, 0, 0)),
        target = cube.clone().add(new T.Vector3(20, 0, 0));
      const rockResult = animate(from, target),
        rockClearance = cube.x - rockResult.x;
      // Run the actual render animation against another ship in the clear fishing area.
      const center = oldPos.clone(),
        other = { id: 99999, pos: center, r: 4, alive: true };
      q.G.ships = [p, other];
      const shipResult = animate(
          center.clone().add(new T.Vector3(-20, 0, 0)),
          center.clone().add(new T.Vector3(20, 0, 0)),
        ),
        shipClearance = center.x - shipResult.x;
      return { rockClearance, shipClearance, hookRadius: S.FISH_HOOK_RADIUS, rockHalf: V / 2 };
    } finally {
      q.fishLine(p, null);
      p.vpos.copy(oldPos);
      p.vq.copy(oldQ);
      q.G.fish = oldFish;
      q.G.ships = oldShips;
    }
  });
  assert.ok(collisions.rockClearance >= collisions.hookRadius + collisions.rockHalf);
  assert.ok(collisions.shipClearance >= 4 + collisions.hookRadius - 0.02);
  console.log('PASS rendered hook cannot animate through asteroid or ship', JSON.stringify(collisions));
  await b.setViewportSize({ width: 1440, height: 1000 });
  const wrapping = await b.evaluate(() => {
    const q = __q3,
      S = QUB3,
      T = THREE,
      p = q.P,
      oldPos = p.vpos.clone(),
      oldQ = p.vq.clone(),
      oldFish = q.G.fish,
      oldShips = q.G.ships,
      oldCam = q.cam.position.clone(),
      oldCamQ = q.cam.quaternion.clone();
    const results = [];
    let preview = null;
    try {
      q.G.fish = null;
      p.vq.identity();
      q.G.ships = [p];
      const rock = q.G.field.find(a => a.r > 10 && a.r < 18),
        objects = q.G.field.concat(q.G.hulks || []);
      for (const kind of ['asteroid', 'ship']) {
        const center = kind === 'asteroid' ? rock.c.clone() : oldPos.clone(),
          radius = kind === 'asteroid' ? rock.r : 4,
          other = { id: 99999, pos: center.clone(), r: radius, alive: true };
        q.G.ships = kind === 'ship' ? [p, other] : [p];
        p.vpos.copy(center).add(new T.Vector3(-radius - 8, 0, 0));
        const start = S.fishAnchor(p, p.vpos, p.vq),
          end = center.clone().add(new T.Vector3(radius + 8, 0, 0)),
          F = {};
        if (!S.fishRope(F, start, end, objects, q.G.mined, q.G.ships, p, 300))
          throw Error('No ' + kind + ' test route');
        q.fishLine(p, end, S.fishRopePack(F), true);
        p.fl.started = true;
        p.fl.bob.position.copy(end);
        q.cam.position.copy(center).add(new T.Vector3(25, 20, 35));
        q.cam.lookAt(center);
        q.fishLines(1 / 60);
        const f = p.fl,
          points = f.route;
        if (!points || points.length < 3) throw Error(kind + ' must have a visible bend');
        for (let i = 1; i < points.length; i++)
          if (S.fishLineBlocked(points[i - 1], points[i], objects, q.G.mined, q.G.ships, p))
            throw Error(kind + ' rendered span crosses a solid');
        if (f.line.geometry.drawRange.count !== points.length) throw Error('Distant line drops bend points');
        const matrix = new T.Matrix4(),
          point = new T.Vector3();
        for (let i = 0; i < f.links.count; i++) {
          f.links.getMatrixAt(i, matrix);
          point.setFromMatrixPosition(matrix);
          if (S.fishLineBlocked(point, point, objects, q.G.mined, q.G.ships, p, 0.36))
            throw Error('Chain link inside ' + kind);
        }
        results.push({ kind, bends: points.length - 2, length: S.fishRopeLength(points), links: f.links.count });
        if (kind === 'asteroid') {
          q.R.render(q.scene, q.cam);
          preview = q.R.domElement.toDataURL('image/png');
        }
        q.cam.position.copy(center).addScalar(2000);
        q.fishLines(1 / 60);
        if (f.links.visible || !f.line.visible) throw Error('Distant line representation missing');
        q.fishLine(p, null);
      }
      return { results, preview };
    } finally {
      q.fishLine(p, null);
      p.vpos.copy(oldPos);
      p.vq.copy(oldQ);
      q.G.fish = oldFish;
      q.G.ships = oldShips;
      q.cam.position.copy(oldCam);
      q.cam.quaternion.copy(oldCamQ);
    }
  });
  fs.writeFileSync(path.join(out, 'chain-wrapping.png'), Buffer.from(wrapping.preview.split(',')[1], 'base64'));
  delete wrapping.preview;
  console.log('PASS full rendered chain and distant line wrap asteroids and ships', JSON.stringify(wrapping));
  assert.deepEqual(errors, []);
  assert.ok(!log.includes('match step error'));
  fs.writeFileSync(
    path.join(out, 'browser.log'),
    'ALL PASS\n' + JSON.stringify({ detail, collisions, wrapping, errors }, null, 2),
  );
  console.log('ALL BROWSER CHECKS PASS');
})()
  .catch(e => {
    console.error(e);
    fs.writeFileSync(path.join(out, 'browser.log'), String(e) + '\n' + errors.join('\n'));
    process.exitCode = 1;
  })
  .finally(async () => {
    if (browser) await browser.close();
    server.kill();
    fs.writeFileSync(path.join(out, 'browser-server.log'), log);
  });
