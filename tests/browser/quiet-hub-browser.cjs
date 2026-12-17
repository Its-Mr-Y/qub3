const fs = require('fs'),
  path = require('path'),
  assert = require('node:assert/strict'),
  { spawn } = require('child_process');
const { launchBrowser, browserExecutable, fixtureGraphics } = require('./test-support/browser.cjs');
const { ringPoint } = require('./dock-pilot.cjs');
const S = require('./shared.js')(require('three'));
const { checkParkedSteps } = require('./quiet-deck-checks.cjs');
const crypto = require('node:crypto');
const out = path.resolve(__dirname, '../test-results'),
  db = path.join(out, 'quiet-hub.json'),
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
  skills: {},
  fitMoved: 1,
});
fs.writeFileSync(
  db,
  JSON.stringify({
    players: Object.fromEntries(tokens.map((t, i) => [t, base('QuietPilot' + i)])),
    bots: null,
    steam: {},
    bans: {},
  }),
);
const tracedSteps = new Map();
let tracedSource = null;
const server = spawn(process.execPath, ['--require', path.join(__dirname, 'quiet-deck-trace.cjs'), 'server.js'], {
  stdio: ['ignore', 'pipe', 'pipe', 'ipc'],
  cwd: __dirname,
  windowsHide: true,
  env: {
    ...process.env,
    HOST: '127.0.0.1',
    PORT: '8116',
    ADMIN_PORT: '8117',
    QUB3_DATA: db,
    QUB3_LEDGER: path.join(out, 'quiet-hub-ledger.jsonl'),
    QUB3_ACCOUNTS: 'off',
    STUB_OPEN: '1',
    QUB3_TEST: '1',
    QUB3_QUIET_DECK_TRACE: '1',
    PIRATES: '0',
    RIM_HUNTERS: '0',
  },
});
let log = '',
  browser;
server.on('message', sample => {
  if (sample.type === 'quiet-deck-source') tracedSource = sample.sourceSha256;
  if (sample.type === 'quiet-deck-step') {
    tracedSteps.set(`${sample.id}:${sample.sp}:${sample.ack}`, sample);
    if (tracedSteps.size > 32768) tracedSteps.delete(tracedSteps.keys().next().value);
  }
});
server.stdout.on('data', d => (log += d));
server.stderr.on('data', d => (log += d));
const sleep = ms => new Promise(r => setTimeout(r, ms)),
  errors = [];
