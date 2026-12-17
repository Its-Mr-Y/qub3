'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const S = require('./shared')(require('three'));
const { dockbot, priceSheet, craftSalvageLimit, ownsPilot } = require('./dockbot');
const native = require('./native-protocol.cjs');
const loot = require('./mmo/loot');
const { GearExchange } = require('./mmo/mmo-economy');
const now = 1_800_000_000_000,
  week = 7 * 86400_000;
const pilots = ['a', 'b', 'c', 'x', 'y', 'z'];
const fish = S.FISH_KEYS[0];
let nextId = 0;
const order = (owner = 'a', changes = {}) => ({
  owner,
  id: String(++nextId),
  item: 'ferrite',
  side: 'sell',
  price: 3,
  left: 100,
  until: now + week - 60000,
  ...changes,
});
const sales = (changes = {}) => pilots.slice(0, 3).map(who => order(who, changes));
const bids = (changes = {}) => pilots.slice(3).map(who => order(who, { side: 'buy', ...changes }));
function fixture(orders = []) {
  const profile = { credits: 100000, tradeSeq: 7, vault: Object.fromEntries(S.VAULT_KEYS.map(k => [k, 0])) };
  const db = {
    players: { p: profile, ...Object.fromEntries(pilots.map(k => [k, { vault: {} }])) },
    marketOrders: orders,
  };
  const ledger = [],
    saves = [];
  const c = { ship: { tok: 'p', spawnN: 1 }, prof: profile, match: {}, tok: 'p' };
  c.ship.human = c;
  const act = dockbot(
    S,
    db,
    t => saves.push(t),
    (...args) => ledger.push(args),
  );
  const request = (m, at = now) => act(c, m, at);
  const quote = () => request({ t: 'dockQuote' }).offer;
  const trade = (q, changes = {}, at) =>
    request({ t: 'dockTrade', side: 'buy', item: 'ferrite', n: 1, seq: q.seq + 1, quote: q.id, ...changes }, at);
  return { profile, db, c, ledger, saves, request, quote, trade, act };
}
const prices = orders => priceSheet(S, fixture(orders).db, 'p', now);

test('Dormant, malformed, expired, extreme and self orders create no artificial supply or demand', () => {
  const ignored = [
    null,
    {},
    order('absent'),
    order('p'),
    order('toString'),
    ...[
      { price: 1.5 },
      { price: '3' },
      { price: 17 },
      { price: 0 },
      { left: 0 },
      { left: 4 },
      { left: 10001 },
      { left: 9.9 },
      { item: '__proto__' },
      { until: now },
      { until: now + week - 59999 },
      { until: now + week + 1 },
      { until: NaN },
      { until: null },
      { side: 'ask' },
      { filledGross: 3 },
      { filledGross: Infinity },
      { side: 'buy', filledGross: 4 },
      { side: 'buy', filledGross: 30000 },
      { id: ' ' },
      { id: 'dup' },
      { id: 'dup' },
      { id: null },
      { owner: ['a'] },
    ].map(change => order('a', change)),
  ];
  assert.deepEqual(prices(ignored), prices([]));
  assert.deepEqual(prices(sales().concat(ignored)), prices(sales()));
  assert.equal(prices(Array(48001).fill(null)), null);
});

test('Ferrite: exact bounded curve, capped independent depth, full book not first page, no mutation', () => {
  const cases = [
    [[], 32, 'empty'],
    [bids(), 32, 'empty'],
    [[order('a', { left: 25 })], 28, 'thin'],
    [Array.from({ length: 24 }, () => order()), 23, 'thin'],
    [sales(), 5, 'normal'],
    [sales({ price: 8 }), 10, 'normal'],
    [sales().concat(bids()), 12, 'normal'],
    [sales().concat(bids({ price: 1 })), 5, 'normal'],
  ];
  for (const [orders, ask, band] of cases) {
    const before = structuredClone(orders);
    const f = prices(orders).ferrite;
    assert.deepEqual([f.ask, f.bid, f.supply], [ask, 1, band]);
    assert.deepEqual(orders, before);
  }
  const beyond = Array.from({ length: 20 }, () => order('x', { item: 'plate' })).concat(sales());
  assert.deepEqual(prices(beyond), prices(sales()));
  const mixed = [
    order('a', { price: 12 }),
    order('a', { price: 2, left: 25 }),
    order('c', { price: 7 }),
    order('x', { side: 'buy' }),
  ];
  assert.deepEqual(prices(mixed), prices([...mixed].reverse()));
  assert.equal(prices([order('a', { price: 3, left: 25 }), order('a', { price: 3, left: 25 })]).ferrite.ask, 23);
});

