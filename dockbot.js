// Hub Market: a read-only view of Exchange liquidity and an independent NPC till.
// Never call tradingPost.act/expire here. Escrow and the listing tax belong to pilots.
'use strict';
const { randomUUID } = require('node:crypto');
const WEEK = 7 * 24 * 3600 * 1000;
const SEASON = 60_000;
const TTL = 30_000;
const MAX_UNITS = 250,
  MAX_COST = 10_000;
const FISH_LIMIT = 10_000,
  FISH_CREDITS = 1_000_000;
const count = n => Number.isSafeInteger(n) && n >= 0;

// Deliberately NOT S.RAW: even Lumen is Mining 10. One lot is a small workshop
// refill, not a single unit of dust. Price anchors in cr; see docs/hub-market.md.
const STOCK = {
  ferrite: { kind: 'ore', lot: 25, min: 5, floor: 5, cap: 32, use: '5 ore → 1 plate. 2 plates → Fishing Rig I.' },
  scrap: { kind: 'salvage', lot: 10, min: 2, floor: 8, cap: 48, use: '10 Scrap + 15 plates → Cargo Pod I.' },
  circuitry: {
    kind: 'salvage',
    lot: 4,
    min: 2,
    floor: 24,
    cap: 120,
    use: '4 Circuitry + 6 lenses → Shield Booster I.',
  },
};

// Craft grants the actual module AND a bonus gear roll. Prevent recycling that roll
// for more than the raw value of a recipe which can be purchased entirely here.
// Stamp the roll at creation, not by owner: player transfers cannot erase the limit.
function craftSalvageLimit(S, recipe) {
  let limit = 0;
  for (const [key, n] of Object.entries(recipe.cost)) {
    const r = S.REFINE[key];
    const raw = r ? r.from : key;
    if (!Object.hasOwn(STOCK, raw)) return undefined;
    limit += n * (r ? r.n : 1) * S.VALUE[raw];
  }
  return limit;
}

