// Real browser decoding/playback and HTTP range checks against a disposable local server.
const fs = require('node:fs'),
  path = require('node:path'),
  assert = require('node:assert/strict'),
  { spawn } = require('node:child_process');
const { launchBrowser, browserExecutable, fixtureGraphics } = require('./test-support/browser.cjs');
const out = path.resolve(__dirname, '../test-results/music-playlist'),
  base = 'http://127.0.0.1:8126';
fs.mkdirSync(out, { recursive: true });
const hudToken = '8b'.repeat(24);
fs.writeFileSync(
  path.join(out, 'db.json'),
  JSON.stringify({
    players: {
      [hudToken]: {
        callsign: 'RadioPilot',
        named: true,
        picked: true,
        tutDone: true,
        lo: { hull: 'fighter' },
        owned: { hull: ['fighter'] },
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
    PORT: '8126',
    ADMIN_PORT: '8127',
    QUB3_DATA: path.join(out, 'db.json'),
    QUB3_LEDGER: path.join(out, 'ledger.jsonl'),
    QUB3_ACCOUNTS: 'off',
    STUB_OPEN: '1',
    PIRATES: '0',
    RIM_HUNTERS: '0',
  },
});
let log = '',
  browser;
server.stdout.on('data', d => (log += d));
server.stderr.on('data', d => (log += d));
const sleep = ms => new Promise(r => setTimeout(r, ms));
(async () => {
  for (let i = 0; i < 150 && !log.includes('QUB3 server on'); i++) await sleep(100);
  assert.ok(log.includes('QUB3 server on'), log);
  for (const name of [
    'music/enigma.wav',
    'music/stalled.wav',
    'music/fling.mp3',
    'music/adrift.mp3',
    'music/docked.mp3',
  ]) {
    const size = fs.statSync(path.join(__dirname, 'public', name)).size,
      head = await fetch(base + '/' + name, { method: 'HEAD' });
    assert.equal(head.status, 200);
    assert.equal(head.headers.get('content-type'), name.endsWith('.mp3') ? 'audio/mpeg' : 'audio/wav');
    assert.equal(+head.headers.get('content-length'), size);
    const range = await fetch(base + '/' + name, { headers: { Range: 'bytes=0-43' } });
    assert.equal(range.status, 206);
    assert.equal((await range.arrayBuffer()).byteLength, 44);
    const suffix = await fetch(base + '/' + name, { headers: { Range: 'bytes=-6' } });
    assert.equal(suffix.status, 206);
    assert.equal((await suffix.arrayBuffer()).byteLength, 6);
    assert.equal((await fetch(base + '/' + name, { headers: { Range: 'bytes=' + size + '-' } })).status, 416);
  }
  browser = await launchBrowser({
    headless: true,
    executablePath: browserExecutable,
    args: ['--enable-webgl', '--ignore-gpu-blocklist'],
  });
  const page = await browser.newPage(),
    errors = [];
  page.on('pageerror', e => {
    errors.push(e.message);
    console.error('PAGE ERROR', e.message);
  });
  await page.addInitScript(() =>
    localStorage.setItem('qub3_me', JSON.stringify({ set: { bgMute: false, quality: 'low' } })),
  );
  await page.route('**/play', async route => {
    const response = await route.fetch(),
      html = await response.text();
    assert.ok(!html.includes('window.musicTest'));
    const tail = 'requestAnimationFrame(frame);\npreloadSectors(connect);\n';
    assert.ok(html.includes(tail));
    await route.fulfill({
      response,
      body: html.replace(
        tail,
        tail +
          'window.musicTest={G,me,musicOn,syncMusic,applyAudio,S,get audio(){return menuMusic},get index(){return musicIndex}};',
      ),
    });
  });
  await page.goto(base + '/play');
  console.log('Loaded', page.url(), await page.title());
  await page.waitForFunction(() => window.musicTest);
  await page.mouse.click(10, 10);
  await page.waitForFunction(() => musicTest.audio && !musicTest.audio.paused && musicTest.audio.currentTime > 0, {
    timeout: 30000,
  });
  assert.ok(Math.abs((await page.evaluate(() => musicTest.audio.duration)) - 138.05875283446713) < 0.01);
  const sectors = await page.evaluate(() => Object.keys(musicTest.S.SECTORS));
  for (const sector of [...sectors, null]) {
    const before = await page.evaluate(() => musicTest.audio.currentTime);
    await page.evaluate(sector => {
      musicTest.G.state = 'match';
      musicTest.G.sector = sector;
      musicTest.syncMusic();
    }, sector);
    await sleep(120);
    assert.ok(
      await page.evaluate(t => !musicTest.audio.paused && musicTest.audio.currentTime >= t, before),
      'uninterrupted sector ' + sector,
    );
  }
  for (const state of ['menu', 'results']) {
    await page.evaluate(state => {
      musicTest.G.state = state;
      musicTest.syncMusic();
    }, state);
    assert.equal(await page.evaluate(() => musicTest.audio.paused), false);
  }
  console.log('PASS WAV delivery and ranges; real playback across every sector, arena, menus and results');
  await page.evaluate(() => {
    musicTest.me.set.master = 0.4;
    musicTest.me.set.music = 0.5;
    musicTest.applyAudio();
  });
  assert.equal(await page.evaluate(() => musicTest.audio.volume), 0.2);
  await page.evaluate(() => {
    musicTest.me.set.music = 0;
    musicTest.applyAudio();
  });
  assert.equal(await page.evaluate(() => musicTest.audio.paused), true);
  const paused = await page.evaluate(() => musicTest.audio.currentTime);
  await sleep(150);
  assert.equal(await page.evaluate(() => musicTest.audio.currentTime), paused);
  await page.evaluate(() => {
    musicTest.me.set.music = 0.5;
    musicTest.applyAudio();
  });
  await page.waitForFunction(() => !musicTest.audio.paused);
  await page.evaluate(() => {
    musicTest.me.set.bgMute = true;
    Object.defineProperty(document, 'hidden', { configurable: true, value: true });
    musicTest.applyAudio();
  });
  assert.equal(await page.evaluate(() => musicTest.audio.paused), true);
  await page.evaluate(() => {
    delete document.hidden;
    musicTest.me.set.bgMute = false;
    musicTest.applyAudio();
  });
  await page.waitForFunction(() => !musicTest.audio.paused);
  console.log('PASS master/music volume, mute/resume position and background mute');
  await page.evaluate(() => {
    musicTest.audio.currentTime = musicTest.audio.duration - 0.2;
  });
  await page.waitForFunction(
    () =>
      musicTest.index === 1 &&
      !musicTest.audio.paused &&
      musicTest.audio.currentTime > 0 &&
      musicTest.audio.currentTime < 3,
    { timeout: 15000 },
  );
  assert.ok((await page.evaluate(() => musicTest.audio.currentSrc)).endsWith('/music/stalled.wav'));
  assert.ok(Math.abs((await page.evaluate(() => musicTest.audio.duration)) - 111.81920634920635) < 0.02);
  await page.evaluate(() => {
    musicTest.audio.currentTime = musicTest.audio.duration - 0.2;
  });
  await page.waitForFunction(() => musicTest.index === 2 && musicTest.audio.currentTime > 0);
  assert.ok((await page.evaluate(() => musicTest.audio.currentSrc)).endsWith('/music/fling.mp3'));
  await page.evaluate(() => {
    musicTest.audio.currentTime = musicTest.audio.duration - 0.2;
  });
  await page.waitForFunction(() => musicTest.index === 3 && musicTest.audio.currentTime > 0);
  assert.ok((await page.evaluate(() => musicTest.audio.currentSrc)).endsWith('/music/adrift.mp3'));
  await page.evaluate(() => {
    musicTest.audio.currentTime = musicTest.audio.duration - 0.2;
  });
  await page.waitForFunction(() => musicTest.index === 0 && !musicTest.audio.paused && musicTest.audio.currentTime > 0);
  if (await page.locator('#pname').isVisible()) {
    await page.locator('#pnin').fill('Playlist Review');
    await page.locator('#pnform button').click();
    await page.locator('#pname').waitFor({ state: 'hidden' });
  }
  await page.evaluate(() => document.querySelector('#opensettings').click());
  await page.locator('[data-tab="audio"]').click();
  const track = page.locator('#music-track'),
    next = page.getByRole('button', { name: 'Next track' });
  assert.equal(await track.textContent(), 'Enigma');
  await page.evaluate(() => {
    window.firstAudio = musicTest.audio;
  });
  await next.focus();
  await page.keyboard.press('Enter');
  await page.waitForFunction(() => musicTest.index === 1 && !musicTest.audio.paused && musicTest.audio.currentTime > 0);
  assert.equal(await track.textContent(), 'Stalled');
  assert.equal(await page.locator('#music-state').textContent(), 'Now playing');
  await page.evaluate(() => {
    musicTest.G.state = 'match';
    musicTest.G.sector = 'haven';
    musicTest.syncMusic();
  });
  assert.equal(await page.evaluate(() => musicTest.index), 1);
  assert.equal(await page.evaluate(() => musicTest.audio === firstAudio && musicTest.audio.volume === 0.2), true);
  await page.evaluate(() => {
    musicTest.me.set.music = 0;
    musicTest.applyAudio();
  });
  await next.focus();
  await page.keyboard.press('Space');
  assert.equal(await track.textContent(), 'Fling');
  assert.equal(await page.evaluate(() => musicTest.audio.paused && musicTest.audio.volume === 0), true);
  await page.evaluate(() => {
    musicTest.me.set.music = 0.5;
    musicTest.me.set.bgMute = true;
    Object.defineProperty(document, 'hidden', { configurable: true, value: true });
    musicTest.applyAudio();
  });
  await next.click();
  assert.equal(await track.textContent(), 'Adrift');
  assert.equal(await page.evaluate(() => musicTest.audio.paused), true);
  await page.evaluate(() => {
    delete document.hidden;
    musicTest.me.set.bgMute = false;
    musicTest.applyAudio();
  });
  await page.waitForFunction(() => musicTest.audio.currentTime > 0 && !musicTest.audio.paused);
  await page.evaluate(() => {
    musicTest.audio.currentTime = musicTest.audio.duration - 0.2;
  });
  await page.waitForFunction(
    () => document.querySelector('#music-track').textContent === 'Enigma' && musicTest.audio.currentTime > 0,
  );
  await page.getByLabel('Shuffle playlist').check();
  let previous = 0;
  for (let cycle = 0; cycle < 3; cycle++) {
    const seen = new Set(cycle === 0 ? [previous] : []);
    for (let i = cycle === 0 ? 1 : 0; i < 4; i++) {
      await next.click();
      const index = await page.evaluate(() => musicTest.index);
      assert.notEqual(index, previous);
      previous = index;
      seen.add(index);
      assert.equal(await page.locator('#hud-song').textContent(), await track.textContent());
    }
    assert.equal(seen.size, 4);
  }
  await page.waitForFunction(() => !document.querySelector('#hud-music').hidden);
  assert.equal(await page.locator('#hud-music-mode').textContent(), 'Shuffle');
  await page.context().close();
  const software = process.env.QUB3_SOFTWARE_WEBGL === '1';
  const flight = await browser.newPage({
    viewport: software ? { width: 640, height: 480 } : { width: 1280, height: 800 },
  });
  flight.on('pageerror', e => {
    errors.push(e.message);
    console.error('FLIGHT PAGE ERROR', e.message);
  });
  async function checkHudAnchor(cockpit) {
    await flight.waitForFunction(cockpit => {
      const hud = document.querySelector('#hud-music').getBoundingClientRect();
      if (
        !hud.height ||
        !window.musicHudTest ||
        document.querySelector('#hud').classList.contains('cockpit') !== cockpit
      )
        return false;
      let x = innerWidth / 2,
        gap;
      if (cockpit) {
        const { cam, cockpitScreens } = window.musicHudTest;
        const screen = cockpitScreens.find(s => s.id === 'flight');
        const edge = screen.mesh.localToWorld(new THREE.Vector3(0, -screen.h / 2, 0)).project(cam);
        x = ((edge.x + 1) * innerWidth) / 2;
        gap = hud.top - ((1 - edge.y) * innerHeight) / 2;
      } else {
        const radar = window.lastHudRadar;
        if (!radar || radar.width !== innerWidth || radar.height !== innerHeight) return false;
        x = radar.x;
        gap = radar.top - hud.bottom;
        const controls = document.querySelectorAll('#hud .status, #hud .abil, #controls, #modetag');
        for (const item of controls) {
          const rect = item.getBoundingClientRect();
          if (!rect.width || !rect.height) continue;
          if (rect.left < hud.right && rect.right > hud.left && rect.top < hud.bottom && rect.bottom > hud.top)
            return false;
        }
      }
      return Math.abs(hud.left + hud.width / 2 - x) < 2 && gap >= 2 && gap <= 9 && hud.bottom <= innerHeight;
    }, cockpit);
  }
  await flight.addInitScript(
    ({ token, settings }) => {
      const drawEllipse = CanvasRenderingContext2D.prototype.ellipse;
      CanvasRenderingContext2D.prototype.ellipse = function (x, y, rx, ry, ...rest) {
        if (this.canvas.id === 'hud2d' && rx === Math.min(78, innerWidth * 0.09) && ry === rx * 0.6) {
          window.lastHudRadar = { x, top: y - ry, width: innerWidth, height: innerHeight };
        }
        return drawEllipse.call(this, x, y, rx, ry, ...rest);
      };
      localStorage.setItem('qub3_tok', JSON.stringify(token));
      localStorage.setItem('qub3_me', JSON.stringify({ set: settings }));
    },
    { token: hudToken, settings: fixtureGraphics({ bgMute: false, quality: 'low', cockpit: false, visuals: false }) },
  );
  // Serve the navigation from the loopback origin. A synthetic top-level response
  // from route.fulfill prevents Chromium from opening the local game WebSocket.
  // The runner staged this production build in a disposable test directory.
  const gameFile = path.join(__dirname, 'public', 'index.html');
  const gameHtml = fs.readFileSync(gameFile, 'utf8');
  const startup = 'requestAnimationFrame(frame);\npreloadSectors(connect);\n';
  assert.equal(gameHtml.split(startup).length, 2);
  try {
    fs.writeFileSync(
      gameFile,
      gameHtml.replace(startup, startup + 'window.musicHudTest={cam,cockpitScreens,RENDERER,G,N,me};'),
    );
    await flight.goto(base + '/play');
  } finally {
    fs.writeFileSync(gameFile, gameHtml);
  }
  try {
    await flight.locator('#hud.on').waitFor({ timeout: software ? 90000 : 30000 });
  } catch (error) {
    console.error(
      'Flight startup',
      await flight.evaluate(() => ({
        path: location.pathname,
        renderer: window.musicHudTest?.RENDERER.active,
        connected: window.musicHudTest?.N.ok,
        named: window.musicHudTest?.me.named,
        picked: window.musicHudTest?.me.picked,
        state: window.musicHudTest?.G.state,
        screens: [...document.querySelectorAll('.screen.on')].map(s => s.id),
        preload: document.querySelector('#preload')?.textContent,
      })),
    );
    throw error;
  }
  await flight.locator('#gl').click({ position: { x: 180, y: 160 } });
  await flight.locator('#hud:not(.cockpit) #hud-music:visible').waitFor();
  assert.equal(await flight.locator('#hud-song').innerText(), 'Enigma');
  await checkHudAnchor(false);
  await flight.screenshot({ path: path.join(out, 'now-playing-chase.png') });
  await flight.keyboard.press('v');
  await flight.locator('#hud.cockpit #hud-music:visible').waitFor();
  assert.equal(await flight.locator('#hud-song').innerText(), 'Enigma');
  await checkHudAnchor(true);
  await flight.screenshot({ path: path.join(out, 'now-playing-cockpit.png') });
  await flight.setViewportSize({ width: 390, height: 844 });
  await checkHudAnchor(true);
  await flight.screenshot({ path: path.join(out, 'now-playing-cockpit-compact.png') });
  await flight.keyboard.press('v');
  await checkHudAnchor(false);
  await flight.screenshot({ path: path.join(out, 'now-playing-chase-compact.png') });
  console.log('PASS Now Playing follows the cockpit flight screen and chase radar at both viewport sizes');
  assert.deepEqual(errors, []);
  console.log(
    'PASS natural and manual playlist wrap, current title and single player across screens, volumes and background mute',
  );
})()
  .catch(e => {
    console.error(e);
    process.exitCode = 1;
  })
  .finally(async () => {
    if (browser) await browser.close();
    server.kill();
    fs.writeFileSync(path.join(out, 'server.log'), log);
  });
