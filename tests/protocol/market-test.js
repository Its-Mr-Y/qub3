const fs = require('node:fs');
const assert = require('node:assert/strict');
const { once } = require('node:events');
const WebSocket = require('ws');
const S = require('./shared')(require('three'));
const a = '01'.repeat(24),
  b = '02'.repeat(24);
if (process.argv[2] === '--seed') {
  const pilot = name => ({
    callsign: name,
    named: true,
    tutDone: true,
    credits: 1000,
    priceV: 1,
    fitMoved: 1,
    fit: { tool: 'rig1' },
    skills: { engineering: S.XP_AT[name === 'Miner' ? 4 : 5] },
    vault: {
      plate: name === 'Miner' ? 1 : 5,
      ferrite: S.REFINE.plate.n,
      softBait: 60,
      flashBait: 10,
      scrap: 15,
      mineralCase: 2,
      wreckLead: 2,
      mineralPigment: 2,
      pearlPigment: 2,
      lens: 1,
    },
    lo: S.DEFLO,
  });
  fs.writeFileSync(process.argv[3], JSON.stringify({ players: { [a]: pilot('Miner'), [b]: pilot('Angler') } }));
  process.exit(0);
}
async function connect(token) {
  const ws = new WebSocket(process.env.URL),
    messages = [];
  ws.on('message', raw => messages.push(JSON.parse(raw)));
  await once(ws, 'open');
  async function request(packet, accept) {
    const start = messages.length;
    ws.send(JSON.stringify(packet));
    for (let i = 0; i < 150; i++) {
      const found = messages.slice(start).find(accept);
      if (found) return found;
      await new Promise(r => setTimeout(r, 25));
    }
    throw Error('Missing response to ' + packet.t + ' ' + (packet.action || ''));
  }
  const welcome = await request({ t: 'hello', token }, x => x.t === 'welcome');
  await request({ t: 'sector' }, x => x.t === 'match' && x.mode === 'hub');
  const flightRequests = [
    { t: 'lo', lo: { hull: 'frigate' } },
    { t: 'buy' },
    { t: 'upgrade' },
    { t: 'refine' },
    { t: 'craft' },
    { t: 'fit' },
    { t: 'mount' },
    { t: 'sell' },
    { t: 'postBook' },
    { t: 'postOrder' },
    { t: 'workshopItem', action: 'identify' },
  ];
  for (const packet of flightRequests) {
    const denial = await request(packet, m => m.t === 'note');
    assert.match(denial.msg, /Dock on the Hub ring/);
  }
  await require('./dock-pilot.cjs').parkProtocol(request, token === a ? 0 : 1);
  let seq = welcome.prof.tradeSeq;
  return {
    ws,
    request,
    profile: welcome.prof,
    act: (t, fields) => {
      const n = ++seq;
      return request({ t, seq: n, ...fields }, x => x.t === 'cg' && x.tradeSeq === n);
    },
    book: () => request({ t: 'postBook' }, x => x.t === 'orderBook'),
    close: async () => {
      ws.close();
      await once(ws, 'close');
    },
  };
}
(async () => {
  let seller = await connect(a);
  assert.deepEqual(seller.profile.owned.trails, []);
  assert.equal(seller.profile.lo.trail, '');
  const low = await seller.request({ t: 'craft', item: 'ionBlue' }, x => x.t === 'note');
  assert.match(low.msg, /Engineering 5/);
  let state = await seller.act('workshopItem', { action: 'loadBait', item: 'softBait', n: 50 });
  assert.equal(state.bait.n, 50);
  assert.equal(state.vault.softBait, 10);
  for (const item of ['softBait', 'flashBait']) {
    state = await seller.act('workshopItem', { action: 'loadBait', item, n: 1 });
    assert.equal(state.bait.n, 50);
    assert.equal(state.vault[item], 10);
  }
  state = await seller.request({ t: 'fit', slot: 'tool', item: '' }, x => x.t === 'cg' && x.fit.tool === null);
  assert.equal(state.bait, null);
  assert.equal(state.vault.softBait, 60);
  state = await seller.act('workshopItem', { action: 'identify', item: 'mineralCase' });
  const paint = Object.keys(S.FINISHES).find(k => state.vault[k] > 0);
  assert.ok(paint);
  assert.equal(state.vault.mineralCase, 1);
  state = await seller.request(
    { t: 'workshopItem', seq: state.tradeSeq, action: 'identify', item: 'mineralCase' },
    x => x.t === 'cg',
  );
  assert.equal(state.vault.mineralCase, 1);
  state = await seller.act('postOrder', { action: 'post', side: 'sell', item: paint, n: 1, price: 125 });
  const sale = (await seller.book()).rows[0];
  await seller.close();
  const buyer = await connect(b);
  const colors = Object.keys(S.TRAIL_RECIPES);
  assert.equal(colors.length, 6);
  const unowned = await buyer.request({ t: 'lo', lo: { ...S.DEFLO, trail: colors[0] } }, x => x.t === 'prof');
  assert.equal(unowned.prof.lo.trail, '');
  for (const [i, id] of colors.entries()) {
    if (i === 5) {
      const missing = await buyer.request({ t: 'craft', item: id }, x => x.t === 'note');
      assert.match(missing.msg, /1 Ferrite plate/);
      await buyer.request({ t: 'refine', r: 'plate', n: 1 }, x => x.t === 'cg' && x.vault.plate === 1);
    }
    const made = await buyer.request({ t: 'craft', item: id }, x => x.t === 'prof');
    assert.equal(made.prof.vault.plate, Math.max(0, 4 - i));
    assert.deepEqual(made.prof.owned.trails, colors.slice(0, i + 1));
    assert.equal(made.prof.lo.trail, '');
    const repeat = await buyer.request({ t: 'craft', item: id }, x => x.t === 'note');
    assert.match(repeat.msg, /already unlocked/);
  }
  state = await buyer.act('postOrder', { action: 'fill', id: sale.id, n: 1 });
  assert.equal(state.credits, 875);
  assert.equal(state.vault[paint], 1);
  state = await buyer.act('workshopItem', { action: 'unlock', item: paint });
  assert.equal(state.vault[paint], 0);
  assert.ok(state.finishes.includes(paint));
  state = await buyer.act('postOrder', { action: 'post', item: 'scrap', side: 'buy', n: 10, price: 5 });
  assert.equal(state.credits, 822);
  const buy = (await buyer.book()).rows[0];
  await buyer.close();
  seller = await connect(a);
  assert.equal(seller.profile.credits, 1118);
  state = await seller.act('postOrder', { action: 'fill', id: buy.id, n: 4 });
  assert.equal(state.credits, 1137);
  assert.equal(state.vault.scrap, 11);
  const again = await connect(b);
  assert.equal(again.profile.vault.scrap, 19);
  state = await again.act('postOrder', { action: 'cancel', id: buy.id });
  assert.equal(state.credits, 852);
  const deadline = Date.now() + 5000;
  while (Date.now() < deadline) {
    const db = JSON.parse(fs.readFileSync(process.env.QUB3_DATA));
    if (db.players[b].credits === 852 && db.marketOrders?.length === 0 && db.players[a].credits === 1137) break;
    await new Promise(r => setTimeout(r, 100));
  }
  const db = JSON.parse(fs.readFileSync(process.env.QUB3_DATA));
  assert.equal(db.players[a].credits, 1137);
  assert.equal(db.players[b].credits, 852);
  assert.deepEqual(db.marketOrders, []);
  state = await again.request({ t: 'craft', item: 'pearlCase3' }, x => x.t === 'cg' && x.vault.pearlPigment === 0);
  assert.ok(state.vault.pearlCase3 >= 1);
  const index = S.FINISHES[paint].index;
  const fitted = await again.request(
    { t: 'lo', lo: { ...S.DEFLO, paint: index, trim: index, gearPaint: index, trail: 'irisViolet' } },
    x => x.t === 'prof',
  );
  assert.equal(fitted.prof.lo.trim, index);
  assert.equal(fitted.prof.lo.paint, index);
  const undock = await seller.request({ t: 'postBook' }, m => m.t === 'm' && m.park);
  await seller.request(
    { t: 'in', sp: undock.sp, c: [[undock.ack + 1, 0, 0, 0, 0, 0, 0, false, 0]] },
    m => m.t === 'm' && !m.park,
  );
  const locked = await seller.request({ t: 'postBook' }, m => m.t === 'note');
  assert.match(locked.msg, /Dock/);
  state = await seller.act('workshopItem', { action: 'plot', item: 'wreckLead' });
  assert.equal(state.wreckTrip, true);
  assert.equal(state.vault.wreckLead, 1);
  state = await seller.act('workshopItem', { action: 'plot', item: 'wreckLead' });
  assert.equal(state.vault.wreckLead, 1);
  const note = await seller.request(
    { t: 'tp', p: S.SECTORS.hub.gates.find(g => g.to === 'drift').p },
    x => x.t === 'note' && x.msg.includes('Coordinates resolved'),
  );
  assert.ok(note);
  const denied = await seller.request({ t: 'postBook' }, x => x.t === 'note');
  assert.match(denied.msg, /Hub/);
  await seller.close();
  await again.close();
  const reconnected = await connect(b);
  assert.equal(reconnected.profile.lo.gearPaint, index);
  assert.equal(reconnected.profile.lo.trail, 'irisViolet');
  assert.deepEqual(reconnected.profile.owned.trails, colors);
  const restored = await reconnected.request(
    { t: 'lo', lo: { ...reconnected.profile.lo, trail: '' } },
    x => x.t === 'prof',
  );
  assert.equal(restored.prof.lo.trail, '');
  assert.equal(restored.prof.vault.plate, 0);
  assert.deepEqual(restored.prof.owned.trails, colors);
  await reconnected.close();
  console.log(
    'PASS funded and item escrow, offline settlement, partial fill, replay, learned paint and physical rig capacity',
  );
})().catch(e => {
  console.error(e);
  process.exit(1);
});
