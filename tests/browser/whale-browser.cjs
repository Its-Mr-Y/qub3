const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { launchBrowser, browserExecutable, fixtureGraphics } = require('./test-support/browser.cjs');
const { startFixture, until, tokens, pose, place } = require('./whale-fixture.cjs');

async function review(f, browser) {
  const page = await browser.newPage({ viewport: { width: 1280, height: 800 }, deviceScaleFactor: 1 });
  const errors = [];
  page.on('pageerror', e => errors.push(e.message));
  await page.addInitScript(
    ({ token, settings }) => {
      localStorage.setItem('qub3_tok', JSON.stringify(token));
      localStorage.setItem('qub3_me', JSON.stringify({ set: settings }));
    },
    {
      token: tokens[2],
      settings: fixtureGraphics({
        quality: 'high',
        preset: 'high',
        scale: 1,
        aa: true,
        visuals: false,
        music: 0,
        fpsCap: 60,
      }),
    },
  );
  await page.goto('http://127.0.0.1:' + f.port + '/play');
  await page.waitForFunction(() => window.__q3?.G.sector === 'hub' && __q3.P?.alive, null, { timeout: 60000 });
  // Snapshot the renderer inside one frame. A later screenshot could miss a quick swallow on software WebGL.
  await page.evaluate(() => {
    const q = __q3;
    const captures = (window.whaleCaptures = {});
    function render(from, at) {
      q.view = { p: from.toArray(), at: at.toArray() };
      q.cam.position.copy(from);
      q.cam.lookAt(at);
      q.cam.updateMatrixWorld();
      q.visualRender();
      return { png: q.R.domElement.toDataURL('image/png'), calls: q.R.info.render.calls };
    }
    function watch() {
      requestAnimationFrame(watch);
      const w = q.G.whale;
      const root = q.scene.getObjectByName('hub-space-whale');
      if (!w || root?.userData.phase !== w.phase || captures[w.phase] || w.phase === 'swallowed') return;
      if ((w.phase === 'wormhole' && w.age < 1.1) || (w.phase === 'cloud' && w.age < 5)) return;
      const body = root.getObjectByName('whale-body'),
        eye = body?.getObjectByName('whale-eye');
      if (!eye) return;
      const heading = new THREE.Vector3(...w.dir);
      const side = new THREE.Vector3(heading.z, 0, -heading.x).normalize();
      const aim = new THREE.Vector3(...w.p);
      if (w.phase === 'cruise') {
        // Include the real Hub spindle and ring below the whale in a second, wider view.
        const radial = new THREE.Vector3(aim.x, 0, aim.z).normalize();
        const wide = aim.clone().addScaledVector(radial, 1450).addScaledVector(heading, 480);
        wide.y += 255;
        captures['hub-scale'] = render(wide, aim.clone().multiplyScalar(0.7));
      }
      const eyePoint = aim.clone();
      if (w.phase === 'cruise') {
        eyePoint.addScaledVector(side, 650).addScaledVector(heading, 700);
        eyePoint.y += 520;
      } else {
        eyePoint.addScaledVector(side, 750).addScaledVector(heading, w.phase === 'wormhole' ? 950 : 560);
        eyePoint.y -= 350;
      }
      captures[w.phase] = {
        ...render(eyePoint, aim),
        color: eye.material.color.toArray(),
        portal: root.getObjectByName('whale-wormhole')?.visible,
        cloud: root.getObjectByName('whale-cloud')?.visible,
        phase: root.userData.phase,
      };
    }
    requestAnimationFrame(watch);
  });
  const capture = async phase => {
    await page.waitForFunction(p => window.whaleCaptures[p], phase, { timeout: 30000 });
    const data = await page.evaluate(p => window.whaleCaptures[p], phase);
    fs.writeFileSync(path.join(f.out, phase + '.png'), Buffer.from(data.png.split(',')[1], 'base64'));
    assert.ok(data.calls > 0);
    return data;
  };
  const actor = await f.join(0);
  actor.send({ t: 'worldtest', action: 'whale-midpass' });
  const calm = await capture('cruise');
  await capture('hub-scale');
  const route = pose(actor.whale);
  place(actor, route.p.clone().addScaledVector(route.side, 225), route.side.clone().negate());
  actor.fire = true;
  await until(() => actor.whale?.phase === 'chase', 'real miner provocation');
  actor.fire = false;
  const angry = await capture('chase');
  const [r, g, b] = angry.color;
  assert.ok(r > g * 2 && r > b * 2, 'eyes turn red in the chase');
  assert.notDeepEqual(calm.color, angry.color);
  assert.ok((await capture('wormhole')).portal, 'wormhole is visible');
  await page.waitForFunction(() => !__q3.G.whale && !__q3.scene.getObjectByName('hub-space-whale'));
  actor.send({ t: 'worldtest', action: 'whale-cloud' });
  assert.ok((await capture('cloud')).cloud, 'gas cloud is visible');
  await page.waitForFunction(() => !__q3.G.whale && !__q3.scene.getObjectByName('hub-space-whale'));
  assert.deepEqual(errors, []);
  assert.doesNotMatch(f.log, /handler error|match step error/);
  console.log('PASS real WebGL whale, red eyes, wormhole, cloud and scene cleanup');
}

(async () => {
  const fixture = await startFixture('whale-browser', 8412);
  let browser;
  try {
    browser = await launchBrowser({
      headless: true,
      executablePath: browserExecutable,
      args: ['--enable-webgl', '--ignore-gpu-blocklist'],
    });
    await review(fixture, browser);
  } finally {
    if (browser) await browser.close();
    await fixture.close();
  }
})().catch(error => {
  console.error(error);
  process.exitCode = 1;
});
