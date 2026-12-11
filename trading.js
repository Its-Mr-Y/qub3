// All escrow and pilot balances live in one store snapshot. Operations are synchronous.
const { randomUUID } = require('node:crypto');
const WEEK = 7 * 24 * 3600 * 1000;
const PAGE_SIZE = 20;
function tradingPost(S, db, save, ledger) {
  const orders = (db.marketOrders ||= []);
  const validUnits = n => Number.isSafeInteger(n) && n > 0 && n <= 10000;
  const changed = new Set();
  function transfer(owner, item, units, credits, action, id) {
    const pilot = db.players[owner];
    if (units) pilot.vault[item] += units;
    pilot.credits += credits;
    ledger(owner, action, { order: id, cr: credits, vault: { [item]: units } });
    changed.add(owner);
    save(owner);
  }
  function close(order, reason) {
    orders.splice(orders.indexOf(order), 1);
    const sale = order.side === 'sell';
    transfer(order.owner, order.item, sale ? order.left : 0, sale ? 0 : order.left * order.price, reason, order.id);
  }
  function expire(now = Date.now()) {
    for (const order of [...orders]) if (order.until <= now) close(order, 'market-expire');
  }
  function book(owner, query = {}) {
    const rows = orders.filter(
      o =>
        (!query.item || o.item === query.item) &&
        (!query.side || o.side === query.side) &&
        (!query.mine || o.owner === owner),
    );
    rows.sort(
      (a, b) =>
        a.side.localeCompare(b.side) ||
        (a.side === 'sell' ? a.price - b.price : b.price - a.price) ||
        a.until - b.until,
    );
    const pages = Math.max(1, Math.ceil(rows.length / PAGE_SIZE));
    const page = Math.min(pages - 1, Math.max(0, Math.floor(Number(query.page) || 0)));
    return {
      page,
      pages,
      rows: rows
        .slice(page * PAGE_SIZE, (page + 1) * PAGE_SIZE)
        .map(({ id, item, side, price, left, owner: maker, until }) => ({
          id,
          item,
          side,
          price,
          left,
          until,
          mine: maker === owner,
        })),
    };
  }
  function act(owner, msg) {
    const p = db.players[owner];
    if (msg.action === 'post') {
      const { item, side, price, n } = msg;
      if (
        !S.VAULT_KEYS.includes(item) ||
        !['buy', 'sell'].includes(side) ||
        !validUnits(n) ||
        !Number.isSafeInteger(price) ||
        price < 1 ||
        price > 1000000
      )
        return 'Choose a valid item, quantity and unit price.';
      if (orders.filter(o => o.owner === owner).length >= 24) return 'You already have 24 open orders.';
      if (side === 'sell' && p.vault[item] < n) return 'Insufficient stock in your vault.';
      if (side === 'buy' && p.credits < price * n) return 'Insufficient credits to fund this order.';
      const id = randomUUID();
      orders.push({ id, owner, item, side, price, left: n, until: Date.now() + WEEK });
      transfer(owner, item, side === 'sell' ? -n : 0, side === 'buy' ? -price * n : 0, 'market-post', id);
      return 'Order posted for seven days.';
    }
    const order = orders.find(o => o.id === msg.id);
    if (!order) return 'That order has closed.';
    if (msg.action === 'cancel' && order.owner === owner) {
      close(order, 'market-cancel');
      return 'Order cancelled. Remaining escrow returned.';
    }
    if (msg.action !== 'fill' || order.owner === owner) return 'Choose another pilot’s order to fill.';
    if (!validUnits(msg.n) || msg.n > order.left) return 'That quantity is no longer available.';
    const { item, price, id } = order;
    const buying = order.side === 'sell';
    const total = msg.n * price;
    if (buying && p.credits < total) return 'Insufficient credits.';
    if (!buying && p.vault[item] < msg.n) return 'Insufficient stock in your vault.';
    transfer(owner, item, buying ? msg.n : -msg.n, buying ? -total : total, 'market-fill', id);
    transfer(order.owner, item, buying ? 0 : msg.n, buying ? total : 0, 'market-settle', id);
    order.left -= msg.n;
    if (!order.left) orders.splice(orders.indexOf(order), 1);
    return 'Trade complete · ' + msg.n + ' units for ' + total + ' credits.';
  }
  return { act, book, expire, changed };
}
module.exports = { tradingPost };
