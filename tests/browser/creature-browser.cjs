// Actual client artwork, fish lifecycle, and UI handoff checks; disposable runner only.
const fs = require('fs'),
  path = require('path'),
  assert = require('node:assert/strict'),
  { spawn } = require('child_process'),
  { launchBrowser, browserExecutable, fixtureGraphics } = require('./test-support/browser.cjs');
const out = path.resolve(__dirname, '../test-results/creatures'),
  token = 'c'.repeat(48);
fs.mkdirSync(out, { recursive: true });
const db = path.join(out, 'players.json');
fs.writeFileSync(
  db,
  JSON.stringify({
    players: {
      [token]: {
        callsign: 'ArtReview',
        named: true,
        picked: true,
        tutDone: true,
        tutOffer: false,
        fitMoved: 1,
        vault: { ferrite: 15, haven_crumbpod: 2 },
        flog: { haven_crumbpod: 1 },
      },
    },
  }),
);
const server = spawn(process.execPath, ['server.js'], {
  cwd: __dirname,
  windowsHide: true,
  env: {
    ...process.env,
    HOST: '127.0.0.1',
    PORT: '8300',
    ADMIN_PORT: '8301',
    QUB3_DATA: db,
    QUB3_LEDGER: path.join(out, 'ledger.jsonl'),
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
const errors = [],
  checks = [],
  sleep = ms => new Promise(r => setTimeout(r, ms));
const check = (v, n) => {
  assert.ok(v, n);
  checks.push(n);
};
(async () => {
  for (let i = 0; i < 100 && !log.includes('QUB3 server on'); i++) await sleep(100);
  assert.match(log, /QUB3 server on/);
  browser = await launchBrowser({
    headless: true,
    executablePath: browserExecutable,
    args: ['--enable-webgl', '--ignore-gpu-blocklist'],
  });
  const page = await browser.newPage({ viewport: { width: 1440, height: 900 } });
  page.on('pageerror', e => errors.push(e.message));
  await page.addInitScript(
    ({ token: t, graphics }) => {
      localStorage.setItem('qub3_tok', JSON.stringify(t));
      localStorage.setItem('qub3_me', JSON.stringify({ set: graphics }));
    },
    { token, graphics: fixtureGraphics({ preset: 'high', quality: 'high', music: 0, fpsCap: 60, scale: 1, aa: true }) },
  );
  await page.goto('http://127.0.0.1:8300/play?renderer=webgpu');
  await page.waitForFunction(() => window.__q3?.P?.alive);
  check(
    await page.evaluate(() => __q3.RENDERER.active === 'webgl'),
    'WebGPU URL cannot enable the experimental backend in a normal build',
  );
  await page.keyboard.press('Escape');
  await page.locator('#menu [data-go="skills"]').click();
  await page.locator('#sklist [data-skill="fishing"]').click();
  check((await page.locator('.flgrid img').count()) === 36, 'All 36 fish log entries use rendered models');
  check((await page.locator('.fl.unk').count()) === 35, 'Uncaught entries remain unidentified');
  await page.locator('.flgrid img').evaluateAll(imgs => Promise.all(imgs.map(i => i.decode())));
  await page.screenshot({ path: path.join(out, 'fish-log.png') });
  const metrics = await page.evaluate(() => {
    const q = __q3,
      t = performance.now(),
      keys = Object.keys(QUB3.FISH);
    for (const k of keys) q.fishSprite(k, 72);
    const first = performance.now() - t,
      t2 = performance.now();
    for (const k of keys) q.fishSprite(k, 72);
    return {
      models: keys.length,
      firstMs: first,
      cachedMs: performance.now() - t2,
      geometryCaches: q.FISH_ART.meshes.size,
      iconCaches: q.FISH_ART.icons.size,
    };
  });
  check(metrics.models === 45, 'All creatures and junk render successfully');
  check(metrics.cachedMs < 20, 'Cached icons avoid repeated GPU renders');
  const silhouette = await page.evaluate(async () => {
    const image = new Image();
    image.src = __q3.fishArtRender('rim_farwake', 128, true);
    await image.decode();
    const c = document.createElement('canvas');
    c.width = c.height = 128;
    const ctx = c.getContext('2d');
    ctx.drawImage(image, 0, 0);
    const p = ctx.getImageData(0, 0, 128, 128).data;
    let opaque = 0,
      transparent = 0,
      max = 0;
    for (let i = 0; i < p.length; i += 4) {
      if (p[i + 3] === 255) {
        opaque++;
        max = Math.max(max, p[i], p[i + 1], p[i + 2]);
      }
      if (!p[i + 3]) transparent++;
    }
    return { opaque, transparent, max };
  });
  check(
    silhouette.opaque > 100 && silhouette.transparent > 100 && silhouette.max < 100,
    'Uncaught models are dark silhouettes on transparent backgrounds',
  );
  await page.keyboard.press('Escape');
  await require('./dock-pilot.cjs').parkBrowser(page);
  await page.locator('#menu [data-go="station"]').click();
  check((await page.locator('[data-stab="skills"]').count()) === 0, 'Workshop duplicate Skills tab removed');
  await page.locator('[data-stab="sell"]').click();
  await page.locator('#stfish img').first().waitFor();
  check((await page.locator('#stfish img').count()) === 1, 'Hub Market uses the fish model portrait');
  await page.locator('[data-stab="refine"]').click();
  check(
    (await page.locator('[data-refine-qty="plate"]').inputValue()) === '3',
    'Refinery defaults to the available batch',
  );
  await page.locator('[data-refine="plate"]').click();
  await page.waitForFunction(() => __q3.me.vault.plate === 3);
  await page.locator('[data-stab="craft"]').click();
  check((await page.locator('#stnote').innerText()).trim() === '', 'Changing workshop tabs clears the old status');
  await page.keyboard.press('Escape');
  await page.locator('#menu [data-go="hangar"]').click();
  await page.screenshot({ path: path.join(out, 'hangar.png') });
  await page.keyboard.press('Escape');
  await page.locator('#cs').fill('ArtReviewNew');
  await page.locator('#cs').press('Enter');
  await page.waitForFunction(() => document.querySelector('#cssaved').textContent.includes('Saved'));
  check(true, 'Enter saves the pilot name with visible feedback');
  await page.evaluate(() => __q3.show(null));
  const lifecycle = await page.evaluate(() => {
    const q = __q3,
      p = q.P,
      b = p.pos
        .clone()
        .add(new THREE.Vector3(15, 4, 0))
        .toArray(),
      states = [];
    for (const id of ['haven_crumbpod', 'rim_vesperglass', 'drift_keelwander']) {
      q.fishMsg({ ph: 'reel', id, r: QUB3.FISH[id].r, b, tn: 0.2, pg: 0.2, p: 0.7 });
      q.fishCreatureTick(p, p.fl, 0.1);
      const m = p.fl.creature;
      states.push(m && p.fl.creatureId === id && m.parent === p.fl.group);
      const old = m.rotation.y;
      q.fishCreatureTick(p, p.fl, 0.1);
      states.push(m.rotation.y !== old);
      q.fishMsg({ ph: null, why: 'snap' });
      states.push(!p.fl && m.parent === null && m.children.length === 0);
    }
    return states;
  });
  check(
    lifecycle.every(Boolean),
    'Correct hooked species wobble and detach on line removal without leaking instance children',
  );
  await page.evaluate(() => __q3.fishCatch({ id: 'haven_crumbpod', xp: 8, kept: true, first: true }));
  check((await page.locator('#fishcard img').count()) === 1, 'Catch card uses the model portrait');
  await page.screenshot({ path: path.join(out, 'catch-card.png') });
  // Keep the server-controlled flight intact; isolate the confirmation UI state.
  await page.evaluate(() => {
    const q = __q3;
    q.G.sector = null;
    q.G.state = 'match';
    q.G.mode = 'solo';
    q.G.practice = false;
    q.G.tutorial = false;
    document.querySelector('#pause').classList.add('on');
    document.querySelector('#forfeit').textContent = 'Leave match';
  });
  await page.locator('#forfeit').click();
  check(
    (await page.locator('#pause.on').isVisible()) && /confirm/i.test(await page.locator('#forfeit').innerText()),
    'Rated match first leave click only arms confirmation',
  );
  const renderCost = await page.evaluate(async () => {
    const q = __q3,
      T = THREE,
      p = q.P,
      b = p.pos.clone().add(new T.Vector3(20, 5, 0));
    q.G.sector = 'hub';
    q.G.state = 'match';
    document.querySelector('#pause').classList.remove('on');
    q.fishMsg({ ph: 'reel', id: 'haven_porchback', r: 'legendary', b: b.toArray(), tn: 0.2, pg: 0.2, p: 0.7 });
    q.fishCreatureTick(p, p.fl, 0.1);
    q.view = {
      p: b
        .clone()
        .add(new T.Vector3(15, 9, 18))
        .toArray(),
      at: b.toArray(),
    };
    const m = p.fl.creature,
      rows = [];
    for (const mode of [
      { visible: false, enhanced: false },
      { visible: true, enhanced: false },
      { visible: true, enhanced: true },
    ]) {
      const visible = mode.visible;
      m.visible = visible;
      q.setVisualMode(mode.enhanced);
      for (let i = 0; i < 10; i++) {
        q.visualRender();
        await new Promise(requestAnimationFrame);
      }
      const cpu = [];
      for (let i = 0; i < 90; i++) {
        await new Promise(requestAnimationFrame);
        const t = performance.now();
        q.visualRender();
        cpu.push(performance.now() - t);
      }
      cpu.sort((a, b) => a - b);
      rows.push({
        creature: visible,
        enhanced: q.VIS.active,
        cpuP50: cpu[45],
        cpuP95: cpu[85],
        calls: q.R.info.render.calls,
        triangles: q.R.info.render.triangles,
      });
    }
    return rows;
  });
  await page.screenshot({ path: path.join(out, 'hooked-porchback.png') });
  metrics.renderCost = renderCost;
  assert.deepEqual(errors, []);
  assert.doesNotMatch(log, /handler error|match step error/);
  fs.writeFileSync(path.join(out, 'metrics.json'), JSON.stringify({ metrics, silhouette }, null, 2));
})()
  .catch(e => {
    console.error(e);
    process.exitCode = 1;
  })
  .finally(async () => {
    if (browser) await browser.close();
    if (server.exitCode === null) {
      const end = new Promise(r => server.once('exit', r));
      server.kill();
      await end;
    }
    fs.writeFileSync(
      path.join(out, 'results.json'),
      JSON.stringify({ passed: !process.exitCode, checks, errors }, null, 2),
    );
    fs.writeFileSync(path.join(out, 'server.log'), log);
    console.log(JSON.stringify({ checks, errors }));
  });
