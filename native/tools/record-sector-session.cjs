#!/usr/bin/env node
// Offline disposable-fixture capture adapter and structural replay. Never connects or launches a server.
'use strict';
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const { isDeepStrictEqual } = require('node:util');
const ROOT = path.resolve(__dirname, '../..');
const KIND = 'qub3-native-sector-trace';
const SOURCES = ['shared.js', 'server.js', 'native-protocol.cjs'];
const SECTORS = ['hub', 'haven', 'drift', 'rim'];
const FEATURES = [
  'hub-flight',
  'account-cookie',
  'world-chunks',
  'ack-replay',
  'hub-docking',
  'hub-services',
  'sector-travel',
];
const LIMITS = Object.freeze({
  inputBytes: 128 * 1024 * 1024,
  bytes: 64 * 1024 * 1024,
  frames: 50000,
  frameBytes: 256 * 1024,
  actors: 64,
  worlds: 256,
  bodies: 512,
  bodyInts: 2000000,
  worldInts: 8000000,
  durationMs: 60 * 60 * 1000,
});
function fail() {
  throw Error('Invalid or unsupported synthetic sector trace');
}
function check(ok) {
  if (!ok) fail();
}
function object(x) {
  check(x !== null && typeof x === 'object' && !Array.isArray(x));
  return x;
}
function number(x, min = -1e9, max = 1e9) {
  check(typeof x === 'number' && Number.isFinite(x) && x >= min && x <= max);
  return x;
}
function integer(x, min = 0, max = Number.MAX_SAFE_INTEGER) {
  number(x, min, max);
  check(Number.isSafeInteger(x));
  return x;
}
function bool(x) {
  check(typeof x === 'boolean');
  return x;
}
function oneOf(x, values) {
  check(values.includes(x));
  return x;
}
function array(x, max) {
  check(Array.isArray(x) && x.length <= max);
  return x;
}
function vector(x, count) {
  array(x, count);
  check(x.length === count);
  return x.map(n => number(n));
}
function optional(out, src, keys, validator = number) {
  for (const k of keys) if (src[k] !== undefined) out[k] = validator(src[k]);
  return out;
}
function digest(x) {
  return crypto.createHash('sha256').update(x).digest('hex');
}
function hash(x) {
  check(typeof x === 'string' && /^[a-f0-9]{64}$/.test(x));
  return x;
}
function sourceHashes(root = ROOT) {
  return Object.fromEntries(SOURCES.map(f => [f, digest(fs.readFileSync(path.join(root, f)))]));
}
function readJsonBounded(file) {
  const fd = fs.openSync(file, 'r');
  try {
    check(fs.fstatSync(fd).isFile() && fs.fstatSync(fd).size <= LIMITS.inputBytes);
    // Read at most the limit even if another process grows the file after stat.
    const chunks = [];
    let size = 0;
    for (;;) {
      const b = Buffer.allocUnsafe(65536),
        n = fs.readSync(fd, b, 0, b.length, null);
      if (!n) break;
      size += n;
      check(size <= LIMITS.inputBytes);
      chunks.push(b.subarray(0, n));
    }
    const raw = Buffer.concat(chunks);
    return { value: JSON.parse(raw.toString('utf8')), sha256: digest(raw) };
  } finally {
    fs.closeSync(fd);
  }
}
function protocol(x, welcome) {
  object(x);
  check(x.name === 'qub3-native' && x.major === 1);
  const out = { name: 'qub3-native', major: 1, minor: integer(x.minor, 0, 3) };
  if (welcome) {
    out.features = array(x.features, FEATURES.length).map(f => oneOf(f, FEATURES));
    check(new Set(out.features).size === out.features.length);
    for (const f of FEATURES.slice(0, 4)) check(out.features.includes(f));
    check(out.features.includes('hub-docking') === out.minor >= 1);
    check(out.features.includes('hub-services') === out.minor >= 2);
    check(out.features.includes('sector-travel') === out.minor >= 3);
    if (out.minor >= 2) out.catalogHash = hash(x.catalogHash);
  }
  return out;
}
function flight(x) {
  object(x);
  object(x.handling);
  const out = {
    speed: number(x.speed, 0, 100000),
    turn: number(x.turn, 0, 1000),
    radius: number(x.radius, 0, 100000),
    handling: {
      brake: number(x.handling.brake, 0, 100),
      turn: number(x.handling.turn, 0, 100),
    },
    hub: bool(x.hub),
    boosting: bool(x.boosting),
  };
  optional(out, x, ['free'], n => number(n, 0, 1e9));
  return optional(out, x, ['landingHeight'], n => number(n, 0, 100000));
}
// These fields are numeric display statistics only. No inventory item keys, names or economic commands survive.
function profile(x) {
  object(x);
  const out = {};
  optional(out, x, ['credits', 'tradeSeq', 'rating', 'kills', 'deaths', 'matches'], n =>
    number(n, 0, Number.MAX_SAFE_INTEGER),
  );
  for (const field of ['cargo', 'vault'])
    if (x[field] !== undefined) {
      const values = Object.values(object(x[field]));
      check(values.length <= 512);
      out[field + 'Units'] = values.reduce((sum, n) => number(sum + number(n, 0, 1e12), 0, 1e15), 0);
    }
  // Already-projected profiles pass through the exact same allowlist on replay.
  optional(out, x, ['cargoUnits', 'vaultUnits'], n => number(n, 0, 1e15));
  return out;
}
class Projector {
  constructor() {
    this.ids = new Map();
    this.counts = new Map();
  }
  id(group, value) {
    check(
      (typeof value === 'string' && value.length > 0 && value.length <= 128) ||
        (typeof value === 'number' && Number.isSafeInteger(value) && value >= 0),
    );
    const key = group + ':' + typeof value + ':' + value;
    if (!this.ids.has(key)) {
      check(this.ids.size < 100000);
      const next = (this.counts.get(group) || 0) + 1;
      this.counts.set(group, next);
      this.ids.set(key, next);
    }
    return this.ids.get(key);
  }
  ship(x) {
    object(x);
    const out = { id: this.id('ship', integer(x.id)) };
    optional(out, x, ['sp'], n => integer(n, 0));
    optional(out, x, ['thr', 'park', 'cargoUnits']);
    optional(out, x, ['alive', 'eo', 'gd', 'human'], bool);
    for (const [k, n] of [
      ['p', 3],
      ['q', 4],
      ['v', 3],
    ])
      if (x[k] !== undefined) out[k] = vector(x[k], n);
    return out;
  }
  message(x, direction) {
    object(x);
    check(typeof x.t === 'string' && x.t.length <= 64);
    const out = { t: x.t };
    if (direction === 'client') {
      switch (x.t) {
        case 'hello':
          out.protocol = protocol(x.protocol, false);
          break;
        case 'sector':
          out.s = oneOf(x.s, SECTORS);
          break;
        case 'in':
          if (x.mid !== undefined) out.mid = this.id('match', integer(x.mid));
          out.sp = integer(x.sp);
          out.c = array(x.c, 40).map(c => {
            array(c, 9);
            check(c.length === 9);
            return [
              integer(c[0]),
              ...c.slice(1, 6).map(n => number(n, -1, 1)),
              number(c[6], -0.45, 1),
              bool(c[7]),
              integer(c[8], 0, 1023),
            ];
          });
          break;
        case 'ping':
          out.c = number(x.c, 0, 1e15);
          break;
        case 'leave':
          break;
        case 'rimok':
          if (x.mid !== undefined) out.mid = this.id('match', integer(x.mid));
          break;
        default:
          return null;
      }
      return out;
    }
    switch (x.t) {
      case 'welcome':
        out.protocol = protocol(x.protocol, true);
        out.pid = 'pilot-' + this.id('pilot', x.pid);
        if (x.prof !== undefined) out.prof = profile(x.prof);
        break;
      case 'match':
        out.mid = this.id('match', integer(x.mid));
        out.mode = oneOf(x.mode, SECTORS);
        if (x.sector !== undefined) out.sector = oneOf(x.sector, SECTORS);
        out.you = this.id('ship', integer(x.you));
        out.ships = array(x.ships, 512).map(s => this.ship(s));
        out.nativeFlight = flight(x.nativeFlight);
        if (x.mined !== undefined)
          out.mined = array(x.mined, 512).map(row => {
            array(row, 2);
            check(row.length === 2);
            return [integer(row[0], 0, 511), array(row[1], 500000).map(n => integer(n, 0, 499999))];
          });
        break;
      case 'nw': {
        out.mid = this.id('match', integer(x.mid));
        const forms = [x.begin === true, x.end === true, x.body !== undefined, x.vox !== undefined];
        check(forms.filter(Boolean).length === 1);
        if (x.begin === true) {
          out.begin = true;
          out.mode = oneOf(x.mode, SECTORS);
          out.bound = number(x.bound, 1, 1e7);
          out.voxelSize = number(x.voxelSize, 0.001, 1000);
          object(x.torus);
          out.torus = { R: number(x.torus.R, 0, 1e7), r: number(x.torus.r, 0, 1e7) };
          out.gates = array(x.gates, 16).map(g => ({ p: vector(object(g).p, 3), to: oneOf(g.to, SECTORS) }));
          if (x.sector !== undefined) out.sector = oneOf(x.sector, SECTORS);
          optional(out, x, ['bodyCount'], n => integer(n, 0, LIMITS.bodies));
          optional(out, x, ['voxelIntegers'], n => integer(n, 0, LIMITS.worldInts));
          if (out.voxelIntegers !== undefined) check(out.voxelIntegers % 4 === 0);
          if (x.clouds !== undefined)
            out.clouds = array(x.clouds, 512).map(c => ({
              id: integer(object(c).id),
              p: vector(c.p, 3),
              r: number(c.r, 0, 1e7),
              kind: oneOf(c.kind, ['gas']),
            }));
        } else if (x.end === true) out.end = true;
        else if (x.body !== undefined) {
          const b = object(x.body);
          out.body = {
            id: integer(b.id, 0, 511),
            kind: oneOf(b.kind, ['voxels', 'box', 'core', 'ring', 'halo', 'sphere']),
            p: vector(b.p, 3),
            r: number(b.r, 0, 1e7),
          };
          if (b.half !== undefined) out.body.half = vector(b.half, 3).map(n => number(n, 0));
          if (b.sourceKind !== undefined) out.body.sourceKind = oneOf(b.sourceKind, ['asteroid', 'hulk']);
          optional(out.body, b, ['sourceId'], n => integer(n, 0, 1000000));
          optional(out.body, b, ['tint'], n => integer(n, 0, 3));
          optional(out.body, b, ['voxelIntegers'], n => integer(n, 0, LIMITS.bodyInts));
          if (out.body.voxelIntegers !== undefined) check(out.body.voxelIntegers % 4 === 0);
        } else {
          out.id = integer(x.id, 0, 511);
          out.offset = integer(x.offset, 0, LIMITS.bodyInts);
          out.vox = array(x.vox, 4096).map(n => integer(n, -1000000, 1000000));
          check(out.vox.length > 0 && out.vox.length % 4 === 0 && out.offset % 4 === 0);
          for (let i = 3; i < out.vox.length; i += 4) integer(out.vox[i], 0, 255);
        }
        break;
      }
      case 'm':
        out.ack = integer(x.ack);
        out.sp = integer(x.sp);
        for (const [k, n] of [
          ['p', 3],
          ['q', 4],
          ['v', 3],
          ['av', 3],
        ])
          out[k] = vector(x[k], n);
        optional(out, x, ['be', 'bcd', 'thr', 'park', 'cargoUnits']);
        optional(out, x, ['eo', 'gd'], bool);
        if (x.nativeFlight !== undefined) out.nativeFlight = flight(x.nativeFlight);
        break;
      case 's':
        out.s = array(x.s, 512).map(row => {
          array(row, 64);
          check(row.length >= 15);
          return [this.id('ship', integer(row[0])), ...row.slice(1, 15).map(n => number(n))];
        });
        break;
      case 'e':
        out.e = [];
        for (const e of array(x.e, 1024)) {
          array(e, 64);
          switch (e[0]) {
            case 'add':
              out.e.push(['add', this.ship(e[1])]);
              break;
            case 'rem':
              out.e.push(['rem', this.id('ship', integer(e[1]))]);
              break;
            case 'sp':
              check(e.length >= 10);
              out.e.push(['sp', this.id('ship', integer(e[1])), ...e.slice(2, 9).map(n => number(n)), integer(e[9])]);
              break;
            case 'vx':
              check(e.length === 4);
              out.e.push(['vx', integer(e[1], 0, 511), integer(e[2], 0, 499999), this.id('ship', integer(e[3]))]);
              break;
            case 'vr':
              check(e.length === 3);
              out.e.push(['vr', integer(e[1], 0, 511), integer(e[2], 0, 499999)]);
              break;
            default:
              break;
          }
        }
        break;
      case 'rimwarn':
        if (x.mid !== undefined) out.mid = this.id('match', integer(x.mid));
        out.to = oneOf(x.to, ['rim']);
        out.v = number(x.v, 0, 1e15);
        if (x.cargo !== undefined) out.cargoUnits = profile({ cargo: x.cargo }).cargoUnits;
        else out.cargoUnits = number(x.cargoUnits, 0, 1e15);
        break;
      case 'prof':
        out.prof = profile(x.prof);
        break;
      case 'cg':
        // cg is a flat authoritative profile extension, not an instruction to credit cargo.
        Object.assign(out, profile(x));
        optional(out, x, ['used', 'cap'], n => number(n, 0, 1e15));
        break;
      case 'left':
        if (x.prof !== undefined) out.prof = profile(x.prof);
        break;
      case 'pong':
        out.c = number(x.c, 0, 1e15);
        break;
      case 'note':
      case 'refused':
        break; // Never copy human-readable strings, even on errors.
      default:
        return null;
    }
    return out;
  }
}
class Replay {
  constructor() {
    this.clients = new Map();
    this.protocols = [];
    this.totalWorlds = 0;
    this.stats = {
      frames: 0,
      clientFrames: 0,
      serverFrames: 0,
      inputs: 0,
      commands: 0,
      matches: 0,
      completedWorlds: 0,
      bodies: 0,
      voxelIntegers: 0,
      selfStates: 0,
      snapshots: 0,
      voxelEdits: 0,
      rimWarnings: 0,
      rimConfirmations: 0,
      transitions: [],
      profiles: [],
    };
  }
  push(f) {
    const key = f.actor;
    let c = this.clients.get(key);
    if (!c || c.generation !== f.generation) {
      if (c) {
        check(f.generation > c.generation);
        check(!c.match || c.world?.done);
      }
      check(c || this.clients.size < LIMITS.actors);
      c = {
        generation: f.generation,
        ms: -1,
        requested: null,
        negotiated: null,
        match: null,
        world: null,
        warning: false,
      };
      this.clients.set(key, c);
    }
    check(f.ms >= c.ms);
    c.ms = f.ms;
    this.stats.frames++;
    this.stats[f.direction === 'client' ? 'clientFrames' : 'serverFrames']++;
    const m = f.message;
    if (f.direction === 'client') {
      if (m.t === 'hello') {
        check(!c.requested);
        c.requested = m.protocol;
        return;
      }
      check(c.negotiated);
      if (m.t === 'in') {
        check(c.match && c.world?.done);
        if (c.negotiated.minor === 3) check(m.mid === c.match.mid);
        const mask = 64 | 128 | 512 | (c.negotiated.minor >= 1 ? 256 : 0);
        for (const cmd of m.c) check((cmd[8] & ~mask) === 0);
        this.stats.inputs++;
        this.stats.commands += m.c.length;
      }
      if (m.t === 'rimok') {
        check(c.negotiated.minor === 3 && c.warning && c.world?.done && m.mid === c.match.mid);
        this.stats.rimConfirmations++;
        c.warning = false;
      }
      if (m.t === 'sector') check(m.s === 'hub' || c.negotiated.minor === 3);
      if (m.t === 'leave') {
        c.match = null;
        c.world = null;
        c.warning = false;
      }
      return;
    }
    if (m.t === 'welcome') {
      check(c.requested && !c.negotiated && m.protocol.minor === c.requested.minor);
      c.negotiated = m.protocol;
      this.protocols.push({ actor: f.actor, generation: f.generation, ...m.protocol });
      if (m.prof) this.profile(f, m.prof);
      return;
    }
    if (m.t === 'refused') {
      check(c.requested);
      return;
    }
    check(c.negotiated);
    switch (m.t) {
      case 'match': {
        check(!c.match || c.world?.done);
        check(c.negotiated.minor === 3 || m.mode === 'hub');
        if (c.negotiated.minor === 3) check(m.sector === m.mode && m.nativeFlight.free !== undefined);
        check(m.ships.some(s => s.id === m.you));
        check(new Set(m.ships.map(s => s.id)).size === m.ships.length);
        check(++this.totalWorlds <= LIMITS.worlds);
        c.match = m;
        c.world = null;
        c.warning = false;
        this.stats.matches++;
        this.stats.transitions.push({ actor: f.actor, generation: f.generation, mid: m.mid, sector: m.mode });
        break;
      }
      case 'nw': {
        check(c.match && m.mid === c.match.mid);
        if (m.begin) {
          check(!c.world && m.mode === c.match.mode);
          if (c.negotiated.minor === 3)
            check(
              m.sector === m.mode &&
                Array.isArray(m.clouds) &&
                m.bodyCount !== undefined &&
                m.voxelIntegers !== undefined,
            );
          c.world = { done: false, bodies: [], ints: 0, expectedBodies: m.bodyCount, expectedInts: m.voxelIntegers };
        } else {
          const w = c.world;
          check(w && !w.done);
          if (m.body) {
            const b = m.body;
            check(b.id === w.bodies.length && w.bodies.length < LIMITS.bodies);
            if (w.expectedBodies !== undefined) check(w.bodies.length < w.expectedBodies);
            if (b.kind === 'box') check(b.half);
            if (c.negotiated.minor === 3 && b.kind === 'voxels') {
              check(b.sourceKind && b.sourceId !== undefined && b.voxelIntegers > 0);
              if (b.sourceKind === 'asteroid') check(b.tint !== undefined);
              else check(b.tint === undefined);
            }
            w.bodies.push({ ...b, ints: 0 });
            this.stats.bodies++;
          } else if (m.vox) {
            const b = w.bodies[m.id];
            check(b && b.kind === 'voxels' && m.offset === b.ints);
            b.ints += m.vox.length;
            w.ints += m.vox.length;
            check(b.ints <= LIMITS.bodyInts && w.ints <= LIMITS.worldInts);
            if (b.voxelIntegers !== undefined) check(b.ints <= b.voxelIntegers);
            if (w.expectedInts !== undefined) check(w.ints <= w.expectedInts);
            this.stats.voxelIntegers += m.vox.length;
          } else if (m.end) {
            check(w.bodies.every(b => b.kind !== 'voxels' || b.ints > 0));
            if (w.expectedBodies !== undefined) check(w.bodies.length === w.expectedBodies);
            if (w.expectedInts !== undefined) check(w.ints === w.expectedInts);
            for (const b of w.bodies) if (b.voxelIntegers !== undefined) check(b.ints === b.voxelIntegers);
            for (const row of c.match.mined || []) for (const index of row[1]) this.cell(c, row[0], index);
            w.done = true;
            this.stats.completedWorlds++;
          }
        }
        break;
      }
      case 'm':
        check(c.world?.done);
        if (c.negotiated.minor === 3) check(m.nativeFlight?.free !== undefined);
        this.stats.selfStates++;
        break;
      case 's':
        check(c.world?.done);
        this.stats.snapshots++;
        break;
      case 'e':
        check(c.match);
        for (const e of m.e)
          if (e[0] === 'vx' || e[0] === 'vr') {
            check(c.negotiated.minor === 3 && c.world?.done);
            this.cell(c, e[1], e[2]);
            this.stats.voxelEdits++;
          }
        break;
      case 'rimwarn':
        check(c.negotiated.minor === 3 && c.world?.done && m.mid === c.match.mid);
        c.warning = true;
        this.stats.rimWarnings++;
        break;
      case 'prof':
        this.profile(f, m.prof);
        break;
      case 'cg':
        this.profile(f, Object.fromEntries(Object.entries(m).filter(([k]) => k !== 't')));
        break;
      case 'left':
        c.match = null;
        c.world = null;
        c.warning = false;
        if (m.prof) this.profile(f, m.prof);
        break;
      default:
        break;
    }
  }
  profile(f, prof) {
    check(this.stats.profiles.length < 4096);
    this.stats.profiles.push({ actor: f.actor, generation: f.generation, ...prof });
  }
  cell(c, field, index) {
    const b = c.world.bodies[field];
    check(b && b.kind === 'voxels' && b.sourceKind === 'asteroid' && index < b.ints / 4);
  }
  finish() {
    for (const c of this.clients.values()) {
      check(c.negotiated);
      check(!c.world || c.world.done);
      // A match without nw.begin is a truncated capture, not a valid completed world.
      check(!c.match || c.world?.done);
    }
    check(this.protocols.length > 0);
    return { protocols: this.protocols, stats: this.stats };
  }
}
class Recorder {
  constructor(options = {}) {
    check(options.syntheticFixture === true);
    this.root = options.sourceRoot || ROOT;
    this.hashes = sourceHashes(this.root);
    this.projector = new Projector();
    this.replay = new Replay();
    this.frames = [];
    this.rawFrames = 0;
    this.dropped = 0;
    this.bytes = 0;
    this.closed = false;
    this.clock = new Map();
    this.inputSha256 = options.inputSha256 === undefined ? null : hash(options.inputSha256);
    this.captureSourceHashes = null;
    if (options.captureSourceHashes !== undefined) {
      const h = object(options.captureSourceHashes);
      // Only exact, complete game source provenance can be asserted as capture provenance.
      check(SOURCES.every(k => h[k] !== undefined));
      this.captureSourceHashes = Object.fromEntries(SOURCES.map(k => [k, hash(h[k])]));
    }
  }
  push(frame) {
    check(!this.closed && !this.failed);
    this.failed = true;
    check(++this.rawFrames <= LIMITS.frames);
    object(frame);
    oneOf(frame.direction, ['client', 'server']);
    const message = this.projector.message(frame.message, frame.direction);
    if (message === null) {
      this.dropped++;
      this.failed = false;
      return false;
    }
    const generation = frame.generation === undefined ? 1 : integer(frame.generation, 1, 1000000);
    const actor = 'client-' + this.projector.id('actor', frame.actor === undefined ? 'default' : frame.actor);
    check(this.projector.counts.get('actor') <= LIMITS.actors);
    const ms = frame.ms === undefined ? 0 : number(frame.ms, 0, 1e15);
    const clockKey = actor + ':' + generation;
    if (!this.clock.has(clockKey)) {
      check(this.clock.size < LIMITS.worlds);
      this.clock.set(clockKey, ms);
    }
    const elapsed = number(ms - this.clock.get(clockKey), 0, LIMITS.durationMs);
    const clean = { actor, generation, ms: elapsed, direction: frame.direction, message };
    const size = Buffer.byteLength(JSON.stringify(clean));
    check(size <= LIMITS.frameBytes && (this.bytes += size) <= LIMITS.bytes);
    this.replay.push(clean);
    this.frames.push(clean);
    this.failed = false;
    return true;
  }
  finish() {
    check(!this.closed && !this.failed);
    this.closed = true;
    check(isDeepStrictEqual(sourceHashes(this.root), this.hashes));
    const result = this.replay.finish();
    const out = {
      kind: KIND,
      format: 1,
      synthetic: true,
      provenance: {
        mode: 'offline-synthetic-import',
        inputSha256: this.inputSha256,
        sourceHashes: this.hashes,
        captureSourceHashes: this.captureSourceHashes,
      },
      droppedFrames: this.dropped,
      ...result,
      frames: this.frames,
    };
    check(Buffer.byteLength(JSON.stringify(out)) <= LIMITS.bytes);
    return out;
  }
}
function sanitizeTrace(input, options = {}) {
  object(input);
  check(input.synthetic === true && input.kind !== KIND);
  check(!(input.trace !== undefined && input.frames !== undefined));
  const rows = array(input.trace === undefined ? input.frames : input.trace, LIMITS.frames);
  const recorder = new Recorder({
    ...options,
    ...(input.sourceHashes === undefined ? {} : { captureSourceHashes: input.sourceHashes }),
  });
  for (const f of rows) recorder.push(f);
  return recorder.finish();
}
function replayTrace(input, options = {}) {
  object(input);
  check(input.kind === KIND && input.format === 1 && input.synthetic === true);
  const p = object(input.provenance);
  check(p.mode === 'offline-synthetic-import');
  if (p.inputSha256 !== null) hash(p.inputSha256);
  const sources = object(p.sourceHashes);
  check(isDeepStrictEqual(Object.keys(sources).sort(), SOURCES.slice().sort()));
  for (const v of Object.values(sources)) hash(v);
  if (p.captureSourceHashes !== null) {
    check(isDeepStrictEqual(Object.keys(object(p.captureSourceHashes)).sort(), SOURCES.slice().sort()));
    for (const v of Object.values(p.captureSourceHashes)) hash(v);
  }
  if (options.verifySources) {
    const actual = sourceHashes(options.sourceRoot || ROOT);
    check(isDeepStrictEqual(sources, actual));
    if (p.captureSourceHashes !== null) check(isDeepStrictEqual(p.captureSourceHashes, actual));
    for (const negotiated of array(input.protocols, LIMITS.worlds))
      if (negotiated.minor >= 2) check(negotiated.catalogHash === actual['shared.js']);
  }
  integer(input.droppedFrames, 0, LIMITS.frames);
  const recorder = new Recorder({
    syntheticFixture: true,
    sourceRoot: options.sourceRoot || ROOT,
    ...(p.inputSha256 === null ? {} : { inputSha256: p.inputSha256 }),
    ...(p.captureSourceHashes === null ? {} : { captureSourceHashes: p.captureSourceHashes }),
  });
  for (const f of array(input.frames, LIMITS.frames)) recorder.push(f);
  const actual = recorder.finish();
  check(actual.droppedFrames === 0 && isDeepStrictEqual(actual.frames, input.frames));
  check(isDeepStrictEqual(actual.stats, input.stats) && isDeepStrictEqual(actual.protocols, input.protocols));
  // Strict whole-document schema: metadata is not an unfiltered back channel for credentials.
  actual.provenance = p;
  actual.droppedFrames = input.droppedFrames;
  check(
    isDeepStrictEqual(Object.keys(p).sort(), ['mode', 'inputSha256', 'sourceHashes', 'captureSourceHashes'].sort()),
  );
  check(isDeepStrictEqual(actual, input));
  return { protocols: actual.protocols, stats: actual.stats };
}
function main(args) {
  const [command, ...rest] = args;
  if (command === '--help' || command === 'help' || command === undefined) {
    console.log(
      'Offline synthetic disposable traces only. No network or server execution.\n' +
        'sanitize --input FILE --output FILE --synthetic-fixture\n' +
        'replay --input FILE    (structural validation; does not send inputs)\n' +
        'verify --input FILE    (also checks current source hashes; never rewrites fixtures)',
    );
    return;
  }
  oneOf(command, ['sanitize', 'replay', 'verify']);
  const options = {};
  for (let i = 0; i < rest.length; i++) {
    const k = rest[i];
    check(['--input', '--output', '--synthetic-fixture'].includes(k) && options[k] === undefined);
    if (k === '--synthetic-fixture') options[k] = true;
    else {
      check(typeof rest[i + 1] === 'string' && !rest[i + 1].startsWith('--'));
      options[k] = rest[++i];
    }
  }
  check(options['--input']);
  const { value, sha256 } = readJsonBounded(options['--input']);
  if (command === 'sanitize') {
    check(options['--synthetic-fixture'] === true && options['--output']);
    const trace = sanitizeTrace(value, { syntheticFixture: true, inputSha256: sha256 });
    const result = replayTrace(trace);
    // Exclusive creation: never overwrite a golden, source, capture, or existing player's file.
    fs.writeFileSync(options['--output'], JSON.stringify(trace) + '\n', { flag: 'wx', mode: 0o600 });
    console.log(JSON.stringify({ kind: KIND, ...result, droppedFrames: trace.droppedFrames }));
  } else {
    check(options['--output'] === undefined && options['--synthetic-fixture'] === undefined);
    console.log(JSON.stringify(replayTrace(value, { verifySources: command === 'verify' })));
  }
}
module.exports = { Recorder, sanitizeTrace, replayTrace, sourceHashes, readJsonBounded, LIMITS, main };
if (require.main === module) {
  try {
    main(process.argv.slice(2));
  } catch {
    console.error('Sector trace rejected; no raw messages, identities, paths or credentials are printed. See --help.');
    process.exitCode = 1;
  }
}
