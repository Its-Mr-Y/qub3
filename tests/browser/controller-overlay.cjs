// Exercise real polling, flight input and settings with a synthetic standard gamepad.
const fs = require('node:fs'),
  path = require('node:path'),
  assert = require('node:assert/strict'),
  { spawn } = require('node:child_process');
const { launchBrowser, browserExecutable, fixtureGraphics } = require('./test-support/browser.cjs');
const out = path.resolve(__dirname, '../test-results/controller-overlay');
fs.mkdirSync(out, { recursive: true });
const server = spawn(process.execPath, ['server.js'], {
  cwd: __dirname,
  windowsHide: true,
  env: {
    ...process.env,
    HOST: '127.0.0.1',
    PORT: '8360',
    ADMIN_PORT: '8361',
    QUB3_DATA: path.join(out, 'players.json'),
    QUB3_LEDGER: path.join(out, 'ledger.jsonl'),
    QUB3_TEST: '0',
    QUB3_ACCOUNTS: 'off',
    STUB_OPEN: '1',
  },
});
let browser,
  log = '';
const checks = [],
  errors = [];
server.stdout.on('data', d => (log += d));
server.stderr.on('data', d => (log += d));
(async () => {
  try {
    for (let i = 0; i < 100 && !log.includes('QUB3 server on'); i++) await new Promise(r => setTimeout(r, 100));
    assert.match(log, /QUB3 server on/);
    browser = await launchBrowser({
      headless: true,
      executablePath: browserExecutable,
      args: ['--enable-webgl', '--ignore-gpu-blocklist'],
    });
    const page = await browser.newPage({ viewport: { width: 1280, height: 720 } });
    page.on('pageerror', e => errors.push(e.message));
    const sent = [];
    page.on('websocket', ws => ws.on('framesent', ({ payload }) => sent.push(JSON.parse(payload))));
    await page.addInitScript(
      graphics => {
        // Test input polling and bindings without capturing the host pointer.
        Element.prototype.requestPointerLock = () => {};
        if (!localStorage.getItem('qub3_me')) localStorage.setItem('qub3_me', JSON.stringify({ set: graphics }));
        window.padReads = 0;
        window.testPad = {
          id: 'Standard test controller',
          mapping: 'standard',
          connected: true,
          axes: [0, 0, 0, 0],
          buttons: Array.from({ length: 17 }, () => ({ pressed: false, value: 0 })),
        };
        Object.defineProperty(navigator, 'getGamepads', {
          value: () => {
            window.padReads++;
            return testPad.connected ? [testPad] : [];
          },
        });
      },
      fixtureGraphics({ quality: 'low', fpsCap: 60, music: 0 }),
    );
    await page.goto('http://127.0.0.1:8360/play');
    await page.locator('#pnin').fill('ControllerCheck');
    await page.locator('#pnform button').click();
    await page.waitForFunction(() => window.__q3?.P?.alive);
    await page.locator('#controls.on').waitFor();
    const key = a => page.locator('#controls [data-held="' + a + '"]');
    const device = d => page.waitForFunction(d => document.querySelector('#controls').dataset.device === d, d);
    const pad = async (buttons = [], axes = [0, 0, 0, 0]) => {
      const reads = await page.evaluate(
        ({ buttons, axes }) => {
          testPad.axes = axes;
          testPad.buttons.forEach((b, i) => {
            b.pressed = buttons.includes(i);
            b.value = b.pressed ? 1 : 0;
          });
          return window.padReads;
        },
        { buttons, axes },
      );
      // Hold this input through two real controller polls, including edge and held states.
      await page.waitForFunction(reads => window.padReads >= reads + 2, reads);
    };
    const held = async (a, on = true) => {
      await page.waitForFunction(
        ({ a, on }) => document.querySelector('#controls [data-held="' + a + '"]').classList.contains('on') === on,
        { a, on },
      );
      assert.equal(await key(a).evaluate(e => e.classList.contains('on')), on, a + ' highlight');
    };
    await device('keyboard');
    assert.equal(await key('thrUp').textContent(), 'W');
    assert.equal(await key('engine').textContent(), 'Y');
    assert.equal(await key('brake').textContent(), 'X');
    await pad([], [0.05, 0.05, 0.05, 0.05]);
    await device('keyboard');
    checks.push('Idle controller and stick drift do not replace keyboard prompts');
    await pad([], [0.7, -0.7, 0, 0]);
    await device('controller');
    assert.equal(await key('thrUp').textContent(), 'LS ↑');
    assert.equal(await key('strafeR').textContent(), 'LS →');
    await held('thrUp');
    await held('strafeR');
    await held('thrDown', false);
    assert.ok(await page.evaluate(() => __q3.P.thr > 0));
    await pad([], [0, 0, 0.7, 0]);
    await held('steer');
    assert.equal(await key('steer').textContent(), 'RS');
    assert.ok(await page.evaluate(() => __q3.G.cur.x > 0));
    await pad([7, 6, 4, 0, 10]);
    for (const a of ['fire1', 'fire2', 'rollL', 'up', 'boost']) await held(a);
    assert.equal(await key('fire1').textContent(), 'RT');
    assert.equal(await key('fire2').textContent(), 'LT');
    assert.equal(await key('boost').textContent(), 'L3');
    assert.equal(await key('brake').textContent(), 'X');
    assert.equal(await key('engine').textContent(), 'View+D↑');
    assert.equal(await key('gear').textContent(), 'View+D↓');
    checks.push('Controller buttons and both sticks show their bindings and highlight actual flight input');
    await pad([10], [0, -0.8, 0.6, 0]);
    await page.waitForFunction(() => __q3.N.lastC.boost && Math.abs(__q3.N.lastC.yaw) > 0.1);
    assert.ok(
      await page.evaluate(() => __q3.N.lastC.boost && Math.abs(__q3.N.lastC.yaw) > 0.1),
      'L3 boosts while right stick steers',
    );
    const chordStart = sent.length;
    await pad([2, 10]);
    await held('brake');
    const chordSeq = await page.evaluate(() => __q3.N.seq);
    await page.waitForFunction(seq => __q3.N.seq >= seq + 6 && __q3.N.lastC.brake && __q3.N.lastC.boost, chordSeq);
    assert.ok(
      sent.slice(chordStart).some(m => m.t === 'in' && m.c.some(c => c[7] && c[8] & 64)),
      'the server receives simultaneous L3 boost and X air brake',
    );
    assert.ok(
      await page.evaluate(() => !__q3.P.boosting && __q3.P.thr === 0),
      'air brake suppresses thrust while the controller chord is held',
    );
    await pad();
    const utilitiesStart = sent.length;
    await pad([8]);
    await pad([8, 12]);
    await held('engine');
    assert.ok(await page.evaluate(() => __q3.G.engineOff));
    await pad([8, 12]);
    assert.ok(await page.evaluate(() => __q3.G.engineOff), 'holding engines chord toggles once');
    await pad([12]);
    await pad();
    assert.ok(await page.evaluate(() => __q3.G.engineOff), 'releasing modifier does not retrigger');
    await pad([8, 12]);
    await pad();
    assert.equal(await page.evaluate(() => __q3.G.engineOff), false);
    await pad([8]);
    await pad([8, 13]);
    await held('gear');
    assert.ok(await page.evaluate(() => __q3.G.gearDown));
    await pad([8, 13]);
    assert.ok(await page.evaluate(() => __q3.G.gearDown), 'holding gear chord toggles once');
    await pad([13]);
    await pad();
    assert.ok(await page.evaluate(() => __q3.G.gearDown));
    await pad([8, 13]);
    await pad();
    assert.equal(await page.evaluate(() => __q3.G.gearDown), false);
    const utilityMessages = sent.slice(utilitiesStart),
      commands = utilityMessages.filter(m => m.t === 'in').flatMap(m => m.c);
    assert.ok(
      commands.some(c => c[8] & 128),
      'engine state sent to server',
    );
    assert.ok(
      commands.some(c => c[8] & 256),
      'gear state sent to server',
    );
    assert.ok(
      commands.every(c => !(c[8] & 8)),
      'engine chord must not spend repair',
    );
    assert.ok(
      utilityMessages.every(m => m.t !== 'hack'),
      'gear chord must not start hacking',
    );
    checks.push(
      'L3 boosts with right-stick steering; X brakes; engine/gear chords toggle once and send flight state without repair or hack side effects',
    );
    await pad();
    await device('controller');
    await page.screenshot({ path: path.join(out, 'controller-1280.png') });
    await page.keyboard.down('KeyW');
    await device('keyboard');
    await held('thrUp');
    await page.keyboard.up('KeyW');
    await page.keyboard.down('ShiftLeft');
    await page.keyboard.down('KeyX');
    await page.waitForFunction(() => __q3.N.lastC.brake && __q3.N.lastC.boost && !__q3.P.boosting);
    await page.keyboard.up('KeyX');
    await page.keyboard.up('ShiftLeft');
    await pad([2]);
    await pad();
    await page.mouse.move(650, 350);
    await device('keyboard');
    await pad([2]);
    await pad();
    await page.mouse.wheel(0, 100);
    await device('keyboard');
    await pad([2]);
    await pad();
    await page.mouse.down();
    await device('keyboard');
    await page.mouse.up();
    checks.push('Keyboard, mouse movement, mouse click and wheel restore keyboard prompts');
    await page.keyboard.press('Escape');
    await page.locator('#opensettings').click();
    await page.locator('[data-set="padSwap"]').check();
    const search = page.getByRole('searchbox', { name: 'Search bindings' });
    const visibleRows = page.locator('#binding-list tbody tr:visible');
    const brakeRow = page.locator('#binding-list [data-action="brake"]');
    const totalRows = await visibleRows.count();
    await search.fill('AIR BRAKE');
    assert.equal(await visibleRows.count(), 1);
    assert.ok(await brakeRow.isVisible());
    await search.fill('X');
    assert.ok(await brakeRow.isVisible());
    await search.fill('Left mouse');
    assert.ok(await page.locator('#binding-list [data-action="fire1"]').isVisible());
    await search.fill('View + D-pad down');
    assert.ok(await page.locator('#binding-list [data-action="gear"]').isVisible());
    await search.fill('Air brake');
    await brakeRow.locator('[data-bk="brake"]').click();
    await page.locator('[data-bk="brake"].wait').waitFor();
    await page.keyboard.press('KeyJ');
    assert.equal(await search.inputValue(), 'Air brake');
    await search.fill('J');
    assert.ok(await brakeRow.isVisible());
    assert.equal(await brakeRow.locator('[data-bk="brake"]').textContent(), 'J');
    await search.fill('');
    await search.pressSequentially('ybx-no-result');
    assert.equal(await visibleRows.count(), 0);
    assert.ok(await page.locator('#binding-empty').isVisible());
    assert.deepEqual(await page.evaluate(() => [__q3.G.engineOff, !!__q3.G.freecam, __q3.G.released]), [
      false,
      false,
      true,
    ]);
    await search.fill('');
    assert.equal(await visibleRows.count(), totalRows);
    assert.ok(await page.locator('#binding-empty').isHidden());
    await search.fill('Air brake');
    await search.press('Tab');
    assert.ok(await brakeRow.locator('[data-bk="brake"]').evaluate(e => document.activeElement === e));
    await page.keyboard.press('Enter');
    await page.locator('[data-bk="brake"].wait').waitFor();
    await page.keyboard.press('KeyJ');
    await search.focus();
    await page.keyboard.press('Escape');
    await page.locator('#setov').waitFor({ state: 'hidden' });
    await page.locator('#opensettings').click();
    assert.equal(await search.inputValue(), '');
    checks.push(
      'Search matches actions, rebound keyboard, mouse and controller inputs; native Tab and Enter rebind, Escape returns to the deck, and clearing restores all rows',
    );
    assert.equal(await page.locator('[data-bp="thrUp"]').textContent(), 'Right stick ↑');
    await page.locator('[data-bp="boost"]').click();
    await pad([3]);
    await pad();
    assert.equal(await page.locator('[data-bp="boost"]').textContent(), 'Y');
    await page.locator('[data-bp="gear"]').click();
    await pad([2]);
    await pad();
    assert.equal(await page.locator('[data-bp="gear"]').textContent(), 'X');
    await page.locator('#setclose').click();
    await page.keyboard.press('Escape');
    await pad([], [0, 0, 0.6, -0.6]);
    await device('controller');
    assert.equal(await key('thrUp').textContent(), 'RS ↑');
    assert.equal(await key('steer').textContent(), 'LS');
    await held('thrUp');
    await held('strafeR');
    assert.equal(await key('boost').textContent(), 'Y');
    assert.equal(await key('gear').textContent(), 'X');
    assert.equal(await key('brake').textContent(), 'Unbound');
    await pad([3]);
    await held('boost');
    await pad();
    await page.screenshot({ path: path.join(out, 'controller-swapped-1280.png') });
    checks.push('Settings rebinding and swapped sticks update prompts and highlights without reloading');
    // Make sure the extra movement rows fit the supported compact safe-sector HUD.
    await page.setViewportSize({ width: 390, height: 844 });
    await page.waitForTimeout(250);
    await pad([10]);
    await pad();
    const overflow = await page.locator('#controls').evaluate(e => ({
      width: e.clientWidth,
      scroll: e.scrollWidth,
      top: e.getBoundingClientRect().top,
      left: e.getBoundingClientRect().left,
      right: e.getBoundingClientRect().right,
      rows: [...e.children].filter(r => r.scrollWidth > r.clientWidth).map(r => r.textContent),
    }));
    assert.ok(overflow.top >= 0 && overflow.left >= 0 && overflow.right <= 390);
    assert.ok(overflow.scroll <= overflow.width, JSON.stringify(overflow));
    assert.deepEqual(overflow.rows, []);
    await page.screenshot({ path: path.join(out, 'controller-390.png') });
    checks.push('Controller overlay fits 1280px and 390px viewports');
    await page.evaluate(() => (testPad.connected = false));
    await device('keyboard');
    assert.equal(await key('thrUp').textContent(), 'W');
    assert.equal(await key('thrUp').evaluate(e => e.classList.contains('on')), false);
    checks.push('Disconnect clears controller prompts and held inputs');
    await page.setViewportSize({ width: 1280, height: 720 });
    await page.evaluate(() => (testPad.connected = true));
    await page.keyboard.press('Escape');
    await page.locator('#opensettings').click();
    await page.locator('#resetbinds').click();
    assert.equal(await page.locator('[data-bp="boost"]').textContent(), 'Left stick press');
    assert.equal(await page.locator('[data-bp="brake"]').textContent(), 'X');
    assert.equal(await page.locator('[data-bp="gear"]').textContent(), 'View + D-pad down');
    await page.locator('[data-bp="engine"]').click();
    await pad([8]);
    await pad([8, 14]);
    await pad();
    assert.equal(await page.locator('[data-bp="engine"]').textContent(), 'View + D-pad left');
    await page.locator('#setclose').click();
    await page.keyboard.press('Escape');
    const customStart = sent.length;
    await pad([8, 14]);
    await held('engine');
    assert.ok(await page.evaluate(() => __q3.G.engineOff));
    await pad([14]);
    await pad();
    assert.ok(
      sent
        .slice(customStart)
        .filter(m => m.t === 'in')
        .flatMap(m => m.c)
        .every(c => !(c[8] & 16)),
      'custom chord must not fire ship skill',
    );
    // Keep a legacy custom boost binding to X: the new default brake must not
    // silently share that button. Explicit null assignments also survive reload.
    await page.evaluate(() => {
      const me = JSON.parse(localStorage.getItem('qub3_me'));
      me.set.binds.boost = { p: 2 };
      me.set.binds.gear = { p: null };
      localStorage.setItem('qub3_me', JSON.stringify(me));
    });
    await page.reload();
    await page.waitForFunction(() => window.__q3?.P?.alive);
    await pad([2]);
    await device('controller');
    assert.equal(await key('boost').textContent(), 'X');
    assert.equal(await key('brake').textContent(), 'Unbound');
    assert.equal(await key('gear').textContent(), 'Unbound');
    assert.equal(await key('engine').textContent(), 'View+D←');
    checks.push(
      'Reset restores new defaults; custom combinations work and persist; legacy custom bindings and explicit unbinds survive without duplicate defaults',
    );
    assert.deepEqual(errors, []);
    assert.doesNotMatch(log, /handler error|match step error/);
    console.log(JSON.stringify({ passed: true, checks }, null, 2));
  } catch (e) {
    console.error(e);
    process.exitCode = 1;
  } finally {
    if (browser) await browser.close();
    if (server.exitCode === null) {
      const ended = new Promise(r => server.once('exit', r));
      server.kill();
      await ended;
    }
    fs.writeFileSync(
      path.join(out, 'results.json'),
      JSON.stringify({ passed: !process.exitCode, checks, errors }, null, 2),
    );
    fs.writeFileSync(path.join(out, 'server.log'), log);
  }
})();
