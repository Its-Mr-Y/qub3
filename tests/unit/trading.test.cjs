const test = require('node:test'),
  assert = require('node:assert/strict');
const S = require('./shared')(require('three'));
const { tradingPost } = require('./trading');
function fixture() {
  const pilot = () => ({ credits: 500, vault: { plate: 8 } });
  const db = { players: { a: pilot(), b: pilot(), c: pilot() } };
  return {
    db,
    market: tradingPost(
      S,
      db,
      () => {},
      () => {},
    ),
  };
}
test('escrow, partial offline settlement, final unit contention and expiry', () => {
  const { db, market: m } = fixture();
  m.act('a', { action: 'post', item: 'plate', side: 'sell', n: 6, price: 20 });
  const [order] = m.book('b').rows;
  assert.equal(order.mine, false);
  assert.equal(JSON.stringify(order).includes('"owner"'), false);
  assert.equal(db.players.a.vault.plate, 2);
  m.act('b', { action: 'fill', id: order.id, n: 5 });
  assert.equal(db.players.a.credits, 594);
  assert.equal(db.players.b.vault.plate, 13);
  m.act('c', { action: 'fill', id: order.id, n: 1 });
  m.act('b', { action: 'fill', id: order.id, n: 1 });
  assert.equal(db.players.a.credits, 614);
  assert.equal(db.players.b.credits, 400);
  m.act('b', { action: 'post', item: 'plate', side: 'buy', n: 4, price: 25 });
  const [buy] = m.book('b').rows;
  m.act('a', { action: 'fill', id: buy.id, n: 2 });
  assert.equal(db.players.a.vault.plate, 0);
  assert.equal(db.players.b.vault.plate, 15);
  m.expire(buy.until + 1);
  assert.equal(db.players.b.credits, 345);
  assert.equal(db.players.a.credits, 661);
  assert.equal(m.book('a').rows.length, 0);
});
test('unfunded, fractional and non-owner order operations preserve escrow', () => {
  const { db, market: m } = fixture();
  for (const [side, n, price] of [
    ['buy', 1, 501],
    ['sell', 9, 1],
    ['sell', 0, 1],
    ['buy', 1, 0.5],
  ])
    m.act('a', { action: 'post', item: 'plate', side, n, price });
  assert.equal(db.marketOrders.length, 0);
  m.act('a', { action: 'post', item: 'plate', side: 'sell', n: 8, price: 400 });
  const id = db.marketOrders[0].id;
  for (const who of ['b', 'a']) m.act(who, { action: 'fill', id, n: 2 });
  m.act('b', { action: 'cancel', id });
  assert.equal(db.marketOrders[0].left, 8);
  m.act('a', { action: 'cancel', id });
  assert.equal(db.players.a.vault.plate, 8);
});
test('fees must be funded before escrow moves and remain paid after cancellation or expiry', () => {
  const { db, market: m } = fixture();
  for (const side of ['buy', 'sell']) {
    const funds = side === 'buy' ? 42 : 2;
    db.players.a.credits = funds;
    const post = { action: 'post', item: 'plate', side, n: 1, price: 41 };
    m.act('a', post);
    assert.equal(db.marketOrders.length, 0);
    assert.equal(db.players.a.vault.plate, 8);
    assert.equal(db.players.a.credits, funds);
    db.players.a.credits = 44;
    const before = Date.now();
    m.act('a', post);
    const [order] = db.marketOrders;
    const week = 7 * 24 * 60 * 60 * 1000;
    assert.ok(order.until >= before + week && order.until <= Date.now() + week);
    if (side === 'buy') m.act('a', { action: 'cancel', id: order.id });
    else {
      m.expire(order.until - 1);
      assert.equal(db.marketOrders.length, 1);
      m.expire(order.until);
    }
    assert.equal(db.players.a.credits, 41);
    assert.equal(db.players.a.vault.plate, 8);
    assert.equal(db.marketOrders.length, 0);
  }
});
test('buy-side fill tax carries across partial fills and restart, including legacy orders', () => {
  const { db, market: m } = fixture();
  db.marketOrders.push({
    id: 'legacy',
    owner: 'b',
    side: 'buy',
    item: 'plate',
    left: 4,
    price: 7,
    until: Date.now() + 1000,
  });
  const fill = { action: 'fill', id: 'legacy', n: 1 };
  m.act('a', { ...fill, minProceeds: 7 });
  assert.equal(db.marketOrders[0].left, 4);
  m.act('a', fill);
  assert.equal(db.players.a.credits, 506);
  const restored = JSON.parse(JSON.stringify(db));
  const next = tradingPost(
    S,
    restored,
    () => {},
    () => {},
  );
  next.act('a', fill);
  next.act('a', { ...fill, n: 2 });
  assert.equal(restored.players.a.credits, 526);
  assert.equal(restored.players.b.vault.plate, 12);
  assert.equal(restored.marketOrders.length, 0);
});
test('search, filters and sort are applied to the complete book before paging', () => {
  const { db, market: m } = fixture();
  for (let i = 1; i <= 23; i++) {
    db.marketOrders.push({
      id: String(i),
      owner: i === 1 ? 'a' : 'b',
      item: 'softBait',
      side: 'buy',
      price: i,
      left: i,
      until: 100 - i,
    });
  }
  db.marketOrders.push({ id: 'other', owner: 'a', item: 'plate', side: 'sell', price: 99, left: 1, until: 101 });
  assert.deepEqual(
    m.book('b', { category: 'Materials' }).rows.map(o => o.id),
    ['other'],
  );
  assert.equal(m.book('b', { category: 'Fishing', page: 1 }).rows.length, 3);
  const query = { search: '  SoFt  ', side: 'buy' };
  for (const sort of ['high', 'quantity', 'expiry', 'best']) {
    const book = m.book('a', { ...query, sort });
    assert.equal(book.pages, 2);
    assert.equal(book.rows[0].id, '23');
    assert.equal(m.book('a', { ...query, sort, page: 1 }).rows.length, 3);
  }
  for (const sort of ['low', 'newest']) assert.equal(m.book('a', { ...query, sort }).rows[0].id, '1');
  assert.equal(m.book('a', { ...query, mine: true }).rows[0].id, '1');
  assert.equal(m.book('a', { ...query, item: 'plate' }).rows.length, 0);
  assert.equal(m.book('a', { search: S.NAMES2.softBait || S.CRAFT.softBait.name }).pages, 2);
  assert.deepEqual(
    m.book('b', { orderId: '23' }).rows.map(o => o.id),
    ['23'],
  );
  assert.deepEqual(m.book('b', { orderId: 'closed' }).rows, []);
  const names = m.book('a', { sort: 'item' }).rows.map(o => S.NAMES2[o.item] || S.CRAFT[o.item].name);
  assert.deepEqual(
    names,
    [...names].sort((a, b) => a.localeCompare(b)),
  );
});
test('five paint tiers in each family and legacy palette ownership', () => {
  const owned = { hull: ['fighter'], wep: ['laser'], shd: ['adaptive'] };
  for (const key of Object.keys(S.PAINT_CASES)) {
    [0, 0.55, 0.83, 0.951, 0.991].forEach((r, i) => {
      const item = S.rollPaint(key, () => r),
        index = S.FINISHES[item].index;
      assert.equal(S.FINISHES[item].tier, i);
      assert.equal(S.PAINTS[index][2], item);
      const lo = { ...S.DEFLO, paint: index, trim: index, gearPaint: index };
      assert.equal(S.ownedLo(lo, owned).gearPaint, -1);
      assert.equal(S.ownedLo(lo, owned, [], [item]).gearPaint, index);
      assert.equal(S.ownedLo(lo, owned).paint, S.DEFLO.paint);
      assert.equal(S.ownedLo(lo, owned, [], [item]).trim, index);
    });
  }
  for (const gearPaint of [undefined, null, -1, 2.5, S.PAINTS.length]) {
    assert.equal(S.cleanLo({ gearPaint }).gearPaint, -1);
  }
  assert.equal(S.ownedLo({ gearPaint: 0 }, owned).gearPaint, 0);
  assert.equal(S.ownedLo({ ...S.DEFLO, paint: 21 }, owned).paint, 21);
});
test('all 40 extra paints are reachable in their family and keep saved palette positions stable', () => {
  assert.equal(S.PAINTS.length, 78);
  assert.equal(S.FINISHES.squadStencil.index, 37);
  assert.equal(S.FINISHES.salvageCase5.index, 36);
  const seen = new Set();
  const extra = Object.values(S.FINISHES).filter(p => p.index >= 38);
  assert.equal(new Set(extra.map(p => S.PAINTS[p.index][1])).size, 40);
  for (const family of Object.keys(S.PAINT_CASES)) {
    for (const roll of [0.1, 0.65, 0.9, 0.97, 0.995]) {
      for (let n = 0; n < 48; n++) {
        const draws = [roll, n / 48];
        const key = S.rollPaint(family, () => draws.shift());
        assert.equal(S.FINISHES[key].family, family);
        assert.ok(S.VAULT_KEYS.includes(key));
        seen.add(key);
      }
    }
  }
  assert.equal(seen.size, 55);
  for (const surface of ['matte', 'metal']) {
    let previous;
    for (let tier = 0; tier < 5; tier++) {
      const group = extra.filter(p => p.tier === tier && p.surface === surface);
      assert.equal(group.length, 4);
      const p = group[0];
      if (previous) {
        assert.ok(surface === 'matte' ? p.roughness > previous.roughness : p.roughness < previous.roughness);
        assert.ok(surface === 'matte' ? p.metalness < previous.metalness : p.metalness > previous.metalness);
      }
      previous = p;
    }
  }
});
test('rig bait changes luck, strain or wait without changing the base rig', () => {
  const rig = S.CRAFT.rig1.fx.fish;
  assert.ok(S.baitedRig(rig, 'prismBait').luck > rig.luck);
  assert.equal(S.baitedRig(rig, 'flashBait').waitScale, 0.4);
  assert.ok(S.baitedRig(rig, 'softBait').tens < rig.tens);
  assert.equal(S.baitedRig(rig, null), rig);
  assert.equal(rig.waitScale, undefined);
  assert.equal(
    S.baitedCatch('haven', 6, 0, 'peachBait', () => 0.1),
    'haven_peachskip',
  );
  assert.notEqual(
    S.baitedCatch('haven', 1, 0, 'peachBait', () => 0.1),
    'haven_peachskip',
  );
  for (const key of Object.keys(S.BAITS)) {
    assert.equal(S.CRAFT[key].yield, 10);
    assert.ok(S.VAULT_KEYS.includes(key));
  }
});

test('skimmed materials are searchable by exact name and must unload before sale', () => {
  for (const [item, name, category] of [
    ['gas_h2o', 'H2O', 'Bio & Cooking'],
    ['gas_nitrogen', 'Nitrogen', 'Bio & Cooking'],
    ['liquidNitrogen', 'Liquid Nitrogen', 'Materials'],
  ]) {
    const { db, market } = fixture();
    const { a, b } = db.players;
    a.vault[item] = b.vault[item] = 0;
    a.cargo = { [item]: 2 };
    const offer = { action: 'post', item, side: 'sell', n: 2, price: 10 };
    assert.match(market.act('a', offer), /insufficient stock/i);
    assert.equal(market.book('b').rows.length, 0);
    a.vault[item] = a.cargo[item];
    a.cargo[item] = 0;
    market.act('a', offer);
    const [order] = market.book('b', { search: name, category }).rows;
    assert.equal(order.item, item);
    assert.equal(a.vault[item], 0);
    market.act('b', { action: 'fill', id: order.id, n: 2 });
    assert.equal(b.vault[item], 2);
    assert.equal(market.book('a').rows.length, 0);
  }
});
