// Controlled local baseline: simulated network delay and CPU throttling are not device measurements.
const fs = require('fs'),
  path = require('path'),
  assert = require('node:assert/strict'),
  { spawn } = require('child_process');
const { launchBrowser, browserExecutable } = require('./test-support/browser.cjs');
const out = path.resolve(__dirname, '../test-results/performance');
fs.mkdirSync(out, { recursive: true });
const rows = [],
  sleep = ms => new Promise(r => setTimeout(r, ms));
let browser,
  server,
  log = '',
  errors = [];
async function stop() {
  if (server) {
    const ended = new Promise(r => server.once('exit', r));
    server.kill();
    await ended;
    server = null;
  }
}
async function sample(page, label) {
  return page.evaluate(async label => {
    const q = __q3,
      intervals = [],
      cpu = [],
      original = q.R.render;
    let last = null;
    const stats = values => {
      values = values.slice().sort((a, b) => a - b);
      const p = k => +(values[Math.min(values.length - 1, Math.floor(values.length * k))] || 0).toFixed(2);
      return { p50: p(0.5), p95: p(0.95), p99: p(0.99) };
    };
    q.R.render = function (...args) {
      const t = performance.now();
      if (last !== null) intervals.push(t - last);
      last = t;
      try {
        return original.apply(this, args);
      } finally {
        cpu.push(performance.now() - t);
      }
    };
    try {
      await new Promise(r => setTimeout(r, 8000));
    } finally {
      q.R.render = original;
    }
    return {
      label,
      samples: intervals.length,
      renderIntervalMs: stats(intervals),
      renderSubmitCpuMs: stats(cpu),
      averageFps: +(1000 / (intervals.reduce((a, b) => a + b, 0) / intervals.length)).toFixed(1),
      pingMs: q.N.ping,
      render: {
        calls: q.R.info.render.calls,
        triangles: q.R.info.render.triangles,
        geometries: q.R.info.memory.geometries,
        textures: q.R.info.memory.textures,
      },
      prediction: q.N.err,
      position: q.P.pos.toArray(),
      resolution: [innerWidth, innerHeight],
      dpr: devicePixelRatio,
    };
  }, label);
}