const authoritative = new WeakMap();
async function untilState(page, predicate) {
  for (let n = 0; n < 600; n++) {
    const state = authoritative.get(page);
    if (state && predicate(state)) return state;
    await sleep(50);
  }
  throw Error('Authoritative flight state timed out: ' + JSON.stringify(authoritative.get(page)));
}
async function pilot(token) {
  const page = await browser.newPage({ viewport: { width: 1440, height: 1000 } });
  page.on('pageerror', e => errors.push(e.stack));
  let snapshotTime = 0;
  page.on('websocket', ws =>
    ws.on('framereceived', ({ payload }) => {
      const m = JSON.parse(payload);
      if (m.t === 's') snapshotTime = m.ts;
      if (m.t === 'm') {
        const state = { ...m, timestamp: snapshotTime };
        authoritative.set(page, state);
      }
    }),
  );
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
        music: 0,
        fpsCap: 60,
      }),
    },
  );
  await page.route('**/play', async route => {
    const response = await route.fetch();
    let html = await response.text();
    if (!html.includes('window.__q3')) {
      const tail = 'requestAnimationFrame(frame);\npreloadSectors(connect);\n';
      assert.ok(html.includes(tail));
      html = html.replace(
        tail,
        tail +
          'window.__q3={toggleEngine,engineUpd,nearbyEngines,get ENG(){return ENG},G,N,K,me,send,get P(){return P}};',
      );
      assert.ok(html.includes('updFx(dt);\n  camUpdate(dt);'));
      html = html.replace(
        'updFx(dt);\n  camUpdate(dt);',
        'updFx(dt);if(window.__q3&&window.__q3.view){cam.position.fromArray(window.__q3.view.p);cam.lookAt(...window.__q3.view.at)}else camUpdate(dt);',
      );
    }
    await route.fulfill({ response, body: html });
  });
  await page.goto('http://127.0.0.1:8116/play');
  try {
    await page.waitForFunction(() => window.__q3?.G.state === 'match', null, { timeout: 60000 });
  } catch (e) {
    console.log(
      'Pilot state',
      await page.evaluate(() => ({
        state: window.__q3?.G.state,
        connected: window.__q3?.N.ok,
        ws: window.__q3?.N.ws?.readyState,
        body: document.body.innerText.slice(-1200),
      })),
    );
    throw e;
  }
  await page.evaluate(() => {
    __q3.P.thr = 0;
  });
  return page;
}
async function tp(page, p) {
  await page.keyboard.down('x');
  await page.evaluate(p => {
    const q = __q3;
    q.G.engineOff = false;
    q.P.engineOff = false;
    q.P.thr = 0;
    q.send({ t: 'tp', p, q: [0, 0, 0, 1] });
  }, p);
  await untilState(page, m => !m.eo && Math.hypot(...m.p.map((v, i) => v - p[i])) < 5);
  await page.waitForFunction(p => !__q3.P.engineOff && __q3.P.pos.distanceTo(new THREE.Vector3(...p)) < 5, p);
  await page.keyboard.up('x');
}
(async () => {
  for (let i = 0; i < 100 && !log.includes('QUB3 server on'); i++) await sleep(100);
  browser = await launchBrowser({
    headless: true,
    executablePath: browserExecutable,
    args: [
      '--enable-webgl',
      '--ignore-gpu-blocklist',
      '--autoplay-policy=no-user-gesture-required',
      '--disable-features=LocalNetworkAccessChecks',
    ],
  });
  const a = await pilot(tokens[0]),
    b = await pilot(tokens[1]);
  await a.evaluate(() => {
    __q3.view = { p: [1400, 650, 1600], at: [0, 200, 0] };
    document.querySelector('#hud').style.opacity = 0;
    document.querySelector('#hud2d').style.opacity = 0;
  });
  await sleep(800);
  await a.screenshot({ path: path.join(out, 'grand-hub-overview.png') });
  await a.evaluate(() => {
    __q3.view = null;
    document.querySelector('#hud').style.opacity = 1;
    document.querySelector('#hud2d').style.opacity = 1;
  });
  await tp(a, [0, 1400, 0]);
  await a.keyboard.down('w');
  await untilState(a, m => !m.eo && Math.hypot(...m.v) > 45);
  await a.waitForFunction(() => __q3.P.vel.length() > 45);
  await a.keyboard.up('w');
  await a.keyboard.press('y');
  await a.waitForFunction(() => __q3.P.engineOff);
  // Measure two seconds of acknowledged simulation, independent of software GPU FPS.
  const coast = await untilState(a, m => m.eo && Math.hypot(...m.v) > 40);
  const later = await untilState(a, m => m.eo && m.ack >= coast.ack + 120);
  await a.waitForFunction(v => __q3.P.vel.distanceTo(new THREE.Vector3(...v)) < 0.01, later.v, { polling: 50 });
  assert.ok(Math.hypot(...coast.v) > 40);
  assert.ok(
    Math.hypot(...coast.v.map((v, i) => v - later.v[i])) < 0.01,
    'server reconciliation must preserve momentum',
  );
  assert.ok(Math.hypot(...later.p.map((v, i) => v - coast.p[i])) > 60);
  console.log('PASS real client/server engine-off flight preserves velocity while covering distance');
  await tp(a, ringPoint(0));
  await tp(b, ringPoint(Math.PI / 6));
  // The observer must ride the same moving deck, rather than drifting out of audio range.
  await b.keyboard.press('n');
  await b.waitForFunction(() => !!__q3.P.park);
  const aid = await a.evaluate(() => __q3.P.id);
  await b.waitForFunction(id => __q3.nearbyEngines.has(id), aid);
  await a.keyboard.press('n');
  await a.keyboard.press('y');
  await a.waitForFunction(
    () =>
      __q3.P.engineOff &&
      __q3.P.park > 0 &&
      __q3.P.vel.distanceTo(new THREE.Vector3(...Object.values(QUB3.hubDiscVel(0, __q3.G.hubSeconds)))) < 0.5,
  );
  await b.waitForFunction(id => __q3.G.byId.get(id)?.engineOff && !__q3.nearbyEngines.has(id), aid);
  await a.waitForFunction(() => __q3.me.vault.ferrite === 10 && __q3.me.cargo.ferrite === 0);
  // Headless audio output can stop processing render quanta even while the
  // browser's animation and flight clocks continue. Verify the real engine
  // audio path schedules silence, then check the fade if audio time advances.
  const audioBefore = await a.evaluate(() => {
    const gain = __q3.ENG.g.gain;
    const original = gain.setTargetAtTime;
    let scheduled = null;
    gain.setTargetAtTime = function (value, startTime, timeConstant) {
      scheduled = { value, startTime, timeConstant };
      return original.call(this, value, startTime, timeConstant);
    };
    try {
      __q3.engineUpd();
    } finally {
      gain.setTargetAtTime = original;
    }
    return { scheduled, time: __q3.ENG.g.context.currentTime, gain: gain.value };
  });
  assert.equal(audioBefore.scheduled?.value, 0, 'Engine-off audio must schedule a silent gain target');
  assert.ok(
    Number.isFinite(audioBefore.scheduled.timeConstant) &&
      audioBefore.scheduled.timeConstant > 0 &&
      audioBefore.scheduled.timeConstant <= 1,
    'Engine-off audio must schedule a prompt fade',
  );
  await sleep(1200);
  const audioAfter = await a.evaluate(() => ({
    time: __q3.ENG.g.context.currentTime,
    gain: __q3.ENG.g.gain.value,
  }));
  const audioElapsed = audioAfter.time - audioBefore.time;
  if (audioElapsed >= 0.75) assert.ok(audioAfter.gain < 0.001, 'Engine gain must fade when audio time advances');
  else if (audioElapsed >= 0.05)
    assert.ok(audioAfter.gain < audioBefore.gain, 'Engine gain must decrease as audio time advances');
  assert.equal(await a.evaluate(() => __q3.P.mesh.userData.eng.visible), false);
  assert.equal(await b.evaluate(id => __q3.G.byId.get(id).mesh.userData.eng.visible, aid), false);
  const parkedBefore = await untilState(a, m => m.eo && m.park > 0);
  await a.keyboard.down('w');
  await a.keyboard.down('Shift');
  const parkedAfter = await untilState(a, m => m.eo && m.park > 0 && m.ack >= parkedBefore.ack + 36);
  await a.keyboard.up('w');
  await a.keyboard.up('Shift');
  assert.equal(
    tracedSource,
    crypto
      .createHash('sha256')
      .update(fs.readFileSync(path.join(__dirname, 'shared.js')))
      .digest('hex'),
    'Observe the exact staged shared physics source',
  );
  // Snapshot time is not the clock of the last processed input. During an idle
  // snapshot the ack may repeat; during a batch several real steps share a clock.
  // Match each ack to its exact server S.fly output, never infer time from acks.
  for (let n = 0; n < 200 && !tracedSteps.has(`${aid}:${parkedAfter.sp}:${parkedAfter.ack}`); n++) await sleep(10);
  const steps = [];
  for (let ack = parkedBefore.ack; ack <= parkedAfter.ack; ack++) {
    const step = tracedSteps.get(`${aid}:${parkedBefore.sp}:${ack}`);
    assert.ok(step, 'Every acknowledged parked physics step must be observed: ' + ack);
    steps.push(step);
  }
  const motionEvidence = checkParkedSteps(S, steps, parkedBefore, parkedAfter, aid, 0, true);
  motionEvidence.sameMillisecondSteps = steps.filter(
    (step, i) => i && step.deckClock === steps[i - 1].deckClock,
  ).length;
  motionEvidence.simulatedElapsedMs = (steps.length - 1) * S.STEP * 1000;
  motionEvidence.snapshotClockDeltaMs = [parkedBefore, parkedAfter].map(state => ({
    ack: state.ack,
    snapshot: state.timestamp,
    flight: tracedSteps.get(`${aid}:${state.sp}:${state.ack}`).deckClock,
    delta: state.timestamp - tracedSteps.get(`${aid}:${state.sp}:${state.ack}`).deckClock,
  }));
  console.log('Exact parked clock/ack evidence', JSON.stringify(motionEvidence));
  console.log(
    'PASS authoritative shutdown, silent local/remote engines, dark exhaust, stable landing and cargo unload',
  );
  await a.evaluate(() => {
    const p = __q3.P.pos;
    __q3.view = { p: [p.x + 55, p.y + 23, p.z + 80], at: p.toArray() };
  });
  await sleep(300);
  await a.screenshot({ path: path.join(out, 'grand-hub-landed.png') });
  await a.evaluate(() => {
    __q3.view = null;
  });
  await a.keyboard.press('y');
  await a.waitForFunction(() => !__q3.P.engineOff && !!__q3.P.park);
  const beforeTakeoff = await untilState(a, m => !m.eo && !!m.park);
  await a.keyboard.press('n');
  const afterTakeoff = await untilState(a, m => !m.eo && !m.park && !m.gd && m.ack > beforeTakeoff.ack);
  // Launch raises the current settled position, not an idealized stationary deck.
  assert.ok(afterTakeoff.p[1] - beforeTakeoff.p[1] > 6, 'authoritative launch lifts clear of its berth');
  await b.waitForFunction(id => __q3.nearbyEngines.has(id), aid);
  await a.keyboard.down('w');
  // The client samples held keys once per simulated step (60 Hz).
  const takeoffStep = await a.evaluate(() => __q3.N.seq);
  await a.waitForFunction(step => __q3.N.seq >= step + 24, takeoffStep);
  await a.keyboard.up('w');
  assert.ok(await a.evaluate(() => __q3.P.vel.length() > 5));
  await a.keyboard.press('Escape');
  await a.locator('#menu.on').waitFor();
  assert.equal(await a.locator('#enginemenu,#enginebutton').count(), 0);
  await a.keyboard.press('Escape');
  await a.waitForFunction(() => !document.querySelector('.screen.on'));
  await a.keyboard.press('y');
  await a.waitForFunction(() => __q3.P.engineOff);
  await a.keyboard.press('y');
  await a.waitForFunction(() => !__q3.P.engineOff);
  assert.equal(await a.evaluate(() => !!__q3.K.Mouse0), false);
  await a.keyboard.press('y');
  await a.waitForFunction(() => __q3.P.engineOff);
  await a.setViewportSize({ width: 390, height: 844 });
  await a.screenshot({ path: path.join(out, 'quiet-engine-mobile.png') });
  assert.deepEqual(errors, []);
  assert.ok(!log.includes('match step error'));
  console.log('PASS restart/takeoff, remote sound restoration, keyboard controls, no engine buttons and mobile HUD');
})()
  .catch(e => {
    console.error(e);
    console.error(errors);
    process.exitCode = 1;
  })
  .finally(async () => {
    if (browser) await browser.close();
    server.kill();
    fs.writeFileSync(path.join(out, 'quiet-hub-server.log'), log);
  });
