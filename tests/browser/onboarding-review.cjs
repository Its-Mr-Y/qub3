// DOM-driven checkpoints with synthetic inventories, not a timed human playthrough.
const fs = require('fs'),
  path = require('path'),
  assert = require('node:assert/strict'),
  { spawn } = require('child_process');
const { launchBrowser, browserExecutable, fixtureGraphics } = require('./test-support/browser.cjs');
const software = process.env.QUB3_SOFTWARE_WEBGL === '1';
const out = path.resolve(__dirname, '../test-results/onboarding');
fs.mkdirSync(out, { recursive: true });
const S = require('./shared')(require('three')),
  db = path.join(out, 'players.json'),
  base = 'http://127.0.0.1:8188',
  audit = process.argv.includes('--audit');
const tok = n => String(n).repeat(48),
  pilot = (name, extra = {}) => ({
    callsign: name,
    named: true,
    picked: true,
    tutDone: false,
    tutOffer: false,
    owned: { hull: ['fighter'], wep: ['laser'], shd: ['adaptive'] },
    lo: { hull: 'fighter', wep: 'laser', shd: 'adaptive' },
    fitMoved: 1,
    ...extra,
  });
fs.writeFileSync(
  db,
  JSON.stringify({
    players: {
      [tok(1)]: pilot('PartialRefine', { vault: { ferrite: 5, plate: 1 } }),
      [tok(2)]: pilot('FirstFisher', {
        fit: { tool: 'rig1' },
        loc: { s: 'haven', p: require('./fish-test-spots.cjs')('haven') },
      }),
    },
  }),
);
const server = spawn(process.execPath, ['server.js'], {
  cwd: __dirname,
  windowsHide: true,
  env: {
    ...process.env,
    HOST: '127.0.0.1',
    PORT: '8188',
    ADMIN_PORT: '8189',
    QUB3_DATA: db,
    QUB3_LEDGER: path.join(out, 'ledger.jsonl'),
    QUB3_ACCOUNTS: 'off',
    STUB_OPEN: '1',
    QUB3_TEST: '1',
    QUB3_SMTP_USER: '',
    QUB3_SMTP_PASS: '',
    PIRATES: '0',
    RIM_HUNTERS: '0',
  },
});
let log = '',
  browser;
server.stdout.on('data', d => (log += d));
server.stderr.on('data', d => (log += d));
const errors = [],
  findings = [],
  sleep = ms => new Promise(r => setTimeout(r, ms));
