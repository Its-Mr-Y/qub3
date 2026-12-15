// Disposable local WebSocket relay: latency/jitter, ordered TCP-like stalls and reconnect.
// No claim of OS-level packet-loss emulation: WebSocket/TCP retransmits lost packets.
const fs = require('fs'),
  path = require('path'),
  http = require('http'),
  assert = require('node:assert/strict'),
  { spawn } = require('child_process'),
  WS = require('ws'),
  { launchBrowser, browserExecutable } = require('./test-support/browser.cjs');
const out = path.resolve(__dirname, '../test-results/network-review');
fs.mkdirSync(out, { recursive: true });
const token = 'a'.repeat(48),
  db = path.join(out, 'players.json');
fs.writeFileSync(
  db,
  JSON.stringify({
    players: {
      [token]: {
        callsign: 'NetworkReview',
        named: true,
        picked: true,
        tutDone: true,
        tutOffer: false,
        fitMoved: 1,
        loc: { s: 'hub', p: [0, 600, 2100] },
        vault: { ferrite: 100 },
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
    PORT: '8350',
    ADMIN_PORT: '8351',
    QUB3_DATA: db,
    QUB3_LEDGER: path.join(out, 'ledger.jsonl'),
    QUB3_ACCOUNTS: 'off',
    QUB3_TEST: '1',
    STUB_OPEN: '1',
    PIRATES: '0',
    RIM_HUNTERS: '0',
  },
});
let log = '',
  browser,
  setting = { delay: 0, jitter: 0, stall: 0 },
  links = new Set(),
  rows = [],
  errors = [],
  seed = 73;
const sleep = ms => new Promise(r => setTimeout(r, ms)),
  rand = () => (seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0) / 4294967296;
server.stdout.on('data', d => (log += d));
server.stderr.on('data', d => (log += d));
const relay = http.createServer((req, res) => {
    const r = http.request(
      { hostname: '127.0.0.1', port: 8350, path: req.url, method: req.method, headers: req.headers },
      up => {
        res.writeHead(up.statusCode, up.headers);
        up.pipe(res);
      },
    );
    r.on('error', () => {
      res.writeHead(502);
      res.end();
    });
    req.pipe(r);
  }),
  wss = new WS.WebSocketServer({ noServer: true });
relay.on('upgrade', (req, socket, head) =>
  wss.handleUpgrade(req, socket, head, client => {
    const upstream = new WS('ws://127.0.0.1:8350/ws'),
      pair = { client, upstream, count: 0, stalls: 0 };
    links.add(pair);
    const queue = to => {
      let due = 0;
      return data => {
        const now = Date.now();
        pair.count++;
        const stall = setting.stall && pair.count % 47 === 0 ? setting.stall : 0;
        if (stall) pair.stalls++;
        due = Math.max(due, now + Math.max(0, setting.delay + (rand() - 0.5) * 2 * setting.jitter) + stall);
        setTimeout(
          () => {
            if (to.readyState === WS.OPEN) to.send(data, { binary: false });
          },
          Math.max(0, due - now),
        );
      };
    };
    const pending = [];
    let deliver;
    client.on('message', d => (deliver ? deliver(d) : pending.push(d)));
    upstream.on('open', () => {
      deliver = queue(upstream);
      pending.splice(0).forEach(deliver);
    });
    upstream.on('message', queue(client));
    const close = () => {
      links.delete(pair);
      client.terminate();
      upstream.terminate();
    };
    client.on('close', close);
    upstream.on('close', close);
    client.on('error', () => {});
    upstream.on('error', () => {});
  }),
);
async function sample(page) {
  await page.evaluate(() => {
    __q3.PROF.log = [];
    __q3.PROF.cpu = [];
  });
  await sleep(5000);
  return page.evaluate(() => {
    const q = __q3,
      a = q.PROF.log.slice(),
      cpu = q.PROF.cpu.slice(),
      stats = v => {
        v.sort((a, b) => a - b);
        return {
          p50: v[Math.floor(v.length * 0.5)],
          p95: v[Math.floor(v.length * 0.95)],
          p99: v[Math.floor(v.length * 0.99)],
        };
      };
    return {
      fps: (1000 * a.length) / a.reduce((n, v) => n + v, 0),
      frames: a.length,
      frameMs: stats(a),
      cpuMs: stats(cpu),
      ping: q.N.ping,
      buffer: [q.R.domElement.width, q.R.domElement.height],
      correction: q.N.err,
    };
  });
}
(async () => {
  try {
    for (let i = 0; i < 100 && !log.includes('QUB3 server on'); i++) await sleep(100);
    assert.match(log, /QUB3 server on/);
    await new Promise(r => relay.listen(8352, '127.0.0.1', r));
    browser = await launchBrowser({
      headless: true,
      executablePath: browserExecutable,
      args: ['--enable-webgl', '--ignore-gpu-blocklist'],
    });
    for (const config of [
      { name: 'local-low', quality: 'low', delay: 0, jitter: 0, stall: 0, cpu: 1 },
      { name: '240ms-jitter-stalls', quality: 'low', delay: 120, jitter: 60, stall: 300, cpu: 1 },
      { name: '450ms-jitter-stalls', quality: 'low', delay: 225, jitter: 90, stall: 400, cpu: 1 },
      { name: 'cpu-4x-low', quality: 'low', delay: 0, jitter: 0, stall: 0, cpu: 4 },
    ]) {
      setting = config;
      const context = await browser.newContext({ viewport: { width: 1280, height: 720 } });
      await context.addInitScript(t => {
        localStorage.setItem('qub3_tok', JSON.stringify(t));
        localStorage.setItem(
          'qub3_me',
          JSON.stringify({
            set: {
              preset: 'low',
              quality: 'low',
              scale: 0.7,
              aa: false,
              dynRes: false,
              fpsCap: 60,
              music: 0,
              showFps: true,
            },
          }),
        );
      }, token);
      const page = await context.newPage();
      page.on('pageerror', e => errors.push(e.message));
      const cdp = await context.newCDPSession(page);
      await cdp.send('Emulation.setCPUThrottlingRate', { rate: config.cpu });
      const start = Date.now();
      await page.goto('http://127.0.0.1:8352/play');
      await page.waitForFunction(() => window.__q3?.P?.alive, null, { timeout: 60000 });
      const loadMs = Date.now() - start;
      await page.evaluate(() => {
        __q3.view = { p: [1400, 650, 1600], at: [0, 200, 0] };
      });
      await page.keyboard.down('KeyX');
      await sleep(1000);
      await page.keyboard.up('KeyX');
      const modes = [];
      for (const enhanced of [false, true]) {
        await page.evaluate(on => __q3.setVisualMode(on), enhanced);
        await sleep(1800);
        const p = await page.evaluate(() => __q3.P.pos.toArray());
        await page.keyboard.down('KeyW');
        await sleep(300);
        await page.keyboard.up('KeyW');
        const data = await sample(page),
          p2 = await page.evaluate(() => __q3.P.pos.toArray());
        assert.ok(Math.hypot(...p2.map((n, i) => n - p[i])) > 10, 'real flight under relay');
        await page.keyboard.down('KeyX');
        await sleep(1600);
        await page.keyboard.up('KeyX');
        modes.push({ enhanced, ...data });
      }
      await page.keyboard.press('KeyY');
      await page.waitForFunction(() => __q3.P.engineOff);
      await page.keyboard.press('KeyN');
      await page.waitForFunction(() => __q3.P.gearDown);
      await sleep(1500);
      assert.ok(await page.evaluate(() => __q3.P.engineOff && __q3.P.gearDown));
      await page.keyboard.press('KeyY');
      await page.keyboard.press('KeyN');
      await page.keyboard.press('Escape');
      await require('./dock-pilot.cjs').parkBrowser(page);
      await page.locator('#menu [data-go="station"]').click();
      await page.locator('[data-stab="refine"]').click();
      const before = await page.evaluate(() => __q3.me.vault.plate || 0);
      await page.locator('[data-refine-qty="plate"]').selectOption('1');
      await page.locator('[data-refine="plate"]').click();
      await page.waitForFunction(n => __q3.me.vault.plate === n + 1, before);
      const disconnected = Date.now();
      let stalls = 0;
      for (const link of [...links]) {
        stalls += link.stalls;
        link.client.terminate();
        link.upstream.terminate();
      }
      await page.waitForFunction(() => !__q3.N.ok);
      await page.waitForFunction(n => __q3.N.ok && __q3.G.state === 'match' && __q3.me.vault.plate === n + 1, before, {
        timeout: 30000,
      });
      const reconnectMs = Date.now() - disconnected;
      rows.push({ ...config, loadMs, modes, reconnectMs, stalls, inventoryExactlyOnce: true, engineAndGear: true });
      console.log('PASS ' + config.name, JSON.stringify(rows.at(-1)));
      await page.screenshot({ path: path.join(out, config.name + '.png') });
      await context.close();
    }
    assert.deepEqual(errors, []);
    assert.doesNotMatch(log, /handler error|match step error/);
  } catch (e) {
    console.error(e);
    process.exitCode = 1;
  } finally {
    if (browser) await browser.close();
    for (const p of links) {
      p.client.terminate();
      p.upstream.terminate();
    }
    wss.close();
    relay.close();
    if (server.exitCode === null) {
      const end = new Promise(r => server.once('exit', r));
      server.kill();
      await end;
    }
    fs.writeFileSync(
      path.join(out, 'results.json'),
      JSON.stringify(
        {
          passed: !process.exitCode,
          method:
            'Real game through local ordered WebSocket relay. Latency/jitter and TCP-like delivery stalls, not kernel packet loss. CPU throttling on the desktop is not an Ally benchmark.',
          rows,
          errors,
        },
        null,
        2,
      ),
    );
    fs.writeFileSync(path.join(out, 'server.log'), log);
  }
})();