test('Maker identity: linked, disabled, removed and ambiguous accounts are not independent liquidity', () => {
  const { db } = fixture(sales());
  const ask = () => priceSheet(S, db, 'p', now, true).ferrite.ask;
  db.accounts = Object.fromEntries(pilots.map(id => [id, { id, pilot: id }]));
  assert.equal(ask(), 5);
  db.accounts.a.disabled = true;
  assert.equal(ask(), 14);
  db.accounts.duplicate = { id: 'duplicate', pilot: 'b' };
  assert.equal(ask(), 23);
  delete db.accounts.c;
  assert.equal(ask(), 32);
  db.players.c.steam = '1';
  db.steam = { '1': 'c' };
  assert.equal(ask(), 23);
  db.players.p.steam = '1';
  assert.equal(ask(), 32);
});

test('Every regime keeps a spread, pilot demand never increases the NPC bid, no order side effects', () => {
  for (const [item, floor, cap, bid] of [
    ['ferrite', 5, 32, 1],
    ['scrap', 8, 48, 1],
    ['circuitry', 24, 120, 3],
  ]) {
    const f = orders => prices(orders)[item];
    assert.equal(f([]).ask, cap);
    assert.equal(f(sales({ item, price: 1 })).ask, floor);
    assert.equal(f([]).bid, bid);
    for (const price of [1, 2, 5, 12, 16, 24, 60, 1000000])
      for (const left of [1, 2, 4, 5, 10, 25, 50, 10000]) {
        const supply = sales({ item, price, left });
        const before = f(supply),
          after = f(supply.concat(bids({ item, price: 6 })));
        assert.ok(before.ask >= floor && after.ask >= before.ask && after.ask <= cap);
        assert.ok(0 < after.bid && after.bid <= before.bid && before.bid < floor);
      }
  }
  assert.equal(prices(bids({ item: 'circuitry', price: 4 })).circuitry.bid, 2);
});

test('Allowlist is not RAW. No starter, Bio, rare, refined, discovery, crop or progression supply', () => {
  const { profile, quote } = fixture();
  for (const k of [...S.VAULT_KEYS, 'gas_h2o', 'gas_nitrogen', 'liquidNitrogen', 'sellCrop', 'seed'])
    profile.vault[k] = 3;
  const q = quote();
  assert.deepEqual(
    q.rows.filter(r => r.ask).map(r => r.item),
    ['ferrite', 'scrap', 'circuitry'],
  );
  assert.deepEqual(
    q.rows.filter(r => r.kind === 'fish').map(r => r.item),
    S.FISH_KEYS,
  );
  assert.equal(q.rows.length, 39);
  for (const r of q.rows.filter(r => r.kind === 'fish'))
    assert.deepEqual([r.maxBuy, r.ask, r.bid], [0, 0, S.fishPrice(r.item)]);
});

test('Quote is bound to exact credits and complete stock, not just tradeSeq (Bio/legacy/incoming writers)', () => {
  const other = S.FISH_KEYS.find(k => k !== fish && S.fishPrice(k) === S.fishPrice(fish));
  assert.ok(other);
  for (const change of [
    p => p.credits++,
    p => p.credits--,
    p => p.vault[fish]++,
    p => p.vault.scrap++,
    p => p.tradeSeq++,
    p => {
      p.vault[fish]--;
      p.vault[other]++;
    },
  ]) {
    for (const spec of [{}, { side: 'sell', item: 'all', n: 2 }]) {
      const { profile, quote, trade, ledger, saves } = fixture();
      profile.vault[fish] = 2;
      const q = quote();
      change(profile);
      const before = structuredClone(profile);
      assert.equal(trade(q, spec).ok, false);
      assert.deepEqual(profile, before);
      assert.deepEqual([ledger, saves], [[], []]);
    }
  }
});

test('No stale terms on either side; cancelled and newly mature listings reprice before commit', () => {
  for (const old of [[], sales()]) {
    const { db, quote, trade, ledger } = fixture(old);
    const q = quote();
    db.marketOrders = old.length ? [] : sales();
    assert.equal(trade(q).ok, false);
    assert.equal(ledger.length, 0);
  }
  const { db, profile, quote, trade } = fixture(sales({ until: now + week - 59_999 }));
  assert.equal(trade(quote(), {}, now + 1).ok, false);
  profile.vault.circuitry = 2;
  const q = quote();
  db.marketOrders = bids({ item: 'circuitry', price: 5 });
  assert.equal(trade(q, { side: 'sell', item: 'circuitry' }).ok, false);
});