// Never quote from a truncated sample. Normal work is linear in live orders;
// the Exchange permits 24 listings per pilot. Fail closed on an oversized store.
function priceSheet(S, db, owner, now, accounts = false) {
  const orders = db.marketOrders;
  if (!Array.isArray(orders) || orders.length > 48_000) return null;
  const seen = new Set(),
    duplicates = new Set();
  for (const order of orders) {
    if (seen.has(order?.id)) duplicates.add(order?.id);
    seen.add(order?.id);
  }
  const books = new Map(Object.keys(STOCK).map(k => [k, new Map()]));
  const pilot = db.players[owner];
  // Do not use display names, IPs, or the tester invite as a proxy for identity.
  // One pilot per account. Index only the tokens in this snapshot, never a scan
  // of all accounts per order. Disabled/ambiguous links are not market makers.
  const linked = new Map();
  if (orders.length && db.accounts) {
    const tokens = new Set(orders.map(o => o?.owner));
    let visited = 0;
    for (const id in db.accounts) {
      if (++visited > 100_000) return null;
      const a = db.accounts[id];
      if (a?.pilot && tokens.has(a.pilot))
        linked.set(a.pilot, !linked.has(a.pilot) && !a.disabled && a.id === id ? a : null);
    }
  }
  for (const o of orders) {
    const book = books.get(o?.item);
    if (!book || o.owner === owner || typeof o.owner !== 'string' || !o.owner || !Object.hasOwn(db.players, o.owner))
      continue;
    const maker = db.players[o.owner];
    if (!maker?.vault || maker === pilot || (maker.steam && maker.steam === pilot.steam)) continue;
    const link = linked.get(o.owner);
    if (
      link === null ||
      (link?.steam && link.steam !== maker.steam) ||
      (accounts && !link && !(maker.steam && db.steam?.[maker.steam] === o.owner))
    )
      continue;
    const spec = STOCK[o.item];
    // Seven-day expiry is written by the server. Ignore the first minute to make
    // post/quote/cancel ineffective. Ignore stale, broken, tiny and extortionate rows.
    if (
      typeof o.id !== 'string' ||
      !o.id.trim() ||
      o.id.length > 64 ||
      duplicates.has(o.id) ||
      !count(o.until) ||
      o.until <= now ||
      o.until > now + WEEK - SEASON ||
      !count(o.left) ||
      o.left < spec.min ||
      o.left > 10_000 ||
      !count(o.price) ||
      o.price < 1 ||
      o.price > spec.cap / 2 ||
      (o.side !== 'sell' && o.side !== 'buy') ||
      (o.filledGross !== undefined &&
        (!count(o.filledGross) ||
          o.filledGross % o.price !== 0 ||
          o.filledGross / o.price + o.left > 10_000 ||
          (o.side === 'sell' && o.filledGross)))
    )
      continue;
    // Each account has one pilot. Collapse any linked Steam alias as well.
    const key = maker.steam ? 's:' + maker.steam : 'p:' + o.owner;
    if (!book.has(key)) book.set(key, { bids: 0, sales: [] });
    const depth = book.get(key);
    if (o.side === 'sell') depth.sales.push(o);
    else if (o.price > Math.max(1, Math.floor(S.VALUE[o.item] * 0.4))) depth.bids += o.left;
  }
  const sheet = {};
  for (const [item, makers] of books) {
    const { lot, floor, cap } = STOCK[item];
    const target = 6 * lot;
    const buckets = Array(cap / 2 + 1).fill(0);
    let demand = 0;
    for (const { bids, sales } of makers.values()) {
      demand = Math.min(target, demand + Math.min(2 * lot, bids));
      let room = 2 * lot;
      // At most 24 rows per maker normally. Sort our own references, not the book.
      for (const o of sales.sort((a, b) => a.price - b.price)) {
        const units = Math.min(room, o.left);
        buckets[o.price] += units;
        room -= units;
        if (!room) break;
      }
    }
    let units = 0,
      savings = 0;
    for (let price = 1; price < buckets.length && units < target; price++) {
      const n = Math.min(target - units, buckets[price]);
      savings += n * (cap - Math.max(floor, Math.ceil((price * 5) / 4)));
      units += n;
    }
    // Even at full depth, charge >=125% of competing asks on average. Funded
    // demand can claw back up to a quarter of the discount, never lift the bid.
    const ask = cap - Math.floor((savings * (4 * target - demand)) / (4 * target * target));
    const base = Math.max(1, Math.floor(S.VALUE[item] * 0.4));
    const bid = base - Math.floor((base * demand) / (3 * target));
    const supply = !units ? 'empty' : units < target ? 'thin' : 'normal';
    const reason = !units
      ? `No qualifying sellers. Ceiling: ${cap} cr.`
      : (units < target ? 'Thin supply. Scarcity markup.' : 'Deep supply. Competition discount.') +
        (demand ? ' Pilot bids compete.' : '');
    sheet[item] = { ask, bid, supply, reason };
  }
  return sheet;
}

