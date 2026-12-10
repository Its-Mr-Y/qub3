// store.js: loading, safe writes, change tracking with the full sweep as a safety net, verify mode, and the ledger.
'use strict';
const test = require('node:test'),
  assert = require('node:assert/strict'),
  fs = require('node:fs'),
  os = require('node:os'),
  path = require('node:path');
const { createStore, StoreRefusal, SAVE_DELAY_MS, LEDGER_DELAY_MS } = require('./store.js');

function fixture(t, options = {}) {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-store-')),
    file = path.join(dir, 'qub3.json'),
    logs = [],
    live = new Set();
  t.after(() => fs.rmSync(dir, { recursive: true, force: true }));
  if (options.initial !== undefined)
    fs.writeFileSync(file, typeof options.initial === 'string' ? options.initial : JSON.stringify(options.initial));
  const make = (extra = {}) =>
    createStore({
      file,
      ledgerFile: path.join(dir, 'ledger.jsonl'),
      log: (...a) => logs.push(a.join(' ')),
      defaults: { players: {}, bots: null, steam: {}, bans: {} },
      livePlayers: () => live,
      label: tok => 'pid-' + tok,
      sweepMs: Infinity, // timed writes never sweep unless a test asks
      ...options.store,
      ...extra,
    });
  const read = () => JSON.parse(fs.readFileSync(file, 'utf8'));
  return { dir, file, logs, live, make, read };
}
const pilots = {
  a: { callsign: 'Ace', credits: 10 },
  b: { callsign: 'Bee', credits: 20 },
  c: { callsign: 'Cee', credits: 30 },
};

test('load: a missing file starts fresh with the defaults', t => {
  const f = fixture(t),
    store = f.make();
  assert.equal(store.load(), 0);
  assert.deepEqual(store.data, { players: {}, bots: null, steam: {}, bans: {} });
  assert.match(f.logs.join('\n'), /no data file yet/);
});

test('load: an unreadable or non-QUB3 save is refused and copied aside, unless allowFresh', t => {
  for (const bad of ['{"players":{"a":', '', '[]', '{"players":[]}', '{"players":{"a":null}}', '{}']) {
    const f = fixture(t, { initial: bad });
    assert.throws(() => f.make().load(), StoreRefusal);
    assert.equal(fs.readFileSync(f.file, 'utf8'), bad, 'the save is left untouched');
    assert.equal(fs.readFileSync(f.file + '.corrupt', 'utf8'), bad, 'a copy is kept aside');
    const fresh = f.make({ allowFresh: true });
    assert.equal(fresh.load(), 0);
    assert.deepEqual(fresh.data.players, {});
  }
});

test('saveNow writes exactly JSON.stringify of the save, through a temp file, keeping .prev', t => {
  const f = fixture(t, { initial: { players: structuredClone(pilots), steam: {}, bans: {}, todo: { items: [] } } }),
    store = f.make();
  assert.equal(store.load(), 3);
  store.data.accounts = { x: { user: 'u' } };
  store.data.skipped = undefined; // JSON.stringify drops undefined values; so must the assembled save
  assert.equal(store.saveNow(), true);
  assert.equal(fs.readFileSync(f.file, 'utf8'), JSON.stringify(store.data));
  assert.deepEqual(JSON.parse(fs.readFileSync(f.file + '.prev', 'utf8')).players, pilots);
  assert.ok(!fs.existsSync(f.file + '.tmp'));
});

test('a write never replaces saved pilots with an empty list', t => {
  const f = fixture(t, { initial: { players: structuredClone(pilots) } }),
    store = f.make();
  store.load();
  for (const k of Object.keys(store.data.players)) delete store.data.players[k];
  assert.equal(store.saveNow(), false);
  assert.deepEqual(f.read().players, pilots);
  assert.match(f.logs.join('\n'), /save skipped: would replace 3 saved pilots with none/);
});

