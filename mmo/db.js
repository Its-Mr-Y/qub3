'use strict';

const fs = require('fs');
const path = require('path');
const crypto = require('crypto');

const DEFAULT_TABLES = Object.freeze([
  'guilds',
  'quests',
  'contracts',
  'events',
  'ledgers',
  'relics',
  'meta',
  'wvw',
  'instance_lockouts',
  'gear_exchange',
  'guild_halls',
  'seasonal_leaderboards',
]);

const SNAPSHOT_VERSION = 1;

function deepClone(value) {
  if (value === null || value === undefined) return value;
  if (typeof value !== 'object') return value;
  return JSON.parse(JSON.stringify(value));
}

function computeChecksum(payloadJson) {
  return crypto.createHash('sha256').update(payloadJson).digest('hex').slice(0, 16);
}

function fsyncDirBestEffort(dirPath) {
  let fd = null;
  try {
    fd = fs.openSync(dirPath, 'r');
    fs.fsyncSync(fd);
  } catch (_) {
    // Windows NTFS does not support fsync on directory handles.
  } finally {
    if (fd !== null) {
      try {
        fs.closeSync(fd);
      } catch (_) {
        /* ignore */
      }
    }
  }
}

class WalDatabase {
  constructor(dir, options = {}) {
    if (!dir || typeof dir !== 'string') {
      throw new Error('WalDatabase requires a directory path');
    }
    this.dir = path.resolve(dir);
    this.snapshotPath = path.join(this.dir, options.snapshotFile || 'snapshot.json');
    this.walPath = path.join(this.dir, options.walFile || 'db.wal');
    this.autoCompactEvery =
      typeof options.autoCompactEvery === 'number' ? Math.max(0, Math.floor(options.autoCompactEvery)) : 500;

    const configuredTables =
      Array.isArray(options.tables) && options.tables.length > 0 ? options.tables : DEFAULT_TABLES;
    this.tableNames = Array.from(new Set([...DEFAULT_TABLES, ...configuredTables]));

    this.tables = Object.create(null);
    for (const name of this.tableNames) {
      this.tables[name] = Object.create(null);
    }

    this.seq = 0;
    this.walEntriesSinceCompact = 0;
    this.recoveryStats = {
      loadedSnapshot: false,
      snapshotSeq: 0,
      replayedEntries: 0,
      skippedEntries: 0,
      corruptedLines: 0,
      truncatedBytes: 0,
    };

    this._activeTx = null;
    this._walFd = null;
    this._closed = false;

    this._openAndRecover();
  }

  _assertOpen() {
    if (this._closed) {
      throw new Error('WalDatabase is closed');
    }
  }

  _assertTable(tableName) {
    if (typeof tableName !== 'string' || !Object.prototype.hasOwnProperty.call(this.tables, tableName)) {
      throw new Error(`Unknown table: ${String(tableName)}`);
    }
  }

  _assertKey(key) {
    if (typeof key !== 'string' || key.length === 0) {
      throw new Error('Row key must be a non-empty string');
    }
  }

