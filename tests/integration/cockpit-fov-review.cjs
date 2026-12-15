// Cockpit FOV screenshots. node shots.cjs <qub3 dir> <out dir> [port]
const fs = require('node:fs'),
  path = require('node:path'),
  { spawn } = require('node:child_process');
const assert = require('node:assert/strict');
const root = __dirname,
  out = path.resolve(__dirname, '../test-results/cockpit-fov'),
  port = 8292;
const { launchBrowser, browserExecutable } = require(path.join(root, 'test-support/browser.cjs'));
fs.mkdirSync(out, { recursive: true });
const data = path.join(out, '_data');
fs.mkdirSync(data, { recursive: true });
const tok = 'c'.repeat(48);
fs.writeFileSync(
  path.join(data, 'players.json'),
  JSON.stringify({
    players: {
      [tok]: {
        callsign: 'FovCheck',
        named: true,
        picked: true,
        fitMoved: 1,
        fit: { tool: 'rig1' },
        loc: { s: 'haven', p: [240, 282, -1225] },
      },
    },
  }),
);
const server = spawn(process.execPath, ['server.js'], {
  cwd: root,
  windowsHide: true,
  env: {
    ...process.env,
    HOST: '127.0.0.1',
    PORT: String(port),
    ADMIN_PORT: String(port + 1),
    QUB3_DATA: path.join(data, 'players.json'),
    QUB3_LEDGER: path.join(data, 'ledger.jsonl'),
    QUB3_ACCOUNTS: 'off',
    STUB_OPEN: '1',
    QUB3_TEST: '0',
  },
});
let log = '';
server.stdout.on('data', d => (log += d));
server.stderr.on('data', d => (log += d));
const sleep = ms => new Promise(r => setTimeout(r, ms));
const errors = [];
let browser;
const report = [];
(async () => {
  try {
    for (let i = 0; i < 150 && !log.includes('QUB3 server on'); i++) await sleep(100);
    if (!log.includes('QUB3 server on')) throw Error('server: ' + log);
    browser = await launchBrowser({
      headless: true,
      executablePath: browserExecutable,
      args: ['--enable-webgl', '--ignore-gpu-blocklist'],
    });
    const ctx = await browser.newContext({ viewport: { width: 1600, height: 900 } });
    await ctx.addInitScript(t => {
      localStorage.setItem('qub3_tok', JSON.stringify(t));
      localStorage.setItem(
        'qub3_me',
        JSON.stringify({ set: { cockpit: true, quality: 'high', fpsCap: 60, music: 0 } }),
      );
    }, tok);
    const page = await ctx.newPage();
    page.on('pageerror', e => errors.push(e.message));
    await page.addInitScript(() => {
      window.__noShell = !!localStorage.getItem('noshell');
    });
    if (process.env.NOSHELL) await page.addInitScript(() => localStorage.setItem('noshell', '1'));
    await page.goto(`http://127.0.0.1:${port}/play`);
    await page
      .waitForFunction(() => window.__q3?.P?.alive, null, { timeout: 60000 })
      .catch(async e => {
        await page.screenshot({ path: path.join(out, '_fail.png') });
        console.log(await page.evaluate(() => document.body.innerText.slice(0, 800)));
        throw e;
      });
    await page
      .waitForFunction(() => !document.querySelector('#center').textContent, null, { timeout: 20000 })
      .catch(() => {});
    const cases =
      '1600x900@60,1600x900@70,1600x900@100,1600x900@110,2560x1080@100,2560x1080@110,1280x1024@110,390x844@100'.split(
        ',',
      );
    for (const enhanced of [false, true]) {
      await page.evaluate(on => __q3.setVisualMode(on), enhanced);
      for (const c of cases) {
        const [[w, h], fov] = [c.split('@')[0].split('x').map(Number), +c.split('@')[1]];
        await page.setViewportSize({ width: w, height: h });
        await page.evaluate(f => {
          __q3.me.set.fov = f;
          __q3.cam.fov = f;
          __q3.cam.updateProjectionMatrix();
        }, fov);
        await page.waitForTimeout(1200);
        const r = await page
          .evaluate(ns => {
            if (ns) for (const o of [...__q3.cockpitDeck.children]) if (o.renderOrder < 100) __q3.cockpitDeck.remove(o);
            const ok = __q3.cockpitCoverage ? __q3.cockpitCoverage() : null;
            return { fov: __q3.cam.fov, aspect: __q3.cam.aspect, coverage: ok };
          }, false)
          .catch(e => ({ err: e.message }));
        assert.equal(r.coverage?.missed, 0, JSON.stringify({ case: c, enhanced, ...r }));
        assert.equal(r.coverage.rays, 393);
        report.push({ case: c, enhanced, ...r });
        await page.screenshot({ path: path.join(out, `fov${fov}-${w}x${h}-${enhanced ? 'after' : 'before'}.png`) });
      }
    }
    // Prove the coverage assertion detects the missing shell, then restore it.
    const negative = await page.evaluate(() => {
      const q = __q3,
        d = q.cockpitDeck,
        removed = d.children.filter(o => o.renderOrder < 100);
      removed.forEach(o => d.remove(o));
      try {
        return q.cockpitCoverage();
      } finally {
        removed.forEach(o => d.add(o));
      }
    });
    assert.ok(negative.missed > 0);
    if (true) {
      await page.setViewportSize({ width: 1600, height: 900 });
      await page.evaluate(() => {
        __q3.me.set.fov = 70;
        __q3.cam.fov = 70;
        __q3.cam.updateProjectionMatrix();
      });
      await page.waitForTimeout(1200);
      await page.setViewportSize({ width: 900, height: 1000 });
      for (const [name, off] of [
        ['center', [0, 0, 0]],
        ['lean-left-up', [-0.25, 0.2, 0.15]],
        ['lean-right-down', [0.25, -0.15, 0.2]],
      ]) {
        await page.evaluate(off => {
          const C = __q3.COCK,
            T = THREE,
            p = new T.Vector3(...off).applyQuaternion(C.quaternion).add(C.position),
            at = new T.Vector3(0, 0, -10).applyQuaternion(C.quaternion).add(p);
          __q3.view = { p: p.toArray(), at: at.toArray() };
          __q3.cam.up.set(0, 1, 0).applyQuaternion(C.quaternion);
          __q3.cam.fov = 112;
          __q3.cam.aspect = 0.9;
          __q3.cam.updateProjectionMatrix();
        }, off);
        await page.waitForTimeout(400);
        await page.evaluate(() => {
          __q3.cam.fov = 112;
          __q3.cam.aspect = 0.9;
          __q3.cam.updateProjectionMatrix();
        });
        await page.waitForTimeout(300);
        const coverage = await page.evaluate(() => __q3.cockpitCoverage());
        assert.equal(coverage?.missed, 0, 'emulated VR ' + name);
        report.push({ case: 'vr-' + name, coverage });
        await page.screenshot({ path: path.join(out, 'vr-eye-' + name + '.png') });
      }
    }
    assert.deepEqual(errors, []);
    assert.doesNotMatch(log, /handler error|match step error/);
    fs.writeFileSync(
      path.join(out, 'results.json'),
      JSON.stringify({ passed: true, report, negative, errors, realHeadsetTested: false }, null, 2),
    );
    console.log(JSON.stringify({ report, negative, errors }, null, 1));
  } catch (e) {
    console.error(e);
    process.exitCode = 1;
  } finally {
    if (browser) await browser.close();
    if (server.exitCode === null) {
      const end = new Promise(r => server.once('exit', r));
      server.kill();
      await end;
    }
    fs.writeFileSync(path.join(out, '_server.log'), log);
  }
})();
