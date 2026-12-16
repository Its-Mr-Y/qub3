// Real protocol and client checks; movement hooks only position disposable pilots.
const fs = require('node:fs'),
  path = require('node:path'),
  assert = require('node:assert/strict'),
  WS = require('ws'),
  { spawn } = require('node:child_process'),
  { launchBrowser, browserExecutable } = require('./test-support/browser.cjs');
const out = path.resolve(__dirname, '../test-results/engine-stealth');
fs.mkdirSync(out, { recursive: true });
const tokens = ['6'.repeat(48), '7'.repeat(48), '8'.repeat(48)],
  players = {};
tokens.forEach(
  (t, i) =>
    (players[t] = {
      callsign: 'Stealth' + i,
      named: true,
      picked: true,
      tutDone: true,
      tutOffer: false,
      fitMoved: 1,
      lo: { hull: 'fighter' },
      owned: { hull: ['fighter'] },
      loc: { s: i === 2 ? 'drift' : 'rim', p: [0, 1800, i ? 0 : 120] },
    }),
);
const db = path.join(out, 'players.json');
fs.writeFileSync(db, JSON.stringify({ players }));
const server = spawn(process.execPath, ['server.js'], {
  cwd: __dirname,
  windowsHide: true,
  env: {
    ...process.env,
    HOST: '127.0.0.1',
    PORT: '8368',
    ADMIN_PORT: '8369',
    QUB3_DATA: db,
    QUB3_LEDGER: path.join(out, 'ledger.jsonl'),
    QUB3_TEST: '1',
    QUB3_ACCOUNTS: 'off',
    STUB_OPEN: '1',
    PIRATES: '1',
    RIM_HUNTERS: '0',
  },
});
let browser,
  page,
  peer,
  timer,
  log = '',
  off = false,
  seq = 0,
  info,
  peerState,
  peerTarget = 0;
const checks = [],
  errors = [],
  states = [],
  snapshots = [],
  sleep = ms => new Promise(r => setTimeout(r, ms));
