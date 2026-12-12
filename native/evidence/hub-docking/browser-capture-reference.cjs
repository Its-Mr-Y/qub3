const path = require('path'),
  fs = require('fs');
const root = path.resolve(__dirname, '../../..');
const { chromium } = require(root + '/node_modules/playwright');
(async () => {
  const browser = await chromium.launch({
    headless: true,
    args: ['--no-sandbox', '--enable-webgl', '--use-angle=swiftshader', '--enable-unsafe-swiftshader'],
  });
  try {
    const context = await browser.newContext({ viewport: { width: 1280, height: 720 } });
    const response = await context.request.post('http://127.0.0.1:18096/api/account/login', {
      data: { user: 'nativefixture', pass: 'fixture-native-password' },
    });
    if (!response.ok()) throw Error('fixture login ' + response.status());
    await context.addInitScript(() => {
      localStorage.setItem(
        'qub3_me',
        JSON.stringify({
          picked: true,
          set: { quality: 'low', fpsCap: 60, music: 0, visuals: false, fov: 70, cockpit: false },
        }),
      );
    });
    const page = await context.newPage(),
      errors = [];
    page.on('pageerror', e => errors.push(e.message));
    await page.goto('http://127.0.0.1:18096/play/');
    await page.waitForFunction(() => window.__q3?.P?.alive && __q3.G.sector === 'hub', null, { timeout: 90000 });
    await page.waitForFunction(() => __q3.scene.background?.image?.width > 0);
    await page.waitForTimeout(7000);
    await page.screenshot({ path: '/tmp/qub3-browser-before-pin.png' });
    await page.evaluate(() => {
      const q = __q3;
      q.setVisualMode(false, false);
      q.N.ws.onmessage = null;
      const render = q.R.render.bind(q.R);
      q.captureCalls = 0;
      q.R.render = (scene, camera) => {
        q.captureCalls++;
        const p = q.P;
        p.pos.set(-1.3657202046, 1.81, 558.675811411);
        p.vpos.copy(p.pos);
        p.q.identity();
        p.vq.identity();
        p.vel.set(0, 0, 0);
        p.thr = 0;
        p.gearDown = true;
        p.park = 1;
        q.G.gearDown = true;
        p.mesh.position.copy(p.pos);
        p.mesh.quaternion.copy(p.q);
        if (p.mesh.userData.gear) {
          p.mesh.userData.gear.visible = true;
          p.mesh.userData.gear.scale.y = 1;
        }
        q.cam.position.set(p.pos.x, p.pos.y + p.r + 1.7, p.pos.z + p.r * 3.1 + 7.5);
        q.cam.quaternion.identity();
        return render(scene, camera);
      };
    });
    await page.waitForTimeout(5000);
    const out = '/tmp/qub3-browser-docking-reference';
    fs.mkdirSync(out, { recursive: true });
    await page.screenshot({ path: out + '/browser-docked.png' });
    const details = await page.evaluate(() => ({
      calls: __q3.captureCalls,
      lost: __q3.R.getContext().isContextLost(),
      canvases: [...document.querySelectorAll('canvas')].map(c => ({
        w: c.width,
        h: c.height,
        display: getComputedStyle(c).display,
        visibility: getComputedStyle(c).visibility,
        opacity: getComputedStyle(c).opacity,
      })),
      p: __q3.P.pos.toArray(),
      q: __q3.P.q.toArray(),
      r: __q3.P.r,
      lo: __q3.P.lo,
      cam: __q3.cam.position.toArray(),
      camQ: __q3.cam.quaternion.toArray(),
      fov: __q3.cam.fov,
      enhanced: __q3.VIS.active,
      graphics: __q3.R.getContext().getParameter(__q3.R.getContext().RENDERER),
    }));
    fs.writeFileSync(
      out + '/browser-frame.json',
      JSON.stringify(
        {
          warning:
            'Controlled renderer-only pose after disabling message reception in a disposable debug browser. NOT server docking evidence or pixel-aligned native parity.',
          errors,
          ...details,
        },
        null,
        2,
      ),
    );
    console.log(JSON.stringify({ errors, ...details }));
  } finally {
    await browser.close();
  }
})().catch(e => {
  console.error(e);
  process.exitCode = 1;
});
