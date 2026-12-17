// Run directly: QUB3_SOFTWARE_WEBGL=1 node tests/browser/hub-market.cjs
// Offline UI contract check, not a settlement test. Use the actual source fragments
// and gamepad polling, replacing only the flight loop/connection with a dock fixture.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const root = fs.existsSync(path.join(__dirname, 'shared.js')) ? __dirname : path.resolve(__dirname, '../..');
const { launchBrowser } = require(path.join(root, 'test-support/browser.cjs'));
const read = f => fs.readFileSync(path.join(root, f), 'utf8');
const S = require(path.join(root, 'shared.js'))(require('three'));
const three = path.dirname(require.resolve('three'));
const fragments = [
  'partA',
  'world',
  'liveries',
  'guidance',
  'cockpit',
  'partB',
  'mounts',
  'market',
  'freecam',
  'fishart',
  'visuals',
  'visualfx',
  'partC',
];
const source = fragments
  .map(name => read(`public/_${name}.js`))
  .join('')
  .split('\nvisualInit();\n')[0];
const fixture = `import * as THREE from '/three.module.js'; window.THREE=THREE;
await import('/shared.js'); const BUILD='fixture';
${['fishvox.js', 'guidance.js', 'public/_garden.js'].map(read).join('')}
{${source}
window.sent=[];
Object.assign(N,{ok:true,pid:7,ws:{readyState:1,send:data=>sent.push(JSON.parse(data))}});
Object.assign(G,{state:'match',sector:'hub',released:true,gearDown:true,confirmedDock:1});
P={alive:true,lo:me.lo};
window.fixture={onMsg,me,G,N,show,renderStation,setConfirmedDock,refreshDockServices,pollPad};
}`;
const origin = 'http://127.0.0.1';
async function run(page) {
  const errors = [];
  page.on('pageerror', e => {
    errors.push(e.message);
    console.error(e);
  });
  await page.route('**/*', route => {
    const url = new URL(route.request().url());
    if (url.origin !== origin) return route.abort();
    const file = url.pathname.slice(1);
    if (!file)
      return route.fulfill({
        contentType: 'text/html',
        body:
          read('public/_head.html').replace(/<link[^>]*>/g, '') +
          '<script type="module" src="/fixture.js"></script></body></html>',
      });
    if (['three.module.js', 'three.core.js'].includes(file)) return route.fulfill({ path: path.join(three, file) });
    if (['fixture.js', 'shared.js'].includes(file))
      return route.fulfill({ contentType: 'text/javascript', body: file === 'fixture.js' ? fixture : read(file) });
    return route.abort();
  });
  await page.addInitScript(() => {
    Element.prototype.requestPointerLock = () => {};
    const gp = {
      id: 'Fixture controller',
      connected: true,
      axes: [0, 0, 0, 0],
      buttons: Array.from({ length: 17 }, () => ({ pressed: false, value: 0 })),
    };
    Object.defineProperty(navigator, 'getGamepads', { value: () => [gp] });
    window.pad = button => {
      gp.buttons[button].pressed = true;
      fixture.pollPad(0.25);
      gp.buttons[button].pressed = false;
      fixture.pollPad(0.25);
    };
  });
  page.setDefaultTimeout(5000);
  await page.goto(origin);
  await page.waitForFunction(() => window.fixture);
  const el = selector => page.locator(selector),
    click = selector => el(selector).click();
  const text = selector => el(selector).innerText();
  const sent = t => page.evaluate(t => window.sent.filter(x => x.t === t), t);
  const recv = data => page.evaluate(m => fixture.onMsg(m), data);
  const input = el('#dock-n');
  const fish = ['haven_crumbpod', 'drift_rivetgill'];
  let vault = { ferrite: 3, scrap: 8, haven_crumbpod: 3, drift_rivetgill: 2 },
    credits = 600,
    seq = 6;
  const profile = () => recv({ t: 'cg', vault, credits, tradeSeq: seq, cargo: {}, fit: {}, skills: {}, cap: 100 });
  const quote = (id, extra = {}, last) => {
    const row = (item, kind, ask, bid) => ({
      item,
      name: S.NAMES2[item],
      kind,
      stock: vault[item] || 0,
      ask,
      bid,
      supply: ask ? 'empty' : 'fixed',
      reason: ask ? 'No eligible sellers. Maximum markup.' : 'Fixed fish payout.',
      use: 'From your station vault.',
      maxBuy: ask ? Math.floor(credits / ask) : 0,
      maxSell: vault[item] || 0,
    });
    const rows = [
      row('ferrite', 'ore', 32, 1),
      row('scrap', 'salvage', 48, 1),
      row('circuitry', 'salvage', 120, 2),
      ...fish.filter(k => vault[k]).map(k => row(k, 'fish', 0, S.fishPrice(k))),
    ];
    return recv({
      t: 'dockMarket',
      op: 'quote',
      ok: true,
      last,
      offer: {
        id,
        seq,
        ttlMs: 30000,
        credits,
        rows,
        fishCount: fish.reduce((n, k) => n + (vault[k] || 0), 0),
        fishTotal: fish.reduce((n, k) => n + (vault[k] || 0) * S.fishPrice(k), 0),
        canSellAll: fish.some(k => vault[k]),
        ...extra,
      },
    });
  };
  const fit = async width => {
    await page.setViewportSize({ width, height: width > 700 ? 820 : 800 });
    const tooWide = await page.evaluate(() =>
      [
        ...document.querySelectorAll(
          '.stationpanel,#stpane-sell,#dock-board,#dock-ticket,#dock-review,.stationtabs,.stationtabs button',
        ),
      ]
        .filter(e => e.scrollWidth > e.clientWidth + 1)
        .map(e => [e.id || e.className, e.clientWidth, e.scrollWidth]),
    );
    assert.deepEqual(tooWide, [], `No horizontal overflow at ${width}: ${JSON.stringify(tooWide)}`);
  };
  await profile();
  await page.evaluate(() => fixture.show('station'));
  assert.match(await text('#stfish'), /40%/);
  await el('#sttab-vault').focus();
  await page.keyboard.press('ArrowRight');
  assert.equal(await text('#sttab-sell'), 'Hub Market');
  assert.deepEqual(await sent('dockQuote'), [{ t: 'dockQuote' }]);
  await quote('q1');
  assert.equal(await el('#stfish img').count(), 2);
  for (const width of [1280, 780, 390, 320]) await fit(width);
  assert.ok(
    await page.evaluate(() => {
      document.querySelector('[data-sell="all"]').click();
      return document.querySelector('#dock-confirm').disabled;
    }),
  );
  await fit(320);
  assert.match(await text('#dock-summary'), /5 fish/);
  assert.match(await text('#dock-summary'), /36 cr/);
  assert.doesNotMatch(await text('#dock-species'), /Ferrite|Scrap/);
  for (const k of fish) assert.ok((await text('#dock-species')).includes(S.FISH[k].n));
  await page.keyboard.press('Escape');
  assert.ok(await el('#dock-board').isVisible());
  await page.evaluate(() => {
    pad(13);
    pad(12);
  });
  assert.ok(await el('[data-sell="all"]:focus').count());
  await page.evaluate(() => pad(0));
  assert.ok(await el('#dock-review').isVisible());
  await page.evaluate(() => pad(1));
  assert.ok(await el('#dock-board').isVisible());
  assert.deepEqual(await sent('dockTrade'), []);
  await click('[data-dock-item="drift_rivetgill"]');
  await click('#dock-max');
  assert.equal(await input.inputValue(), '2');
  await click('#dock-action');
  await click('#dock-cancel');
  await click('#dock-less');
  await page.evaluate(() => {
    const b = document.querySelector('#dock-action');
    b.click();
    b.click();
  });
  assert.deepEqual(await sent('dockTrade'), [
    { t: 'dockTrade', side: 'sell', quote: 'q1', item: fish[1], n: 1, seq: 7 },
  ]);
  credits += S.fishPrice(fish[1]);
  seq++;
  vault[fish[1]]--;
  await profile();
  assert.equal((await sent('dockQuote')).length, 1);
  const receipt = {
    id: 'q1',
    side: 'sell',
    seq,
    item: fish[1],
    name: S.FISH[fish[1]].n,
    n: 1,
    unit: S.fishPrice(fish[1]),
    total: S.fishPrice(fish[1]),
    stock: 1,
    credits,
  };
  await recv({ t: 'dockMarket', op: 'trade', ok: true, receipt });
  assert.equal((await sent('dockQuote')).length, 2);
  await quote('q2', {}, receipt);
  assert.match(await text('#dock-trade-receipt'), /Trade complete/);
  assert.ok(await el('#dock-trade-receipt button:focus').count());
  assert.ok(await el('#dock-receipt').isHidden());
  await click('[data-sell="all"]');
  await click('#dock-confirm');
  assert.deepEqual((await sent('dockTrade')).at(-1), {
    t: 'dockTrade',
    side: 'sell',
    quote: 'q2',
    item: 'all',
    n: 4,
    seq: 8,
  });
  console.log(
    'PASS species portraits, review, Escape and controller Back, one-shot sale, receipt and fish-only bulk request',
  );
  await recv({ t: 'dockMarket', op: 'trade', ok: false, msg: 'Changed quote' });
  assert.match(await text('#dock-status'), /Changed quote/);
  await click('#dock-refresh');
  await quote('q3');
  await click('[data-dock-side="buy"]');
  assert.equal(await el('#dock-rows img').count(), 0);
  assert.match(await text('#dock-reason'), /No eligible sellers/);
  for (const n of ['-1', '0', '2.5', '1e2', '20', '']) {
    await input.fill(n);
    assert.ok(await el('#dock-action').isDisabled(), n);
  }
  await input.fill('4');
  assert.ok((await text('#dock-totals')).includes(`${credits} cr → ${credits - 128} cr`));
  await click('#dock-action');
  assert.match(await text('#dock-summary'), /4 × 32 cr/);
  credits--;
  await profile();
  assert.match(await text('#dock-status'), /balance changed/);
  await click('#dock-refresh');
  await quote('q4', { ttlMs: 250 });
  await page.getByText(/Quote expired/).waitFor();
  assert.ok(await el('#dock-board').isHidden());
  assert.equal((await sent('dockTrade')).length, 2);
  await click('#dock-refresh');
  await quote('q5');
  await click('[data-dock-kind="ore"]');
  await click('#dock-compare');
  assert.equal(await el('#book-item').inputValue(), 'ferrite');
  assert.equal((await sent('postBook')).at(-1).side, 'sell');
  assert.deepEqual(await sent('postOrder'), []);
  assert.ok(await el('#post-editor').isHidden());
  console.log('PASS refusal, bounds, balance, expiry, stale review and filtered player Exchange');
  vault = {};
  credits = 0;
  await profile();
  await click('#sttab-sell');
  await quote('q6');
  assert.match(await text('#dock-totals'), /Need 32 cr/);
  assert.ok(await el('#dock-action').isDisabled());
  await click('[data-dock-side="sell"]');
  assert.match(await text('#dock-rows'), /Nothing here/);
  credits = 120;
  await profile();
  await click('#dock-refresh');
  await quote('q7');
  await click('[data-dock-side="buy"]');
  await click('#dock-action');
  await click('#dock-confirm');
  assert.deepEqual((await sent('dockTrade')).at(-1), {
    t: 'dockTrade',
    quote: 'q7',
    seq: 8,
    n: 1,
    item: 'ferrite',
    side: 'buy',
  });
  await click('#sttab-vault');
  vault.ferrite = 1;
  credits -= 32;
  seq++;
  await profile();
  await click('#sttab-sell');
  await quote(
    'q8',
    {},
    { id: 'q7', side: 'buy', seq, item: 'ferrite', name: 'Ferrite', n: 1, unit: 32, total: 32, stock: 1, credits },
  );
  assert.match(await text('#dock-trade-receipt'), /Bought 1 × Ferrite.*88 cr/);
  await click('#dock-trade-receipt button');
  assert.ok(await el('#stpane-vault').isVisible());
  await click('#sttab-sell');
  const count = (await sent('dockQuote')).length;
  await click('#sttab-vault');
  await click('#sttab-sell');
  await quote('previous-tab');
  assert.equal((await sent('dockQuote')).length, count + 1);
  assert.ok(await el('#dock-board').isHidden());
  await page.evaluate(() => {
    const now = Date.now;
    Date.now = () => now() + 11000;
  });
  await page.getByText(/Dockbot did not reply/).waitFor();
  await click('#dock-refresh');
  assert.equal((await sent('dockQuote')).length, count + 2);
  await quote('q9');
  await click('[data-dock-side="sell"]');
  await click('#dock-compare');
  assert.equal((await sent('postBook')).at(-1).side, 'buy');
  assert.equal((await sent('postBook')).at(-1).item, 'ferrite');
  await click('#sttab-sell');
  await quote('q10');
  await click('#dock-action');
  await page.evaluate(() => {
    fixture.setConfirmedDock(0);
    fixture.refreshDockServices();
  });
  assert.ok(await el('#station').isHidden());
  assert.equal((await sent('dockTrade')).length, 3);
  assert.deepEqual(await sent('sell'), []);
  assert.deepEqual(errors, []);
  console.log(
    'PASS empty vault, unaffordable buy, high-share purchase, last receipt on re-entry, late replies, quote timeout, docking loss and 320–1280px layouts',
  );
}
(async () => {
  const browser = await launchBrowser({ headless: true });
  try {
    await run(await browser.newPage());
  } finally {
    await browser.close();
  }
})().catch(e => {
  console.error(e);
  process.exitCode = 1;
});