test('a timed write re-serializes marked and in-play pilots and reuses the cache for the rest', t => {
  t.mock.timers.enable({ apis: ['setTimeout'] });
  const f = fixture(t, { initial: { players: structuredClone(pilots) } }),
    store = f.make();
  store.load();
  store.saveNow(); // fills the cache
  const P = store.data.players;
  P.a.credits = 11; // marked
  P.b.credits = 21; // in play
  f.live.add('b');
  P.c.credits = 31; // offline and not marked: a missing mark
  P.d = { callsign: 'Dee', credits: 40 }; // new pilots are always serialized
  store.save('a');
  t.mock.timers.tick(SAVE_DELAY_MS);
  const saved = f.read().players;
  assert.equal(saved.a.credits, 11);
  assert.equal(saved.b.credits, 21);
  assert.equal(saved.d.credits, 40);
  assert.equal(saved.c.credits, 30, 'an unmarked offline change waits for the sweep');
  assert.equal(store.stats().lastSerialized, 3);
  // b left play: it is still re-serialized once more (changes made just before leaving are kept)
  f.live.clear();
  P.b.credits = 22;
  store.save();
  t.mock.timers.tick(SAVE_DELAY_MS);
  assert.equal(f.read().players.b.credits, 22);
  // the sweep (and shutdown) catches the missing mark and reports it once
  store.saveNow();
  assert.equal(f.read().players.c.credits, 31);
  assert.equal(fs.readFileSync(f.file, 'utf8'), JSON.stringify(store.data));
  assert.equal(store.stats().missed, 1);
  assert.match(f.logs.join('\n'), /store: pilot pid-c changed without being marked/);
});

test('saves are debounced: many save() calls inside the delay make one write', t => {
  t.mock.timers.enable({ apis: ['setTimeout'] });
  const f = fixture(t),
    store = f.make();
  store.load();
  store.data.players.a = { callsign: 'Ace' };
  for (let i = 0; i < 50; i++) store.save('a');
  assert.ok(!fs.existsSync(f.file), 'nothing written before the delay');
  t.mock.timers.tick(SAVE_DELAY_MS);
  assert.equal(store.stats().writes, 1);
  assert.equal(f.read().players.a.callsign, 'Ace');
});

test('a sweep interval re-checks every pilot on a timed write', t => {
  t.mock.timers.enable({ apis: ['setTimeout'] });
  const f = fixture(t, { initial: { players: structuredClone(pilots) }, store: { sweepMs: 0 } }),
    store = f.make();
  store.load();
  store.saveNow();
  store.data.players.c.credits = 99;
  store.save();
  t.mock.timers.tick(SAVE_DELAY_MS);
  assert.equal(f.read().players.c.credits, 99);
  assert.equal(store.stats().lastSweep, true);
});

test('verify mode sweeps every write and records missed marks in the verify log', t => {
  t.mock.timers.enable({ apis: ['setTimeout'] });
  const f = fixture(t, { initial: { players: structuredClone(pilots) } }),
    verifyLog = path.join(f.dir, 'verify.log'),
    store = f.make({ verify: true, verifyLog });
  store.load();
  store.saveNow();
  store.data.players.a.credits = 12;
  store.save('a');
  t.mock.timers.tick(SAVE_DELAY_MS);
  assert.ok(!fs.existsSync(verifyLog), 'a marked change is not a finding');
  store.data.players.b.credits = 0;
  store.save();
  t.mock.timers.tick(SAVE_DELAY_MS);
  assert.equal(f.read().players.b.credits, 0, 'verify mode never writes a stale pilot');
  assert.match(fs.readFileSync(verifyLog, 'utf8'), /pilot pid-b changed without being marked/);
  assert.equal(store.stats().verifyFailures, 0);
});

test('a failed timed write is logged and the next write still carries the change', t => {
  t.mock.timers.enable({ apis: ['setTimeout'] });
  const f = fixture(t, { initial: { players: structuredClone(pilots) } }),
    store = f.make();
  store.load();
  store.saveNow();
  store.data.players.a.credits = 13;
  const copy = fs.copyFileSync;
  fs.copyFileSync = () => {
    throw Object.assign(new Error('disk full'), { code: 'ENOSPC' });
  };
  try {
    store.save('a');
    t.mock.timers.tick(SAVE_DELAY_MS);
  } finally {
    fs.copyFileSync = copy;
  }
  assert.match(f.logs.join('\n'), /save failed disk full/);
  assert.equal(f.read().players.a.credits, 10);
  store.save();
  t.mock.timers.tick(SAVE_DELAY_MS);
  assert.equal(f.read().players.a.credits, 13);
});

test('ledger lines are buffered, appended in order, and readable', t => {
  t.mock.timers.enable({ apis: ['setTimeout'] });
  const f = fixture(t),
    store = f.make();
  store.load();
  store.appendLedger('{"k":"one"}');
  store.appendLedger('{"k":"two"}');
  assert.ok(!fs.existsSync(path.join(f.dir, 'ledger.jsonl')), 'buffered');
  t.mock.timers.tick(LEDGER_DELAY_MS);
  store.appendLedger('{"k":"three"}');
  assert.deepEqual(store.ledgerLines(), ['{"k":"one"}', '{"k":"two"}', '{"k":"three"}'], 'reading flushes first');
});