function board(S, p, sheet) {
  if (!sheet || !count(p.credits) || !count(p.tradeSeq) || !count(p.tradeSeq + 1)) return null;
  const rows = [];
  let fishCount = 0,
    fishTotal = 0;
  for (const [item, { kind, use }] of Object.entries(STOCK)) {
    const stock = p.vault[item];
    if (!count(stock)) return null;
    const { ask, bid } = sheet[item];
    rows.push({
      item,
      name: S.NAMES2[item],
      kind,
      use,
      stock,
      ...sheet[item],
      maxBuy: Math.min(MAX_UNITS, Math.floor(Math.min(MAX_COST, p.credits) / ask), Number.MAX_SAFE_INTEGER - stock),
      maxSell: Math.min(MAX_UNITS, stock, Math.floor((Number.MAX_SAFE_INTEGER - p.credits) / bid)),
    });
  }
  for (const item of S.FISH_KEYS) {
    const stock = p.vault[item];
    if (!count(stock)) return null;
    if (!stock) continue;
    const bid = S.fishPrice(item);
    fishCount += stock;
    fishTotal += stock * bid;
    if (!count(fishCount) || !count(fishTotal)) return null;
    rows.push({
      item,
      name: S.FISH[item].n,
      kind: 'fish',
      stock,
      ask: 0,
      bid,
      supply: 'fixed',
      use: 'Your fish log keeps this catch.',
      reason: 'Fixed payout · 40% of reference value.',
      maxBuy: 0,
      maxSell: Math.min(
        stock,
        FISH_LIMIT,
        Math.floor(Math.min(FISH_CREDITS, Number.MAX_SAFE_INTEGER - p.credits) / bid),
      ),
    });
  }
  return {
    seq: p.tradeSeq,
    credits: p.credits,
    rows,
    fishCount,
    fishTotal,
    canSellAll: fishCount > 0 && fishCount <= FISH_LIMIT && fishTotal <= FISH_CREDITS && count(p.credits + fishTotal),
  };
}

// Compare the actual species vector, not just the number or value of fish.
function settlement(m, quoted, live) {
  const { side, item, n } = m;
  if (
    !live ||
    !count(n) ||
    !n ||
    (side !== 'buy' && side !== 'sell') ||
    live.seq !== quoted.seq ||
    live.credits !== quoted.credits ||
    m.seq !== live.seq + 1
  )
    return null;
  // Bio payouts and legacy fish sales can change the displayed balance/stock
  // without moving tradeSeq. Reject even a same-count swap between species.
  if (
    live.rows.length !== quoted.rows.length ||
    live.rows.some((r, i) => r.item !== quoted.rows[i].item || r.stock !== quoted.rows[i].stock)
  )
    return null;
  if (item === 'all') {
    if (side !== 'sell' || !quoted.canSellAll || !live.canSellAll || n !== live.fishCount || n !== quoted.fishCount)
      return null;
    const vault = {};
    for (const [i, row] of live.rows.entries()) {
      if (row.kind !== 'fish') continue;
      if (quoted.rows[i].bid !== row.bid) return null;
      vault[row.item] = -row.stock;
    }
    return { name: 'All fish', unit: 0, cr: live.fishTotal, stock: 0, vault };
  }
  const row = live.rows.find(q => q.item === item),
    old = quoted.rows.find(q => q.item === item);
  if (!row || !old || old.stock !== row.stock) return null;
  const buy = side === 'buy',
    price = buy ? 'ask' : 'bid',
    max = buy ? 'maxBuy' : 'maxSell';
  if (n > row[max] || n > old[max] || old[price] !== row[price] || old.supply !== row.supply) return null;
  const units = buy ? n : -n;
  return {
    name: row.name,
    unit: row[price],
    cr: -units * row[price],
    stock: row.stock + units,
    vault: { [item]: units },
  };
}

// Only server-created receipt fields go back across the wire, even on reload.
function lastReceipt(S, p) {
  if (!p.lastDockTrade) return null;
  const { id, seq, side, item, n, unit, total, credits, stock } = p.lastDockTrade;
  const all = item === 'all',
    material = typeof item === 'string' && Object.hasOwn(STOCK, item);
  if (
    typeof id !== 'string' ||
    !/^[0-9a-f-]{36}$/.test(id) ||
    !count(seq) ||
    seq < 1 ||
    seq > p.tradeSeq ||
    (!material && !all && !S.FISH_KEYS.includes(item)) ||
    (side !== 'sell' && !(material && side === 'buy')) ||
    ![n, unit, total, credits, stock].every(count) ||
    !n ||
    !total ||
    n > (material ? MAX_UNITS : FISH_LIMIT) ||
    total > (material ? MAX_COST : FISH_CREDITS) ||
    (all ? unit || stock : total !== unit * n)
  )
    return null;
  return {
    id,
    seq,
    side,
    item,
    name: all ? 'All fish' : material ? S.NAMES2[item] : S.FISH[item].n,
    n,
    unit,
    total,
    credits,
    stock,
  };
}