(async () => {
  browser = await launchBrowser({
    headless: true,
    executablePath: browserExecutable,
    args: ['--enable-webgl', '--ignore-gpu-blocklist'],
  });
  for (const setting of [
    { name: 'desktop-low', quality: 'low', delay: 0, cpu: 1 },
    { name: 'desktop-high', quality: 'high', delay: 0, cpu: 1 },
    { name: 'simulated-240ms-rtt', quality: 'low', delay: 120, cpu: 1 },
    { name: 'cpu-throttle-4x', quality: 'low', delay: 0, cpu: 4 },
  ]) {
    const db = path.join(out, setting.name + '.json'),
      token = '9'.repeat(48);
    fs.writeFileSync(
      db,
      JSON.stringify({
        players: {
          [token]: {
            callsign: 'PerfPilot',
            named: true,
            picked: true,
            tutDone: true,
            tutOffer: false,
            lo: { hull: 'fighter' },
            owned: { hull: ['fighter'] },
            fitMoved: 1,
            loc: { s: 'hub', p: [0, 600, 2100] },
          },
        },
      }),
    );
    log = '';
    server = spawn(process.execPath, ['server.js'], {
      cwd: __dirname,
      windowsHide: true,
      env: {
        ...process.env,
        HOST: '127.0.0.1',
        PORT: '8190',
        ADMIN_PORT: '8191',
        QUB3_DATA: db,
        QUB3_LEDGER: path.join(out, setting.name + '.jsonl'),
        QUB3_TEST: '0',
        QUB3_ACCOUNTS: 'off',
        STUB_OPEN: '1',
        QUB3_SMTP_USER: '',
        QUB3_SMTP_PASS: '',
        LAG_MS: String(setting.delay),
        PIRATES: '0',
        RIM_HUNTERS: '0',
      },
    });
    server.stdout.on('data', d => (log += d));
    server.stderr.on('data', d => (log += d));
    for (let i = 0; i < 100 && !log.includes('QUB3 server on'); i++) await sleep(100);
    assert.match(log, /QUB3 server on/);
    const context = await browser.newContext({ viewport: { width: 1440, height: 900 } });
    await context.addInitScript(
      ({ token, quality }) => {
        localStorage.setItem('qub3_tok', JSON.stringify(token));
        localStorage.setItem(
          'qub3_me',
          JSON.stringify({
            set: { preset: quality, quality, scale: 1, aa: quality === 'high', fpsCap: 60, music: 0, bgMute: false },
          }),
        );
      },
      { token, quality: setting.quality },
    );
    const page = await context.newPage();
    page.on('pageerror', e => errors.push(e.message));
    const cdp = await context.newCDPSession(page);
    await cdp.send('Emulation.setCPUThrottlingRate', { rate: setting.cpu });
    const start = Date.now();
    await page.goto('http://127.0.0.1:8190/play');
    await page.waitForFunction(() => __q3?.G.state === 'match', null, { timeout: 90000 });
    const loadMs = Date.now() - start;
    await page.evaluate(() => {
      __q3.P.thr = 0;
      __q3.view = { p: [1400, 650, 1600], at: [0, 200, 0] };
    });
    await page.keyboard.down('y');
    await sleep(1000);
    await page.keyboard.up('y');
    await sleep(1500);
    const stationary = await sample(page, 'Hub stationary');
    await page.keyboard.down('w');
    await sleep(500);
    await page.keyboard.up('w');
    const moving = await sample(page, 'Forward flight');
    assert.ok(
      Math.hypot(...moving.position.map((v, i) => v - stationary.position[i])) > 20,
      'Flight sample must actually travel away from its starting point',
    );
    await page.keyboard.press('x');
    await page.waitForFunction(() => __q3.P.engineOff);
    await sleep(setting.delay * 3 + 500);
    const speed = await page.evaluate(() => __q3.P.vel.length());
    await page.keyboard.press('n');
    await page.waitForFunction(() => __q3.P.gearDown);
    assert.ok(speed > 1);
    await sleep(1000);
    const driftSpeed = await page.evaluate(() => __q3.P.vel.length());
    assert.ok(Math.abs(speed - driftSpeed) < 0.1);
    await page.keyboard.press('x');
    await page.waitForFunction(() => !__q3.P.engineOff);
    await page.keyboard.press('n');
    await page.waitForFunction(() => !__q3.P.gearDown);
    const reconnectAt = Date.now();
    await page.evaluate(() => __q3.N.ws.close());
    await page.waitForFunction(() => !__q3.N.ok);
    await page.waitForFunction(() => __q3.N.ok && __q3.G.state === 'match', null, { timeout: 30000 });
    const reconnectMs = Date.now() - reconnectAt;
    await page.screenshot({ path: path.join(out, setting.name + '.png') });
    rows.push({
      ...setting,
      loadMs,
      reconnectMs,
      stationary,
      moving,
      controls: { engineToggle: true, gearToggle: true, coastSpeedBefore: speed, coastSpeedAfter: driftSpeed },
    });
    console.log('PASS ' + setting.name, JSON.stringify(rows.at(-1)));
    await context.close();
    await stop();
    fs.writeFileSync(path.join(out, setting.name + '-server.log'), log);
    assert.doesNotMatch(log, /handler error|match step error/);
    fs.writeFileSync(
      path.join(out, 'measurements.json'),
      JSON.stringify(
        { hardware: 'Local host; headless Chrome, not a low-end or mobile hardware benchmark', rows, errors },
        null,
        2,
      ),
    );
  }
  assert.deepEqual(errors, []);
})()
  .catch(e => {
    console.error(e);
    process.exitCode = 1;
  })
  .finally(async () => {
    if (browser) await browser.close();
    await stop();
    fs.writeFileSync(
      path.join(out, 'measurements.json'),
      JSON.stringify(
        { hardware: 'Local host; headless Chrome, not a low-end or mobile hardware benchmark', rows, errors },
        null,
        2,
      ),
    );
  });
