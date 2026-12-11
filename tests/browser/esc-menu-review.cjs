const fs = require('fs'),
  path = require('path'),
  assert = require('node:assert/strict'),
  { spawn } = require('child_process');
const { launchBrowser, browserExecutable } = require('./test-support/browser.cjs');
const out = path.resolve(__dirname, '../test-results/esc-menu');
fs.mkdirSync(out, { recursive: true });
const token = 'e'.repeat(48),
  db = path.join(out, 'players.json');
fs.writeFileSync(
  db,
  JSON.stringify({
    players: {
      [token]: {
        callsign: 'MenuReview',
        named: true,
        picked: true,
        tutDone: true,
        tutOffer: false,
        lo: { hull: 'fighter' },
        owned: { hull: ['fighter'], wep: ['laser'], shd: ['adaptive'] },
        fitMoved: 1,
        vault: { plate: 2 },
        loc: { s: 'hub', p: [0, 600, 2100] },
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
    PORT: '8230',
    ADMIN_PORT: '8231',
    QUB3_DATA: db,
    QUB3_LEDGER: path.join(out, 'ledger.jsonl'),
    QUB3_TEST: '1',
    QUB3_ACCOUNTS: 'off',
    STUB_OPEN: '1',
    PIRATES: '0',
    RIM_HUNTERS: '0',
  },
});
let log = '',
  browser;
const errors = [],
  checks = [],
  sleep = ms => new Promise(r => setTimeout(r, ms));
server.stdout.on('data', d => (log += d));
server.stderr.on('data', d => (log += d));
const check = (v, label) => {
  assert.ok(v, label);
  checks.push(label);
};
(async () => {
  try {
    for (let i = 0; i < 100 && !log.includes('QUB3 server on'); i++) await sleep(100);
    assert.match(log, /QUB3 server on/);
    browser = await launchBrowser({
      headless: true,
      executablePath: browserExecutable,
      args: ['--enable-webgl', '--ignore-gpu-blocklist'],
    });
    const ctx = await browser.newContext({ viewport: { width: 1440, height: 900 } });
    await ctx.addInitScript(token => {
      localStorage.setItem('qub3_tok', JSON.stringify(token));
      localStorage.setItem(
        'qub3_me',
        JSON.stringify({ set: { quality: 'high', scale: 1, music: 0, master: 0, fpsCap: 60 } }),
      );
    }, token);
    const page = await ctx.newPage();
    page.on('pageerror', e => errors.push(e.message));
    await page.goto('http://127.0.0.1:8230/play');
    await page.waitForFunction(() => window.__q3?.P?.alive);
    await page.waitForTimeout(1500);
    await page.keyboard.press('Escape');
    await page.locator('#menu.on').waitFor();
    check(await page.evaluate(() => __q3.G.released), 'Esc releases flight controls');
    await page.screenshot({ path: path.join(out, 'esc-desktop.png') });
    for (const width of [390, 320, 1440]) {
      await page.setViewportSize({ width, height: width === 1440 ? 900 : 844 });
      await page.locator('#menu .menu').evaluate(e => (e.scrollTop = 0));
      check(
        await page.locator('#menu .menu').evaluate(e => e.scrollWidth <= e.clientWidth + 1),
        'Menu fits ' + width + 'px',
      );
      await page.screenshot({ path: path.join(out, 'esc-' + width + '.png') });
    }
    await page.locator('#menu [data-go="skills"]').click();
    check((await page.locator('#sklist [data-skill]').count()) === 7, 'Esc menu opens all seven skills');
    await page.screenshot({ path: path.join(out, 'skills.png') });
    await page.keyboard.press('Escape');
    await require('./dock-pilot.cjs').parkBrowser(page);
    await page.locator('#menu [data-go="station"]').click();
    await page.locator('#stpane-craft').waitFor();
    await page.waitForFunction(() =>
      [...document.querySelectorAll('#stcraft img')].every(i => i.complete && i.naturalWidth > 0),
    );
    check(true, 'Esc menu opens workshop');
    const craftable = page.getByRole('checkbox', { name: 'Craftable now' });
    await craftable.focus();
    await page.keyboard.press('Space');
    check(await craftable.isChecked(), 'Space toggles the Workshop crafting filter');
    await page.keyboard.press('Space');
    check(!(await craftable.isChecked()), 'Space clears the Workshop crafting filter');
    await page.keyboard.press('Tab');
    check(!(await craftable.evaluate(e => e === document.activeElement)), 'Tab moves between Workshop controls');
    await page.locator('[data-stab="refine"]').focus();
    await page.keyboard.press('Enter');
    await page.locator('#stpane-refine').waitFor();
    check(true, 'Enter activates the focused Workshop tab');
    await page.keyboard.press('Escape');
    await page.locator('#menu [data-go="hangar"]').click();
    await page.locator('#hangar.on').waitFor();
    check(true, 'Esc menu opens ship customization');
    await page.keyboard.press('Escape');
    await page.locator('#opensettings').click();
    await page.locator('#setov.on').waitFor();
    await page.screenshot({ path: path.join(out, 'settings.png') });
    await page.keyboard.press('Escape');
    await page.locator('#menu.on').waitFor();
    check(true, 'Settings closes back to Esc menu');
    await page.locator('#haven').click();
    await page.waitForFunction(() => !__q3.G.released);
    await page.keyboard.press('KeyY');
    await page.waitForFunction(() => __q3.P.engineOff && __q3.P.park);
    await page.keyboard.press('KeyY');
    await page.waitForFunction(() => !__q3.P.engineOff && __q3.P.park);
    check(true, 'Keyboard engine toggle works while docked');
    await page.keyboard.press('Escape');
    await page.locator('#arenamenu summary').click();
    await page.locator('#practice').click();
    await page.waitForFunction(() => __q3.G.state === 'match' && !__q3.G.sector && __q3.G.cd <= 3);
    await page.keyboard.press('Escape');
    await page.locator('#pause.on').waitFor();
    await page.screenshot({ path: path.join(out, 'match-esc.png') });
    check(await page.locator('#forfeit').isVisible(), 'Match menu provides Leave practice');
    if (!process.env.ESC_BASELINE)
      check(
        (await page.locator('#leavenote').innerText()).includes('does not affect your rating'),
        'Practice menu has correct leaving explanation',
      );
    await page.locator('#opensettings2').click();
    await page.locator('#setov.on').waitFor();
    await page.keyboard.press('Escape');
    await page.locator('#pause.on').waitFor();
    await page.locator('#resume').click();
    await page.waitForFunction(() => !__q3.G.released);
    check(true, 'Match settings and resume work');
    if (!process.env.ESC_BASELINE) {
      check((await page.locator('#enginebutton,#enginemenu').count()) === 0, 'No engine action buttons in menu or HUD');
      check((await page.locator('#menu [data-go="board"]').count()) === 1, 'One leaderboard entry in menu');
      check(
        (await page.locator('#menu #tutorial').count()) === 1 && (await page.locator('#tutoffergo').count()) === 0,
        'One flight lesson action',
      );
    }
    assert.deepEqual(errors, []);
    assert.doesNotMatch(log, /handler error|match step error/);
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
    console.log(JSON.stringify({ checks, errors }));
  }
})();
