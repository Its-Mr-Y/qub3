const assert = require('node:assert/strict');
const S = require('./shared')(require('three'));
const { launchBrowser, browserExecutable, fixtureGraphics } = require('./test-support/browser.cjs');
const { startFixture, tokens, until } = require('./hub-fixture.cjs');
const { parkBrowser } = require('./dock-pilot.cjs');
async function main() {
  const data = [
    { owned: { hull: ['fighter'], trails: ['slipRings'] }, lo: { hull: 'fighter', trail: 'slipRings' } },
    {},
    {
      skills: { mining: S.XP_AT[10], hacking: S.XP_AT[15], piloting: S.XP_AT[25] },
      w: 25,
      flog: Object.fromEntries(S.FISH_KEYS.map(k => [k, 1])),
    },
  ];
  const fixture = await startFixture('achievement-trails', 8420, data);
  let browser;
  try {
    const observer = await fixture.join(0);
    browser = await launchBrowser({
      headless: true,
      executablePath: browserExecutable,
      args: ['--enable-webgl', '--ignore-gpu-blocklist'],
    });
    const page = await browser.newPage({ viewport: { width: 840, height: 640 } });
    const errors = [];
    page.on('pageerror', e => errors.push(e.message));
    await page.addInitScript(
      ({ token, settings }) => {
        localStorage.setItem('qub3_tok', JSON.stringify(token));
        localStorage.setItem('qub3_me', JSON.stringify({ set: settings }));
      },
      {
        token: tokens[2],
        settings: fixtureGraphics({ preset: 'low', quality: 'low', visuals: false, music: 0, fpsCap: 60 }),
      },
    );
    await page.goto('http://127.0.0.1:' + fixture.port + '/play');
    await page.waitForFunction(() => window.__q3?.P?.alive && __q3.G.sector === 'hub', null, { timeout: 60000 });
    assert.equal(await page.evaluate(() => __q3.P.lo.trail), '');
    await page.waitForFunction(
      id => __q3.G.byId.get(id)?.mesh.userData.achievementPlume?.userData.shape === 'rings',
      observer.id,
    );
    console.log('PASS equipped trail renders on a remote ship from its join snapshot');
    observer.throttle = 1;
    observer.engineOff = false;
    for (const boost of [false, true, false]) {
      observer.boost = boost;
      await page.waitForFunction(
        ({ id, boost }) => {
          const s = __q3.G.byId.get(id);
          return s.boosting === boost && s.thr === 1 && s.mesh.userData.achievementPlume.visible;
        },
        { id: observer.id, boost },
      );
      const { ringSpeed, localRate } = await page.evaluate(async id => {
        const s = __q3.G.byId.get(id);
        const ring = s.mesh.userData.achievementPlume.userData.particles;
        // The first ring travels the full plume from nozzle to tip once per cycle.
        const phase = () => ring.instanceMatrix.array[14] / (5.4 * (s.boosting ? 1.8 : 1));
        await new Promise(requestAnimationFrame);
        const start = phase(),
          startTime = __q3.G.t,
          local = __q3.P.trail.time.value;
        while (__q3.G.t - startTime < 0.15) await new Promise(requestAnimationFrame);
        const dt = __q3.G.t - startTime;
        return { ringSpeed: ((phase() - start + 1) % 1) / dt, localRate: (__q3.P.trail.time.value - local) / dt };
      }, observer.id);
      assert.ok(Math.abs(ringSpeed - (boost ? 0.96 : 0.48)) < 0.01, 'observed ring speed follows boost state');
      assert.ok(Math.abs(localRate - 1) < 0.01, 'remote boost leaves local exhaust at cruise speed');
    }
    console.log('PASS observed exhaust doubles its animation rate during boost and returns to cruise');
    await parkBrowser(page, Math.PI / 16);
    const mine = await page.evaluate(() => __q3.P.id);
    const earned = Object.entries(S.TRAILS).filter(([, v]) => v.shape);
    assert.equal(earned.length, 6);
    for (const [id, def] of earned) {
      await page.evaluate(id => {
        const old = __q3.P.mesh.userData.achievementPlume;
        window.oldDisposed = !old;
        if (old)
          old.children[0].geometry.addEventListener('dispose', () => {
            window.oldDisposed = true;
          });
        __q3.send({ t: 'lo', lo: { ...__q3.me.lo, trail: id } });
      }, id);
      await page.waitForFunction(
        ({ id, shape }) => {
          const s = __q3.P,
            plume = s.mesh.userData.achievementPlume;
          return (
            s.lo.trail === id &&
            plume?.userData.shape === shape &&
            plume.visible &&
            plume.userData.particles.instanceMatrix.version > 0 &&
            window.oldDisposed
          );
        },
        { id, shape: def.shape },
      );
      await until(
        () => observer.events.some(e => e[0] === 'lo' && e[1] === mine && e[2].trail === id),
        id + ' observer loadout',
      );
      const render = await page.evaluate(() => {
        const { particles, ribbons } = __q3.P.mesh.userData.achievementPlume.userData;
        return {
          matrices: [...particles.instanceMatrix.array].every(Number.isFinite),
          parts: particles.count,
          ribbons: ribbons.length,
          colors: particles.instanceColor.version,
        };
      });
      assert.ok(render.matrices && render.parts > 0 && render.colors > 0);
      assert.equal(render.ribbons, def.shape === 'stitch' ? 2 : def.shape === 'aurora' ? 3 : 0);
    }
    await page.reload();
    await page.waitForFunction(
      () => window.__q3?.P?.mesh.userData.achievementPlume?.userData.shape === 'aurora',
      null,
      { timeout: 60000 },
    );
    assert.deepEqual(await page.evaluate(() => __q3.me.owned.trails.slice().sort()), earned.map(([id]) => id).sort());
    await parkBrowser(page, Math.PI / 16);
    await page.evaluate(() => __q3.send({ t: 'lo', lo: { ...__q3.me.lo, trail: '' } }));
    await page.waitForFunction(() => __q3.P.lo.trail === '' && !__q3.P.mesh.userData.achievementPlume);
    assert.deepEqual(errors, []);
    assert.doesNotMatch(fixture.log, /handler error|match step error/);
    console.log(
      'PASS all six docked trail swaps, animated geometry, observer broadcasts, resource disposal, reconnect and default restoration',
    );
  } finally {
    if (browser) await browser.close();
    await fixture.close();
  }
}
main().catch(e => {
  console.error(e);
  process.exitCode = 1;
});