test('No stale socket, pilot, session, spawn, ship, match, replay or malformed quantity', () => {
  const { c, db } = fixture();
  db.accounts = { a: { id: 'a', pilot: 'p' } };
  db.sessions = { key: { a: 'a', exp: now + 1000 } };
  const valid = () => ownsPilot(db, c, true, now);
  assert.equal(valid(), false);
  c.acct = db.accounts.a;
  c.sess = 'key';
  assert.equal(valid(), true);
  for (const [obj, key, val] of [
    [c.acct, 'disabled', true],
    [c.acct, 'pilot', 'b'],
    [db.sessions.key, 'exp', now],
    [db.sessions.key, 'a', 'b'],
    [db.accounts, 'a', { ...c.acct }],
    [c.ship, 'human', null],
    [c.ship, 'tok', 'x'],
    [db.players, 'p', {}],
  ]) {
    const prev = obj[key];
    obj[key] = val;
    assert.equal(valid(), false);
    obj[key] = prev;
  }
  for (const mutate of [
    f => (f.c.tok = 'b'),
    f => f.c.ship.spawnN++,
    f => (f.c.ship = {}),
    f => (f.c.match = {}),
    f => f.quote(),
  ]) {
    const f = fixture(),
      q = f.quote();
    mutate(f);
    assert.equal(f.trade(q).ok, false);
    assert.equal(f.ledger.length, 0);
  }
  for (const [patch, at = now] of [
    [{}, now + 30000],
    [{}, now - 1],
    [{ seq: 7 }],
    [{ seq: 9 }],
    [{ side: 'Buy' }],
    [{ item: 'all' }],
    [{ item: '__proto__' }],
    [{ item: ['ferrite'] }],
    [{ item: 'lumen' }],
    [{ item: 'circuitry', n: 84 }],
    ...[0, -1, 1.1, NaN, Infinity, '1', true, 251, null].map(n => [{ n }]),
  ]) {
    const f = fixture(),
      q = f.quote();
    assert.equal(f.trade(q, patch, at).ok, false);
    assert.equal(f.trade(q).ok, false);
    assert.equal(f.ledger.length, 0);
  }
});

test('Exact arithmetic near safe-integer limits and independent gross/unit/availability bounds', () => {
  const { profile, quote, trade } = fixture();
  const row = k => quote().rows.find(r => r.item === k);
  assert.equal(row('ferrite').maxBuy, 250);
  assert.equal(row('circuitry').maxBuy, 83);
  profile.vault.ferrite = Number.MAX_SAFE_INTEGER;
  assert.equal(row('ferrite').maxBuy, 0);
  profile.vault.ferrite = 4;
  profile.credits = Number.MAX_SAFE_INTEGER;
  assert.equal(row('ferrite').maxSell, 0);
  assert.equal(trade(quote(), { side: 'sell' }).ok, false);
  profile.credits = 31;
  assert.equal(trade(quote()).ok, false);
  profile.credits = 32;
  assert.equal(trade(quote()).receipt.credits, 0);
  profile.vault[fish] = 10_001;
  assert.equal(quote().canSellAll, false);
  profile.vault[fish] = -1;
  assert.equal(quote(), undefined);
  profile.vault[fish] = 0;
  profile.tradeSeq = Number.MAX_SAFE_INTEGER;
  assert.equal(quote(), undefined);
});

test('Fish-only settlement debits exact species, writes once and recovers only the public receipt', () => {
  const { profile, ledger, saves, quote, trade } = fixture();
  const [a, b] = S.FISH_KEYS;
  Object.assign(profile.vault, { [a]: 1, [b]: 4, ferrite: 3, plate: 5 });
  const before = structuredClone(profile),
    q = quote(),
    total = S.fishPrice(a) + 4 * S.fishPrice(b);
  const deal = { side: 'sell', item: 'all', n: 5 };
  const { receipt } = trade(q, deal, now + 29999);
  assert.equal(trade(q, deal).ok, false);
  assert.deepEqual(saves, ['p']);
  assert.deepEqual(ledger, [['p', 'dock-sell', { quote: q.id, seq: 8, cr: total, vault: { [a]: -1, [b]: -4 } }]]);
  assert.deepEqual(profile.vault, { ...before.vault, [a]: 0, [b]: 0 });
  assert.equal(profile.credits, before.credits + total);
  assert.equal(receipt.total, total);
  const reload = fixture();
  Object.assign(reload.profile, structuredClone(profile));
  reload.profile.lastDockTrade.owner = 'no';
  assert.deepEqual(reload.request({ t: 'dockQuote' }).last, receipt);
  reload.profile.lastDockTrade.n = -1;
  assert.equal(reload.request({ t: 'dockQuote' }).last, undefined);
});

