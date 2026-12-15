'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const S = require('../../../shared.js')(require('three'));
const { tradingPost } = require('../../../trading.js');
const root = path.resolve(__dirname, '../../..');

test('unchanged browser cumulative-tax floor matches bounded native quote cases', () => {
  const rows = [
    [1, 1, 0, 0],
    [1, 1, 1, 1],
    [1, 1, 19, 1],
    [1, 1, 20, 0],
    [3, 7, 19, 20],
    [9, 2, 19, 17],
    [1000000, 10000, 77, 9500000000],
  ];
  for (const [price, n, previous, floor] of rows) assert.equal(price * n - S.marketTax(price * n, previous), floor);
  const browser = fs.readFileSync(path.join(root, 'public/_market.js'), 'utf8');
  assert.match(browser, /minProceeds: order\.side === 'buy' \? gross - S\.marketTax\(gross, order\.filledGross\)/);
  const ui = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/StationUI.cs'), 'utf8');
  assert.match(ui, /Station\.QuoteFill\(order, validUnits \? n : 0,/);
  assert.match(ui, /Send\(quote\.Request\)/);
  assert.match(ui, /"Sell now · receive " \+ quote\.Proceeds\.ToString\("N0"\)/);
  assert.match(ui, /\+ " cr \(" \+ quote\.Tax\.ToString\("N0"\) \+ " cr tax\)"/);
  assert.doesNotMatch(ui, /Act\("postOrder", "action", "fill", "id", id, "n", n\)/);
});

test('actual tradingPost rejects changed buy-fill payout; no-floor negative sells for zero', () => {
  const db = {
    players: { maker: { credits: 100, vault: { scrap: 0 } }, seller: { credits: 0, vault: { scrap: 21 } } },
  };
  const ledger = [];
  const market = tradingPost(
    S,
    db,
    () => {},
    (...args) => ledger.push(args),
  );
  assert.match(market.act('maker', { action: 'post', side: 'buy', item: 'scrap', price: 1, n: 21 }), /Order posted/);
  const id = market.book('seller').rows[0].id;
  assert.equal(market.act('seller', { action: 'fill', id, n: 19 }), 'Sold for 18 cr after 1 cr tax.');
  const observed = market.book('seller').rows[0];
  const floor = observed.price - S.marketTax(observed.price, observed.filledGross);
  assert.equal(observed.filledGross, 19);
  assert.equal(floor, 1);
  assert.equal(market.act('seller', { action: 'fill', id, n: 1 }), 'Sold for 1 cr after 0 cr tax.');
  const before = { stock: db.players.seller.vault.scrap, credits: db.players.seller.credits, ledgers: ledger.length };
  assert.equal(
    market.act('seller', { action: 'fill', id, n: 1, minProceeds: floor }),
    'The payout changed. Review the updated order.',
  );
  assert.deepEqual(
    { stock: db.players.seller.vault.scrap, credits: db.players.seller.credits, ledgers: ledger.length },
    before,
  );
  assert.equal(market.act('seller', { action: 'fill', id, n: 1 }), 'Sold for 0 cr after 1 cr tax.');
  assert.equal(db.players.seller.vault.scrap, before.stock - 1);
  assert.equal(db.players.seller.credits, before.credits);
});