  _openAndRecover() {
    fs.mkdirSync(this.dir, { recursive: true });

    // 1. Load checkpoint snapshot if present.
    if (fs.existsSync(this.snapshotPath)) {
      const raw = fs.readFileSync(this.snapshotPath, 'utf8');
      if (raw.trim().length > 0) {
        const snap = JSON.parse(raw);
        if (snap && typeof snap === 'object' && snap.tables && typeof snap.tables === 'object') {
          this.seq = typeof snap.seq === 'number' && Number.isFinite(snap.seq) ? snap.seq : 0;
          this.recoveryStats.loadedSnapshot = true;
          this.recoveryStats.snapshotSeq = this.seq;
          for (const name of this.tableNames) {
            const src = snap.tables[name];
            if (src && typeof src === 'object') {
              const target = Object.create(null);
              for (const k of Object.keys(src)) {
                target[k] = deepClone(src[k]);
              }
              this.tables[name] = target;
            }
          }
        }
      }
    }

    // 2. Replay WAL journal if present, trimming any partial/corrupted trailing bytes.
    if (fs.existsSync(this.walPath)) {
      const buf = fs.readFileSync(this.walPath);
      let offset = 0;
      let validEndOffset = 0;
      let sawCorruption = false;

      while (offset < buf.length) {
        const nlIdx = buf.indexOf(0x0a, offset); // '\n'
        const lineEnd = nlIdx === -1 ? buf.length : nlIdx;
        const nextOffset = nlIdx === -1 ? buf.length : nlIdx + 1;
        const lineStr = buf.slice(offset, lineEnd).toString('utf8').replace(/\r$/, '');

        if (lineStr.trim().length === 0) {
          offset = nextOffset;
          if (!sawCorruption) validEndOffset = nextOffset;
          continue;
        }

        const parsed = this._parseWalLine(lineStr);
        if (!parsed) {
          sawCorruption = true;
          this.recoveryStats.corruptedLines += 1;
          break;
        }

        if (parsed.seq <= this.seq) {
          this.recoveryStats.skippedEntries += 1;
        } else {
          this._applyOpsToMemory(parsed.ops);
          this.seq = parsed.seq;
          this.recoveryStats.replayedEntries += 1;
          this.walEntriesSinceCompact += 1;
        }

        offset = nextOffset;
        validEndOffset = nextOffset;
      }

      if (sawCorruption || (buf.length > 0 && buf[buf.length - 1] !== 0x0a && validEndOffset < buf.length)) {
        const truncateTo = validEndOffset;
        this.recoveryStats.truncatedBytes = buf.length - truncateTo;
        const fd = fs.openSync(this.walPath, 'r+');
        try {
          fs.ftruncateSync(fd, truncateTo);
          fs.fsyncSync(fd);
        } finally {
          fs.closeSync(fd);
        }
      }
    }

    // 3. Open WAL for append.
    this._walFd = fs.openSync(this.walPath, 'a');
  }

  _parseWalLine(line) {
    let record;
    try {
      record = JSON.parse(line);
    } catch (_) {
      return null;
    }
    if (!record || typeof record !== 'object') return null;
    if (typeof record.seq !== 'number' || !Number.isInteger(record.seq) || record.seq <= 0) return null;
    if (!Array.isArray(record.ops)) return null;
    if (typeof record.crc !== 'string') return null;

    const payloadJson = JSON.stringify({
      seq: record.seq,
      ts: record.ts,
      ops: record.ops,
    });
    if (computeChecksum(payloadJson) !== record.crc) {
      return null;
    }
    return record;
  }

  _applyOpsToMemory(ops) {
    for (const op of ops) {
      if (!op || typeof op !== 'object') continue;
      if (!Object.prototype.hasOwnProperty.call(this.tables, op.table)) {
        this.tables[op.table] = Object.create(null);
        if (!this.tableNames.includes(op.table)) {
          this.tableNames.push(op.table);
        }
      }
      const tbl = this.tables[op.table];
      if (op.op === 'set') {
        tbl[op.key] = deepClone(op.value);
      } else if (op.op === 'del') {
        delete tbl[op.key];
      }
    }
  }

  _appendWalRecord(ops) {
    const nextSeq = this.seq + 1;
    const payload = {
      seq: nextSeq,
      ts: Date.now(),
      ops,
    };
    const payloadJson = JSON.stringify(payload);
    const crc = computeChecksum(payloadJson);
    const line =
      JSON.stringify({
        seq: payload.seq,
        ts: payload.ts,
        ops: payload.ops,
        crc,
      }) + '\n';

    const buf = Buffer.from(line, 'utf8');
    fs.writeSync(this._walFd, buf, 0, buf.length);
    fs.fsyncSync(this._walFd);

    this.seq = nextSeq;
    this.walEntriesSinceCompact += 1;
    return nextSeq;
  }

  _stageWrite(tableName, key, opType, value) {
    this._assertOpen();
    this._assertTable(tableName);
    this._assertKey(key);

    if (this._activeTx) {
      const tx = this._activeTx;
      const tbl = this.tables[tableName];
      const undoKey = `${tableName}\0${key}`;
      if (!tx.undo.has(undoKey)) {
        const existed = Object.prototype.hasOwnProperty.call(tbl, key);
        tx.undo.set(undoKey, {
          table: tableName,
          key,
          existed,
          prevValue: existed ? deepClone(tbl[key]) : undefined,
        });
      }

      if (opType === 'set') {
        const cloned = deepClone(value);
        tbl[key] = cloned;
        tx.ops.push({ op: 'set', table: tableName, key, value: cloned });
      } else {
        delete tbl[key];
        tx.ops.push({ op: 'del', table: tableName, key });
      }
      return;
    }

    // Outside an explicit transaction: wrap in an implicit atomic transaction.
    this.transaction(() => {
      this._stageWrite(tableName, key, opType, value);
    });
  }

