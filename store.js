// QUB3 persistence: the save file (pilots, accounts, sessions, bans, ladders, ...) and the transaction ledger.
//
// The game keeps everything in memory in `store.data` and changes it in place. The store decides when and how that
// reaches disk:
//  - save(tok) schedules a write (at most one per SAVE_DELAY_MS); passing a pilot token marks that pilot as changed.
//  - Each pilot's JSON is cached. A scheduled write re-serializes only the pilots that were marked, plus every pilot
//    the game reports as in play (livePlayers), and reuses the cache for the rest. Other collections are small and
//    are serialized in full every time.
//  - A full sweep re-serializes every pilot at least every sweepMs and on saveNow() (shutdown). A pilot whose JSON
//    changed without being marked or in play is logged, so a missing mark costs at most one sweep interval and is
//    visible. verify (QUB3_STORE_VERIFY=1, used by tests) sweeps on every write and also checks the assembled file
//    against a plain JSON.stringify of the whole save.
//  - Every write goes to a temp file, is flushed to disk, then renamed over the save; the save being replaced is
//    kept as .prev. A write never replaces a file of pilots with an empty player list.
'use strict';
const fs = require('fs'),
  path = require('path');

const SAVE_DELAY_MS = 1500,
  LEDGER_DELAY_MS = 1000;

// load() refuses to continue (the caller should stop) when an existing save cannot be read or is not a QUB3 save.
class StoreRefusal extends Error {}

const isRecord = o => !!o && typeof o === 'object' && !Array.isArray(o);