async function pageFor(token) {
  const context = await browser.newContext({
    viewport: { width: 1440, height: 900 },
    deviceScaleFactor: software ? 0.5 : 1,
  });
  await context.addInitScript(
    ({ token, graphics }) => {
      // Exercise unlocked controls only; never capture the host pointer.
      Element.prototype.requestPointerLock = () => Promise.reject(new Error('Pointer lock disabled in fixture'));
      if (token) localStorage.setItem('qub3_tok', JSON.stringify(token));
      localStorage.setItem('qub3_me', JSON.stringify({ set: graphics }));
    },
    {
      token,
      graphics: fixtureGraphics({ preset: 'low', quality: 'low', music: 0, aa: false, fpsCap: 60, visuals: !software }),
    },
  );
  const page = await context.newPage();
  page.on('pageerror', e => errors.push(e.message));
  await page.goto(base + '/play');
  return { page, context };
}
async function waitForFlight(page, sector) {
  // Each pilot starts a fresh renderer and preloads the sectors before connecting.
  await page.locator('#hud.on').waitFor({ timeout: software ? 60000 : 30000 });
  assert.equal(await page.evaluate(() => __q3.G.sector), sector);
  console.log('Entered', sector, 'with the flight HUD visible');
}
function check(ok, message) {
  findings.push({ passed: !!ok, message });
  if (!ok && !audit) throw Error(message);
}
(async () => {
  for (let i = 0; i < 100 && !log.includes('QUB3 server on'); i++) await sleep(100);
  assert.match(log, /QUB3 server on/);
  browser = await launchBrowser({
    headless: true,
    executablePath: browserExecutable,
    args: ['--enable-webgl', '--ignore-gpu-blocklist'],
  });
  let { page, context } = await pageFor(null);
  await page.locator('#pname.on').waitFor();
  await page.locator('#pnin').fill('FreshMorningPilot');
  await page.locator('#pnform button').click();
  await waitForFlight(page, 'hub');
  await page.locator('#journeyhud.on').waitFor();
  assert.match(await page.locator('#journeyhud').innerText(), /10 Ferrite/);
  await page.screenshot({ path: path.join(out, 'fresh-hub.png') });
  await page.keyboard.press('Escape');
  await page.locator('#menu.on').waitFor();
  await require('./dock-pilot.cjs').parkBrowser(page);
  await page.locator('[data-go="station"]').click();
  await page.locator('[data-stab="craft"]').click();
  assert.equal(await page.locator('[data-craft="rig1"]').isDisabled(), true);
  findings.push({
    passed: true,
    message:
      'Fresh name selection, automatic Hub entry, visible ore objective, Esc menu, station tabs and unavailable craft action',
  });
  await context.close();
  ({ page, context } = await pageFor(tok(1)));
  await waitForFlight(page, 'hub');
  await page.keyboard.press('Escape');
  await require('./dock-pilot.cjs').parkBrowser(page);
  await page.locator('#journeyaction').waitFor();
  const refineText = await page.locator('#journeytext').innerText();
  findings.push({ checkpoint: 'partial-refine', text: refineText });
  await page.screenshot({ path: path.join(out, 'partial-refine.png') });
  check(
    /5 Ferrite/.test(refineText) && /1 plate/.test(refineText),
    'Partial refinement tells the pilot to refine only the remaining five ore into one plate',
  );
  await page.locator('#journeyaction').click();
  await page.locator('[data-refine="plate"][data-n="1"]').first().click();
  await page.waitForFunction(() => __q3.me.vault.plate === 2);
  await page.locator('[data-stab="craft"]').click();
  await page.locator('[data-craft="rig1"]').click();
  await page.waitForFunction(() => __q3.me.vault.rig1 === 1);
  await page.locator('[data-stab="equip"]').click();
  await page.locator('[data-fit="tool"]').selectOption('rig1');
  await page.waitForFunction(() => __q3.me.fit.tool === 'rig1');
  findings.push({
    passed: true,
    message: 'Refine, craft and equip work through actual station buttons with real server inventory updates',
  });
  await context.close();
  ({ page, context } = await pageFor(tok(2)));
  await waitForFlight(page, 'haven');
  await page.locator('#journeyhud.on').waitFor();
  const fishText = await page.locator('#journeyhud').innerText();
  findings.push({ checkpoint: 'first-fish', text: fishText });
  await page.screenshot({ path: path.join(out, 'first-fish.png') });
  check(
    /gas cloud/i.test(fishText) && /tow|moving/i.test(fishText) && !/brake near a rock/i.test(fishText),
    'First-fish objective explains moving the hook through gas clouds instead of waiting beside a rock',
  );
  await page.setViewportSize({ width: 390, height: 844 });
  await page.screenshot({ path: path.join(out, 'first-fish-mobile.png') });
  const bounds = await page.locator('#journeyhud').boundingBox();
  check(bounds && bounds.x >= 0 && bounds.x + bounds.width <= 390, 'First-fish objective fits the narrow viewport');
  for (const width of [390, 320]) {
    await page.setViewportSize({ width, height: 844 });
    const panels = await page.evaluate(() =>
      ['#controls', '.status', '.abil', '#modetag'].map(selector => {
        const r = document.querySelector('#hud ' + selector).getBoundingClientRect();
        return { selector, x: r.x, y: r.y, right: r.right, bottom: r.bottom };
      }),
    );
    for (const panel of panels)
      check(panel.x >= 0 && panel.right <= width, 'HUD panel stays inside ' + width + 'px: ' + panel.selector);
    for (let i = 0; i < panels.length; i++)
      for (let j = i + 1; j < panels.length; j++) {
        const a = panels[i],
          b = panels[j];
        check(
          !(a.x < b.right && a.right > b.x && a.y < b.bottom && a.bottom > b.y),
          'HUD panels do not overlap at ' + width + 'px: ' + a.selector + ' / ' + b.selector,
        );
      }
    await page.screenshot({ path: path.join(out, 'hud-' + width + '.png') });
  }
  await context.close();
  assert.deepEqual(errors, []);
  assert.doesNotMatch(log, /handler error|match step error/);
  console.log(JSON.stringify(findings, null, 2));
})()
  .catch(e => {
    console.error(e);
    process.exitCode = 1;
  })
  .finally(async () => {
    if (browser) await browser.close();
    const ended = new Promise(r => server.once('exit', r));
    server.kill();
    await ended;
    fs.writeFileSync(path.join(out, 'server.log'), log);
    fs.writeFileSync(path.join(out, 'findings.json'), JSON.stringify({ audit, findings, errors }, null, 2));
  });
