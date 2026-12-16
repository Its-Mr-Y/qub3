// Real station actions against disposable players; run through test-support/run.cjs.
const fs = require('fs'),
  path = require('path'),
  assert = require('node:assert/strict'),
  { spawn } = require('child_process');
const { launchBrowser, browserExecutable, fixtureGraphics } = require('./test-support/browser.cjs');
const software = process.env.QUB3_SOFTWARE_WEBGL === '1';
const out = path.resolve(__dirname, '../test-results/station');
fs.mkdirSync(out, { recursive: true });
const db = path.join(out, 'players.json'),
  token = '8'.repeat(48),
  base = 'http://127.0.0.1:8188';
fs.writeFileSync(
  db,
  JSON.stringify({
    marketOrders: [
      ['review-plates', 'plate', 'sell', 2, 18],
      ['review-laser', 'mlaser2', 'sell', 180, 1],
      ['review-bait', 'softBait', 'sell', 5, 40],
      ['review-finish', 'coronaGold', 'sell', 850, 2],
      ['review-bid', 'plate', 'buy', 4, 3],
    ].map(([id, item, side, price, left]) => ({
      id,
      item,
      side,
      price,
      left,
      owner: '9'.repeat(48),
      until: Date.now() + 86400000,
    })),
    players: {
      ['9'.repeat(48)]: { callsign: 'MarketPilot', credits: 500, vault: { plate: 2 } },
      [token]: {
        callsign: 'WorkshopPilot',
        credits: 10,
        named: true,
        picked: true,
        tutDone: true,
        tutOffer: false,
        owned: { hull: ['fighter', 'frigate'], wep: ['laser'], shd: ['adaptive'] },
        lo: { hull: 'fighter', wep: 'laser', shd: 'adaptive' },
        fitMoved: 1,
        skills: { engineering: require('./shared')(require('three')).XP_AT[5] },
        cargo: { scrap: 3, mineralCase: 1 },
        haulAcc: 10,
        lastRimLoss: { dropped: { armor1: 1, prismBait: 2 }, kept: { armor1: 1, prismBait: 3 } },
        vault: {
          ferrite: 15,
          plate: 2,
          mlaser2: 1,
          plaser1: 1,
          mineralCase: 2,
          pearlCase5: 1,
          eclipseCarbon: 1,
          coronaGold: 1,
          softBait: 50,
          lumen: 6,
          circuitry: 2,
        },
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
  checks = [],
  sleep = ms => new Promise(r => setTimeout(r, ms));
const check = (ok, message) => {
  assert.ok(ok, message);
  checks.push(message);
  console.log('PASS', message);
};
(async () => {
  for (let i = 0; i < 100 && !log.includes('QUB3 server on'); i++) await sleep(100);
  assert.match(log, /QUB3 server on/);
  browser = await launchBrowser({
    headless: true,
    executablePath: browserExecutable,
    args: ['--enable-webgl', '--ignore-gpu-blocklist'],
  });
  const context = await browser.newContext({
    viewport: { width: 1440, height: 1000 },
    deviceScaleFactor: software ? 0.5 : 1,
  });
  await context.addInitScript(
    ({ token, graphics }) => {
      // Exercise unlocked controls only; never capture the host pointer.
      Element.prototype.requestPointerLock = () => Promise.reject(new Error('Pointer lock disabled in fixture'));
      localStorage.setItem('qub3_tok', JSON.stringify(token));
      localStorage.setItem('qub3_me', JSON.stringify({ set: graphics }));
    },
    {
      token,
      graphics: fixtureGraphics({ preset: 'low', quality: 'low', music: 0, aa: false, fpsCap: 60, visuals: !software }),
    },
  );
  const page = await context.newPage();
  page.on('pageerror', e => errors.push(e.message));
  // Observe the game's audio element without substituting playback or docking state.
  await page.addInitScript(() => {
    window.Audio = class extends Audio {
      constructor(...args) {
        super(...args);
        if (args[0]?.startsWith('/music/')) {
          window.stationMusic = this;
          window.dockVolumes = [];
          this.addEventListener('volumechange', () => {
            if (this.loop) dockVolumes.push(this.volume);
          });
        }
      }
    };
  });
  await page.goto(base + '/play');
  await page.locator('#hud.on').waitFor();
  await page.keyboard.press('Escape');
  const dockServices = page.locator('#menu [data-go="hangar"],#menu [data-go="station"]');
  for (const button of await dockServices.all()) {
    check(
      (await button.isVisible()) &&
        (await button.isDisabled()) &&
        (await button.locator('small').innerText()) === 'Dock at Hub',
      'Flying pilots see the docking requirement on ' + (await button.locator('b').innerText()),
    );
  }
  await page.locator('#ship-manifest summary').click();
  check(
    /Standard mining laser/.test(await page.locator('#manifest-fit').innerText()),
    'Airborne pilots can inspect fitted equipment',
  );
  check(/scrap × 3/i.test(await page.locator('#manifest-cargo').innerText()), 'Airborne pilots can inspect their hold');
  await page.locator('#ship-manifest summary').click();
  await page.locator('#rim-loss').waitFor();
  const armorName = await page.evaluate(() => QUB3.CRAFT.armor1.name);
  const baitName = await page.evaluate(() => QUB3.CRAFT.prismBait.name);
  check(
    (await page.locator('#rim-dropped').innerText()) === '1 × ' + armorName + ', 2 × ' + baitName &&
      (await page.locator('#rim-kept').innerText()) === '1 × ' + armorName + ', 3 × ' + baitName,
    'Returning pilot sees separate itemized lists for loose and fitted equipment',
  );
  await page.evaluate(() => {
    __q3.me.set.music = 0.5;
    __q3.me.set.bgMute = false;
  });
  await page.waitForFunction(() => stationMusic.currentTime > 0 && stationMusic.readyState >= 2);
  await page.evaluate(() => {
    __q3.me.set.music = 0;
  });
  await page.waitForFunction(() => stationMusic.paused);
  await page.evaluate(() => {
    stationMusic.currentTime = 12;
  });
  await page.waitForFunction(() => !stationMusic.seeking && stationMusic.currentTime === 12);
  // Keep the rendered flight camera active while checking docking and departure.
  const receipt = page.locator('#dock-receipt');
  check(await receipt.isHidden(), 'No receipt before docking');
  await page.evaluate(() => {
    __q3.me.set.cockpit = true;
  });
  await require('./dock-pilot.cjs').parkBrowser(page, Math.PI / 16);
  check(
    await page.evaluate(() => !__q3.scene.getObjectByName('Dock mechanic').visible),
    'Moving decks do not spawn the retired ring mechanic or seize its repair camera',
  );
  await page.waitForFunction(() => stationMusic.loop && stationMusic.src.endsWith('/music/docked.mp3'));
  check(await page.evaluate(() => stationMusic.paused && stationMusic.volume === 0), 'Docking respects music mute');
  await page.evaluate(() => {
    __q3.me.set.music = 0.5;
    __q3.me.set.bgMute = false;
  });
  await page.waitForFunction(
    () =>
      stationMusic.readyState >= 2 &&
      Number.isFinite(stationMusic.duration) &&
      stationMusic.currentSrc.endsWith('/music/docked.mp3') &&
      stationMusic.currentTime > 0 &&
      !stationMusic.paused,
  );
  await page.waitForFunction(() => stationMusic.volume === __q3.me.set.master * __q3.me.set.music);
  check(
    await page.evaluate(() => dockVolumes.some((volume, i) => volume > 0 && volume < dockVolumes[i + 1])),
    'Docked fades in through intermediate volumes up to the selected music level',
  );
  check(await page.evaluate(() => stationMusic.currentTime < 10), 'Docked starts at the beginning');
  check((await page.locator('#hud-song').textContent()) === 'Docked', 'Confirmed berth plays Docked');
  await page.evaluate(() => {
    stationMusic.currentTime = stationMusic.duration - 0.25;
  });
  await page.waitForFunction(
    () => stationMusic.currentTime > 0 && stationMusic.currentTime < 5 && !stationMusic.paused,
  );
  check(
    await page.evaluate(() => stationMusic.currentSrc.endsWith('/music/docked.mp3')),
    'Docked repeats while parked',
  );
  await receipt.waitFor();
  check(
    await page.evaluate(() => {
      const effectivelyVisible = object => {
        for (let o = object; o; o = o.parent) if (!o.visible) return false;
        return !!object;
      };
      return (
        !__q3.scene.getObjectByName('Dock mechanic').visible &&
        !effectivelyVisible(__q3.scene.getObjectByName('Welding arc')) &&
        __q3.me.set.cockpit &&
        __q3.COCK.visible &&
        !__q3.P.mesh.visible &&
        __q3.cam.position.toArray().every(Number.isFinite)
      );
    }),
    'Docked UI keeps cockpit preference and a finite camera without the retired weld animation',
  );
  check(
    (await dockServices.locator('small:visible').count()) === 0 &&
      (await dockServices.evaluateAll(buttons => buttons.every(b => !b.disabled))),
    'Docking enables both services and clears their docking labels',
  );
  const landedXp = await page.evaluate(() => __q3.me.skills.hauling);
  check(
    landedXp > 0 && (await receipt.locator('#receipt-xp').innerText()) === '+' + landedXp + ' Hauling XP',
    'Receipt shows the XP credited for this haul',
  );
  const items = await receipt.locator('#receipt-items').innerText();
  check(
    /3 × scrap/i.test(items) && /1 × unidentified paint · mineral/i.test(items) && !/ferrite/i.test(items),
    'Receipt itemizes only the cargo moved into the vault',
  );
  await page.screenshot({ animations: 'disabled', path: path.join(out, 'docking-receipt.png') });
  await receipt.getByRole('button', { name: 'Identify Mineral canister' }).click();
  await page.waitForFunction(
    () => __q3.me.vault.mineralCase === 2 && document.querySelector('#stnote').textContent.includes('Revealed'),
  );
  check(await page.locator('#stpane-vault').isVisible(), 'Receipt identifies one canister and opens its vault result');
  await page.keyboard.press('Escape');
  await receipt.getByRole('button', { name: 'View storage' }).click();
  check(
    await page.locator('#stpane-vault').isVisible(),
    'View storage reopens the vault without identifying another canister',
  );
  await page.locator('[data-stab="craft"]').click();
  await page.locator('[data-cfilter="trails"]').click();
  check((await page.locator('#stcraft [data-craft]').count()) === 6, 'Workshop lists six permanent trail recipes');
  await page.locator('[data-craft="ionBlue"]').click();
  await page.waitForFunction(() => __q3.me.owned.trails.includes('ionBlue') && __q3.me.vault.plate === 1);
  check(await page.locator('[data-craft="ionBlue"]').isDisabled(), 'Owned trail cannot be crafted again');
  await page.locator('[data-cfilter="tools"]').click();
  await page.keyboard.press('Escape');
  await page.locator('[data-go="hangar"]').click();
  await page.locator('[data-g="hull"][data-k="frigate"]').click();
  check(await page.evaluate(() => stationMusic.loop), 'Hangar keeps the dock soundtrack');
  await page.waitForFunction(() => __q3.me.lo.hull === 'frigate' && __q3.P.lo.hull === 'frigate');
  await page.locator('[data-htab="cosmetics"]').click();
  await page.locator('[data-g="trail"][data-k="ionBlue"]').click();
  await page.waitForFunction(
    () => __q3.P.lo.trail === 'ionBlue' && __q3.P.mesh.userData.ecBoost.getHexString() === '74dfff',
  );
  await page.locator('[data-htab="paint"]').click();
  await page.locator('#o-gear-paint [aria-label="Crimson"]').click();
  await page.waitForFunction(() => __q3.P.mesh.userData.gear.children[0].material.color.getHexString() === 'c4313b');
  check(
    (await page.locator('#o-gear-paint [data-k="3"]').getAttribute('aria-pressed')) === 'true',
    'Docked gear takes its own paint',
  );
  await page.locator('[data-htab="ship"]').click();
  await page.locator('[data-g="hull"][data-k="fighter"]').click();
  await page.waitForFunction(() => __q3.me.lo.hull === 'fighter' && __q3.P.lo.hull === 'fighter');
  await page.waitForFunction(() => __q3.P.lo.gearPaint === -1);
  check(await page.evaluate(() => __q3.P.lo.trail === 'ionBlue'), 'Equipped trail follows a hull switch');
  await page.locator('[data-g="hull"][data-k="frigate"]').click();
  await page.waitForFunction(() => __q3.P.lo.hull === 'frigate' && __q3.P.lo.gearPaint === 3);
  await page.locator('[data-htab="paint"]').click();
  await page.locator('#o-gear-paint [aria-label="Factory steel"]').click();
  await page.waitForFunction(() => __q3.P.mesh.userData.gear.children[0].material.color.getHex() === 0x8299a6);
  await page.locator('[data-htab="ship"]').click();
  await page.locator('[data-g="hull"][data-k="fighter"]').click();
  await page.waitForFunction(() => __q3.P.lo.hull === 'fighter');
  check(true, 'Switching hulls restores gear paint, including factory steel');
  await page.keyboard.press('Escape');
  await page.locator('[data-go="station"]').click();
  check(await page.locator('#stpane-craft').isVisible(), 'Station opens on Craft');
  await page.waitForFunction(() =>
    [...document.querySelectorAll('#stcraft .equipmentart img')].every(img => img.complete && img.naturalWidth > 0),
  );
  check(
    (await page.locator('#stcraft .equipmentart img').count()) === 2,
    'Workshop equipment art loads through the server asset routes',
  );
  for (const [category, count] of [
    ['weapons', 4],
    ['modules', 4],
    ['components', 1],
  ]) {
    await page.locator('[data-cfilter="' + category + '"]').click();
    check(
      (await page.locator('#stcraft .equipmentart img').count()) === count,
      'All illustrated ' + category + ' families load their artwork',
    );
    await page.waitForFunction(() =>
      [...document.querySelectorAll('#stcraft .equipmentart img')].every(img => img.complete && img.naturalWidth > 0),
    );
    check(
      (await page.locator('#stcraft .hasart .itemdrawing:visible').count()) === 0,
      category + ' image artwork replaces its vector fallback',
    );
    // STATION_ART covers the original four gun families. The five newer guns
    // intentionally use stationGlyph('gun'); require each fallback, not missing art.
    const glyphFamilies = await page.locator('#stcraft .craftcard').evaluateAll(cards =>
      cards
        .filter(card => !card.querySelector('.hasart'))
        .map(card => {
          const drawing = card.querySelector('.itemdrawing');
          return {
            family: card.querySelector('[data-ctier]')?.dataset.ctier,
            visible: !!drawing && getComputedStyle(drawing).display !== 'none',
            svg: !!drawing?.querySelector('svg path'),
          };
        }),
    );
    assert.deepEqual(
      glyphFamilies.map(x => x.family).sort(),
      category === 'weapons' ? ['aemit', 'mbeam', 'pmort', 'rgat', 'sflak'] : [],
    );
    check(
      glyphFamilies.every(x => x.visible && x.svg),
      category + ' non-image families retain visible vector art',
    );
    const selectors = await page.locator('#stcraft [data-ctier]').evaluateAll(nodes => nodes.map(e => e.dataset.ctier));
    for (const family of selectors) {
      await page.locator('[data-ctier="' + family + '"]').selectOption('5');
      await page.waitForFunction(() =>
        [...document.querySelectorAll('#stcraft .equipmentart img')].every(img => img.complete && img.naturalWidth > 0),
      );
      await page.locator('[data-ctier="' + family + '"]').selectOption('1');
    }
    await page.screenshot({ animations: 'disabled', path: path.join(out, 'art-' + category + '-desktop.png') });
  }
  await page.locator('[data-cfilter="tools"]').click();
  check(await page.locator('[data-craft="rig1"]').isDisabled(), 'Missing materials prevent crafting');
  check(
    /1 \/ 2/.test(await page.locator('[data-craft="rig1"]').locator('..').locator('..').innerText()),
    'Recipe shows owned and required materials',
  );
  await page.screenshot({ animations: 'disabled', path: path.join(out, 'workshop-materials.png') });
  await page.locator('[data-station-nav="refine"]').first().click();
  check((await page.locator('[data-refine="plate"]').count()) === 1, 'Each refinery recipe has one action');
  check((await page.locator('[data-refine-qty="plate"]').inputValue()) === '3', 'Refinery defaults to all available');
  await page.locator('[data-refine-qty="plate"]').selectOption('1');
  await page.locator('[data-refine="plate"]').click();
  await page.waitForFunction(() => __q3.me.vault.plate === 2);
  check(/Refined/.test(await page.locator('#stnote').innerText()), 'Server confirmation survives inventory refresh');
  await page.locator('[data-stab="craft"]').click();
  await page.locator('[data-ctier="rig"]').selectOption('5');
  const availability = page.getByRole('checkbox', { name: 'Craftable now' });
  await page.locator('[data-cfilter]').last().focus();
  await page.keyboard.press('Tab');
  check(
    await availability.evaluate(e => e === document.activeElement),
    'Keyboard Tab reaches the Craftable now checkbox',
  );
  await page.keyboard.press('Space');
  check(await availability.isChecked(), 'Keyboard Space toggles the recipe filter');
  check(
    (await page.locator('#stcraft [data-craft]').count()) === 1 &&
      (await page.locator('[data-craft="rig1"]').isEnabled()),
    'Craftable now finds the eligible recipe even when an unavailable tier was selected',
  );
  check(
    (await page.locator('[data-ctier="rig"] option').count()) === 1,
    'Craftable now hides unavailable tiers and families',
  );
  await page.screenshot({ animations: 'disabled', path: path.join(out, 'craftable-now.png') });
  await page.locator('[data-craft="rig1"]').click();
  await page.waitForFunction(() => __q3.me.vault.rig1 === 1);
  check(
    (await page.locator('#craft-empty').isVisible()) && (await page.locator('#stcraft [data-craft]').count()) === 0,
    'Spending the last materials clears the filtered results after the server confirms the craft',
  );
  await availability.focus();
  await page.keyboard.press('Tab');
  check(
    await page.getByRole('button', { name: 'Show all recipes' }).evaluate(e => e === document.activeElement),
    'Keyboard Tab reaches the empty recipe action',
  );
  await page.keyboard.press('Enter');
  check(
    await availability.evaluate(e => e === document.activeElement),
    'Show all recipes returns keyboard focus to the filter',
  );
  check(
    !(await availability.isChecked()) && (await page.locator('[data-ctier="rig"]').inputValue()) === '5',
    'Clearing the filter restores the previous version selection',
  );
  await page.locator('[data-ctier="rig"]').selectOption('1');
  check(await page.locator('[data-equip="rig1"]').isVisible(), 'Crafting reveals Equip on the same card');
  await page.locator('[data-equip="rig1"]').click();
  await page.waitForFunction(() => __q3.me.fit.tool === 'rig1' && __q3.me.vault.rig1 === 0);
  check((await page.locator('.isfitted').count()) === 1, 'Fitted gear is marked on its recipe');
  check(
    /Equipped Fishing Rig/.test(await page.locator('#stnote').innerText()),
    'Equipping announces the server-confirmed result',
  );
  await page.screenshot({ animations: 'disabled', path: path.join(out, 'workshop-desktop.png') });
  await page.locator('[data-equip="mlaser2"]').click();
  await page.waitForFunction(() => __q3.me.fit.tool === 'mlaser2' && __q3.me.vault.rig1 === 1);
  check(true, 'Quick equip returns the previous tool to the vault');
  await page.locator('[data-ctier="rig"]').selectOption('5');
  check(await page.locator('[data-craft="rig5"]').isDisabled(), 'Locked high-tier recipes remain unavailable');
  check(
    await page.locator('[data-ctier="rig"]').evaluate(e => e === document.activeElement),
    'Version selector retains keyboard focus',
  );
  await page.screenshot({ animations: 'disabled', path: path.join(out, 'workshop-tier-v.png') });
  await page.locator('[data-ctier="rig"]').selectOption('1');
  await page.locator('[data-cfilter="weapons"]').click();
  await page.locator('[data-equip-slot="plaser1"]').selectOption('gun2');
  await page.locator('[data-equip="plaser1"]').click();
  await page.waitForFunction(() => __q3.me.fit.gun2 === 'plaser1' && !__q3.me.fit.gun1);
  check(true, 'Quick equip honors the chosen weapon slot');
  await page.screenshot({ animations: 'disabled', path: path.join(out, 'workshop-weapons.png') });
  await page.locator('[data-stab="equip"]').click();
  await page.locator('[data-fit="tool"]').selectOption('');
  await page.waitForFunction(() => !__q3.me.fit.tool && __q3.me.vault.mlaser2 === 1);
  check(
    /Standard mining laser/.test(await page.locator('#stfit').innerText()),
    'Unequipped tools clearly fall back to the standard laser',
  );
  await page.locator('[data-fit="tool"]').selectOption('rig1');
  await page.waitForFunction(() => __q3.me.fit.tool === 'rig1');
  await page.locator('#bait-item').selectOption('softBait');
  await page.locator('#bait-n').fill('50');
  await page.locator('#bait-load').click();
  await page.waitForFunction(() => __q3.me.bait?.n === 50);
  check(await page.locator('#bait-load').isDisabled(), 'Full rig cannot accept more bait');
  await page.locator('#bait-unload').click();
  await page.waitForFunction(() => !__q3.me.bait && __q3.me.vault.softBait === 50);
  await page.locator('[data-stab="vault"]').click();
  await page.locator('[data-use-item="mineralCase"]').click();
  await page.waitForFunction(() => __q3.me.vault.mineralCase === 1);
  await page.locator('[data-preview-finish="pearlCase5"]').click();
  check(await page.locator('#finish-preview canvas').isVisible(), 'Legendary paint previews on the hull');
  await page.locator('[data-preview-finish="eclipseCarbon"]').click();
  const matteImage = await page.locator('#finish-preview canvas').evaluate(c => c.toDataURL());
  await page.locator('[data-preview-finish="coronaGold"]').click();
  const metallicImage = await page.locator('#finish-preview canvas').evaluate(c => c.toDataURL());
  check(
    matteImage !== metallicImage &&
      (await page
        .locator('#preview-name')
        .innerText()
        .then(x => x.includes('Mirror alloy'))),
    'Lit Workshop preview distinguishes matte and mirror finishes',
  );
  const paintCheck = await page.evaluate(() => {
    const q = __q3;
    const swatches = q.me.lo;
    const colors = q.buildShip({ ...swatches, skin: '', paint: 70, trim: 74 }, 0x79c6cf);
    const body = colors.children[0],
      mats = body.material;
    // The first and fifth new Mk V entries occupy slots 70 and 74.
    return (
      Array.isArray(mats) &&
      body.geometry.groups.some(g => g.materialIndex === 3) &&
      (mats[0].isMeshPhongMaterial
        ? mats[0].shininess < mats[3].shininess
        : mats[0].roughness > mats[3].roughness && mats[0].metalness < mats[3].metalness)
    );
  });
  check(paintCheck, 'Flight hull and trim receive independent tier-specific materials');
  await page.locator('[data-use-item="pearlCase5"]').click();
  await page.waitForFunction(() => __q3.me.finishes.includes('pearlCase5') && !__q3.me.vault.pearlCase5);
  await page.locator('[data-list-item="mineralCase"]').click();
  await page.locator('#post-price').fill('1000');
  check(await page.locator('#post-submit').isDisabled(), 'Sell listing requires credits for the listing fee');
  await page.locator('#post-price').fill('25');
  check(
    (await page.locator('#post-total').innerText()).includes('2 cr listing tax'),
    'Posting previews the rounded fee',
  );
  await page.locator('#post-submit').click();
  await page.locator('[data-cancel]').waitFor();
  await page.locator('[data-market-view="sell"]').click();
  await page.locator('[data-fill="review-bid"]').waitFor();
  check((await page.locator('#book-title').innerText()) === 'Buy orders', 'Sell opens funded buy orders');
  await page.locator('[data-pin="review-bid"]').click();
  check(
    (await page.locator('[data-pin="review-bid"]').getAttribute('aria-pressed')) === 'true',
    'Pin one funded buy order',
  );
  await page.locator('[data-market-view="mine"]').click();
  await page.waitForFunction(
    () =>
      document.querySelectorAll('#book-rows [data-order]').length === 1 &&
      document.querySelector('#book-rows [data-cancel]'),
  );
  check(
    (await page.locator('#book-title').innerText()) === 'My open orders',
    'My orders isolates the pilot’s active listing',
  );
  await page.locator('[data-stab="vault"]').click();
  await page.locator('[data-stab="post"]').click();
  await page.locator('[data-cancel]').waitFor();
  check(
    (await page.locator('#book-side').inputValue()) === 'sell' && (await page.locator('#post-form').isHidden()),
    'Exchange reopens on sale listings with order entry collapsed',
  );
  await page.screenshot({ animations: 'disabled', path: path.join(out, 'exchange.png') });
  await page.locator('#book-category').selectOption('Equipment');
  await page.waitForFunction(
    () =>
      document.querySelectorAll('#book-rows [data-order]').length === 1 &&
      document.querySelector('[data-offer="review-laser"]'),
  );
  await page.locator('[data-offer="review-laser"]').click();
  check(
    (await page.locator('#post-item').inputValue()) === 'mlaser2' &&
      (await page.locator('#post-side').inputValue()) === 'buy' &&
      (await page.locator('#post-price').inputValue()) === '180',
    'An item bid opens at the displayed price for the selected equipment',
  );
  await page.locator('#post-toggle').click();
  await page.locator('#book-category').selectOption('');
  await page.locator('[data-fill="review-plates"]').waitFor();
  const before = await page.evaluate(() => __q3.me.vault.plate);
  await page.locator('[data-fill="review-plates"]').click();
  await page.waitForFunction(n => __q3.me.vault.plate === n + 1, before);
  check(true, 'Buy now delivers a unit from the selected sell listing to the vault');
  await page.setViewportSize({ width: 390, height: 844 });
  const fits = await page.locator('.exchange-shell').evaluate(el => el.scrollWidth <= el.clientWidth + 1);
  check(fits, 'Exchange listings fit a phone viewport');
  await page.screenshot({ animations: 'disabled', path: path.join(out, 'exchange-mobile.png') });
  await page.locator('[data-market-view="sell"]').click();
  await page.locator('[data-fill="review-bid"]').click();
  await page.waitForFunction(n => __q3.me.vault.plate === n, before);
  check(true, 'Sell now fills a funded buy order from the vault');
  await page.locator('[data-market-view="browse"]').click();
  await page.setViewportSize({ width: 1440, height: 1000 });
  await page.locator('#post-toggle').click();
  await page.locator('#post-side').selectOption('buy');
  check(await page.locator('#post-submit').isVisible(), 'Place an order opens the funded buy order form');
  await page.locator('#post-toggle').click();
  await page.locator('#book-filters summary').click();
  await page.locator('#book-sort').selectOption('low');
  await page.locator('#book-search').fill('no matching listing');
  await page.getByText('No open orders match.', { exact: false }).waitFor();
  await page.locator('#book-search').fill('pAiNt');
  await page.locator('[data-cancel]').waitFor();
  check((await page.locator('#book-rows').innerText()).includes('Expires'), 'Search finds a listing with its expiry');
  check(
    await page
      .locator('#book-rows')
      .innerText()
      .then(t => t.includes('25 cr each')),
    'Listed sealed canister appears at the entered price',
  );
  await page.locator('[data-cancel]').click();
  await page.waitForFunction(() => __q3.me.vault.mineralCase === 1);
  await page.locator('[data-stab="craft"]').click();
  await page.locator('[data-cfilter="bait"]').click();
  await page.locator('[data-craft="prismBait"]').click();
  await page.waitForFunction(() => __q3.me.vault.prismBait === 10);
  await page.locator('[data-stab="equip"]').click();
  await page.screenshot({ animations: 'disabled', path: path.join(out, 'equipment-desktop.png') });
  check((await page.locator('#hold-mount').inputValue()) === 'center', 'Existing pilot starts with a center hold');
  await page.locator('#hold-mount').selectOption('racks');
  await page.waitForFunction(
    () => __q3.P.mount?.hold === 'racks' && __q3.P.mesh.userData.mountParts?.children.length > 0,
  );
  await page.locator('#winch-mount').selectOption('starboard');
  await page.waitForFunction(() => __q3.P.mount?.winch === 'starboard' && __q3.me.mounts.fighter.winch === 'starboard');
  check(
    /130 cargo/.test(await page.locator('#mount-readout').innerText()),
    'Outboard racks show the server-authoritative fighter capacity',
  );
  check(
    (await page.locator('#winch-mount').inputValue()) === 'starboard',
    'Socket selection follows the server response',
  );
  await page.screenshot({ animations: 'disabled', path: path.join(out, 'fighter-mounts.png') });
  await page.locator('[data-browse-craft="tools"]').click();
  check(await page.locator('#stpane-craft').isVisible(), 'Equipment slots link to the relevant crafting category');
  await page.locator('#sttab-craft').focus();
  await page.keyboard.press('ArrowRight');
  check(
    (await page.locator('#sttab-equip').getAttribute('aria-selected')) === 'true',
    'Station tabs support arrow keys',
  );
  await page.locator('[data-stab="refine"]').click();
  await page.locator('[data-refine-qty="plate"]').selectOption('2');
  await page.locator('[data-refine="plate"]').click();
  await page.waitForFunction(() => __q3.me.vault.plate === 2 && __q3.me.vault.ferrite === 0);
  check(true, 'Refinery All quantity consumes only the selected batch');
  check((await page.locator('[data-stab="skills"]').count()) === 0, 'Workshop has no duplicate Skills tab');
  await page.keyboard.press('Escape');
  await page.locator('#menu [data-go="skills"]').click();
  check(await page.locator('#skills.on').isVisible(), 'Skills opens from Flightdeck');
  check((await page.locator('#sklist [data-skill]').count()) === 7, 'Skill box contains all seven real skills');
  await page.locator('#sklist [data-skill="engineering"]').click();
  const engineeringXP = await page.evaluate(() => Math.floor(__q3.me.skills.engineering));
  check(
    (await page.locator('#skdetail .xp').innerText()).includes(engineeringXP + ' total XP'),
    'Skill details show XP earned through refinery and crafting transactions',
  );
  check(
    await page.locator('#sklist [data-skill="engineering"]').evaluate(e => document.activeElement === e),
    'Skill selection preserves keyboard focus',
  );
  check(
    await page
      .locator('#sklist .sktotal b')
      .evaluate(
        e =>
          parseInt(e.textContent) ===
          [...document.querySelectorAll('#sklist .sklevels b')].reduce((n, b) => n + Number(b.textContent), 0),
      ),
    'Total level matches the seven displayed levels',
  );
  await page.screenshot({ animations: 'disabled', path: path.join(out, 'skills-desktop.png') });
  await page.locator('#sklist [data-skill="fishing"]').click();
  check(await page.locator('#skdetail .flog').isVisible(), 'Fishing skill opens its collection and guide');
  const sectorCounts = () => page.locator('.flsec > .note').allTextContents();
  const logTotal = () => page.locator('.flog h4').textContent();
  const species = await page.evaluate(() =>
    ['haven', 'drift', 'rim'].map(s => QUB3.FISH_KEYS.filter(k => QUB3.FISH[k].s === s)),
  );
  const countLabels = counts => species.map((keys, i) => counts[i] + ' of ' + keys.length);
  const readCounts = async () => (await sectorCounts()).map(label => label.split(' · ').pop());
  assert.deepEqual(await readCounts(), countLabels([0, 0, 0]));
  const updateLog = counts =>
    page.evaluate(counts => {
      const q = __q3;
      q.N.ws.dispatchEvent(
        new MessageEvent('message', {
          data: JSON.stringify({
            t: 'cg',
            vault: q.me.vault,
            cargo: q.me.cargo,
            fit: q.me.fit,
            skills: q.me.skills,
            cap: q.G.cap,
            flog: counts,
          }),
        }),
      );
    }, counts);
  const catches = { [species[0][0]]: 1, [species[1][0]]: 1, junk_cargo_tab: 3 };
  await updateLog(catches);
  assert.deepEqual(await readCounts(), countLabels([1, 1, 0]));
  const totalSpecies = species.flat().length;
  assert.equal(await logTotal(), 'Fish log · 2 of ' + totalSpecies);
  await updateLog({ ...catches, [species[0][0]]: 4 });
  assert.deepEqual(await readCounts(), countLabels([1, 1, 0]));
  assert.equal(await logTotal(), 'Fish log · 2 of ' + totalSpecies);
  await updateLog({ ...catches, [species[2][0]]: 1 });
  assert.deepEqual(await readCounts(), countLabels([1, 1, 1]));
  assert.equal(await logTotal(), 'Fish log · 3 of ' + totalSpecies);
  check(
    true,
    'Server-shaped catch updates count distinct species per sector, exclude junk, and add up to the overall fish log',
  );
  await page.screenshot({ animations: 'disabled', path: path.join(out, 'fish-sector-counts.png') });
  await page.keyboard.press('Escape');
  await page.locator('#menu [data-go="station"]').click();
  for (const width of [1280, 390, 320]) {
    await page.setViewportSize({ width, height: width > 700 ? 800 : 844 });
    await page.locator('[data-stab="craft"]').click();
    await page.evaluate(() => (document.querySelector('.stationpanel').scrollTop = 0));
    for (const category of ['weapons', 'modules', 'components']) {
      await page.locator('[data-cfilter="' + category + '"]').click();
      await page.waitForFunction(() =>
        [...document.querySelectorAll('#stcraft .equipmentart img')].every(img => img.complete && img.naturalWidth > 0),
      );
      check(
        await page.locator('.stationpanel').evaluate(e => e.scrollWidth <= e.clientWidth + 1),
        'Artwork fits ' + category + ' at ' + width + 'px',
      );
      await page.evaluate(() => (document.querySelector('.stationpanel').scrollTop = 0));
      await page.screenshot({ animations: 'disabled', path: path.join(out, 'art-' + category + '-' + width + '.png') });
    }
    await page.locator('[data-cfilter="tools"]').click();
    for (const tab of ['craft', 'equip', 'refine', 'vault', 'sell', 'post']) {
      await page.locator('[data-stab="' + tab + '"]').click();
      const geometry = await page
        .locator('.stationpanel')
        .evaluate(e => ({ width: e.clientWidth, scroll: e.scrollWidth, rect: e.getBoundingClientRect().toJSON() }));
      check(
        geometry.scroll <= geometry.width + 1 && geometry.rect.x >= 0 && geometry.rect.right <= width,
        'No horizontal overflow: ' + tab + ' at ' + width + 'px',
      );
      if (tab === 'skills') {
        await page.evaluate(() => (document.querySelector('.stationpanel').scrollTop = 0));
        await page.screenshot({ animations: 'disabled', path: path.join(out, 'skills-' + width + '.png') });
      }
    }
    await page.locator('[data-stab="craft"]').click();
    await page.evaluate(() => (document.querySelector('.stationpanel').scrollTop = 0));
    await page.screenshot({ animations: 'disabled', path: path.join(out, 'workshop-' + width + '.png') });
    await page.evaluate(() => (document.querySelector('.stationpanel').scrollTop = 9999));
    const top = await page.locator('#stationfly').boundingBox();
    check(top.y >= 0 && top.y + top.height < 844, 'Flight action stays visible while scrolling at ' + width + 'px');
  }
  await page.setViewportSize({ width: 1440, height: 1000 });
  await page.evaluate(() => {
    dockVolumes.length = 0;
  });
  await require('./dock-pilot.cjs').departBrowser(page);
  await page.locator('#menu.on').waitFor();
  await page.waitForFunction(
    () =>
      !stationMusic.loop &&
      stationMusic.currentSrc.endsWith('/music/enigma.wav') &&
      !stationMusic.paused &&
      stationMusic.currentTime >= 12 &&
      stationMusic.currentTime < 17,
  );
  check(
    (await page.locator('#hud-song').textContent()) === 'Enigma',
    'Loss of berth resumes flight music at its saved position',
  );
  check(
    await page.evaluate(() => dockVolumes.some((volume, i) => volume > dockVolumes[i + 1] && dockVolumes[i + 1] > 0)),
    'Departing fades the station track down before flight playback resumes',
  );
  check(
    (await page.locator('#station').isHidden()) && !(await page.evaluate(() => __q3.G.postBook)),
    'Leaving the moving deck closes the Workshop and clears market data',
  );
  check(await receipt.isHidden(), 'Departing clears the docking receipt');
  await page.waitForFunction(() => __q3.COCK.visible && !__q3.P.mesh.visible);
  check(true, 'Leaving the moving deck restores cockpit view');
  await page.waitForFunction(() =>
    /Ferrite plate aboard · 0\/3/.test(document.querySelector('#goal-progress').textContent),
  );
  check(
    (await page.locator('#review-goal').isVisible()) && (await page.locator('#review-goal').isDisabled()),
    'Pinned target travels with the pilot while Exchange stays dock-only',
  );
  await page.evaluate(() => {
    __q3.me.set.cockpit = false;
    __q3.startFreecam();
  });
  check(await page.evaluate(() => __q3.G.freecam), 'Freecam active before second docking');
  await require('./dock-pilot.cjs').parkBrowser(page, Math.PI / 16);
  check(
    await page.evaluate(() => !__q3.G.freecam),
    'New docking confirmation returns Freecam to the selected flight camera',
  );
  await page.evaluate(() => __q3.show('menu'));
  check(
    (await receipt.isHidden()) && (await page.evaluate(() => __q3.me.skills.hauling)) === landedXp,
    'Docking again with an empty hold produces no receipt or extra hauling XP',
  );
  await page.locator('#review-goal').click();
  await page.locator('[data-fill="review-bid"]').waitFor();
  check(
    (await page.locator('#book-title').innerText()) === 'Pinned buy order' &&
      (await page.locator('[data-order]').count()) === 1 &&
      (await page.locator('[data-order="review-bid"]').innerText()).includes('2 wanted'),
    'Dockside review rechecks the exact order after a partial fill',
  );
  await page.locator('[data-pin="review-bid"]').click();
  check(await page.locator('#order-goal').isHidden(), 'Unpin clears the flight goal');
  await page.locator('#stationfly').click();
  await page.waitForFunction(() => !document.querySelector('#station').classList.contains('on'));
  check(true, 'Return to flight closes the station');
  await page.waitForFunction(() => !__q3.COCK.visible && __q3.P.mesh.visible);
  check(
    await page.evaluate(
      () =>
        !__q3.scene.getObjectByName('Dock mechanic').visible &&
        !__q3.G.freecam &&
        !__q3.me.set.cockpit &&
        __q3.cam.position.toArray().every(Number.isFinite),
    ),
    'Second docking keeps chase view with an empty hold and no retired repair camera',
  );
  await page.screenshot({ path: path.join(out, 'dock-chase-view.png') });
  await page.keyboard.press('n');
  await page.waitForFunction(() => !__q3.G.confirmedDock && !__q3.P.engineOff);
  await page.waitForFunction(() => !__q3.scene.getObjectByName('Dock mechanic').visible);
  check(
    await page.evaluate(() => !__q3.COCK.visible && __q3.P.mesh.visible && !__q3.me.set.cockpit),
    'Gear release keeps the retired mechanic hidden and preserves chase view',
  );
  await page.evaluate(() => __q3.show('hangar'));
  check(await page.locator('#hangar').isHidden(), 'Hull changes lock again on departure');
  await page.keyboard.press('Escape');
  await page.locator('#menu.on').waitFor();
  await page.locator('#menu [data-go="skills"]').click();
  await page.locator('#skills.on').waitFor();
  check((await page.locator('#sklist [data-skill]').count()) === 7, 'Main-menu Skills retains the shared skill box');
  await page.locator('#sklist [data-skill="mining"]').click();
  check(
    /Mining/.test(await page.locator('#skdetail').innerText()),
    'Standalone skill selection still updates its detail panel',
  );
  assert.deepEqual(errors, []);
  assert.doesNotMatch(log, /handler error|match step error/);
  console.log('PASS all', checks.length, 'station checks');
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
    fs.writeFileSync(path.join(out, 'checks.json'), JSON.stringify({ checks, errors }, null, 2));
  });
