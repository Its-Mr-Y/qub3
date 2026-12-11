// Real browser decoding/playback and HTTP range checks against a disposable local server.
const fs = require('node:fs'),
  path = require('node:path'),
  assert = require('node:assert/strict'),
  { spawn } = require('node:child_process');
const { launchBrowser, browserExecutable } = require('./test-support/browser.cjs');
const out = path.resolve(__dirname, '../test-results/music-playlist'),
  base = 'http://127.0.0.1:8126';
fs.mkdirSync(out, { recursive: true });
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
  for (const name of ['qub3menumusic.wav', 'qub3spacemusic.wav']) {
    const size = fs.statSync(path.join(__dirname, 'public', name)).size,
      head = await fetch(base + '/' + name, { method: 'HEAD' });
    assert.equal(head.status, 200);
    assert.equal(head.headers.get('content-type'), 'audio/wav');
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
  assert.ok((await page.evaluate(() => musicTest.audio.currentSrc)).endsWith('/qub3spacemusic.wav'));
  assert.ok(Math.abs((await page.evaluate(() => musicTest.audio.duration)) - 111.81920634920635) < 0.02);
  await page.evaluate(() => {
    musicTest.audio.currentTime = musicTest.audio.duration - 0.2;
  });
  await page.waitForFunction(
    () =>
      musicTest.index === 0 &&
      !musicTest.audio.paused &&
      musicTest.audio.currentTime > 0 &&
      musicTest.audio.currentTime < 3,
    { timeout: 15000 },
  );
  assert.ok((await page.evaluate(() => musicTest.audio.currentSrc)).endsWith('/qub3menumusic.wav'));
  if (await page.locator('#pname').isVisible()) {
    await page.locator('#pnin').fill('Playlist Review');
    await page.locator('#pnform button').click();
    await page.locator('#pname').waitFor({ state: 'hidden' });
  }
  await page.evaluate(() => document.querySelector('#opensettings').click());
  await page.locator('[data-tab="audio"]').click();
  const track = page.locator('#music-track'),
    next = page.getByRole('button', { name: 'Next track' });
  assert.equal(await track.textContent(), 'Menu theme');
  await page.evaluate(() => {
    window.firstAudio = musicTest.audio;
  });
  await next.focus();
  await page.keyboard.press('Enter');
  await page.waitForFunction(() => musicTest.index === 1 && !musicTest.audio.paused && musicTest.audio.currentTime > 0);
  assert.equal(await track.textContent(), 'Flight theme');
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
  assert.equal(await track.textContent(), 'Menu theme');
  assert.equal(await page.evaluate(() => musicTest.audio.paused && musicTest.audio.volume === 0), true);
  await page.evaluate(() => {
    musicTest.me.set.music = 0.5;
    musicTest.me.set.bgMute = true;
    Object.defineProperty(document, 'hidden', { configurable: true, value: true });
    musicTest.applyAudio();
  });
  await next.click();
  assert.equal(await track.textContent(), 'Flight theme');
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
    () => document.querySelector('#music-track').textContent === 'Menu theme' && musicTest.audio.currentTime > 0,
  );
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