  get(tableName, key) {
    this._assertOpen();
    this._assertTable(tableName);
    this._assertKey(key);
    const tbl = this.tables[tableName];
    if (!Object.prototype.hasOwnProperty.call(tbl, key)) return null;
    return deepClone(tbl[key]);
  }

  has(tableName, key) {
    this._assertOpen();
    this._assertTable(tableName);
    this._assertKey(key);
    return Object.prototype.hasOwnProperty.call(this.tables[tableName], key);
  }

  set(tableName, key, value) {
    this._stageWrite(tableName, key, 'set', value);
    return deepClone(value);
  }

  del(tableName, key) {
    this._assertOpen();
    this._assertTable(tableName);
    this._assertKey(key);
    const existed = Object.prototype.hasOwnProperty.call(this.tables[tableName], key);
    if (!existed) return false;
    this._stageWrite(tableName, key, 'del');
    return true;
  }

  delete(tableName, key) {
    return this.del(tableName, key);
  }

  keys(tableName) {
    this._assertOpen();
    this._assertTable(tableName);
    return Object.keys(this.tables[tableName]);
  }

  values(tableName) {
    this._assertOpen();
    this._assertTable(tableName);
    const tbl = this.tables[tableName];
    return Object.keys(tbl).map(k => deepClone(tbl[k]));
  }

  entries(tableName) {
    this._assertOpen();
    this._assertTable(tableName);
    const tbl = this.tables[tableName];
    return Object.keys(tbl).map(k => [k, deepClone(tbl[k])]);
  }

  all(tableName) {
    this._assertOpen();
    this._assertTable(tableName);
    const tbl = this.tables[tableName];
    const out = {};
    for (const k of Object.keys(tbl)) {
      out[k] = deepClone(tbl[k]);
    }
    return out;
  }

  count(tableName) {
    this._assertOpen();
    this._assertTable(tableName);
    return Object.keys(this.tables[tableName]).length;
  }

  transaction(fn) {
    this._assertOpen();
    if (typeof fn !== 'function') {
      throw new Error('transaction(fn) requires a function');
    }

    // Nested transaction: share outer transaction with savepoint rollback on throw.
    if (this._activeTx) {
      const parentTx = this._activeTx;
      const savedOpsLen = parentTx.ops.length;
      const savedUndoEntries = new Map(parentTx.undo);
      const localUndo = new Map();

      // Snapshot any keys touched after this point by tracking parentTx.ops delta.
      const prevSnapshots = new Map();
      const origStage = this._stageWrite.bind(this);
      const txHandle = this._makeTxHandle();
      try {
        // Track pre-nested state for any key modified during nested fn.
        const savedTableClones = Object.create(null);
        for (const name of this.tableNames) {
          savedTableClones[name] = deepClone(this.tables[name]);
        }
        try {
          return fn(txHandle);
        } catch (err) {
          for (const name of this.tableNames) {
            this.tables[name] = Object.assign(Object.create(null), savedTableClones[name]);
          }
          parentTx.ops.length = savedOpsLen;
          parentTx.undo = savedUndoEntries;
          throw err;
        }
      } finally {
        void localUndo;
        void prevSnapshots;
        void origStage;
      }
    }

    const tx = {
      ops: [],
      undo: new Map(),
    };
    this._activeTx = tx;

    const revert = () => {
      for (const entry of tx.undo.values()) {
        const tbl = this.tables[entry.table];
        if (entry.existed) {
          tbl[entry.key] = entry.prevValue;
        } else {
          delete tbl[entry.key];
        }
      }
    };

    let result;
    try {
      result = fn(this._makeTxHandle());
    } catch (err) {
      this._activeTx = null;
      revert();
      throw err;
    }

    if (result && typeof result.then === 'function') {
      this._activeTx = null;
      revert();
      throw new Error('WalDatabase.transaction(fn) must be synchronous');
    }

    this._activeTx = null;

    if (tx.ops.length > 0) {
      try {
        this._appendWalRecord(tx.ops);
      } catch (err) {
        revert();
        throw err;
      }

      if (this.autoCompactEvery > 0 && this.walEntriesSinceCompact >= this.autoCompactEvery) {
        this.compact();
      }
    }

    return result;
  }

