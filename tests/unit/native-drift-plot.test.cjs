const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const T = require('three');
const S = require('./shared.js')(T);
const NATIVE = require('./native-protocol.cjs');

const source = fs.readFileSync('server.js', 'utf8');
const dsStart = source.indexOf('const dockServices = new Set([');
const dsEnd = source.indexOf('function flushMarketChanges()', dsStart);
const wsStart = source.indexOf('function unloadBait(p) {');
const wsEnd = source.indexOf('function wsSend(ws, m) {', wsStart);
const hs = source.indexOf('function handle(c, m) {');
const he = source.indexOf("  if (m.t === 'mount') {", hs);
const ss = source.indexOf('function send(c, o) {');
const se = source.indexOf('  wsSend(c.ws', ss);
assert.ok(dsStart > 0 && dsEnd > dsStart);
assert.ok(wsStart > 0 && wsEnd > wsStart);
assert.ok(hs > 0 && he > hs);
assert.ok(ss > 0 && se > ss);

const handshake = (minor, capabilities) =>
  NATIVE.negotiate({ name: NATIVE.NAME, major: NATIVE.MAJOR, minor, ...(capabilities ? { capabilities } : {}) }, true)
    .protocol;

function makeHarness() {
  const frames = [];
  const saved = [];
  const ledgerEvents = [];
  const market = { expire() {}, changed: new Set(), act: () => 'ok', book: () => ({ rows: [] }) };
  const context = {
    NATIVE,
    S,
    own: (o, k) => Object.prototype.hasOwnProperty.call(o, k),
    itemName: k => S.NAMES2[k] || k,
    ledger: (tok, kind, detail) => ledgerEvents.push({ tok, kind, detail }),
    save: tok => saved.push(tok),
    pubProf: p => ({ callsign: p.callsign }),
    cgMsg: p => ({ t: 'cg', tradeSeq: p.tradeSeq, wreckTrip: !!p.wreckTrip, vault: { ...p.vault } }),
    market,
    flushMarketChanges() {},
    chatAllowed: () => true,
    frames,
  };
  vm.runInNewContext(
    `function send(c, o) {
      if (o.t === 'chat' && !chatAllowed(c)) return;
      ${source.slice(ss, se).split('\n').slice(2).join('\n')}
      frames.push(JSON.parse(JSON.stringify(o)));
    }
    ${source.slice(dsStart, dsEnd)}
    ${source.slice(wsStart, wsEnd)}
    ${source.slice(hs, he)}
    }
    this.handle = handle;`,
    context,
  );
  return {
    send(c, m) {
      frames.length = 0;
      context.handle(c, m);
      return frames.map(f => ({ ...f }));
    },
    saved,
    ledgerEvents,
  };
}

function makeClient(native, { sector = 'haven', alive = true, park = 0, wreckLead = 2, wreckTrip = false } = {}) {
  return {
    tok: 'tok-1',
    native,
    match: sector === null ? null : { sector },
    ship: alive === null ? null : { alive, park },
    prof: {
      callsign: 'Pilot',
      tradeSeq: 4,
      wreckTrip,
      vault: { wreckLead, salvageCase: 1, hunterGlow: 1 },
      finishes: [],
      fit: { tool: null },
      bait: null,
    },
  };
}

test('native client flying in a sector can plot a Drift wreck route like the browser client', () => {
  for (const [label, native] of [
    ['native 1.2', handshake(2)],
    ['native 1.3', handshake(3)],
    ['native 1.13', handshake(13)],
    ['browser', null],
  ]) {
    const h = makeHarness();
    const c = makeClient(native, { sector: 'haven', alive: true, park: 0 });
    const out = h.send(c, { t: 'workshopItem', action: 'plot', item: 'wreckLead', seq: 5 });
    assert.equal(c.prof.tradeSeq, 5, label);
    assert.equal(c.prof.wreckTrip, true, label);
    assert.equal(c.prof.vault.wreckLead, 1, label);
    assert.equal(out[0].t, 'note', label);
    assert.match(out[0].msg, /Route plotted\. Enter the Drift/, label);
    assert.equal(out[1].t, 'cg', label);
    assert.equal(out[1].wreckTrip, true, label);
    assert.equal(h.ledgerEvents.at(-1).kind, 'plot-wreck', label);
  }
});

test('station-correlation wraps in-flight wreck plotting with cid and cdone', () => {
  const h = makeHarness();
  const c = makeClient(handshake(13, ['station-correlation']), { sector: 'drift', alive: true, park: 0 });
  const out = h.send(c, { t: 'workshopItem', action: 'plot', item: 'wreckLead', seq: 5, cid: 'plot-7' });
  assert.deepEqual(
    out.map(f => [f.t, f.cid]),
    [
      ['note', 'plot-7'],
      ['cg', 'plot-7'],
      ['cdone', 'plot-7'],
    ],
  );
  assert.equal(c.prof.wreckTrip, true);
  assert.equal(c.cid, undefined);
});

test('in-flight exemption applies only to live sector wreckLead plot; all other undocked service ops stay refused', () => {
  const h = makeHarness();
  const native = handshake(13);

  // Dead, missing sector, or arena match (sector falsy) cannot plot while undocked.
  for (const badState of [
    { sector: 'haven', alive: false, park: 0 },
    { sector: '', alive: true, park: 0 },
    { sector: null, alive: null, park: 0 },
  ]) {
    const c = makeClient(native, badState);
    const out = h.send(c, { t: 'workshopItem', action: 'plot', item: 'wreckLead', seq: 5 });
    assert.equal(out[0].msg, 'Dock on the Hub ring to use station services.');
    assert.equal(c.prof.wreckTrip, false);
    assert.equal(c.prof.vault.wreckLead, 2);
  }

  // Other workshopItem actions/items remain refused while undocked in sector.
  for (const msg of [
    { t: 'workshopItem', action: 'unlock', item: 'hunterGlow', seq: 5 },
    { t: 'workshopItem', action: 'identify', item: 'salvageCase', seq: 5 },
    { t: 'workshopItem', action: 'plot', item: 'salvageCase', seq: 5 },
    { t: 'workshopItem', action: 'unloadBait', seq: 5 },
  ]) {
    const c = makeClient(native, { sector: 'haven', alive: true, park: 0 });
    const out = h.send(c, msg);
    assert.equal(out[0].msg, 'Dock on the Hub ring to use station services.', JSON.stringify(msg));
    assert.equal(c.prof.tradeSeq, 4);
  }

  // Every other serviceOperation remains refused while undocked (even in Hub or Haven flight).
  for (const op of NATIVE.serviceOperations) {
    if (op === 'workshopItem') continue;
    const c = makeClient(native, { sector: 'haven', alive: true, park: 0 });
    const out = h.send(c, { t: op, seq: 5 });
    assert.equal(out[0].msg, 'Dock on the Hub ring to use station services.', op);
  }

  // Minor 1 native clients without hub-services remain blocked by NATIVE.allows.
  const minor1 = makeClient(handshake(1), { sector: 'haven', alive: true, park: 0 });
  const refused = h.send(minor1, { t: 'workshopItem', action: 'plot', item: 'wreckLead', seq: 5 });
  assert.match(refused[0].msg, /Hub flight only/);
  assert.equal(minor1.prof.wreckTrip, false);
});