function ownsPilot(db, c, accounts, now) {
  if (!c.tok || db.players[c.tok] !== c.prof || !c.prof || c.ship?.human !== c || c.ship.tok !== c.tok) return false;
  if (!c.acct) return c.steam ? db.steam[c.steam] === c.tok && c.prof.steam === c.steam : !accounts && !c.prof.steam;
  const session = db.sessions[c.sess];
  return (
    db.accounts[c.acct.id] === c.acct &&
    !c.acct.disabled &&
    c.acct.pilot === c.tok &&
    session?.a === c.acct.id &&
    count(session.exp) &&
    session.exp > now
  );
}

function dockbot(S, db, save, ledger, accounts = false) {
  return function act(c, m, now = Date.now(), elapsed = performance.now()) {
    const p = c.prof,
      op = m.t === 'dockQuote' ? 'quote' : 'trade';
    const reply = (ok, msg, data) => ({ t: 'dockMarket', op, ok, msg, ...data });
    const current = () => board(S, p, priceSheet(S, db, c.tok, now, accounts));
    const pending = c.dockQuote;
    c.dockQuote = null; // superseded, consumed or rejected. Never retry automatically.
    if (op === 'quote') {
      if (!c.quoteWindow || now - c.quoteWindow.at >= 1000) c.quoteWindow = { at: now, n: 0 };
      if (++c.quoteWindow.n > 12) return reply(false, 'Too many quotes. Refresh in a second.');
      const terms = current();
      if (!terms) return reply(false, 'Market unavailable. Check your vault and refresh.');
      const offer = { id: randomUUID(), ttlMs: TTL, ...terms };
      c.dockQuote = { offer, at: now, elapsed, tok: c.tok, ship: c.ship, spawn: c.ship.spawnN, match: c.match };
      const last = lastReceipt(S, p);
      return reply(true, 'Dockbot · prices held for review, rechecked at trade.', { offer, ...(last ? { last } : {}) });
    }
    if (
      !pending ||
      pending.tok !== c.tok ||
      pending.ship !== c.ship ||
      pending.spawn !== c.ship.spawnN ||
      pending.match !== c.match ||
      pending.offer.id !== m.quote ||
      // Wall time covers suspend, elapsed time covers clock correction. Expire
      // on the first limit; neither clock can extend an offer on its own.
      elapsed < pending.elapsed ||
      elapsed - pending.elapsed >= TTL ||
      now < pending.at ||
      now - pending.at >= TTL
    )
      return reply(false, 'Quote expired or already used. Refresh and check your last receipt.');
    const deal = settlement(m, pending.offer, current());
    if (!deal)
      return reply(false, 'Terms or inventory changed, or invalid quantity. Nothing traded. Refresh to review.');
    // Synchronous, after all preconditions. One pilot snapshot contains both legs,
    // the sequence and a bounded recovery receipt. No changes to cargo or the log of catches.
    for (const [key, delta] of Object.entries(deal.vault)) p.vault[key] += delta;
    p.credits += deal.cr;
    p.tradeSeq++;
    const { side, item, n } = m;
    const receipt = (p.lastDockTrade = {
      id: m.quote,
      seq: p.tradeSeq,
      side,
      item,
      name: deal.name,
      n,
      unit: deal.unit,
      total: Math.abs(deal.cr),
      credits: p.credits,
      stock: deal.stock,
    });
    ledger(c.tok, 'dock-' + side, { quote: m.quote, seq: p.tradeSeq, cr: deal.cr, vault: deal.vault });
    save(c.tok);
    return reply(true, `${side === 'buy' ? 'Bought' : 'Sold'} ${n} × ${deal.name} for ${receipt.total} cr.`, {
      receipt,
    });
  };
}
module.exports = { dockbot, priceSheet, craftSalvageLimit, ownsPilot };