function createStore({
  file,
  ledgerFile = path.join(path.dirname(file), 'ledger.jsonl'),
  log = console.log,
  allowFresh = false,
  defaults = {},
  livePlayers = () => [],
  label = () => '?',
  sweepMs = 60e3,
  verify = false,
  verifyLog = null, // tests: a file that collects missed marks and verify failures, so a run can fail on them
}) {
  const data = defaults;
  const cache = new Map(); // pilot token -> that pilot's JSON as last serialized
  let loadedPlayers = 0,
    marked = new Set(),
    lastLive = new Set(),
    lastSweep = 0,
    saveT = null,
    ledBuf = [],
    ledT = null;
  const missedOnce = new Set();
  // lastMs = lastSerializeMs (building the JSON) + lastDiskMs (temp file, fsync, .prev copy, rename)
  const stats = {
    writes: 0,
    lastMs: 0,
    lastSerializeMs: 0,
    lastDiskMs: 0,
    lastSerialized: 0,
    lastSweep: false,
    missed: 0,
    verifyFailures: 0,
  };

  // Only a missing file starts fresh. A file that exists but will not parse is refused, so the next write cannot
  // overwrite every pilot with an empty list. allowFresh (QUB3_ALLOW_FRESH=1) overrides that after a look at the file.
  function load() {
    let raw;
    try {
      raw = fs.readFileSync(file, 'utf8');
    } catch (e) {
      if (e.code === 'ENOENT') {
        log('no data file yet, starting fresh');
        return 0;
      }
      throw new StoreRefusal(
        `QUB3: cannot read ${file} (${e.message}). Refusing to start so saves are not overwritten.`,
      );
    }
    let d;
    try {
      d = JSON.parse(raw);
      if (!isRecord(d) || !isRecord(d.players) || Object.values(d.players).some(p => !isRecord(p)))
        throw new Error('not a QUB3 save');
    } catch (e) {
      const aside = file + '.corrupt';
      try {
        if (!fs.existsSync(aside)) fs.copyFileSync(file, aside);
      } catch (_) {}
      if (allowFresh) {
        log(`${file} unreadable (${e.message}); QUB3_ALLOW_FRESH=1 so starting fresh. Copy kept at ${aside}`);
        return 0;
      }
      throw new StoreRefusal(
        `QUB3: ${file} is unreadable (${e.message}). Refusing to start so player saves are not overwritten. A copy is at ${aside}; the previous save is ${file}.prev. Restore one, or set QUB3_ALLOW_FRESH=1 to start empty.`,
      );
    }
    Object.assign(data, d);
    return (loadedPlayers = Object.keys(data.players).length);
  }

  // The save as one JSON string, identical to JSON.stringify(data), with unchanged pilots taken from the cache.
  function serialize(sweep) {
    const live = new Set(livePlayers()),
      fresh = new Set([...marked, ...lastLive, ...live]);
    marked = new Set();
    lastLive = live;
    let serialized = 0;
    const pilotsJson = players => {
      const parts = [];
      for (const tok of Object.keys(players)) {
        let s = cache.get(tok);
        if (sweep || s === undefined || fresh.has(tok)) {
          const now = JSON.stringify(players[tok]);
          serialized++;
          if (s !== undefined && now !== s && !fresh.has(tok)) missed(tok);
          s = now;
          if (s === undefined) cache.delete(tok);
          else cache.set(tok, s);
        }
        if (s !== undefined) parts.push(JSON.stringify(tok) + ':' + s);
      }
      if (sweep)
        for (const tok of cache.keys()) if (!Object.prototype.hasOwnProperty.call(players, tok)) cache.delete(tok);
      return '{' + parts.join(',') + '}';
    };
    const parts = [];
    for (const k of Object.keys(data)) {
      const v = k === 'players' && isRecord(data.players) ? pilotsJson(data.players) : JSON.stringify(data[k]);
      if (v !== undefined) parts.push(JSON.stringify(k) + ':' + v);
    }
    stats.lastSerialized = serialized;
    return '{' + parts.join(',') + '}';
  }
  function finding(msg) {
    log(msg);
    if (verifyLog)
      try {
        fs.appendFileSync(verifyLog, `${new Date().toISOString()} ${path.basename(file)} ${msg}\n`);
      } catch (e) {}
  }
  function missed(tok) {
    stats.missed++;
    if (missedOnce.has(tok)) return;
    missedOnce.add(tok);
    finding(
      `store: pilot ${label(tok)} changed without being marked; saved by the full sweep (later misses are counted, not logged)`,
    );
  }

  function writeFile(json) {
    const n = Object.keys(data.players || {}).length;
    if (loadedPlayers > 0 && n === 0) {
      log(`save skipped: would replace ${loadedPlayers} saved pilots with none`);
      return false;
    }
    fs.mkdirSync(path.dirname(file), { recursive: true });
    const tmp = file + '.tmp',
      fd = fs.openSync(tmp, 'w');
    try {
      fs.writeFileSync(fd, json);
      fs.fsyncSync(fd);
    } finally {
      fs.closeSync(fd);
    }
    try {
      fs.copyFileSync(file, file + '.prev');
    } catch (e) {
      if (e.code !== 'ENOENT') throw e;
    }
    fs.renameSync(tmp, file);
    return true;
  }

  function write(sweep) {
    const t0 = performance.now();
    sweep = sweep || verify;
    let json = serialize(sweep);
    if (sweep) lastSweep = Date.now();
    if (verify) {
      const full = JSON.stringify(data);
      if (full !== json) {
        stats.verifyFailures++;
        finding('store verify: the assembled save differs from a full JSON.stringify; writing the full save');
        json = full;
      }
    }
    const t1 = performance.now(),
      ok = writeFile(json);
    stats.writes++;
    stats.lastSweep = sweep;
    stats.lastSerializeMs = t1 - t0;
    stats.lastDiskMs = performance.now() - t1;
    stats.lastMs = performance.now() - t0;
    return ok;
  }

  // Schedule a write. tok (optional): the pilot that changed. Pilots in play are always re-serialized.
  function save(tok) {
    if (tok) marked.add(tok);
    if (saveT) return;
    saveT = setTimeout(() => {
      saveT = null;
      try {
        write(Date.now() - lastSweep >= sweepMs);
      } catch (e) {
        log('save failed', e.message);
      }
    }, SAVE_DELAY_MS);
  }
  // Mark a pilot as changed without scheduling a write.
  function touch(tok) {
    if (tok) marked.add(tok);
  }
  // Write now (shutdown, claims that must not be lost): a full sweep. Throws if the write fails.
  function saveNow() {
    if (saveT) {
      clearTimeout(saveT);
      saveT = null;
    }
    return write(true);
  }

  // ---------- transaction ledger: one JSON line per entry, appended at most once per LEDGER_DELAY_MS
  function appendLedger(line) {
    ledBuf.push(line);
    if (!ledT) ledT = setTimeout(flushLedger, LEDGER_DELAY_MS);
  }
  function flushLedger() {
    if (ledT) clearTimeout(ledT);
    ledT = null;
    if (!ledBuf.length) return;
    const s = ledBuf.join('\n') + '\n';
    ledBuf = [];
    try {
      fs.mkdirSync(path.dirname(ledgerFile), { recursive: true });
      fs.appendFileSync(ledgerFile, s);
    } catch (e) {
      log('ledger write failed', e.message);
    }
  }
  // Every ledger line written so far (pending lines are flushed first), oldest first.
  function ledgerLines() {
    flushLedger();
    try {
      return fs.readFileSync(ledgerFile, 'utf8').split('\n').filter(Boolean);
    } catch (e) {
      return [];
    }
  }

  return {
    data,
    load,
    save,
    touch,
    saveNow,
    appendLedger,
    flushLedger,
    ledgerLines,
    stats: () => ({ ...stats }),
    get loadedPlayers() {
      return loadedPlayers;
    },
  };
}

module.exports = { createStore, StoreRefusal, SAVE_DELAY_MS, LEDGER_DELAY_MS };