  _makeTxHandle() {
    return {
      get: (table, key) => this.get(table, key),
      has: (table, key) => this.has(table, key),
      set: (table, key, value) => this.set(table, key, value),
      del: (table, key) => this.del(table, key),
      delete: (table, key) => this.del(table, key),
      keys: table => this.keys(table),
      values: table => this.values(table),
      entries: table => this.entries(table),
      all: table => this.all(table),
      count: table => this.count(table),
      appendLedger: (pilotId, kind, detail) => this.appendLedger(pilotId, kind, detail),
    };
  }

  appendLedger(pilotId, kind, detail = null) {
    this._assertOpen();
    const ts = Date.now();
    const rand = crypto.randomBytes(4).toString('hex');
    const id = `${String(ts).padStart(15, '0')}_${String(this.seq + 1).padStart(8, '0')}_${rand}`;
    const entry = {
      id,
      ts,
      pilotId: pilotId == null ? null : String(pilotId),
      kind: String(kind || 'event'),
      detail: detail === undefined ? null : deepClone(detail),
    };
    this.set('ledgers', id, entry);
    return entry;
  }

  queryLedgers(filter = {}) {
    this._assertOpen();
    const { pilotId, kind, limit = 50 } = filter;
    const allEntries = this.values('ledgers');
    const filtered = allEntries.filter(entry => {
      if (!entry) return false;
      if (pilotId !== undefined && pilotId !== null && entry.pilotId !== String(pilotId)) {
        return false;
      }
      if (kind !== undefined && kind !== null && entry.kind !== String(kind)) {
        return false;
      }
      return true;
    });
    filtered.sort((a, b) => {
      if (b.ts !== a.ts) return b.ts - a.ts;
      return String(b.id).localeCompare(String(a.id));
    });
    if (typeof limit === 'number' && limit > 0) {
      return filtered.slice(0, limit);
    }
    return filtered;
  }

  compact() {
    this._assertOpen();
    if (this._activeTx) {
      throw new Error('Cannot compact() while a transaction is active');
    }

    const snapshotObj = {
      version: SNAPSHOT_VERSION,
      seq: this.seq,
      updatedAt: Date.now(),
      tables: {},
    };
    for (const name of this.tableNames) {
      snapshotObj.tables[name] = this.all(name);
    }

    const tmpName = `.snapshot.${process.pid}.${crypto.randomBytes(6).toString('hex')}.tmp`;
    const tmpPath = path.join(this.dir, tmpName);
    const payload = JSON.stringify(snapshotObj, null, 2);

    const tmpFd = fs.openSync(tmpPath, 'w');
    try {
      fs.writeSync(tmpFd, payload, 0, 'utf8');
      fs.fsyncSync(tmpFd);
    } finally {
      fs.closeSync(tmpFd);
    }

    // Atomic temp-file + rename checkpointing.
    fs.renameSync(tmpPath, this.snapshotPath);
    fsyncDirBestEffort(this.dir);

    // Close and truncate WAL safely now that snapshot covers this.seq.
    if (this._walFd !== null) {
      fs.closeSync(this._walFd);
      this._walFd = null;
    }

    const resetFd = fs.openSync(this.walPath, 'w');
    try {
      fs.fsyncSync(resetFd);
    } finally {
      fs.closeSync(resetFd);
    }

    this._walFd = fs.openSync(this.walPath, 'a');
    this.walEntriesSinceCompact = 0;

    return {
      seq: this.seq,
      snapshotPath: this.snapshotPath,
    };
  }

  stats() {
    this._assertOpen();
    const tableCounts = {};
    for (const name of this.tableNames) {
      tableCounts[name] = Object.keys(this.tables[name]).length;
    }
    return {
      seq: this.seq,
      walEntriesSinceCompact: this.walEntriesSinceCompact,
      tableCounts,
      recoveryStats: Object.assign({}, this.recoveryStats),
    };
  }

  close() {
    if (this._closed) return;
    if (this._walFd !== null) {
      try {
        fs.fsyncSync(this._walFd);
      } catch (_) {
        /* ignore */
      }
      try {
        fs.closeSync(this._walFd);
      } catch (_) {
        /* ignore */
      }
      this._walFd = null;
    }
    this._closed = true;
  }
}

function createDb(dir, options) {
  return new WalDatabase(dir, options);
}

module.exports = {
  DEFAULT_TABLES,
  WalDatabase,
  createDb,
  openDb: createDb,
};