server.stdout.on('data', d => (log += d));
server.stderr.on('data', d => (log += d));
async function until(fn, label, timeout = 7500) {
  const deadline = Date.now() + timeout;
  while (Date.now() < deadline) {
    if (fn()) return;
    await sleep(50);
  }
  throw Error('Timed out: ' + label);
}
(async () => {
  try {
    await until(() => log.includes('QUB3 server on'), 'server');
    browser = await launchBrowser({
      headless: true,
      executablePath: browserExecutable,
      args: ['--enable-webgl', '--ignore-gpu-blocklist'],
    });
    page = await browser.newPage({ viewport: { width: 1280, height: 800 } });
    page.on('pageerror', e => errors.push(e.message));
    page.on('websocket', ws =>
      ws.on('framereceived', ({ payload }) => {
        const m = JSON.parse(payload);
        if (m.t === 'm') states.push(m);
        if (m.t === 's') snapshots.push(m);
      }),
    );
    await page.addInitScript(token => {
      // Exercise targeting and engine state without capturing the host pointer.
      Element.prototype.requestPointerLock = () => {};
      if (!localStorage.getItem('qub3_tok')) {
        localStorage.setItem('qub3_tok', JSON.stringify(token));
        localStorage.setItem(
          'qub3_me',
          JSON.stringify({
            set: { preset: 'low', quality: 'low', scale: 0.7, aa: false, fpsCap: 60, master: 0, music: 0 },
          }),
        );
      }
    }, tokens[0]);
    await page.goto('http://127.0.0.1:8368/play?visuals=before');
    await page.waitForFunction(() => window.__q3?.P?.alive && __q3.G.sector === 'rim', null, { timeout: 60000 });
    assert.equal(await page.evaluate(() => __q3.VIS.active), true);
    await page.keyboard.press('F8');
    assert.equal(await page.evaluate(() => __q3.VIS.active), true);
    await page.evaluate(() => document.querySelector('#opensettings').click());
    await page.locator('[data-tab=video]').click();
    assert.doesNotMatch(await page.locator('#setbody').innerText(), /F8|BEFORE|AFTER|comparison/);
    assert.equal(await page.locator('[data-preset]').inputValue(), 'low');
    await page.locator('[data-set=quality]').selectOption('medium');
    await page.waitForFunction(() => __q3.VIS_SHADOW.quality === 'medium');
    await page.locator('[data-visuals]').uncheck();
    await page.keyboard.press('F8');
    assert.equal(await page.evaluate(() => __q3.VIS.active), false);
    await page.screenshot({ path: path.join(out, 'video-settings.png') });
    await page.reload();
    await page.waitForFunction(() => window.__q3?.P?.alive);
    assert.equal(await page.evaluate(() => __q3.VIS.active), false);
    assert.equal(await page.evaluate(() => __q3.me.set.quality), 'medium');
    assert.equal(await page.evaluate(() => __q3.me.set.showFps), false);
    await page.evaluate(() => document.querySelector('#opensettings').click());
    await page.locator('[data-tab=video]').click();
    await page.locator('[data-visuals]').check();
    await page.locator('#setclose').click();
    checks.push(
      'Graphics default on, legacy comparison URL and F8 do not toggle; Video preferences persist without forcing FPS display',
    );
    // Player locking belongs in the auto-balanced PvP sector; Black Rim is PvE.
    await page.evaluate(() => __q3.send({ t: 'wvw', op: 'enter' }));
    await page.waitForFunction(() => __q3.G.sector === 'crucible' && __q3.P.alive);
    peer = new WS('ws://127.0.0.1:8368/ws');
    peer.on('open', () => peer.send(JSON.stringify({ t: 'hello', token: tokens[1] })));
    peer.on('message', d => {
      const m = JSON.parse(d);
      if (m.t === 'welcome') peer.send(JSON.stringify({ t: 'wvw', op: 'enter' }));
      if (m.t === 'match') info = { id: m.you, sp: m.ships.find(s => s.id === m.you).sp };
      if (m.t === 'm') peerState = m;
    });
    await until(() => info, 'peer');
    const send = m => peer.send(JSON.stringify(m));
    timer = setInterval(
      () => send({ t: 'in', sp: info.sp, tg: peerTarget, c: [[++seq, 0, 0, 0, 0, 0, 0, false, 64 | (off ? 128 : 0)]] }),
      1000 / 60,
    );
    await page.waitForFunction(id => __q3.G.sector === 'crucible' && __q3.G.byId.get(id)?.alive, info.id);
    assert.ok(
      await page.evaluate(id => __q3.P.team !== __q3.G.byId.get(id).team, info.id),
      'normal warfront entry assigns opposing teams',
    );
    const brakeSeq = await page.evaluate(() => {
      const q = __q3;
      q.show(null);
      q.G.released = false;
      q.G.cur.x = q.G.cur.y = 0;
      q.K.KeyX = true;
      return q.N.seq + 1;
    });
    // Old steering and throttle commands can still be queued after the menus
    // close. Stop both pilots before positioning the stationary lock fixture.
    const stopped = m => m && !m.thr && Math.hypot(...m.v) < 0.1 && Math.hypot(...m.av) < 0.05;
    await until(
      () => states.at(-1)?.ack >= brakeSeq && stopped(states.at(-1)) && stopped(peerState),
      'both pilots stopped',
      30000,
    );
    send({ t: 'tp', p: [0, 1800, 0], q: [0, 1, 0, 0] });
    await page.evaluate(() => __q3.send({ t: 'tp', p: [0, 1800, 120], q: [0, 0, 0, 1] }));
    await page.waitForFunction(id => {
      const pilot = __q3.P,
        peer = __q3.G.byId.get(id);
      if (!peer?.alive || peer.hid) return false;
      const offset = peer.pos.clone().sub(pilot.pos);
      return (
        Math.abs(offset.length() - 120) < 10 &&
        new THREE.Vector3(0, 0, -1).applyQuaternion(pilot.q).dot(offset.normalize()) > 0.98
      );
    }, info.id);
    await page.evaluate(id => {
      const q = __q3;
      q.pickTarget(q.P);
      if (q.P.tgt?.id !== id) throw Error('Client failed to select powered target');
    }, info.id);
    await until(() => states.at(-1)?.my === info.id, 'server lock');
    await page.waitForFunction(id => __q3.P.lk?.id === id, info.id);
    assert.equal(await page.evaluate(() => __q3.P.lk?.id), info.id);
    off = true;
    await page.waitForFunction(id => __q3.G.byId.get(id)?.engineOff, info.id);
    await page.evaluate(() => __q3.pickTarget(__q3.P));
    assert.equal(await page.evaluate(() => __q3.P.tgt), null);
    await until(() => states.at(-1)?.my === 0, 'lock dropped');
    // Attempt to reacquire by sending a target id directly, bypassing client selection.
    const at = states.length;
    for (let i = 0; i < 12; i++) {
      await page.evaluate(id => __q3.send({ t: 'in', sp: __q3.P.spawnN, c: [], tg: id }), info.id);
      await sleep(100);
    }
    assert.ok(states.length > at + 10 && states.slice(at).every(s => s.my === 0));
    checks.push(
      'Crucible: client selection and existing locks drop; server rejects forged target requests while engines are off',
    );
    off = false;
    await page.waitForFunction(id => !__q3.G.byId.get(id)?.engineOff, info.id);
    await page.evaluate(() => __q3.pickTarget(__q3.P));
    await until(() => states.at(-1)?.my === info.id, 'reacquired');
    checks.push('Restarting engines permits normal targeting and lock acquisition again');
    peerTarget = await page.evaluate(() => __q3.P.id);
    await until(() => peerState?.my === peerTarget, 'peer lock');
    await page.evaluate(() => __q3.toggleEngine());
    await until(() => peerState?.my === 0, 'peer lock cleared');
    await sleep(1200);
    assert.equal(peerState.my, 0);
    await page.screenshot({ path: path.join(out, 'crucible-quiet.png') });
    checks.push('Engine toggle clears another player’s authoritative lock despite continued target requests');
    clearInterval(timer);
    timer = null;
    peer.close();
    await page.evaluate(token => localStorage.setItem('qub3_tok', JSON.stringify(token)), tokens[2]);
    await page.reload();
    await page.waitForFunction(() => window.__q3?.P?.alive && __q3.G.sector === 'drift');
    await page.waitForFunction(() => __q3.G.ships.some(s => !s.human && !s.npcKind && s.team !== __q3.P.team));
    const bot = await page.evaluate(() => {
      const q = __q3,
        b = q.G.ships.find(s => !s.human && !s.npcKind && s.team !== q.P.team);
      q.send({
        t: 'tp',
        p: b.pos
          .clone()
          .add(new THREE.Vector3(0, 0, 160))
          .toArray(),
      });
      return b.id;
    });
    const pid = await page.evaluate(() => __q3.P.id);
    await until(() => snapshots.at(-1)?.s.find(s => s[0] === bot)?.[19] === pid, 'Drift pirate target');
    await page.evaluate(() => __q3.toggleEngine());
    await page.waitForFunction(() => __q3.P.engineOff);
    await until(() => states.at(-1)?.eo, 'authoritative Drift engine shutdown');
    await until(
      () =>
        snapshots
          .at(-1)
          ?.s.filter(s => s[0] !== pid)
          .every(s => s[19] !== pid),
      'Drift pirate lock cleared',
    );
    const quietAt = snapshots.length;
    await sleep(1600);
    assert.ok(snapshots.length > quietAt + 10);
    assert.ok(snapshots.slice(quietAt).every(m => m.s.filter(s => s[0] !== pid).every(s => s[19] !== pid)));
    await page.screenshot({ path: path.join(out, 'drift-quiet.png') });
    checks.push('Drift pirate drops its existing target and cannot reacquire a powered-down pilot');
    assert.deepEqual(errors, []);
    assert.doesNotMatch(log, /handler error|match step error/);
    console.log(JSON.stringify({ passed: true, checks }, null, 2));
  } catch (e) {
    console.error(e);
    if (peerState) {
      console.error(
        'client',
        await page
          .evaluate(id => {
            const q = __q3,
              other = q.G.byId.get(id);
            return {
              sector: q.G.sector,
              pilot: [q.P?.id, q.P?.pos.toArray(), q.P?.q.toArray()],
              peer: other && [other.id, other.pos.toArray(), other.q.toArray(), other.alive, other.hid],
              released: q.G.released,
              brake: q.K.KeyX,
            };
          }, info.id)
          .catch(e => e.message),
      );
      for (const [label, m] of Object.entries({ pilot: states.at(-1), peer: peerState })) {
        if (m) console.error(label, { p: m.p, q: m.q, v: m.v, av: m.av, thr: m.thr, eo: m.eo, ack: m.ack });
      }
    }
    process.exitCode = 1;
  } finally {
    if (timer) clearInterval(timer);
    if (peer) peer.terminate();
    if (browser) await browser.close();
    if (server.exitCode === null) {
      const done = new Promise(r => server.once('exit', r));
      server.kill();
      await done;
    }
    fs.writeFileSync(
      path.join(out, 'results.json'),
      JSON.stringify({ passed: !process.exitCode, checks, errors }, null, 2),
    );
    fs.writeFileSync(path.join(out, 'server.log'), log);
  }
})();