test('Closed recipe graph: manual and full-bag salvage cannot recover the cheapest manipulated spend', () => {
  const floors = prices([
    ...sales({ item: 'ferrite', price: 1 }),
    ...sales({ item: 'scrap', price: 1 }),
    ...sales({ item: 'circuitry', price: 1 }),
  ]);
  const cost = k =>
    floors[k]?.ask ?? (S.REFINE[k] ? S.REFINE[k].n * cost(S.REFINE[k].from) : S.CRAFT[k] ? bill(S.CRAFT[k]) : Infinity);
  const bill = recipe => Object.entries(recipe.cost).reduce((sum, [key, n]) => sum + n * cost(key), 0);
  let count = 0;
  for (const [craftId, recipe] of Object.entries(S.CRAFT)) {
    if (!recipe.slot || recipe.part || !Number.isFinite(bill(recipe))) continue;
    const limit = craftSalvageLimit(S, recipe);
    assert.ok(limit > 0 && limit < bill(recipe), craftId);
    count++;
    for (const rarity of ['common', 'uncommon', 'rare', 'exotic', 'legendary']) {
      const gear = { id: 'item', craftId, rarity, salvageLimit: limit };
      const p = { credits: 0 };
      loot.addLootToProfile(p, gear);
      const manual = loot.salvageGear(p, 'item');
      assert.ok(manual.ok && manual.credits <= limit && manual.novaTokens === 0);
      const full = { credits: 0 };
      loot.ensureGear(full).inventory = Array(60).fill({});
      const auto = loot.addLootToProfile(full, gear);
      assert.ok(auto.autoSalvaged);
      assert.equal(full.credits, manual.credits);
    }
  }
  assert.equal(count, 12);
  assert.equal(craftSalvageLimit(S, S.CRAFT.cargo2), undefined);
  assert.equal(craftSalvageLimit(S, S.CRAFT.rig1), 10);
  assert.equal(craftSalvageLimit(S, S.CRAFT.sboost1), undefined);
});

test('Crafted-roll limit follows the item through Gear Exchange cancellation, purchase, equip and reload; grandfather old gear', () => {
  const exchange = new GearExchange();
  const gear = loot.rollCraftedGear({ craftId: 'rig1', slot: 'utility', tier: 1 });
  gear.rarity = 'legendary';
  gear.salvageLimit = craftSalvageLimit(S, S.CRAFT.rig1);
  const list = item => exchange.listItem({ sellerId: 'a', item, price: 1 }).listing.id;
  const returned = exchange.cancelListing({ listingId: list(gear), sellerId: 'a' }).item;
  assert.equal(returned.salvageLimit, 10);
  const purchase = exchange.buyItem({ listingId: list(returned), buyerId: 'b', buyerCredits: 1 });
  const alt = { credits: 0 };
  loot.addLootToProfile(alt, purchase.item);
  assert.ok(loot.equipGear(alt, gear.id).ok);
  assert.ok(loot.unequipSlot(alt, gear.slot).ok);
  const reload = JSON.parse(JSON.stringify(alt));
  assert.equal(loot.salvageGear(reload, gear.id).credits, 10);
  delete gear.salvageLimit;
  const p = { credits: 0 };
  loot.addLootToProfile(p, gear);
  assert.equal(loot.salvageGear(p, gear.id).credits, 950);
});

test('Hub Market is additive, negotiated and correlated. Standalone opt-in cannot open a lane', () => {
  for (const capabilities of [[], ['station-correlation'], ['hub-market'], ['hub-market', 'station-correlation']]) {
    const { protocol } = native.negotiate({ name: native.NAME, major: 1, minor: 13, capabilities }, true);
    assert.equal(native.allows(protocol, 'sell'), true);
    for (const op of ['dockQuote', 'dockTrade']) assert.equal(native.allows(protocol, op), capabilities.length === 2);
  }
});

test('Wall/elapsed clock divergence can never extend the TTL', () => {
  for (const [wall, elapsed] of [
    [30000, 1],
    [1, 30000],
    [1, -1],
    [-1, 1],
  ]) {
    const f = fixture();
    const { offer } = f.act(f.c, { t: 'dockQuote' }, now, 100);
    const deal = f.act(
      f.c,
      { t: 'dockTrade', quote: offer.id, seq: offer.seq + 1, item: 'ferrite', side: 'buy', n: 1 },
      now + wall,
      100 + elapsed,
    );
    assert.equal(deal.ok, false);
    assert.equal(f.saves.length, 0);
  }
});
