// QUB3 game server: serves the client, runs matches (bots fill empty seats), keeps pilots, credits and the ranked ladder.
'use strict';
const http = require('http'),
  fs = require('fs'),
  path = require('path'),
  crypto = require('crypto');
const { WebSocketServer } = require('ws');
const T = require('three');
const S = require('./shared.js')(T),
  RC = require('./racing.js');
const { createStore, StoreRefusal } = require('./store.js');
const MILESTONES = require('./milestones.js');
const NATIVE = require('./native-protocol.cjs');
const ORBIT = require('./greenhouse-orbit.cjs');
const PROG = require('./progression.js')(S),
  PROJECT_REWARDS = process.env.QUB3_PROJECT_REWARDS !== 'off';
const { WalDatabase } = require('./mmo/db.js');
const { GuildService, GuildError } = require('./mmo/guilds.js');
const {
  WorldEventDirector,
  VALID_SECTORS: MMO_EVENT_SECTORS,
  EVENT_ARCHETYPES: MMO_EVENT_ARCHETYPES,
} = require('./mmo/world-events.js');
const { createQuestEngine } = require('./mmo/quests.js');
const { createContractBoard } = require('./mmo/contracts.js');
const galaxy = require('./mmo/galaxy.js');
const roles = require('./mmo/roles.js');
const socialHub = require('./mmo/social-hub.js');
const {
  ensureProgression,
  allocateStatPoint,
  resetStatPoints,
  grantPilotXp,
  progressionSnapshot,
} = require('./mmo/progression.js');
const {
  RARITY_ORDER,
  RARITY_RANK,
  ensureGear,
  rollDrop,
  rollCraftedGear,
  addLootToProfile,
  equipGear,
  unequipSlot,
  salvageGear,
  computeGearModifiers,
  gearSnapshot,
} = require('./mmo/loot.js');
const {
  ensureHealing,
  grantHealingXp,
  unlockTalent: unlockHealingTalent,
  computeHealingModifiers,
  healingSnapshot,
} = require('./mmo/healing-tree.js');
const { createMetaDirector, META_SECTOR_IDS } = require('./mmo/meta-events.js');
const { createWvwEngine } = require('./mmo/wvw.js');
const { createInstanceManager } = require('./mmo/instances.js');
const { GearExchange, GuildHallService, GUILD_HALL_UPGRADES, SeasonalLeaderboards } = require('./mmo/mmo-economy.js');
const BIO = require('./mmo/bio.js');
const PORT = +process.env.PORT || 8080,
  HOST = process.env.HOST || '0.0.0.0';
const DATA = process.env.QUB3_DATA || path.join(__dirname, 'data', 'qub3.json');
const orbitRollout = ORBIT.createRollout(path.join(path.dirname(DATA), 'greenhouse-orbit-v1.epoch'));
const ORBIT_DRAIN_GRACE_MS = process.env.QUB3_TEST === '1' ? 5000 : 300000;
let orbitPairedSince = null;

const HAVEN_SEED = +process.env.HAVEN_SEED || 424242,
  HAVEN_REGROW = +process.env.HAVEN_REGROW || 1800; // seconds until a mined cube grows back
// Arena launches after 20 seconds; rating requires at least two humans on each team.
const LOBBY_MS = +process.env.LOBBY_MS || 20000,
  TICK = 1 / 30,
  STEP = S.STEP;
const OVERLOAD_MS = 15000;
const LAG_MS = +process.env.LAG_MS || 0,
  TESTHOOK = process.env.QUB3_TEST === '1';
// Human beams/bolts use the targets on the shooter's screen. At 150 ms each way,
// 130 ms interpolation + 300 ms transit + up to two 33 ms batching/tick waits needs 496 ms.
// Keep the rewind bounded and inside the 16 snapshots (~1 second) already retained.
const MAXREW = process.env.MAXREW !== undefined ? +process.env.MAXREW : 500,
  HIST = 16,
  HITLOG = !!process.env.HITLOG; // HITLOG: test only
const _bn = new T.Vector3(),
  _bv = new T.Vector3(),
  _capQ = new T.Quaternion(),
  _capL = new T.Vector3(),
  _capO = new T.Vector3(),
  _capD = new T.Vector3(),
  _capN = new T.Vector3();
// Compound oriented bounding boxes in the capital ship's local frame (+X right, +Y up, -Z bow, +Z stern),
// matching public/_world.js buildCapital() geometry so players fly cleanly along the hull, deck, and bow prongs
// instead of colliding with an invisible 190m-radius sphere. Each box is [cx, cy, cz, hx, hy, hz].
const CAPITAL_BOXES_BASE = [
  [0, -1, 0, 36, 25, 162], // main armored keel + lower keel + stern engine block
  [0, 28, 35, 29, 8, 90], // upper flight deck
  [0, 52, 83, 33, 15, 36], // raised bridge tower + bridge wings
  [-52, -4, 5, 15, 15, 135], // port inner sponson
  [52, -4, 5, 15, 15, 135], // starboard inner sponson
  [-78, -1, 45, 20, 21, 85], // port outer nacelle + wing fin
  [78, -1, 45, 20, 21, 85], // starboard outer nacelle + wing fin
  [-54, 2, -147, 14, 15, 24], // port split bow prong
  [54, 2, -147, 14, 15, 24], // starboard split bow prong
];
const CAPITAL_BOXES_DREAD = CAPITAL_BOXES_BASE.concat([
  [-78, 12, -75, 12, 33, 6], // port forward dreadnought pylon
  [78, 12, -75, 12, 33, 6], // starboard forward dreadnought pylon
  [-34, 52, -115, 6, 33, 8], // port forward dorsal spire
  [34, 52, -115, 6, 33, 8], // starboard forward dorsal spire
  [0, 38, -75, 10, 5, 63], // dorsal spine
]);
function capitalBoxes(cap) {
  return cap.npcKind === 'dreadnought' ? CAPITAL_BOXES_DREAD : CAPITAL_BOXES_BASE;
}
// Returns penetration depth (> 0) and writes world-space outward normal (from capital toward sphere) into outNormal.
function capitalSphereContact(cap, pos, radius, outNormal) {
  _capQ.copy(cap.q).invert();
  _capL.subVectors(pos, cap.pos).applyQuaternion(_capQ);
  const boxes = capitalBoxes(cap),
    r2 = radius * radius;
  let bestPen = 0,
    nx = 0,
    ny = 1,
    nz = 0;
  for (let i = 0; i < boxes.length; i++) {
    const b = boxes[i],
      dx = _capL.x - b[0],
      dy = _capL.y - b[1],
      dz = _capL.z - b[2],
      hx = b[3],
      hy = b[4],
      hz = b[5],
      qx = dx < -hx ? -hx : dx > hx ? hx : dx,
      qy = dy < -hy ? -hy : dy > hy ? hy : dy,
      qz = dz < -hz ? -hz : dz > hz ? hz : dz,
      ox = dx - qx,
      oy = dy - qy,
      oz = dz - qz,
      d2 = ox * ox + oy * oy + oz * oz;
    if (d2 >= r2) continue;
    let pen, lx, ly, lz;
    if (d2 > 1e-8) {
      const d = Math.sqrt(d2);
      pen = radius - d;
      lx = ox / d;
      ly = oy / d;
      lz = oz / d;
    } else {
      const px = hx - Math.abs(dx),
        py = hy - Math.abs(dy),
        pz = hz - Math.abs(dz);
      if (px <= py && px <= pz) {
        pen = px + radius;
        lx = dx < 0 ? -1 : 1;
        ly = 0;
        lz = 0;
      } else if (py <= pz) {
        pen = py + radius;
        lx = 0;
        ly = dy < 0 ? -1 : 1;
        lz = 0;
      } else {
        pen = pz + radius;
        lx = 0;
        ly = 0;
        lz = dz < 0 ? -1 : 1;
      }
    }
    if (pen > bestPen) {
      bestPen = pen;
      nx = lx;
      ny = ly;
      nz = lz;
    }
  }
  if (bestPen <= 0) return 0;
  outNormal.set(nx, ny, nz).applyQuaternion(cap.q).normalize();
  return bestPen;
}
// Ray (o + d*t, 0 <= t <= maxT) against capital ship compound OBB expanded by pad; returns nearest hit distance or Infinity.
function capitalRayHit(cap, capPos, o, d, maxT, pad = 0) {
  _capQ.copy(cap.q).invert();
  _capO.subVectors(o, capPos).applyQuaternion(_capQ);
  _capD.copy(d).applyQuaternion(_capQ);
  const boxes = capitalBoxes(cap);
  let best = Infinity;
  for (let i = 0; i < boxes.length; i++) {
    const b = boxes[i];
    let tmin = 0,
      tmax = Math.min(maxT, best);
    for (let axis = 0; axis < 3; axis++) {
      const orig = axis === 0 ? _capO.x : axis === 1 ? _capO.y : _capO.z,
        dir = axis === 0 ? _capD.x : axis === 1 ? _capD.y : _capD.z,
        minB = b[axis] - b[axis + 3] - pad,
        maxB = b[axis] + b[axis + 3] + pad;
      if (Math.abs(dir) < 1e-8) {
        if (orig < minB || orig > maxB) {
          tmin = 1;
          tmax = 0;
          break;
        }
      } else {
        let t1 = (minB - orig) / dir,
          t2 = (maxB - orig) / dir;
        if (t1 > t2) {
          const tmp = t1;
          t1 = t2;
          t2 = tmp;
        }
        if (t1 > tmin) tmin = t1;
        if (t2 < tmax) tmax = t2;
        if (tmin > tmax) break;
      }
    }
    if (tmin <= tmax && tmin < best) best = tmin;
  }
  return best;
}
function capitalSegHit(cap, capPos, p0, p1, pad = 0) {
  _capN.subVectors(p1, p0);
  const len = _capN.length();
  if (len < 1e-6) return capitalSphereContact(cap, p0, Math.max(0.5, pad), _capN) > 0;
  _capN.divideScalar(len);
  return capitalRayHit(cap, capPos, p0, _capN, len, pad) <= len;
}
const _flightStart = new T.Vector3(),
  _flightEnd = new T.Vector3(),
  _vNext = new T.Vector3(),
  _vUp = new T.Vector3(0, 1, 0),
  _vBossAim = new T.Vector3(),
  _mLook = new T.Matrix4();
const _aim = new T.Vector3(),
  _mo = new T.Vector3(),
  _mv = new T.Vector3(),
  _tp = new T.Vector3(),
  _bd = new T.Vector3(),
  _be = new T.Vector3();
const TZERO = new T.Vector3(),
  TUR_LO = { wep: 'laser', wep2: 'laser' },
  TUR_W = S.WEAPONS.laser,
  TUR_DMUL = 16.8 / S.WEAPONS.laser.dmg; // Engineer turret guns: still laser bolts, 16.8 damage each (as before the Pulse Laser became a beam)
// history = the snapshot samples clients interpolate between (same times, same rounding), so a rewind reproduces their screen
function histPush(s, t, p, v) {
  if (!s.hist) {
    s.hist = [];
    for (let i = 0; i < HIST; i++) s.hist.push({ t: -1, p: new T.Vector3(), v: new T.Vector3() });
    s.hi = 0;
  }
  const h = s.hist[s.hi];
  s.hi = (s.hi + 1) % HIST;
  h.t = t;
  h.p.set(p[0], p[1], p[2]);
  h.v.set(v[0], v[1], v[2]);
}
// where a client rendering time t saw ship s (mirrors the client's interp(): lerp between samples, extrapolate past the newest)
function posAt(s, t, out) {
  if (t < (s.spawnMs || 0) || !s.hist) return null;
  let a = null,
    b = null,
    L = null,
    F = null;
  for (const h of s.hist) {
    if (h.t < 0) continue;
    if (!L || h.t > L.t) L = h;
    if (!F || h.t < F.t) F = h;
    if (h.t <= t) {
      if (!a || h.t > a.t) a = h;
    } else if (!b || h.t < b.t) b = h;
  }
  if (!L) return null;
  if (t >= L.t) return out.copy(L.p).addScaledVector(L.v, Math.min(0.25, (t - L.t) / 1000));
  if (!a) return out.copy(F.p);
  return out.lerpVectors(a.p, b.p, S.clamp((t - a.t) / Math.max(1, b.t - a.t), 0, 1));
}
const _tH = new T.Vector3(),
  _tA = new T.Vector3(),
  _tB = new T.Vector3(),
  _u = new T.Vector3(),
  _w = new T.Vector3(),
  _O = new T.Vector3(); // test only: adds this much delay each way to every socket message
const SCORE_SCALE = +process.env.SCORE_SCALE || 1,
  LOADOUT_TIME = process.env.LOADOUT_TIME ? +process.env.LOADOUT_TIME : S.LOADOUT_TIME;
const log = (...a) => console.log(new Date().toISOString(), ...a);
const r2 = x => Math.round(x * 100) / 100,
  r4 = x => Math.round(x * 1e4) / 1e4,
  v3 = v => [r2(v.x), r2(v.y), r2(v.z)];
const pick = a => a[Math.floor(Math.random() * a.length)],
  uniq = a => [...new Set(a)];
// look up a key a client sent, only among an object's own keys (so 'constructor', '__proto__' and the like match nothing)
const own = (o, k) => (typeof k === 'string' && Object.prototype.hasOwnProperty.call(o, k) ? o[k] : undefined);

// ---------- persistence (store.js): the save file and the transaction ledger
const LEDGER = process.env.QUB3_LEDGER || path.join(path.dirname(DATA), 'ledger.jsonl');
const store = createStore({
  file: DATA,
  ledgerFile: LEDGER,
  log,
  allowFresh: process.env.QUB3_ALLOW_FRESH === '1',
  verify: process.env.QUB3_STORE_VERIFY === '1',
  verifyLog: process.env.QUB3_STORE_VERIFY_LOG || null,
  defaults: { players: {}, bots: null, steam: {}, bans: {} },
  label: tok => pidOf(tok),
  // pilots the game may be changing right now: everyone connected, and every pilot's ship in a match or sector
  // (a logged-off pilot's ship can stay in a sector)
  livePlayers: () => {
    const live = new Set();
    for (const c of conns) if (c.tok) live.add(c.tok);
    for (const m of matches.values()) for (const s of m.ships) if (s.tok) live.add(s.tok);
    return live;
  },
});
try {
  store.load();
} catch (e) {
  if (!(e instanceof StoreRefusal)) throw e;
  console.error(e.message);
  process.exit(1);
}
const DB = store.data;
// save(tok): schedule a write; pass the pilot's token when the change may be to a pilot who is not in play.
const save = tok => store.save(tok),
  saveNow = () => store.saveNow(),
  flushLedger = () => store.flushLedger();
// bot ladder entries: one per callsign. When callsigns are added, existing bots keep their rating and record, and new ones spread across the rating range.
if (!Array.isArray(DB.bots) || DB.bots.length !== S.NAMES.length) {
  const r = S.rng(11),
    old = new Map((Array.isArray(DB.bots) ? DB.bots : []).map(b => [b.name, b]));
  DB.bots = S.NAMES.map((n, i) => {
    const j = old.size ? (i * 37) % S.NAMES.length : i,
      f = {
        name: n,
        rating: Math.round(830 + (j / (S.NAMES.length - 1)) ** 1.1 * 1500 + r() * 70),
        w: Math.floor(r() * 60 + 10),
        l: Math.floor(r() * 60 + 10),
      };
    return old.get(n) || f;
  });
}
// A look is three shape slots followed by three palette slots. A fallback is
// never consent: only a previously valid, explicitly confirmed look stays confirmed.
const validPilotLook = look => typeof look === 'string' && /^[0-2]{3}[0-5]{3}$/.test(look);
const DASHBOARDS = ['crumbpod', 'whale', 'hub', 'hula'];
function migratePilotStyle(p) {
  const valid = validPilotLook(p.pilotLook);
  p.pilotConfirmed = valid && p.pilotConfirmed === true;
  if (!valid) p.pilotLook = '000023';

  // Entitlements come only from the saved collection, never fish or an equipped ID.
  const owned = Array.isArray(p.dashboardOwned) ? p.dashboardOwned : [];
  p.dashboardOwned = DASHBOARDS.filter(id => id === 'crumbpod' || owned.includes(id));
  const equipped = {};
  if (p.dashboardByHull && typeof p.dashboardByHull === 'object' && !Array.isArray(p.dashboardByHull)) {
    for (const hull of p.owned.hull) {
      const id = own(p.dashboardByHull, hull);
      if (id === 'none' || p.dashboardOwned.includes(id)) equipped[hull] = id;
    }
  }
  p.dashboardByHull = equipped; // Missing means Crumbpod; 'none' is an explicit choice.
}
function migrate(p) {
  const veteran =
    p.matches > 0 ||
    p.credits > 0 ||
    Object.values(p.skills || {}).some(x => x > 0) ||
    ['hull', 'wep', 'shd'].some(
      k =>
        Array.isArray((p.owned || {})[k]) &&
        p.owned[k].some(x => x !== { hull: 'fighter', wep: 'laser', shd: 'adaptive' }[k]),
    );
  if (typeof p.tutDone !== 'boolean') {
    p.tutDone = !!veteran;
    p.tutOffer = !!veteran;
  }
  if (typeof p.tutOffer !== 'boolean') p.tutOffer = false;
  if (typeof p.named !== 'boolean') p.named = !!(veteran && p.callsign && !/^Pilot(?:-\d{3})?$/i.test(p.callsign));
  if (!Number.isFinite(p.haulAcc) || p.haulAcc < 0) p.haulAcc = 0;
  p.finishes = Array.isArray(p.finishes)
    ? [...new Set(p.finishes.filter(k => Object.hasOwn(S.FINISHES, k) || k === 'hunterGlow'))]
    : [];
  p.tradeSeq = Number.isSafeInteger(p.tradeSeq) && p.tradeSeq >= 0 ? p.tradeSeq : 0;
  p.cosmetics = Array.isArray(p.cosmetics) ? p.cosmetics.filter(k => S.SKINS.includes(k)) : [];
  p.lo = S.cleanLo(p.lo);
  if (typeof p.credits !== 'number') p.credits = 0;
  if (!p.owned || !Array.isArray(p.owned.hull)) p.owned = { hull: [], wep: Object.keys(S.WEAPONS), shd: ['adaptive'] };
  // weapons and shields cost credits again (they were free for a day; nobody had bought any before that)
  if (!p.priceV) {
    p.owned.wep = Object.keys(S.WEAPONS);
    p.owned.shd = ['adaptive'];
    p.priceV = 1;
  }
  for (const [k, o, d] of [
    ['hull', S.HULLS, 'fighter'],
    ['wep', S.WEAPONS, 'laser'],
    ['shd', S.SHIELDS, 'adaptive'],
  ]) {
    const a = Array.isArray(p.owned[k]) ? p.owned[k].filter(x => own(o, x)) : [];
    if (!a.includes(d)) a.unshift(d);
    p.owned[k] = uniq(a);
  }
  for (const wk of Object.keys(S.WEAPONS)) {
    if (!p.owned.wep.includes(wk)) p.owned.wep.push(wk);
  }
  migratePilotStyle(p);
  p.picked = true; // no starter choice any more: everyone has the Fighter
  p.owned.trails = Object.keys(S.TRAILS).filter(k => Array.isArray(p.owned.trails) && p.owned.trails.includes(k));
  p.up = S.cleanUp(p.up);
  if (p.owned.hull.length) p.lo = S.ownedLo(p.lo, p.owned, p.cosmetics, p.finishes);
  // each hull remembers its own weapons and shield
  const los = {};
  if (p.los && typeof p.los === 'object')
    for (const h in S.HULLS)
      if (p.los[h]) {
        const c = S.cleanLo(
          Object.assign({ paint: p.lo.paint, trim: p.lo.trim, eng: p.lo.eng }, p.los[h], { hull: h }),
        );
        los[h] = {
          wep: c.wep,
          wep2: c.wep2,
          shd: c.shd,
          paint: c.paint,
          trim: c.trim,
          gearPaint: c.gearPaint,
          eng: c.eng,
        };
      }
  p.los = los;
  const st = (o, keys) => {
    const r = {};
    for (const k of keys) r[k] = o && Number.isInteger(o[k]) && o[k] > 0 ? o[k] : 0;
    return r;
  };
  p.cargo = st(p.cargo, S.VAULT_KEYS);
  p.vault = st(p.vault, S.VAULT_KEYS);
  const mounts = {};
  for (const hull of Object.keys(S.HULLS)) {
    if (p.mounts && Object.hasOwn(p.mounts, hull)) mounts[hull] = S.mountLayout(p.mounts[hull]);
  }
  p.mounts = mounts;
  const f = p.fit || {};
  p.fit = {};
  for (const k of S.FIT_SLOTS) p.fit[k] = f[k] && S.fitsSlot(S.CRAFT[f[k]], k) ? f[k] : null;
  const tr = p.toolRarities && typeof p.toolRarities === 'object' ? p.toolRarities : {};
  p.toolRarities = {};
  for (const [k, r] of Object.entries(tr)) {
    if (own(S.CRAFT, k) && S.CRAFT[k]?.slot === 'tool' && Object.hasOwn(RARITY_RANK, r)) p.toolRarities[k] = r;
  }
  if (!p.fitMoved) {
    for (const k of S.FIT_SLOTS) {
      const it = p.fit[k];
      if (it) {
        if (p.vault[it] > 0) p.vault[it]--;
        else p.fit[k] = null;
      }
    }
    p.fitMoved = 1;
  }
  if (!p.bait || !Object.hasOwn(S.BAITS, p.bait.item) || !Number.isInteger(p.bait.n) || p.bait.n <= 0) p.bait = null;
  if (p.bait) {
    p.bait.n = Math.min(p.bait.n, S.BAIT_CAP);
    if (S.CRAFT[p.fit.tool]?.fam !== 'rig') unloadBait(p);
  }
  const sk = p.skills || {};
  p.skills = {};
  for (const k of [
    'mining',
    'salvage',
    'engineering',
    'hauling',
    'hacking',
    'piloting',
    'fishing',
    'botany',
    'skimming',
    'cooking',
  ])
    p.skills[k] = Number.isFinite(sk[k]) && sk[k] > 0 ? sk[k] : 0;
  BIO.ensureBio(p);
  {
    const fl = p.flog || {};
    p.flog = {};
    for (const k in fl) if (own(S.FISH, k) && Number.isInteger(fl[k]) && fl[k] > 0) p.flog[k] = fl[k];
  }
  PROG.normalize(p);
  if (!Number.isFinite(p.credits) || p.credits < 0) p.credits = 0;
  p.credits = Math.floor(p.credits);
  if (!Number.isFinite(p.playSec)) p.playSec = 0;
  return p;
}
for (const p of Object.values(DB.players)) migrate(p);
// ---------- transaction log: one JSON line per change to a pilot's credits or items (append-only; admin.js log <pilot>)
function ledger(tok, k, d) {
  const p = DB.players[tok];
  if (!p) return;
  const e = Object.assign({ t: new Date().toISOString(), pid: pidOf(tok), name: p.callsign, k }, d);
  for (const f of ['items', 'cargo', 'vault'])
    if (e[f]) {
      for (const x in e[f]) if (!e[f][x]) delete e[f][x];
      if (!Object.keys(e[f]).length) delete e[f];
    }
  if (e.cr !== undefined) e.bal = p.credits;
  store.appendLedger(JSON.stringify(e));
}
// the hold carries anything the vault can (containers hold refined materials and modules)
const itemName = k => S.NAMES2[k] || (S.CRAFT[k] && S.CRAFT[k].name) || k;
const cargoUsed = p => S.VAULT_KEYS.reduce((n, k) => n + (p.cargo[k] || 0), 0);
const neg = o => {
  const r = {};
  for (const k in o) r[k] = -o[k];
  return r;
};
const _pidCache = new Map();
const pidOf = tok => {
  if (!tok) return '';
  let id = _pidCache.get(tok);
  if (!id) {
    id = crypto.createHash('sha256').update(tok).digest('hex').slice(0, 12);
    _pidCache.set(tok, id);
  }
  return id;
};

// ---------- MMO systems: WAL database, Guilds, Wizard's Vault Quests & Dynamic Sector World Events
const MMO_WAL_DIR = process.env.QUB3_DATA_DIR
  ? path.join(process.env.QUB3_DATA_DIR, 'mmo-wal')
  : path.join(path.dirname(DATA), 'mmo-wal');
const mmoDb = new WalDatabase(MMO_WAL_DIR);
const mmoPidToTok = new Map();
for (const tok of Object.keys(DB.players)) mmoPidToTok.set(pidOf(tok), tok);
function mmoTokOfPid(pid) {
  if (!pid) return null;
  const cached = mmoPidToTok.get(pid);
  if (cached && DB.players[cached]) return cached;
  for (const tok of Object.keys(DB.players)) {
    const pId = pidOf(tok);
    mmoPidToTok.set(pId, tok);
    if (pId === pid) return tok;
  }
  return null;
}
function mmoConnsByPid(pid) {
  const out = [];
  for (const c of conns) if (c.tok && pidOf(c.tok) === pid) out.push(c);
  return out;
}
function mmoDisplayName(tok, callsign) {
  if (!tok) return callsign;
  return guildService.formatCallsign(pidOf(tok), callsign);
}

const guildService = new GuildService(mmoDb, {
  onSpendCredits: (pid, amount, reason) => {
    const tok = mmoTokOfPid(pid);
    const p = tok && DB.players[tok];
    if (!p || p.credits < amount) return false;
    p.credits -= amount;
    ledger(tok, reason || 'guild_spend', { cr: -amount });
    save(tok);
    return true;
  },
  onGrantCredits: (pid, amount, reason) => {
    const tok = mmoTokOfPid(pid);
    const p = tok && DB.players[tok];
    if (!p) return false;
    p.credits += amount;
    ledger(tok, reason || 'guild_grant', { cr: amount });
    save(tok);
    return true;
  },
  onTakeItem: (pid, item, qty) => {
    const tok = mmoTokOfPid(pid);
    const p = tok && DB.players[tok];
    const k = item && item.itemId;
    if (!p || !S.VAULT_KEYS.includes(k) || (p.vault[k] || 0) < qty) return false;
    p.vault[k] -= qty;
    ledger(tok, 'guild_vault_deposit_item', { vault: { [k]: -qty } });
    save(tok);
    return true;
  },
  onGiveItem: (pid, item, qty) => {
    const tok = mmoTokOfPid(pid);
    const p = tok && DB.players[tok];
    const k = item && item.itemId;
    if (!p || !S.VAULT_KEYS.includes(k)) return false;
    p.vault[k] = (p.vault[k] || 0) + qty;
    ledger(tok, 'guild_vault_withdraw_item', { vault: { [k]: qty } });
    save(tok);
    return true;
  },
});

const questEngine = createQuestEngine({ db: mmoDb });
const mmoEventCredited = new Map(); // eventId -> Set<pid> so Dynamic Event Responder increments once per event

const mmoContractWallet = {
  getBalance(pid) {
    const tok = mmoTokOfPid(pid);
    const p = tok && DB.players[tok];
    return p ? Math.max(0, Math.floor(Number(p.credits) || 0)) : 0;
  },
  debit(pid, amount, reason, meta = {}) {
    if (!Number.isSafeInteger(amount) || amount <= 0) {
      return { ok: false, error: 'Debit amount must be a positive integer' };
    }
    const tok = mmoTokOfPid(pid);
    const p = tok && DB.players[tok];
    if (!p || p.credits < amount) {
      return { ok: false, error: 'Insufficient credits' };
    }
    p.credits -= amount;
    ledger(tok, reason || 'contract_debit', { cr: -amount, ...meta });
    save(tok);
    for (const c of mmoConnsByPid(pid)) {
      send(c, { t: 'prof', prof: pubProf(p) });
      if (c.match && c.ship) c.match.cargo(c.ship);
    }
    return { ok: true, balance: p.credits };
  },
  credit(pid, amount, reason, meta = {}) {
    if (!Number.isSafeInteger(amount) || amount <= 0) {
      return { ok: false, error: 'Credit amount must be a positive integer' };
    }
    const tok = mmoTokOfPid(pid);
    const p = tok && DB.players[tok];
    if (!p) {
      return { ok: false, error: 'Pilot not found' };
    }
    p.credits += amount;
    ledger(tok, reason || 'contract_credit', { cr: amount, ...meta });
    save(tok);
    for (const c of mmoConnsByPid(pid)) {
      send(c, { t: 'prof', prof: pubProf(p) });
      if (c.match && c.ship) c.match.cargo(c.ship);
    }
    return { ok: true, balance: p.credits };
  },
};

const contractBoard = createContractBoard({
  wallet: mmoContractWallet,
  onRewardAwarded: (pilotId, payout) => {
    const tokens = Math.max(0, Math.floor(payout.novaTokens || 0));
    if (tokens > 0) questEngine.grantTokens(pilotId, tokens);
    const connsForPilot = mmoConnsByPid(pilotId);
    let xpAwarded = false;
    for (const c of connsForPilot) {
      if (tokens > 0) send(c, { t: 'quests', ...questEngine.buildClientSnapshot(pilotId) });
      send(c, {
        t: 'note',
        msg: `Contract complete: +${payout.credits} cr${tokens > 0 ? `, +${tokens} Nova Tokens` : ''}, +${payout.repGained} rep (${payout.factionRank}).`,
      });
      if (!xpAwarded) {
        awardPilotXp(c, 90, 'contract');
        xpAwarded = true;
      }
    }
    if (!xpAwarded) {
      const tok = mmoTokOfPid(pilotId);
      const p = tok && DB.players[tok];
      if (p) {
        try {
          grantPilotXp(p, 90, 'contract');
          save(tok);
        } catch (e) {}
      }
    }
  },
});

const tradeManager = socialHub.createTradeManager();
const chatRouter = socialHub.createChatRouter();

function mmoPushDirectTrade(trade, extra = {}) {
  if (!trade || !Array.isArray(trade.pilots)) return;
  const payload = { t: 'directTrade', ok: true, ...extra, trade };
  for (const pid of trade.pilots) {
    for (const rc of mmoConnsByPid(pid)) send(rc, payload);
  }
}

function mmoOnlineHubConn(pid) {
  const list = mmoConnsByPid(pid);
  for (const rc of list) if (dockedAtHub(rc)) return rc;
  return list[0] || null;
}

function mmoResolvePilotId(rawId, rawCallsign) {
  if (typeof rawId === 'string' && rawId.trim()) {
    const trimmed = rawId.trim();
    if (mmoTokOfPid(trimmed)) return trimmed;
    const byName = findPilots(trimmed);
    if (byName.length === 1) return pidOf(byName[0]);
    return trimmed;
  }
  if (typeof rawCallsign === 'string' && rawCallsign.trim()) {
    const byName = findPilots(rawCallsign.trim());
    if (byName.length === 1) return pidOf(byName[0]);
  }
  return '';
}

const DEFAULT_GUILD_BUFFS = Object.freeze({
  miningYieldMult: 1,
  wvwXpMult: 1,
  bossDamageMult: 1,
  fishingLuckMult: 1,
  pilotXpMult: 1,
  rareDropLuckMult: 1,
  prestige: 0,
});

function getPilotGuildBuffs(pid) {
  if (!pid) return DEFAULT_GUILD_BUFFS;
  try {
    const g = guildService.getGuildByPilot(pid);
    if (!g) return DEFAULT_GUILD_BUFFS;
    return guildHallService.getGuildBuffs(g.id);
  } catch (e) {
    return DEFAULT_GUILD_BUFFS;
  }
}

function mmoGuildTagOfPilot(pid) {
  if (!pid) return null;
  try {
    const g = guildService.getGuildByPilot(pid);
    return g && g.tag ? g.tag : null;
  } catch (e) {
    return null;
  }
}

function awardPilotXp(c, amount, source) {
  try {
    if (!c || !c.prof) return null;
    const baseAmt = Math.floor(Number(amount) || 0);
    if (baseAmt <= 0) return null;
    const pid = c.tok ? pidOf(c.tok) : null;
    const gBuffs = getPilotGuildBuffs(pid);
    // Haven signature zone mechanic: Solaris Sanctuary grants +20% Pilot XP for Lv 1-10 pilots
    const havenBonus = c.match && c.match.sector === 'haven' && (c.prof.pilotLevel || 1) <= 10 ? 1.2 : 1;
    const amt = Math.max(1, Math.round(baseAmt * (gBuffs.pilotXpMult || 1) * havenBonus));
    const res = grantPilotXp(c.prof, amt, source);
    if (c.tok) save(c.tok);
    send(c, {
      t: 'pilotXp',
      gained: res.gained,
      source: res.source,
      oldLevel: res.oldLevel,
      newLevel: res.newLevel,
      leveledUp: res.leveledUp,
      progression: res.snapshot,
    });
    if (res.leveledUp) {
      send(c, { t: 'note', msg: `Pilot Level ${res.newLevel} reached!` });
    }
    return res;
  } catch (e) {
    log('awardPilotXp error', e && e.message);
    return null;
  }
}

function grantLootItemToConn(c, item, secName) {
  if (!c || !c.prof || !item) return null;
  ensureProgression(c.prof);
  ensureGear(c.prof);
  const owner = c.prof.callsign || (c.acct && c.acct.user) || 'Pilot';
  const addRes = addLootToProfile(c.prof, item);
  if (c.tok) save(c.tok);
  const isRelic = !!item.oneOfOne;
  const snap = gearSnapshot(c.prof);
  send(c, {
    t: 'lootDrop',
    item,
    isRelic,
    owner,
    autoSalvaged: !!addRes.autoSalvaged,
    salvageCredits: addRes.credits || 0,
  });
  send(c, { t: 'gear', gear: snap });
  if (addRes.autoSalvaged) {
    send(c, { t: 'prof', prof: pubProf(c.prof) });
    send(c, { t: 'note', msg: `Gear bag full — ${item.name} auto-salvaged for +${addRes.credits} cr.` });
  }
  if (isRelic || item.rarity === 'unique') {
    const m = SECT[secName];
    const announcement = isRelic
      ? `SERVER RELIC CLAIMED! ${owner} recovered the 1-of-1 ${item.name} in ${secName}!`
      : `${owner} recovered a Unique drop: ${item.name} in ${secName}!`;
    if (m) {
      for (const sh of m.humans()) {
        if (sh.human && sh.human !== c) {
          send(sh.human, {
            t: 'lootDrop',
            item,
            isRelic,
            owner,
            sectorAnnouncement: true,
          });
        }
        if (sh.human) send(sh.human, { t: 'note', msg: announcement });
      }
    } else {
      send(c, { t: 'note', msg: announcement });
    }
  }
  return { item, addRes, gear: snap };
}

function rollLootForConn(c, sectorId, source, extraLuck = 0, opts = {}) {
  try {
    if (!c || !c.prof) return null;
    ensureProgression(c.prof);
    ensureGear(c.prof);
    const pid = c.tok ? pidOf(c.tok) : null;
    const gBuffs = getPilotGuildBuffs(pid);
    const mods = computeGearModifiers(c.prof);
    const guildLuck = Math.max(0, (gBuffs.rareDropLuckMult || 1) - 1);
    const secName = sectorId || (c.match && c.match.sector) || 'haven';
    const zoneLuckBonus =
      secName === 'reach' && (source === 'salvage' || source === 'npc') ? 0.25 : secName === 'rim' ? 0.35 : 0;
    const luckBonus = Math.max(
      0,
      (Number(extraLuck) || 0) + Math.max(0, (mods.fishingLuckMult || 1) - 1) * 0.25 + guildLuck + zoneLuckBonus,
    );
    const owner = c.prof.callsign || (c.acct && c.acct.user) || 'Pilot';
    const minRarity = opts && typeof opts.guaranteedRarity === 'string' ? opts.guaranteedRarity.toLowerCase() : null;
    const minRank = minRarity ? RARITY_ORDER.indexOf(minRarity) : -1;
    let item = rollDrop({
      sectorId: secName,
      source: source || 'npc',
      pilotLevel: c.prof.pilotLevel || 1,
      luckBonus,
      forceSlot: opts.forceSlot || null,
      excludeSlot: opts.excludeSlot || null,
      walDb: mmoDb,
      ownerName: owner,
    });
    if (minRank >= 0 && item && RARITY_ORDER.indexOf(item.rarity) < minRank) {
      for (let attempt = 0; attempt < 24; attempt++) {
        const candidate = rollDrop({
          sectorId: attempt >= 8 ? 'rim' : secName,
          source: 'boss',
          pilotLevel: Math.max(c.prof.pilotLevel || 1, 55),
          luckBonus: luckBonus + 1 + attempt * 0.35,
          forceSlot: opts.forceSlot || null,
          excludeSlot: opts.excludeSlot || null,
          walDb: mmoDb,
          ownerName: owner,
        });
        if (candidate && RARITY_ORDER.indexOf(candidate.rarity) >= minRank) {
          item = candidate;
          break;
        }
      }
    }
    return item || null;
  } catch (e) {
    log('rollLootForConn error', e && e.message);
    return null;
  }
}

function tryAwardLootDrop(c, sectorId, source, extraLuck = 0, opts = {}) {
  try {
    const secName = sectorId || (c && c.match && c.match.sector) || 'haven';
    const item = rollLootForConn(c, secName, source, extraLuck, opts);
    if (!item) return null;
    return grantLootItemToConn(c, item, secName);
  } catch (e) {
    log('tryAwardLootDrop error', e && e.message);
    return null;
  }
}

function mmoGrantWorldEventPayout(payout) {
  if (!payout || !payout.pilotId) return;
  const tok = mmoTokOfPid(payout.pilotId);
  const p = tok && DB.players[tok];
  const tokens = Math.max(0, Math.floor(payout.novaTokens || 0));
  if (tokens > 0) questEngine.grantTokens(payout.pilotId, tokens);
  if (p) {
    const cr = Math.max(0, Math.floor(payout.credits || 0));
    if (cr > 0) p.credits += cr;
    const mats = {};
    if (payout.materials && typeof payout.materials === 'object') {
      for (const [k, qty] of Object.entries(payout.materials)) {
        const n = Math.floor(qty);
        if (n > 0 && S.VAULT_KEYS.includes(k)) {
          p.vault[k] = (p.vault[k] || 0) + n;
          mats[k] = n;
        }
      }
    }
    ledger(tok, 'world_event_reward', {
      eventId: payout.eventId,
      tier: payout.tier,
      cr,
      tokens,
      vault: mats,
    });
    save(tok);
    const tier = String(payout.tier || 'participant').toLowerCase();
    const eventXp = tier === 'gold' ? 250 : tier === 'silver' ? 175 : tier === 'bronze' ? 115 : 80;
    const eventConns = mmoConnsByPid(payout.pilotId);
    let eventProgAwarded = false;
    for (const c of eventConns) {
      send(c, { t: 'prof', prof: pubProf(p) });
      send(c, { t: 'quests', ...questEngine.buildClientSnapshot(payout.pilotId) });
      send(c, {
        t: 'note',
        msg: `World Event reward (${tier.toUpperCase()}): +${cr} cr, +${tokens} Nova Tokens!`,
      });
      if (!eventProgAwarded) {
        awardPilotXp(c, eventXp, 'world_event');
        if (tier === 'gold' || tier === 'silver') {
          tryAwardLootDrop(c, payout.sector || 'haven', tier === 'gold' ? 'event_gold' : 'event_silver');
        }
        eventProgAwarded = true;
      }
    }
    if (!eventProgAwarded) {
      try {
        grantPilotXp(p, eventXp, 'world_event');
        save(tok);
      } catch (e) {}
    }
  }
}

const worldEventDirector = new WorldEventDirector({
  autoSpawn: false,
  spawnCooldownMs: +process.env.QUB3_EVENT_COOLDOWN_MS || 2 * 60 * 1000,
  onEventStarted: event => {
    const m = SECT[event.sector];
    if (!m) return;
    for (const s of m.humans()) {
      const pid = s.tok ? pidOf(s.tok) : null;
      send(s.human, {
        t: 'worldEvent',
        event,
        ...worldEventDirector.snapshotForSector(event.sector, { pilotId: pid }),
      });
      send(s.human, { t: 'note', msg: `Dynamic World Event started in ${event.sector}: ${event.name}!` });
    }
  },
  onPhaseChanged: (event, info) => {
    const m = SECT[event.sector];
    if (!m) return;
    for (const s of m.humans()) {
      const pid = s.tok ? pidOf(s.tok) : null;
      send(s.human, {
        t: 'worldEvent',
        event,
        phaseChanged: info,
        ...worldEventDirector.snapshotForSector(event.sector, { pilotId: pid }),
      });
    }
  },
  onEventCompleted: (event, payouts) => {
    mmoEventCredited.delete(event.id);
    try {
      mmoDb.set('events', event.id, {
        id: event.id,
        archetype: event.archetype,
        sector: event.sector,
        outcome: event.outcome,
        endedAt: event.endedAt,
        participantCount: Array.isArray(payouts) ? payouts.length : 0,
      });
    } catch (e) {
      log('worldEvent persist error', e.message);
    }
    if (Array.isArray(payouts)) {
      for (const payout of payouts) {
        const claim = worldEventDirector.claimReward(event.id, payout.pilotId);
        if (claim.ok) mmoGrantWorldEventPayout(claim.payout);
      }
    }
    const m = SECT[event.sector];
    if (!m) return;
    for (const s of m.humans()) {
      const pid = s.tok ? pidOf(s.tok) : null;
      send(s.human, {
        t: 'worldEvent',
        event,
        completed: true,
        ...worldEventDirector.snapshotForSector(event.sector, { pilotId: pid }),
      });
      send(s.human, {
        t: 'note',
        msg: `World Event finished in ${event.sector}: ${event.name} (${event.outcome || 'completed'}).`,
      });
    }
  },
});

const gearExchange = new GearExchange({ walDb: mmoDb });
const guildHallService = new GuildHallService({ walDb: mmoDb });
const seasonalLeaderboards = new SeasonalLeaderboards({ walDb: mmoDb });

function mmoBroadcastMeta(sectorId, extra = {}) {
  const m = SECT[sectorId];
  if (!m) return;
  const meta = metaDirector.sectorSnapshot(sectorId);
  const global = metaDirector.globalSnapshot();
  for (const s of m.humans()) {
    if (s.human) {
      send(s.human, { t: 'metaEvent', sector: sectorId, meta, global, ...extra });
    }
  }
}

const metaDirector = createMetaDirector({
  onPhaseChange: info => {
    if (!info || !info.sectorId) return;
    const m = SECT[info.sectorId];
    if (m) {
      if (info.bossPhase === 2 || info.escortSurge) m.onWorldBossPhase(2, info);
      else if (info.bossPhase === 3 || info.enraged) m.onWorldBossPhase(3, info);
      else if (info.reason === 'expired' || info.stage === 4) m.despawnWorldBoss(false);
    }
    mmoBroadcastMeta(info.sectorId, { phaseChanged: info.reason || 'phase' });
  },
  onBossSpawn: info => {
    if (!info || !info.sectorId) return;
    const m = sector(info.sectorId);
    if (m && info.boss) {
      m.spawnWorldBoss(info);
      for (const s of m.humans()) {
        if (s.human) {
          send(s.human, {
            t: 'note',
            msg: `World Boss spawned in ${info.sectorId}: ${info.boss.name}!`,
          });
        }
      }
    }
    mmoBroadcastMeta(info.sectorId, { bossSpawned: true });
  },
  onComplete: result => {
    if (!result) return;
    if (result.sectorId && SECT[result.sectorId]) {
      SECT[result.sectorId].despawnWorldBoss(true);
    }
    const settlements = Array.isArray(result.settlements) ? result.settlements : [];
    for (const st of settlements) {
      const tok = mmoTokOfPid(st.pilotId);
      const p = tok && DB.players[tok];
      const tokens = Math.max(0, Math.floor(st.novaTokens || 0));
      if (tokens > 0) questEngine.grantTokens(st.pilotId, tokens);
      const cr = Math.max(0, Math.floor(st.credits || 0));
      if (p) {
        if (cr > 0) p.credits += cr;
        ledger(tok, 'meta_event_reward', {
          sector: result.sectorId,
          metaId: result.metaId,
          medal: st.medal,
          cr,
          tokens,
        });
        save(tok);
      }
      try {
        seasonalLeaderboards.recordScore(
          'world_bosses',
          st.pilotId,
          st.name || (p && p.callsign) || st.pilotId,
          mmoGuildTagOfPilot(st.pilotId),
          1,
          'add',
        );
      } catch (e) {
        log('meta leaderboard error', e && e.message);
      }
      const connsForPilot = mmoConnsByPid(st.pilotId);
      const guaranteedRarity = (st.lootDrops && st.lootDrops[0] && st.lootDrops[0].guaranteedRarity) || 'rare';
      let awardedOnline = false;
      for (const c of connsForPilot) {
        if (p) send(c, { t: 'prof', prof: pubProf(p) });
        if (tokens > 0) send(c, { t: 'quests', ...questEngine.buildClientSnapshot(st.pilotId) });
        send(c, {
          t: 'note',
          msg: `Meta-Event Victory (${String(st.medal || 'bronze').toUpperCase()}): +${cr} cr, +${tokens} Nova Tokens!`,
        });
        if (!awardedOnline) {
          awardPilotXp(c, st.xp || 500, 'meta_boss');
          tryAwardLootDrop(c, result.sectorId || 'haven', 'boss', st.medal === 'gold' ? 0.5 : 0.25, {
            guaranteedRarity,
          });
          awardedOnline = true;
        }
      }
      if (!awardedOnline && p) {
        try {
          grantPilotXp(p, st.xp || 500, 'meta_boss');
          save(tok);
        } catch (e) {}
      }
    }
    mmoBroadcastMeta(result.sectorId, { completed: true });
  },
});

const wvwEngine = createWvwEngine({ walDb: mmoDb });

const instanceManager = createInstanceManager({
  walDb: mmoDb,
  onClear: result => {
    if (!result || !result.perPilotRewards) return;
    for (const [memberPid, reward] of Object.entries(result.perPilotRewards)) {
      if (!reward) continue;
      const connsForPilot = mmoConnsByPid(memberPid);
      if (reward.lockedOut || !reward.lootEligible) {
        for (const c of connsForPilot) {
          send(c, {
            t: 'note',
            msg: `${result.catalogName} cleared (weekly lockout already claimed for this wing).`,
          });
        }
        continue;
      }
      const tok = mmoTokOfPid(memberPid);
      const mp = tok && DB.players[tok];
      const tokens = Math.max(0, Math.floor(reward.novaTokens || 0));
      if (tokens > 0) questEngine.grantTokens(memberPid, tokens);
      const cr = Math.max(0, Math.floor(reward.credits || 0));
      if (mp) {
        if (cr > 0) mp.credits += cr;
        ledger(tok, 'instance_clear_reward', {
          catalogId: result.catalogId,
          wingIndex: result.wingIndex,
          cr,
          tokens,
        });
        save(tok);
      }
      try {
        seasonalLeaderboards.recordScore(
          'instance_clears',
          memberPid,
          (mp && mp.callsign) || memberPid,
          mmoGuildTagOfPilot(memberPid),
          1,
          'add',
        );
      } catch (e) {
        log('instance leaderboard error', e && e.message);
      }
      let awardedOnline = false;
      for (const c of connsForPilot) {
        if (mp) send(c, { t: 'prof', prof: pubProf(mp) });
        if (tokens > 0) send(c, { t: 'quests', ...questEngine.buildClientSnapshot(memberPid) });
        send(c, {
          t: 'note',
          msg: `Instance Cleared (${result.catalogName}): +${cr} cr, +${tokens} Nova Tokens!`,
        });
        if (!awardedOnline) {
          awardPilotXp(c, reward.pilotXp || 1000, 'instance_clear');
          tryAwardLootDrop(c, 'rim', 'boss', 0.4, {
            guaranteedRarity: reward.guaranteedLootTier || 'rare',
          });
          awardedOnline = true;
        }
      }
      if (!awardedOnline && mp) {
        try {
          grantPilotXp(mp, reward.pilotXp || 1000, 'instance_clear');
          save(tok);
        } catch (e) {}
      }
    }
  },
});

function mmoBroadcastInstance(instanceId, extra = {}) {
  const inst = instanceManager.getInstance(instanceId);
  if (!inst || !Array.isArray(inst.members)) return;
  for (const member of inst.members) {
    const memberConns = mmoConnsByPid(member.pilotId);
    for (const c of memberConns) {
      send(c, {
        t: 'instances',
        ok: true,
        op: 'update',
        instance: inst,
        data: instanceManager.listPublic(member.pilotId),
        ...extra,
      });
    }
  }
}

function mmoSendGuildSnapshotToMembers(guildId, extraPids = []) {
  const pids = new Set(extraPids.filter(Boolean));
  const g = guildId ? guildService.getGuild(guildId) : null;
  if (g && g.members) {
    for (const pid of Object.keys(g.members)) pids.add(pid);
  }
  for (const pid of pids) {
    const snap = guildService.getClientSnapshot(pid);
    for (const c of mmoConnsByPid(pid)) {
      send(c, { t: 'guild', ...snap });
    }
  }
}

function mmoSendWorldEventSnapshot(c, sectorName) {
  if (!c || !c.tok) return;
  const pid = pidOf(c.tok);
  const sec = sectorName || (c.match && c.match.sector) || 'haven';
  const targetSec = MMO_EVENT_SECTORS.includes(sec) ? sec : 'haven';
  const snap = worldEventDirector.snapshotForSector(targetSec, { pilotId: pid });
  send(c, {
    t: 'worldEvent',
    event: snap.events[0] || null,
    ...snap,
  });
}

function mmoRecordActivity(tok, sectorName, kind, amount = 1, meta = {}) {
  if (!tok) return;
  const p = DB.players[tok];
  if (!p) return;
  const pid = pidOf(tok);
  mmoPidToTok.set(pid, tok);
  const qRes = questEngine.recordProgress(pid, kind, amount);
  if (qRes.updated.length > 0) {
    const snap = questEngine.buildClientSnapshot(pid);
    for (const c of mmoConnsByPid(pid)) {
      send(c, { t: 'quests', ...snap });
      for (const done of qRes.newlyCompleted) {
        send(c, { t: 'note', msg: `Objective complete: ${done.title} — claim +${done.rewardTokens} Nova Tokens!` });
      }
    }
  }

  // Advance matching Hub NPC faction contracts
  const contractUpdates = [];
  if (kind === 'mine' && meta.target) {
    contractUpdates.push(
      ...contractBoard.recordPilotActivity(pid, {
        category: 'mining',
        target: meta.target,
        sector: sectorName,
        amount,
      }),
    );
  } else if (kind === 'salvage' && meta.items && typeof meta.items === 'object') {
    for (const [itemKey, qty] of Object.entries(meta.items)) {
      if (qty > 0) {
        contractUpdates.push(
          ...contractBoard.recordPilotActivity(pid, {
            category: 'salvage',
            target: itemKey,
            sector: sectorName,
            amount: qty,
          }),
        );
      }
    }
  } else if (kind === 'fish') {
    if (meta.fishId) {
      contractUpdates.push(
        ...contractBoard.recordPilotActivity(pid, {
          category: 'fishing',
          target: meta.fishId,
          sector: sectorName,
          amount,
        }),
      );
    }
    if (meta.rarity === 'rare' || meta.rarity === 'legendary') {
      contractUpdates.push(
        ...contractBoard.recordPilotActivity(pid, {
          category: 'fishing',
          target: 'rare-fish',
          sector: sectorName,
          amount,
        }),
      );
    }
  } else if (kind === 'kill' && meta.target) {
    contractUpdates.push(
      ...contractBoard.recordPilotActivity(pid, {
        category: 'combat',
        target: meta.target,
        sector: sectorName,
        amount,
      }),
    );
  }
  if (contractUpdates.length > 0) {
    const cSnap = contractBoard.snapshotBoard(pid);
    for (const c of mmoConnsByPid(pid)) {
      send(c, { t: 'contracts', ...cSnap });
      for (const cu of contractUpdates) {
        if (cu.readyToComplete) {
          send(c, { t: 'note', msg: 'Faction contract objective reached — turn it in at the Hub Contract Board!' });
        }
      }
    }
  }

  if (!sectorName || sectorName === 'hub') return;
  const displayName = mmoDisplayName(tok, p.callsign);

  // Advance open-world Sector Meta-Event / World Boss naturally
  if (META_SECTOR_IDS.includes(sectorName)) {
    const mState = metaDirector.getState(sectorName);
    if (mState) {
      if (mState.stage === 1 || mState.stage === 2) {
        let contribAmt = 0;
        let contribKind = kind;
        if (kind === 'kill') {
          contribAmt = meta.isBoss ? 40 : 15;
          contribKind = 'combat';
        } else if (kind === 'mine') {
          contribAmt = Math.max(1, amount) * 5;
          contribKind = 'mining';
        } else if (kind === 'fish') {
          contribAmt = 12;
          contribKind = 'fishing';
        } else if (kind === 'salvage') {
          contribAmt = 15;
          contribKind = 'salvage';
        }
        if (contribAmt > 0) {
          metaDirector.recordContribution(sectorName, pid, displayName, contribAmt, contribKind);
        }
      } else if (mState.stage === 3 && kind === 'kill') {
        const gBuffs = getPilotGuildBuffs(pid);
        const dmg = Math.round((meta.damage || (meta.isBoss ? 2500 : 600)) * (gBuffs.bossDamageMult || 1));
        metaDirector.damageBoss(sectorName, pid, displayName, dmg);
      }
    }
  }

  const activeEvts = worldEventDirector.getActiveEventsForSector(sectorName);
  if (!activeEvts.length) return;
  for (const evt of activeEvts) {
    let contribRes = null;
    if (evt.archetype === 'rich-vein-storm' && kind === 'mine') {
      contribRes = worldEventDirector.recordContribution(evt.id, pid, displayName, meta.eventAmount || amount, {
        kind: 'mine',
      });
    } else if (evt.archetype === 'cloud-migration' && kind === 'fish') {
      contribRes = worldEventDirector.recordContribution(evt.id, pid, displayName, 1, {
        kind: 'fish',
        rarity: meta.rarity || 'common',
      });
    } else if (evt.archetype === 'derelict-raid' && kind === 'salvage') {
      contribRes = worldEventDirector.recordContribution(evt.id, pid, displayName, meta.eventAmount || 25, {
        kind: 'salvage',
      });
    } else if (evt.archetype === 'dreadnought-incursion' && kind === 'kill') {
      if (meta.isBoss) {
        contribRes = worldEventDirector.recordBossDamage(evt.id, pid, displayName, meta.damage || 2500);
      } else {
        contribRes = worldEventDirector.recordEscortKill(evt.id, pid, displayName, 1);
      }
    }
    if (contribRes && contribRes.ok) {
      let seen = mmoEventCredited.get(evt.id);
      if (!seen) {
        seen = new Set();
        mmoEventCredited.set(evt.id, seen);
      }
      if (!seen.has(pid)) {
        seen.add(pid);
        const evQ = questEngine.recordProgress(pid, 'event', 1);
        if (evQ.updated.length > 0) {
          const snap = questEngine.buildClientSnapshot(pid);
          for (const c of mmoConnsByPid(pid)) {
            send(c, { t: 'quests', ...snap });
            for (const done of evQ.newlyCompleted) {
              send(c, {
                t: 'note',
                msg: `Objective complete: ${done.title} — claim +${done.rewardTokens} Nova Tokens!`,
              });
            }
          }
        }
      }
      if (!contribRes.completed) {
        const m = SECT[sectorName];
        if (m) {
          for (const s of m.humans()) mmoSendWorldEventSnapshot(s.human, sectorName);
        }
      }
    }
  }
}

let mmoMetaTickCount = 0;
function mmoWorldEventTick() {
  const now = Date.now();
  worldEventDirector.tick();
  metaDirector.tick(now);
  wvwEngine.tick(now);
  // 3D Crucible Warfront proximity capture tick (1s)
  const crucibleMatch = SECT.crucible;
  const crucibleObjs = S.SECTORS.crucible && S.SECTORS.crucible.warfrontObjectives;
  if (crucibleMatch && !crucibleMatch.done && crucibleObjs) {
    const livePilots = crucibleMatch.ships.filter(s => s.human && s.alive && s.tok);
    if (livePilots.length > 0) {
      let wvwChanged = false;
      const objList = Object.values(crucibleObjs);
      for (const s of livePilots) {
        const pid = pidOf(s.tok);
        const teamFaction = s.wvwFaction || (s.team === 1 ? 'solaris' : s.team === 2 ? 'obsidian' : null);
        if (!teamFaction) continue;
        for (const obj of objList) {
          const dx = s.pos.x - obj.pos[0];
          const dy = s.pos.y - obj.pos[1];
          const dz = s.pos.z - obj.pos[2];
          if (dx * dx + dy * dy + dz * dz <= obj.radius * obj.radius) {
            const capRes = wvwEngine.captureStep(obj.id, teamFaction, pid, 12);
            if (capRes && capRes.ok) {
              wvwChanged = true;
              const p = DB.players[s.tok];
              if (capRes.flipped) {
                const xpGain = capRes.warfrontXpAwarded || 100;
                awardPilotXp(s.human, xpGain, 'wvw_capture');
                try {
                  seasonalLeaderboards.recordScore(
                    'wvw_score',
                    pid,
                    (p && p.callsign) || s.name || pid,
                    mmoGuildTagOfPilot(pid),
                    Math.max(10, (capRes.factionPointsAwarded || 0) + xpGain),
                    'add',
                  );
                } catch (e) {}
                crucibleMatch.bcast({
                  t: 'note',
                  msg: `${teamFaction === 'solaris' ? 'Solaris Vanguard' : 'Obsidian Syndicate'} captured ${obj.name}!`,
                });
              }
            }
          }
        }
      }
      if (wvwChanged) {
        for (const hs of livePilots) {
          send(hs.human, {
            t: 'wvw',
            ok: true,
            op: 'tick',
            state: wvwEngine.snapshot(pidOf(hs.tok)),
          });
        }
      }
    }
  }
  mmoMetaTickCount++;
  if (mmoMetaTickCount % 5 === 0) {
    const gSnap = metaDirector.globalSnapshot(now);
    for (const sec of gSnap.activeSectors) {
      mmoBroadcastMeta(sec);
    }
  }
  for (const secName of Object.keys(SECT)) {
    if (secName === 'hub') continue;
    const m = SECT[secName];
    if (!m || m.done || m.humans().length === 0) continue;
    if (!MMO_EVENT_SECTORS.includes(secName)) continue;
    if (worldEventDirector.getActiveEventsForSector(secName).length > 0) continue;
    const lastEnd = worldEventDirector._sectorLastEndedAt.get(secName) || 0;
    if (lastEnd > 0 && now - lastEnd < worldEventDirector._spawnCooldownMs) continue;
    const eligible = Object.values(MMO_EVENT_ARCHETYPES).filter(a => a.allowedSectors.includes(secName));
    if (!eligible.length) continue;
    const pickEvt = eligible[Math.floor(Math.random() * eligible.length)];
    worldEventDirector.spawnEvent(pickEvt.id, secName);
  }
}

function allowMmo(c) {
  const now = Date.now();
  c.mmoBk = Math.min(20, (c.mmoBk === undefined ? 20 : c.mmoBk) + ((now - (c.mmoBkT || now)) / 1000) * 8);
  c.mmoBkT = now;
  if (c.mmoBk >= 1) {
    c.mmoBk -= 1;
    return true;
  }
  return false;
}
const cleanName = s =>
  String(s || '')
    .replace(/[^\w .\-]/g, '')
    .trim()
    .slice(0, 16);
// callsigns are unique (ignoring case), so a trade partner or a ladder name can't be impersonated
const nameTaken = (n, tok) => {
  const q = n.toLowerCase();
  for (const t in DB.players) if (t !== tok && (DB.players[t].callsign || '').toLowerCase() === q) return true;
  return false;
};
// the team to-do board shown on every pilot's main menu (edit it with admin.js todo ...)
if (!DB.todo)
  DB.todo = {
    title: "Sam's to-do",
    sub: 'Design game art for',
    items: ['Skybox', 'Launchers', 'Items', 'Website background'].map(t => ({ t, done: false })),
  };
const todoMsg = () => ({ t: 'todo', todo: DB.todo });
function pubProf(p) {
  return {
    cosmetics: p.cosmetics,
    skillLiveries: p.skillLiveries || [],
    equippedLivery: p.equippedLivery ?? null,
    pilotLook: p.pilotLook,
    pilotConfirmed: p.pilotConfirmed,
    dashboardOwned: p.dashboardOwned,
    dashboardByHull: p.dashboardByHull,
    project: PROG.status(p),
    cosmeticReceipts: p.cosmeticReceipts || {},
    projectRewards: PROJECT_REWARDS,
    lastRimLoss: p.lastRimLoss || null,
    solo: p.solo,
    callsign: p.callsign,
    named: p.named,
    tutDone: p.tutDone,
    tutOffer: p.tutOffer,
    rating: p.rating,
    w: p.w,
    l: p.l,
    d: p.d,
    kills: p.kills,
    deaths: p.deaths,
    matches: p.matches,
    lo: p.lo,
    credits: p.credits,
    owned: p.owned,
    up: p.up,
    picked: !!p.picked,
    vault: p.vault,
    bait: p.bait,
    finishes: p.finishes,
    tradeSeq: p.tradeSeq,
    wreckTrip: !!p.wreckTrip,
    cargo: p.cargo,
    skills: p.skills,
    fit: p.fit,
    toolRarities: p.toolRarities || {},
    flog: p.flog,
    mounts: p.mounts,
  };
}
function refreshCosmetics(p, tok) {
  const grants = PROG.awardCosmetics(p);
  if (!grants.length) return;
  save(tok);
  for (const c of conns)
    if (c.tok === tok && c.prof === p) {
      send(c, { t: 'prof', prof: pubProf(p) });
      send(c, { t: 'note', msg: 'Achievement unlocked · ' + grants.map(PROG.rewardName).join(', ') });
    }
}
const flightBlock = (c, tut) => (!c.prof.named || (c.acct && !c.acct.named) ? 'Choose a pilot name first.' : null);

// ---------- http: client files + ladder
const PUB = path.join(__dirname, 'public'),
  DLDIR = process.env.QUB3_DL || path.join(__dirname, 'downloads');
// the build id stamped into public/index.html: clients running an older page reload themselves when they reconnect
let BUILD = { m: 0, b: '' };
function build() {
  try {
    const f = path.join(PUB, 'index.html'),
      m = fs.statSync(f).mtimeMs;
    if (m !== BUILD.m) {
      const x = /const BUILD='([0-9a-f]+)'/.exec(fs.readFileSync(f, 'utf8'));
      BUILD = { m, b: x ? x[1] : '' };
    }
  } catch (e) {}
  return BUILD.b;
}
// Release identity and asynchronous, cached file-integrity checks.
const releaseInfo = require('./release-info.cjs').createReleaseInfo(__dirname);
// Browser game retired: /play, /index.html, and /download serve the native Windows Launcher download page.
const DOWNLOAD_PAGE = [path.join(PUB, 'download.html'), 'text/html; charset=utf-8', 0];
const THREE_VERSION = require('./package.json').dependencies.three,
  THREE_BUILD = path.dirname(require.resolve('three'));
const FILES = {
  '/': [path.join(PUB, 'soon.html'), 'text/html; charset=utf-8', 0],
  '/play': DOWNLOAD_PAGE,
  '/play/': DOWNLOAD_PAGE,
  '/download': DOWNLOAD_PAGE,
  '/download/': DOWNLOAD_PAGE,
  '/hulls': [path.join(PUB, 'hulls.html'), 'text/html; charset=utf-8', 0],
  '/hulls/': [path.join(PUB, 'hulls.html'), 'text/html; charset=utf-8', 0],
  '/index.html': DOWNLOAD_PAGE,
  '/icon.png': [path.join(PUB, 'icon.png'), 'image/png', 86400],
  '/shared.js': [path.join(__dirname, 'shared.js'), 'text/javascript; charset=utf-8', 0],
  [`/vendor/three/${THREE_VERSION}/three.module.js`]: [
    path.join(THREE_BUILD, 'three.module.js'),
    'text/javascript; charset=utf-8',
    86400,
  ],
  [`/vendor/three/${THREE_VERSION}/three.core.js`]: [
    path.join(THREE_BUILD, 'three.core.js'),
    'text/javascript; charset=utf-8',
    86400,
  ],
  [`/vendor/three/${THREE_VERSION}/three.webgpu.js`]: [
    path.join(THREE_BUILD, 'three.webgpu.js'),
    'text/javascript; charset=utf-8',
    86400,
  ],
  [`/vendor/three/${THREE_VERSION}/three.tsl.js`]: [
    path.join(THREE_BUILD, 'three.tsl.js'),
    'text/javascript; charset=utf-8',
    86400,
  ],
  '/favicon.svg': [path.join(PUB, 'favicon.svg'), 'image/svg+xml', 86400],
};
// Versioned workshop art: explicit public assets, separate from player data.
for (const file of [
  'fishing-rig-v2.png',
  'mining-laser-v2.png',
  'pulse-laser-v1.png',
  'autocannon-v1.png',
  'rocket-pods-v1.png',
  'mag-driver-v1.png',
  'cargo-pod-v1.png',
  'armor-plating-v1.png',
  'weapon-tuning-kit-v1.png',
  'shield-booster-v1.png',
  'qubite-lattice-v1.png',
])
  FILES['/assets/workshop/' + file] = [path.join(PUB, 'assets', 'workshop', file), 'image/png', 86400];
// tester password on /play, register-interest signups, trailer media (see site.js)
const SITE = require('./site');
SITE.init({ dataDir: path.dirname(DATA), log });
// player accounts (accounts.js): username + password owning one pilot. Off with QUB3_ACCOUNTS=off (then the old per-browser token works as before).
const ACC = require('./accounts.js'),
  ACCOUNTS = process.env.QUB3_ACCOUNTS !== 'off';
function newPilot(name, lo) {
  let nm = cleanName(name) || 'Pilot';
  if (nameTaken(nm, null)) nm = nm.slice(0, 12) + '-' + Math.floor(100 + Math.random() * 900);
  const tok = crypto.randomBytes(24).toString('hex');
  DB.players[tok] = migrate({
    callsign: nm,
    named: false,
    tutDone: false,
    tutOffer: false,
    rating: 1100,
    w: 0,
    l: 0,
    d: 0,
    kills: 0,
    deaths: 0,
    matches: 0,
    lo: S.cleanLo(lo),
    created: Date.now(),
  });
  return tok;
}
ACC.init({
  DB,
  save,
  log,
  publicDir: PUB,
  pilots: {
    exists: t => !!own(DB.players, t),
    byPid: pid => Object.keys(DB.players).find(t => pidOf(t) === pid) || null,
    create: n => newPilot(n),
    nameTaken,
    cleanName,
    pidOf,
    nameOf: t => DB.players[t].callsign,
    playSec: t => (own(DB.players, t) || {}).playSec || 0,
    claimable: t => !!own(DB.players, t) && !DB.players[t].steam,
    setName: (t, n) => {
      DB.players[t].callsign = n;
      DB.players[t].named = true;
      store.touch(t); // accounts.js saves; the pilot may be offline (a carried-over pilot)
      for (const c of conns) if (c.tok === t && c.prof) send(c, { t: 'prof', prof: pubProf(c.prof) });
    },
  },
  tester: SITE.tester || { fromPassword: () => null, fromReq: () => null }, // site.js (live server only) maps a tester password / gate cookie to its tester
  onSignOut: o => {
    for (const c of conns)
      if (c.acct && (o.session ? c.sess === o.session : c.acct.id === o.acct && c.sess !== o.except)) {
        if (c.match) c.match.leave(c, 'disconnect');
        unqueue(c);
        partyLeave(c);
        c.tok = null;
        c.prof = null;
        refuse(c, 'You signed out.', null, 'signin');
      }
  },
});
if (SITE.setAccountCreator) SITE.setAccountCreator(ACC.createApproved);
const SECTOR_LEVEL_BANDS = {
  haven: { min: 1, max: 5, hpMult: 0.35, dmgMult: 0.25, name: 'Solara Belt' },
  abyss: { min: 10, max: 20, hpMult: 1.5, dmgMult: 1.35, name: 'Velvet Abyss' },
  drift: { min: 20, max: 30, hpMult: 2.2, dmgMult: 1.8, name: 'The Drift' },
  foundry: { min: 30, max: 40, hpMult: 3.1, dmgMult: 2.3, name: 'The Foundry' },
  reach: { min: 40, max: 50, hpMult: 4.2, dmgMult: 2.9, name: 'Shattered Reach' },
  rim: { min: 50, max: 60, hpMult: 5.5, dmgMult: 3.6, name: 'Black Rim' },
};
function sectorLevelBand(sec) {
  return SECTOR_LEVEL_BANDS[sec] || null;
}
function pilotLevelOf(tok) {
  const p = tok && DB.players[tok];
  if (!p) return 1;
  try {
    return progressionSnapshot(p)?.level || 1;
  } catch (e) {
    return 1;
  }
}

const MONITOR_SECTORS = [
  { id: 'hub', name: 'Central Hub', band: 'Safe Station' },
  { id: 'quarry', name: 'Haven', band: 'Mining Sanctuary (T1-T3)' },
  { id: 'haven', name: 'Solara Belt', band: 'Lv 1-10' },
  { id: 'abyss', name: 'Neon Abyss', band: 'Lv 10-20 PvE' },
  { id: 'drift', name: 'Fractured Drift', band: 'Lv 20-30 PvE' },
  { id: 'foundry', name: 'Shattered Foundry', band: 'Lv 30-40 PvE' },
  { id: 'reach', name: 'Valkyrie Reach', band: 'Lv 40-50 PvE' },
  { id: 'rim', name: 'Black Rim', band: 'Lv 50-60 PvE' },
  { id: 'crucible', name: 'The Crucible', band: '2-Faction Warfront' },
  { id: 'strike', name: 'Strike Arena', band: 'Instanced Strikes & Raid' },
];
const MONITOR = require('./monitor').create({
  DB,
  ACC,
  S,
  publicDir: PUB,
  dataDir: path.dirname(DATA),
  downloadsDir: DLDIR,
  releaseFile: path.join(__dirname, 'release.json'),
  onSuggestionSaved: reconcileTesterLiveries,
  pidOf,
  log,
  connections: () => [...conns].map(c => ({ ...c, monitorQueued: lobby.conns.has(c) || soloQueue.has(c) })),
  getPilotMmo(pid, p) {
    const out = {
      level: 1,
      guildTag: '',
      archetype: 'Balanced',
      stats: { atk: 0, def: 0, dex: 0, agi: 0, mnd: 0 },
      healingLevel: 1,
      gearEquipped: 0,
      gearBag: 0,
      weapons: [],
    };
    try {
      const prog = progressionSnapshot(p);
      if (prog && prog.level) out.level = prog.level;
    } catch (e) {}
    try {
      out.guildTag = mmoGuildTagOfPilot(pid) || '';
    } catch (e) {}
    try {
      const gm = computeGearModifiers(p);
      if (gm) {
        if (gm.archetype) out.archetype = gm.archetype;
        if (gm.stats) {
          out.stats = {
            atk: Math.round(gm.stats.atk || 0),
            def: Math.round(gm.stats.def || 0),
            dex: Math.round(gm.stats.dex || 0),
            agi: Math.round(gm.stats.agi || 0),
            mnd: Math.round(gm.stats.mnd || 0),
          };
        }
      }
      const gs = gearSnapshot(p);
      if (gs) {
        out.gearEquipped = gs.equipped ? Object.values(gs.equipped).filter(Boolean).length : 0;
        out.gearBag = Array.isArray(gs.bag) ? gs.bag.length : 0;
      }
    } catch (e) {}
    try {
      const hs = healingSnapshot(p);
      if (hs && hs.level) out.healingLevel = hs.level;
    } catch (e) {}
    try {
      const w1 = p.lo?.wep ? S.WEAPONS[p.lo.wep]?.name || p.lo.wep : null;
      const w2 = p.lo?.wep2 ? S.WEAPONS[p.lo.wep2]?.name || p.lo.wep2 : null;
      out.weapons = [w1, w2].filter(Boolean);
    } catch (e) {}
    return out;
  },
  getMmoWorld() {
    let metaGlobal = {};
    try {
      metaGlobal = metaDirector.globalSnapshot() || {};
    } catch (e) {}
    const sectors = MONITOR_SECTORS.map(sec => {
      const m = SECT[sec.id];
      const online = m && typeof m.humans === 'function' ? m.humans().length : 0;
      const meta =
        metaGlobal[sec.id] ||
        (Array.isArray(metaGlobal.sectors) ? metaGlobal.sectors.find(x => x.sectorId === sec.id) : null);
      const boss = m && m.worldBoss && m.worldBoss.alive ? m.worldBoss : null;
      return {
        id: sec.id,
        name: sec.name,
        band: sec.band,
        online,
        metaStage: meta ? meta.stageName || (meta.stage ? `Stage ${meta.stage}` : 'Idle') : '—',
        bossActive: !!(boss || (meta && meta.boss && meta.boss.active)),
        bossName: (boss && boss.name) || (meta && meta.boss && meta.boss.name) || null,
        bossHpPct:
          boss && boss.mhp > 0
            ? Math.max(0, Math.min(100, Math.round((boss.hp / boss.mhp) * 100)))
            : meta && meta.boss && meta.boss.maxHp > 0
              ? Math.max(0, Math.min(100, Math.round((meta.boss.hp / meta.boss.maxHp) * 100)))
              : null,
      };
    });
    let wvw = null;
    try {
      const ws = wvwEngine.snapshot();
      if (ws) {
        wvw = {
          solaris: ws.scores?.solaris ?? ws.factions?.solaris?.score ?? 0,
          obsidian: ws.scores?.obsidian ?? ws.factions?.obsidian?.score ?? 0,
          objectives: Array.isArray(ws.objectives)
            ? ws.objectives.map(o => ({ id: o.id, name: o.name, owner: o.owner || 'neutral' }))
            : [],
        };
      }
    } catch (e) {}
    let guilds = [];
    try {
      const list =
        typeof guildService.listGuilds === 'function'
          ? guildService.listGuilds()
          : Object.values(guildService.guilds || {});
      guilds = list.slice(0, 50).map(g => ({
        id: g.id,
        name: g.name,
        tag: g.tag,
        members: Array.isArray(g.members) ? g.members.length : Object.keys(g.members || {}).length,
      }));
    } catch (e) {}
    let marketListings = 0;
    try {
      const ml =
        typeof gearExchange.listListings === 'function'
          ? gearExchange.listListings()
          : Array.isArray(gearExchange.listings)
            ? gearExchange.listings
            : [];
      marketListings = Array.isArray(ml) ? ml.length : 0;
    } catch (e) {}
    let approvals = null;
    try {
      approvals = SITE.approvals && SITE.approvals.getSummary ? SITE.approvals.getSummary() : null;
    } catch (e) {}
    return {
      sectors,
      wvw,
      guilds,
      marketListings,
      approvals,
      activeWorldBosses: sectors.filter(s => s.bossActive).length,
    };
  },
});
// A malformed request (an unparseable target, a cookie that will not decode) must fail that request, never stop the server.
const server = http.createServer((req, res) => {
  let u;
  try {
    u = new URL(req.url, 'http://x');
  } catch (e) {
    res.writeHead(400, { 'content-type': 'text/plain' });
    return res.end('bad request');
  }
  try {
    httpRoute(req, res, u);
  } catch (e) {
    log('http error', req.method, String(req.url).slice(0, 200), e.stack);
    if (!res.headersSent) res.writeHead(500, { 'content-type': 'text/plain' });
    res.end();
  }
});
function httpRoute(req, res, u) {
  if (MONITOR.route(req, res, u)) return;
  if (ACCOUNTS && ACC.route(req, res, u)) return;
  if (SITE.route(req, res, u)) return;
  if (u.pathname === '/api/ladder') {
    // Human profiles only: DB.bots and sector NPCs never enter any leaderboard.
    const pilots = Object.entries(DB.players).map(([t, p]) => ({ pid: pidOf(t), p })),
      tie = (a, b) => a.pid.localeCompare(b.pid);
    const ranked = solo =>
      pilots
        .filter(({ p }) => (solo ? p.solo : p).matches > 0)
        .map(({ pid, p }) => {
          const r = solo ? p.solo : p;
          return {
            pid,
            name: p.callsign,
            rating: r.rating,
            w: r.w,
            l: r.l,
            draws: solo ? r.d : 0,
            k: r.kills,
            d: r.deaths,
          };
        })
        .sort((a, b) => b.rating - a.rating || tie(a, b))
        .slice(0, 300);
    const skills = {};
    for (const k of [
      'mining',
      'salvage',
      'engineering',
      'hauling',
      'hacking',
      'piloting',
      'fishing',
      'botany',
      'skimming',
      'cooking',
    ])
      skills[k] = pilots
        .filter(({ p }) => p.skills[k] > 0)
        .map(({ pid, p }) => ({ pid, name: p.callsign, xp: p.skills[k], level: S.levelOf(p.skills[k]) }))
        .sort((a, b) => b.xp - a.xp || tie(a, b))
        .slice(0, 300);
    res.writeHead(200, { 'content-type': 'application/json', 'cache-control': 'no-store' });
    return res.end(
      JSON.stringify({
        players: ranked(false),
        solo: ranked(true),
        skills,
        bots: [],
        online: conns.size,
        matches: matches.size,
      }),
    );
  }
  // downloads: the desktop zip, plus installer/update files (exe, yml, blockmap) for a self-updating launcher; byte ranges supported
  const musicPath =
    u.pathname === '/qub3menumusic.wav'
      ? '/music/enigma.wav'
      : u.pathname === '/qub3spacemusic.wav'
        ? '/music/stalled.wav'
        : u.pathname;
  const music = S.MUSIC_TRACKS.find(track => track.src === musicPath);
  const dl = music
    ? ['', music.src.slice(1), path.extname(music.src).slice(1)]
    : /^\/download\/([\w.\-]+\.(zip|exe|yml|blockmap))$/.exec(u.pathname);
  // QUB3-Launcher-Windows.zip is a stable link to the newest portable Launcher + Game zip named in native-latest.yml
  if (dl && dl[1] === 'QUB3-Launcher-Windows.zip') {
    let cur = null;
    try {
      cur = (/^portableFile:\s*['"]?([\w.\-]+\.zip)['"]?\s*$/m.exec(
        fs.readFileSync(path.join(DLDIR, 'native-latest.yml'), 'utf8'),
      ) || [])[1];
    } catch (e) {}
    if (cur) {
      res.writeHead(302, { location: '/download/' + cur, 'cache-control': 'no-cache' });
      return res.end();
    }
  }
  // QUB3-Setup.exe is a stable link to the newest installer named in latest.yml
  if (dl && dl[1] === 'QUB3-Setup.exe') {
    let cur = null;
    try {
      cur = (/^path:\s*['"]?([\w.\-]+\.exe)['"]?\s*$/m.exec(fs.readFileSync(path.join(DLDIR, 'latest.yml'), 'utf8')) ||
        [])[1];
    } catch (e) {}
    if (cur) {
      res.writeHead(302, { location: '/download/' + cur, 'cache-control': 'no-cache' });
      return res.end();
    }
  }
  if (dl) {
    const f = path.join(music ? PUB : DLDIR, dl[1]),
      ext = dl[2];
    return fs.stat(f, (err, st) => {
      if (err || !st.isFile()) {
        res.writeHead(404, { 'content-type': 'text/plain' });
        return res.end('not found');
      }
      const type = {
          wav: 'audio/wav',
          mp3: 'audio/mpeg',
          zip: 'application/zip',
          exe: 'application/octet-stream',
          yml: 'text/yaml; charset=utf-8',
          blockmap: 'application/octet-stream',
        }[ext],
        h = { 'content-type': type, 'accept-ranges': 'bytes', 'cache-control': 'no-cache' };
      if (ext === 'zip' || ext === 'exe') h['content-disposition'] = `attachment; filename="${dl[1]}"`;
      const rg = /^bytes=(\d*)-(\d*)$/.exec(req.headers.range || '');
      if (rg && (rg[1] || rg[2])) {
        let a = rg[1] ? +rg[1] : Math.max(0, st.size - +rg[2]),
          b = rg[1] && rg[2] ? Math.min(+rg[2], st.size - 1) : st.size - 1;
        if (a > b || a >= st.size) {
          res.writeHead(416, { 'content-range': `bytes */${st.size}` });
          return res.end();
        }
        res.writeHead(
          206,
          Object.assign(h, { 'content-range': `bytes ${a}-${b}/${st.size}`, 'content-length': b - a + 1 }),
        );
        if (req.method === 'HEAD') return res.end();
        return fs.createReadStream(f, { start: a, end: b }).pipe(res);
      }
      res.writeHead(200, Object.assign(h, { 'content-length': st.size }));
      if (req.method === 'HEAD') return res.end();
      fs.createReadStream(f).pipe(res);
    });
  }
  if (u.pathname === '/api/health') {
    res.writeHead(200, { 'content-type': 'text/plain' });
    return res.end('ok');
  }
  if (u.pathname === '/api/version') {
    releaseInfo().then(
      v => {
        res.writeHead(200, { 'content-type': 'application/json', 'cache-control': 'no-store' });
        res.end(JSON.stringify({ build: build(), ...v }));
      },
      e => {
        log('version check failed', e.message);
        res.writeHead(500);
        res.end();
      },
    );
    return;
  }
  let f = FILES[u.pathname];
  if (u.pathname === '/' && /Electron\//.test(req.headers['user-agent'] || '')) f = DOWNLOAD_PAGE;
  if (!f) {
    res.writeHead(404, { 'content-type': 'text/plain' });
    return res.end('not found');
  }
  fs.readFile(f[0], (err, buf) => {
    if (err) {
      res.writeHead(404);
      return res.end();
    }
    res.writeHead(200, { 'content-type': f[1], 'cache-control': f[2] ? `public, max-age=${f[2]}` : 'no-cache' });
    res.end(buf);
  });
}

// ---------- matches
const matches = new Map();
let matchSeq = 0;
const ZERO = { yaw: 0, pitch: 0, roll: 0, strafe: 0, lift: 0, boost: false, fire: false };
const TUT = { name: 'Tutorial', score: 1e9, time: 900, kill: 0, min: 0 };
// line-ups bots fill a team from (a human takes the matching seat, or the last one)
const COMPS = [
  ['interceptor', 'fighter', 'fighter', 'frigate', 'interceptor'],
  ['recon', 'fighter', 'engineer', 'frigate', 'lancer'],
  ['interceptor', 'lancer', 'fighter', 'engineer', 'recon'],
  ['fighter', 'recon', 'lancer', 'frigate', 'fighter'],
  ['interceptor', 'engineer', 'fighter', 'lancer', 'frigate'],
  ['harpoon', 'mirage', 'prism', 'aegis', 'furnace'],
  ['sapper', 'breaker', 'breacher', 'anchor', 'oracle'],
  ['harpoon', 'fighter', 'breacher', 'oracle', 'lancer'],
  ['mirage', 'sapper', 'aegis', 'prism', 'interceptor'],
  ['anchor', 'furnace', 'breaker', 'frigate', 'recon'],
  ['breacher', 'harpoon', 'engineer', 'oracle', 'mirage'],
];
const botLo = hull =>
  S.cleanLo({
    hull,
    wep: pick(Object.keys(S.WEAPONS)),
    wep2: pick(Object.keys(S.WEAPONS)),
    shd: pick(Object.keys(S.SHIELDS)),
    paint: Math.floor(Math.random() * S.PAINTS.length),
    trim: Math.random() < 0.6 ? 6 : Math.floor(Math.random() * S.PAINTS.length),
    eng: Math.random() < 0.5 ? 0 : Math.floor(Math.random() * S.ENGINES.length),
  });
const botUp = r => {
  const l = S.clamp(Math.round((r - 1000) / 350), 0, S.UP_MAX);
  return { hull: l, shield: l, engine: l, cool: l };
};
const _a = new T.Vector3(),
  _x1 = new T.Vector3(),
  _x2 = new T.Vector3(),
  _x3 = new T.Vector3(),
  _x4 = new T.Vector3();
class Match {
  // opts: {mode:'tdm'|'dom'|'tut', practice:bool}
  constructor(humans, opts) {
    if (
      ['solo', 'duel'].includes(opts.mode) &&
      (humans.length !== 2 || humans[0].tok === humans[1].tok || humans.some(c => c.ws.readyState !== 1))
    )
      throw Error('1v1 requires two distinct connected pilots');
    // Reject invalid group admission before interrupting another match or queue.
    if (opts.mode === 'greenhouse' && (!opts.owner || humans.length))
      throw Error('Greenhouses require an individual gate crossing');
    this.humanOnly = ['solo', 'duel'].includes(opts.mode);
    this.trial = opts.trial || null;
    for (const c of humans) {
      unqueue(c);
      clearDuel(c, 'Challenge cancelled: a pilot started another activity.');
    }
    for (const c of humans) outOfSector(c, 'match');
    this.id = ++matchSeq;
    this.mode = opts.mode;
    this.practice = !!opts.practice;
    this.tut = this.mode === 'tut';
    if (this.tut) this.tutAt = Date.now();
    if (S.SECTORS[this.mode]) {
      const cfg = this.mode === 'haven' ? Object.assign({}, S.SECTORS[this.mode], { pve: true }) : S.SECTORS[this.mode];
      this.sector = this.mode;
      this.cfg = cfg;
      if (cfg.privateGarden) this.gardenOwner = opts.owner;
      this.practice = true;
      this.def = { time: 1e12, score: 1e12, kill: 0 };
      this.seed = cfg.seed;
      this.field = S.genField(cfg.seed, cfg);
      this.clouds = S.genGasClouds(this.mode);
      this.hulks = S.genHulks(cfg.seed, cfg, this.field);
      this.rocks = this.field.concat(this.hulks, cfg.station ? S.hubBodies() : []);
      this.gates = cfg.gates.map(g => ({ p: new T.Vector3(...g.p), to: g.to }));
      if (this.sector === 'hub') {
        this.gardenGate = this.gates.find(g => g.to === 'greenhouse');
        this.previousGardenGate = this.gardenGate.p.clone();
        this.syncGardenGate(ORBIT.clock());
        this.previousGardenGate.copy(this.gardenGate.p);
      }
      this.teamWarfront = !!cfg.teamWarfront;
      this.ffa = !!cfg.pvp && !cfg.teamWarfront;
      this.track = S.RACES[this.mode] ? { gates: S.raceGates(this.mode, this.field, this.hulks) } : null;
      this.wrecks = [];
      this.wid = 1;
      this.mined = new Map();
      this.ships = [];
      this.projs = [];
      this.ev = [];
      this.t = 0;
      if (cfg.gravity) {
        this.wreck(new T.Vector3(-400, 0, -70), { ferrite: 8 }, null, null);
        this.wreck(new T.Vector3(0, 0, 750), { qubite: 2 }, null, null);
      }
      this.time = 1e12;
      this.cd = 0;
      this.picked = true;
      this.score = [0, 0];
      this.acc = [0, 0];
      this.end = 0;
      this.done = false;
      this.nid = 1;
      this.tick = 0;
      this.beacons = [];
      this.mineLogT = 0;
      this.bound = cfg.size || S.ARENA;
      this.M = {
        ships: this.ships,
        rocks: this.rocks,
        mined: this.mined,
        t: 0,
        bound: this.bound,
        fire: (b, d) => this.fire(b, d, 0),
        obj:
          (cfg.pvp && !cfg.teamWarfront) || this.sector === 'rim'
            ? b => this.hunterObj(b)
            : cfg.pve
              ? b => this.patrol(b)
              : null,
      };
      this.conts = [];
      if (cfg.pve && !cfg.gravityLab) {
        for (const h of this.hulks)
          for (const sp of h.spots)
            if (Math.random() < 0.6)
              this.conts.push({
                id: this.wid++,
                kind: 'cont',
                p: sp.clone(),
                items: {},
                respawn: 0,
                naturalWreck: true,
              });
        for (let i = 0; i < 5; i++) {
          const a = pick(this.field),
            d = new T.Vector3(Math.random() * 2 - 1, Math.random() * 2 - 1, Math.random() * 2 - 1).normalize();
          this.conts.push({
            id: this.wid++,
            kind: 'cont',
            p: a.c.clone().addScaledVector(d, a.r0 + 16),
            items: {},
            respawn: 0,
          });
        }
        for (const k of this.conts) k.items = contRoll();
      } else if (this.sector === 'quarry') {
        // Haven has no hulks, no pirates and only Mining 20 cores. Give beginners
        // real, shared wreck puzzles along the arrival lane, not free inventory.
        for (const point of [
          [210, 90, -1570],
          [-320, 40, -1460],
          [140, 250, -1230],
          [-160, -180, -990],
          [530, 5, -930],
          [0, -260, -580],
        ])
          this.conts.push({
            id: this.wid++,
            kind: 'wreck',
            naturalWreck: true,
            p: new T.Vector3(...point),
            items: { scrap: 2 },
            respawn: 0,
          });
      }
      if (this.sector === 'haven') {
        this.peachSites = S.peachHabitats(this.field, this.gates[0].p);
        this.peachMarks = new Map();
        this.peachSeq = 0;
      }
      this.initTraffic();
      matches.set(this.id, this);
      log(`sector ${this.sector} open`);
      return;
    }
    this.def = this.tut
      ? TUT
      : Object.assign({}, S.MODES[this.mode], { score: Math.ceil(S.MODES[this.mode].score * SCORE_SCALE) });
    this.seed = (Math.random() * 2 ** 31) | 0;
    this.rocks = this.tut ? [] : S.genArena(this.seed);
    this.ships = [];
    this.projs = [];
    this.ev = [];
    this.t = 0;
    this.time = this.def.time;
    this.cd = this.tut || this.trial ? S.COUNTDOWN : LOADOUT_TIME + S.COUNTDOWN;
    this.picked = this.tut || !!this.trial;
    this.score = [0, 0];
    this.acc = [0, 0];
    this.end = 0;
    this.done = false;
    this.nid = 1;
    this.tick = 0;
    this.beacons =
      this.mode === 'dom' ? S.BEACONS.map(b => ({ n: b.n, p: new T.Vector3(...b.p), own: -1, prog: 0 })) : [];
    this.M = {
      ships: this.ships,
      rocks: this.rocks,
      t: 0,
      fire: (b, d) => this.fire(b, d, 0),
      obj: this.mode === 'dom' ? b => this.objective(b) : null,
    };
    const teams = [[], []];
    if (opts.groups) {
      // parties stay together: biggest groups first, each onto the team with room and the lower total rating
      const gs = opts.groups.map(g => g.slice()).sort((a, b) => b.length - a.length || avgR(b) - avgR(a)),
        sum = t => teams[t].reduce((x, c) => x + c.prof.rating, 0);
      for (const g of gs) {
        const opts2 = [0, 1]
          .filter(t => teams[t].length + g.length <= 5)
          .sort((a, b) => teams[a].length - teams[b].length || sum(a) - sum(b));
        teams[opts2.length ? opts2[0] : 0].push(...g);
      }
    } else {
      const hs = humans.slice().sort((a, b) => b.prof.rating - a.prof.rating);
      hs.forEach((c, i) => teams[[0, 1, 1, 0][i % 4]].push(c));
    }
    // Decide rating eligibility from the actual split, including parties, before adding bots.
    this.skirmish = !this.humanOnly && !this.practice && !this.tut && teams.some(t => t.length < 2);
    if (this.skirmish) this.practice = true;
    const hs = humans;
    const avg = hs.reduce((x, c) => x + c.prof.rating, 0) / hs.length,
      used = new Set();
    const pool = DB.bots
      .slice()
      .sort((a, b) => Math.abs(a.rating - avg) - Math.abs(b.rating - avg))
      .slice(0, 16)
      .sort(() => Math.random() - 0.5);
    if (this.tut) {
      this.addHuman(humans[0], 0);
      for (let i = 0; i < 3; i++) {
        const b = this.addBot(pool[i], 1, 'fighter');
        b.passive = true;
        b.name = 'Training drone ' + (i + 1);
        b.skill = 0.1;
        S.setLoadout(b, Object.assign({}, b.lo, { shd: 'adaptive' }));
      }
    } else if (this.humanOnly) {
      humans.forEach((c, i) => this.addHuman(c, i));
    } else
      for (const t of [0, 1]) {
        const comp = pick(COMPS).slice();
        for (const c of teams[t]) {
          const i = comp.indexOf(c.prof.lo.hull);
          if (i >= 0) comp.splice(i, 1);
          else comp.pop();
          this.addHuman(c, t);
        }
        for (const h of comp) {
          const b = pool.find(x => !used.has(x));
          used.add(b);
          this.addBot(b, t, h);
        }
      }
    for (const s of this.ships) this.spawn(s, true);
    for (const c of humans) this.sendStart(c);
    matches.set(this.id, this);
    log(
      `match ${this.id} ${this.mode}${this.practice ? ' practice' : ''} start: ${humans.map(c => c.prof.callsign).join(', ')}`,
    );
  }
  initTraffic() {
    if (this.cfg.gravityLab) {
      // A fixed pair in the clear approach lane. Reuse the same actors on each
      // respawn, so there is no pirate population growth as pilots come and go.
      for (const [name, x, z] of [
        ['Alpha', 95, -1160],
        ['Beta', -190, -910],
      ]) {
        const b = this.addBot({ name: '[Lv 1] Practice ' + name, rating: 420 }, 1, 'fighter');
        S.setLoadout(b, { ...b.lo, wep: 'laser', wep2: 'laser', shd: 'adaptive' });
        b.rangeHome = new T.Vector3(x, 80, z);
        b.skill = 0.15;
        b.fb = { dmg: 0.25, mine: S.MINE_T };
        b.st = { ...b.st, hp: Math.round(b.st.hp * 0.65), sh: Math.round(b.st.sh * 0.5) };
        this.spawn(b, true);
      }
    }
    if (this.sector === 'hub') {
      // Keep QCS Wayfarer patrolling the Hub ring; omit small civilian shuttles so every small ship in the Hub is a real player.
      this.addWorld('guardian', 'QCS Wayfarer', 0);
    }
    if (this.sector === 'rim') this.addWorld('dreadnought', 'Black Crown', 0);
  }
  addWorld(kind, name, index) {
    const s = S.newShip({
      id: this.nid++,
      name,
      team: kind === 'dreadnought' ? 1 : 0,
      lo: S.cleanLo({
        hull: kind === 'civilian' ? 'engineer' : 'frigate',
        wep: 'laser',
        wep2: 'rocket',
        shd: 'adaptive',
        paint: index % 5,
      }),
      human: null,
      rating: 0,
      npcKind: kind,
      routeIndex: index,
      hub: this.sector === 'hub',
    });
    this.ships.push(s);
    this.spawnWorld(s);
    return s;
  }
  spawnWorld(s) {
    S.spawnAt(s, Math.random, { p: [0, 0, 0], look: [0, 0, -1], spread: 0 });
    S.worldStats(s);
    s.engineOff = false;
    s.park = 0;
    s.prot = 0;
    s.returnAt = 0;
    s.spawnMs = Date.now();
    s.hist = null;
    this.worldPosition(s, this.t);
    s.pp = s.pos.clone();
    this.ev.push(['sp', s.id, ...v3(s.pos), r4(s.q.x), r4(s.q.y), r4(s.q.z), r4(s.q.w), s.spawnN, 0]);
  }
  worldPosition(s, t) {
    const pose = S.worldPose(s.npcKind, s.routeIndex || 0, t),
      next = S.worldPose(s.npcKind, s.routeIndex || 0, t + 0.1);
    s.pos.fromArray(pose.p);
    s.vel.fromArray(next.p).sub(s.pos).multiplyScalar(10);
    if (s.vel.lengthSq() > 0.01) {
      _vNext.fromArray(next.p);
      s.q.setFromRotationMatrix(_mLook.lookAt(s.pos, _vNext, _vUp));
    }
    s.thr = pose.stop ? 0 : 0.35;
    s.engineOff = !!pose.stop;
  }
  worldStep(s, dt) {
    if (!s.alive) {
      if (this.t >= s.returnAt) this.spawnWorld(s);
      return;
    }
    this.worldPosition(s, this.t);
    S.gunCool(s, dt);
    S.skillTick(s, dt);
    if (s.npcKind !== 'dreadnought') return;
    const target = this.ships
      .filter(x => x.human && S.targetable(x) && x.prot <= 0 && x.pos.distanceTo(s.pos) < 900)
      .sort((a, b) => a.pos.distanceToSquared(s.pos) - b.pos.distanceToSquared(s.pos))[0];
    s.tgt = target || null;
    if (target) {
      const aim = new T.Vector3().subVectors(target.pos, s.pos).normalize();
      this.fire(s, aim, 0);
      if (this.t % 4 < 1) this.fire(s, aim, 1);
    }
  }
  spawnWorldBoss(info) {
    if (!info || !info.boss) return null;
    this.despawnWorldBoss(false);
    const boss = info.boss;
    const bossId = boss.id || boss.bossId || 'world_boss';
    const isDread = bossId === 'leviathan' || bossId === 'crimson_sovereign';
    const hull =
      bossId === 'sunspear'
        ? 'frigate'
        : isDread
          ? 'frigate'
          : bossId === 'scrap_maw' || bossId === 'hephaestus'
            ? 'furnace'
            : bossId === 'spectral_wraith'
              ? 'oracle'
              : 'frigate';
    const bossHull = isDread ? 'dreadnought' : hull;
    const radius = isDread ? 110 : hull === 'furnace' ? 75 : hull === 'oracle' ? 70 : 65;
    const isStarterBoss = this.sector === 'haven';
    const rawMaxHp = Math.max(1000, Math.round(Number(boss.maxHp || boss.hp) || 25000));
    const maxHp = isStarterBoss ? Math.max(1200, Math.round(rawMaxHp * 0.35)) : rawMaxHp;
    const maxSh = Math.round(maxHp * (isStarterBoss ? 0.1 : 0.15));
    const bPos = boss.pos || { x: 0, y: 40, z: 0 };
    const s = S.newShip({
      id: this.nid++,
      name: boss.name || 'World Boss',
      team: 1,
      lo: S.cleanLo({
        hull,
        wep: 'laser',
        wep2: 'rocket',
        shd: 'adaptive',
        paint: isDread ? 4 : hull === 'furnace' ? 2 : hull === 'oracle' ? 3 : 1,
      }),
      human: null,
      rating: 1600,
      npcKind: isDread ? 'dreadnought' : null,
      hub: false,
    });
    s.isWorldBoss = true;
    s.bossId = bossId;
    s.bossHull = bossHull;
    s.bossPhase = 1;
    s.bossShieldActive = false;
    s.bossEnraged = false;
    s.escortsSpawned = false;
    s.bossAnchor = new T.Vector3(Number(bPos.x) || 0, Number(bPos.y) || 40, Number(bPos.z) || 0);
    s.bossRange = isStarterBoss ? 420 : 900;
    if (isStarterBoss) s.fb = { dmg: 0.35, mine: S.MINE_T };
    s.r = radius;
    s.def = { ...s.def, r: radius };
    s.st = { ...s.st, hp: maxHp, sh: maxSh, regen: 0 };
    s.hp = maxHp;
    s.sh = maxSh;
    s.alive = true;
    s.prot = 0;
    s.returnAt = Infinity;
    s.pos.copy(s.bossAnchor);
    s.vel.set(0, 0, 0);
    s.pp = s.pos.clone();
    s.spawnMs = Date.now();
    this.ships.push(s);
    this.ev.push(['add', this.info(s)]);
    this.ev.push(['sp', s.id, ...v3(s.pos), r4(s.q.x), r4(s.q.y), r4(s.q.z), r4(s.q.w), s.spawnN, 0]);
    log(`${this.sector}: physical 3D World Boss spawned (${s.name}, hull=${bossHull}, hp=${maxHp})`);
    return s;
  }
  onWorldBossPhase(phase, info) {
    const s = this.ships.find(x => x.isWorldBoss && x.alive);
    if (!s) return;
    s.bossPhase = phase;
    if (phase === 2) {
      s.bossShieldActive = true;
      s.sh = s.st.sh;
      if (!s.escortsSpawned) {
        s.escortsSpawned = true;
        for (let i = 0; i < 2; i++) {
          const b = this.addBot({ name: `${s.name} Escort ${i + 1}`, rating: 1150 }, 1, 'fighter');
          b.pirate = true;
          b.isBossEscort = true;
          b.pos.set(s.pos.x + (i === 0 ? -90 : 90), s.pos.y + 18, s.pos.z + (i === 0 ? 60 : -60));
          b.vel.set(0, 0, 0);
          b.pp = b.pos.clone();
          b.alive = true;
          b.prot = 0;
          this.ev.push(['add', this.info(b)]);
          this.ev.push(['sp', b.id, ...v3(b.pos), r4(b.q.x), r4(b.q.y), r4(b.q.z), r4(b.q.w), b.spawnN, 0]);
        }
      }
      if (info && info.callout) this.bcast({ t: 'note', msg: info.callout });
    } else if (phase === 3) {
      s.bossShieldActive = false;
      s.bossEnraged = true;
      s.sh = 0;
      if (info && info.callout) this.bcast({ t: 'note', msg: info.callout });
    }
  }
  despawnWorldBoss(defeated = false) {
    for (let i = this.ships.length - 1; i >= 0; i--) {
      const s = this.ships[i];
      if (!s.isWorldBoss) continue;
      if (defeated && s.alive) {
        s.alive = false;
        s.hp = 0;
        this.ev.push(['k', 0, s.id, ...v3(s.pos), ...v3(s.vel), 0]);
      }
      this.ships.splice(i, 1);
      for (const o of this.ships) if (o.tgt === s) o.tgt = null;
      this.ev.push(['rem', s.id]);
    }
  }
  spawnStrikeBoss(inst, enc) {
    if (!inst || !enc) return null;
    const existing = this.ships.find(
      x => x.isStrikeBoss && x.alive && x.strikeInstanceId === inst.id && x.strikeEncounterIndex === enc.index,
    );
    if (existing) return existing;
    this.despawnStrikeBoss(false);
    const bossHull = enc.bossHull || (enc.kind === 'raid_wing' || enc.kind === 'boss' ? 'dreadnought' : 'frigate');
    const isDread = bossHull === 'dreadnought';
    const hull = isDread ? 'frigate' : bossHull;
    const radius = isDread ? 110 : hull === 'furnace' ? 75 : hull === 'oracle' ? 70 : 65;
    const maxHp = Math.max(1000, Math.round(Number(enc.maxHp || enc.hp) || 15000));
    const curHp = Math.max(1, Math.min(maxHp, Math.round(Number(enc.hp) || maxHp)));
    const maxSh = Math.round(maxHp * 0.15);
    const bossName = enc.bossName || enc.name || 'Strike Boss';
    const totalEscorts = Math.max(0, Math.min(6, Number(enc.escorts) || 2));
    const s = S.newShip({
      id: this.nid++,
      name: bossName,
      team: 1,
      lo: S.cleanLo({
        hull,
        wep: 'laser',
        wep2: 'rocket',
        shd: 'adaptive',
        paint: isDread ? 4 : hull === 'furnace' ? 2 : hull === 'oracle' ? 3 : 1,
      }),
      human: null,
      rating: inst.type === 'raid' ? 1750 : 1550,
      npcKind: isDread ? 'dreadnought' : null,
      hub: false,
    });
    s.isWorldBoss = true;
    s.isStrikeBoss = true;
    s.strikeInstanceId = inst.id;
    s.strikeCatalogId = inst.catalogId;
    s.strikeEncounterIndex = enc.index;
    s.strikeEncounterId = enc.id;
    s.strikeEscortCount = totalEscorts;
    s.bossId = enc.id || 'strike_boss';
    s.bossHull = bossHull;
    s.bossPhase = enc.phase || 1;
    s.bossShieldActive = s.bossPhase === 2;
    s.bossEnraged = s.bossPhase >= 3;
    s.escortsSpawned = false;
    s.bossAnchor = new T.Vector3(0, 60, 260);
    s.r = radius;
    s.def = { ...s.def, r: radius };
    s.st = { ...s.st, hp: maxHp, sh: maxSh, regen: 0 };
    s.hp = curHp;
    s.sh = s.bossShieldActive ? maxSh : Math.round(maxSh * 0.5);
    s.alive = true;
    s.prot = 0;
    s.returnAt = Infinity;
    s.pos.copy(s.bossAnchor);
    s.vel.set(0, 0, 0);
    s.pp = s.pos.clone();
    s.spawnMs = Date.now();
    this.ships.push(s);
    this.ev.push(['add', this.info(s)]);
    this.ev.push(['sp', s.id, ...v3(s.pos), r4(s.q.x), r4(s.q.y), r4(s.q.z), r4(s.q.w), s.spawnN, 0]);
    const initialEscorts = Math.min(2, totalEscorts);
    for (let i = 0; i < initialEscorts; i++) {
      const angle = (i / Math.max(1, initialEscorts)) * Math.PI * 2;
      const b = this.addBot(
        { name: `${bossName} Escort ${i + 1}`, rating: inst.type === 'raid' ? 1250 : 1100 },
        1,
        'fighter',
      );
      b.pirate = true;
      b.isBossEscort = true;
      b.isStrikeEscort = true;
      b.strikeInstanceId = inst.id;
      b.pos.set(s.pos.x + Math.cos(angle) * 140, s.pos.y + 20, s.pos.z + Math.sin(angle) * 140);
      b.vel.set(0, 0, 0);
      b.pp = b.pos.clone();
      b.alive = true;
      b.prot = 0;
      this.ev.push(['add', this.info(b)]);
      this.ev.push(['sp', b.id, ...v3(b.pos), r4(b.q.x), r4(b.q.y), r4(b.q.z), r4(b.q.w), b.spawnN, 0]);
    }
    this.bcast({
      t: 'note',
      msg: `${inst.catalogName} — ${enc.name}: ${bossName} has entered the Strike Arena!`,
    });
    log(
      `${this.sector}: physical 3D Strike Boss spawned (${bossName}, hull=${bossHull}, hp=${curHp}/${maxHp}, escorts=${initialEscorts}/${totalEscorts})`,
    );
    return s;
  }
  onStrikeBossPhase(s, phase) {
    if (!s || !s.alive) return;
    s.bossPhase = phase;
    if (phase === 2) {
      s.bossShieldActive = true;
      s.sh = s.st.sh;
      if (!s.escortsSpawned) {
        s.escortsSpawned = true;
        const reinforceCount = Math.max(1, Math.min(4, (s.strikeEscortCount || 2) - 1));
        for (let i = 0; i < reinforceCount; i++) {
          const angle = ((i + 0.5) / reinforceCount) * Math.PI * 2;
          const b = this.addBot({ name: `${s.name} Reinforcement ${i + 1}`, rating: 1200 }, 1, 'fighter');
          b.pirate = true;
          b.isBossEscort = true;
          b.isStrikeEscort = true;
          b.strikeInstanceId = s.strikeInstanceId;
          b.pos.set(s.pos.x + Math.cos(angle) * 160, s.pos.y + 24, s.pos.z + Math.sin(angle) * 160);
          b.vel.set(0, 0, 0);
          b.pp = b.pos.clone();
          b.alive = true;
          b.prot = 0;
          this.ev.push(['add', this.info(b)]);
          this.ev.push(['sp', b.id, ...v3(b.pos), r4(b.q.x), r4(b.q.y), r4(b.q.z), r4(b.q.w), b.spawnN, 0]);
        }
      }
      this.bcast({ t: 'note', msg: `${s.name} enters Phase 2 — Phase Shields & Escort Reinforcements deployed!` });
    } else if (phase >= 3) {
      s.bossShieldActive = false;
      s.bossEnraged = true;
      s.sh = 0;
      this.bcast({ t: 'note', msg: `${s.name} enters Phase 3 — ENRAGED! Burn the hull!` });
    }
  }
  despawnStrikeBoss(defeated = false) {
    for (let i = this.ships.length - 1; i >= 0; i--) {
      const s = this.ships[i];
      if (!s.isStrikeBoss && !s.isStrikeEscort) continue;
      if (defeated && s.alive) {
        s.alive = false;
        s.hp = 0;
        this.ev.push(['k', 0, s.id, ...v3(s.pos), ...v3(s.vel), 0]);
      }
      this.ships.splice(i, 1);
      for (const o of this.ships) if (o.tgt === s) o.tgt = null;
      this.ev.push(['rem', s.id]);
    }
  }
  worldBossStep(s, dt) {
    if (!s.alive) return;
    const anchor = s.bossAnchor || new T.Vector3(0, 40, 0);
    const a = this.t * (s.bossEnraged ? 0.28 : 0.16);
    const orbitR = 48;
    const nx = anchor.x + Math.cos(a) * orbitR;
    const ny = anchor.y + Math.sin(this.t * 0.4) * 14;
    const nz = anchor.z + Math.sin(a) * orbitR;
    s.vel.set(
      (nx - s.pos.x) / Math.max(dt, 0.01),
      (ny - s.pos.y) / Math.max(dt, 0.01),
      (nz - s.pos.z) / Math.max(dt, 0.01),
    );
    s.pos.set(nx, ny, nz);
    const mState = metaDirector.getState(this.sector);
    if (mState && mState.boss) {
      mState.boss.pos = { x: +s.pos.x.toFixed(1), y: +s.pos.y.toFixed(1), z: +s.pos.z.toFixed(1) };
    }
    S.gunCool(s, dt);
    S.skillTick(s, dt);
    const aggroR = s.bossRange || 900;
    const target = this.ships
      .filter(x => x.human && S.targetable(x) && x.prot <= 0 && x.pos.distanceTo(s.pos) < aggroR)
      .sort((aShip, bShip) => aShip.pos.distanceToSquared(s.pos) - bShip.pos.distanceToSquared(s.pos))[0];
    s.tgt = target || null;
    if (target) {
      _vBossAim.subVectors(target.pos, s.pos).normalize();
      s.q.setFromRotationMatrix(_mLook.lookAt(s.pos, target.pos, _vUp));
      this.fire(s, _vBossAim, 0);
      const rocketCadence = this.sector === 'haven' ? 7.5 : s.bossEnraged ? 2.2 : 3.8;
      if (this.t % rocketCadence < 1) this.fire(s, _vBossAim, 1);
    }
  }
  // hangar upgrades only count in sectors: ranked and practice are flown on base stats
  addHuman(c, team) {
    const s = S.newShip({
      id: this.nid++,
      name: c.prof.callsign,
      team,
      livery: pilotLivery(c),
      pilotLook: c.prof.pilotLook,
      hub: this.sector === 'hub',
      lo: this.trial
        ? S.cleanLo({ ...c.prof.lo, hull: this.trial, wep: 'laser', wep2: 'laser', shd: 'adaptive' })
        : c.prof.lo,
      up: this.sector ? c.prof.up : {},
      human: c,
      tok: c.tok,
      rating: this.mode === 'solo' ? c.prof.solo.rating : c.prof.rating,
      lastSt: 0,
    });
    this.ships.push(s);
    c.match = this;
    c.ship = s;
    return s;
  }
  syncPilotLook(s, look) {
    for (const ship of [s, ...(s.ghosts || [])]) {
      if (ship.pilotLook === look) continue;
      ship.pilotLook = look;
      this.ev.push(['pilotLook', ship.id, look]);
    }
  }
  addBot(ref, team, hull) {
    if (this.humanOnly) throw Error('Bots are forbidden in human-only matches');
    const s = S.newShip({
      id: this.nid++,
      name: ref.name,
      team,
      lo: botLo(hull),
      up: this.sector ? botUp(ref.rating) : {},
      human: null,
      ref: this.practice ? null : ref,
      rating: ref.rating,
      skill: S.skillOf(ref.rating),
    });
    this.ships.push(s);
    return s;
  }
  info(s) {
    return {
      npc: s.npcKind || null,
      isWorldBoss: s.isWorldBoss || undefined,
      isStrikeBoss: s.isStrikeBoss || undefined,
      strikeInstanceId: s.strikeInstanceId || undefined,
      bossId: s.bossId || undefined,
      bossHull: s.bossHull || undefined,
      bossPhase: s.isWorldBoss ? s.bossPhase : undefined,
      livery: s.livery || undefined,
      pilotLook: s.pilotLook,
      id: s.id,
      name: s.tok ? mmoDisplayName(s.tok, s.name) : s.name,
      team: s.team,
      lo: s.lo,
      up: s.up,
      mount: s.mount,
      cargoUnits: s.mount ? s.cargoUnits : undefined,
      st: s.mount || s.rangeHome ? { hp: s.st.hp, sh: s.st.sh } : undefined,
      human: !!(s.decoy && s.owner ? s.owner.human : s.human),
      rating: s.rating,
      alive: s.alive,
      k: s.kills,
      a: s.assists,
      d: s.deaths,
      c: s.caps,
      dmg: Math.round(s.dmgDone),
      sp: s.spawnN,
      eo: !!s.engineOff,
      ...(s.gravityCarry ? { gravityCarry: true } : {}),
      gd: !!s.gearDown,
      park: s.park || 0,
      prot: s.prot,
      thr: s.thr,
      v: v3(s.vel),
      p: v3(s.pos),
      q: [r4(s.q.x), r4(s.q.y), r4(s.q.z), r4(s.q.w)],
    };
  }
  syncGardenGate(now) {
    if (!this.gardenGate || orbitRollout.epoch === null) return;
    this.previousGardenGate.copy(this.gardenGate.p);
    S.greenhouseOrbit(orbitRollout.epoch, now, this.gardenGate.p);
    this.gardenClockMs = now;
  }
  sendStart(c) {
    if (this.gardenOwner && !ownsGarden(c, this)) return;
    const gateOrbit = this.gardenGate && c.orbitCapable ? orbitRollout.frame(this.id, this.gardenClockMs) : undefined;
    partyPing(c);
    if (this.track)
      setTimeout(() => {
        if (c.match === this) send(c, this.raceBoard(c.tok));
      }, 50);
    send(c, {
      t: 'match',
      ...(!c.native && gateOrbit ? { gateOrbit } : {}),
      gravity: !!this.cfg?.gravity,
      gravityScale: this.cfg?.gravity ? (this.cfg.gravityScale ?? 1) : 0,
      nativeFlight: c.native ? NATIVE.flight(S, c.ship, c.native) : undefined,
      mid: this.id,
      mode: this.mode,
      ...(this.tut && NATIVE.tutorial(c.native) ? { tutorial: true } : {}),
      ...(c.native?.features.includes('sector-travel') && c.native.minor >= 3
        ? { sector: this.sector || (NATIVE.competitive(c.native) && !this.tut ? this.mode : undefined) }
        : {}),
      practice: this.practice,
      trial: this.trial,
      skirmish: !!this.skirmish,
      seed: this.seed,
      you: c.ship.id,
      ships: this.ships.map(s => this.info(s)),
      time: this.time,
      cd: this.cd,
      sc: this.score,
      goal: this.def.score,
      bc: this.bc(),
      peachSites: this.peachSites,
      peachMarks: this.peachMarks ? [...this.peachMarks.values()] : undefined,
      lines: this.sector
        ? this.ships.filter(s => s.fish && !(s.ckT > 0)).map(s => [s.id, ...v3(s.fish.b), S.fishRopePack(s.fish)])
        : undefined,
      mined: this.sector ? [...this.mined].map(([aid, m]) => [aid, [...m.keys()]]) : undefined,
      wrecks: this.sector
        ? this.wrecks.concat((this.conts || []).filter(k => wN(k))).map(w => wkEv(w).slice(1))
        : undefined,
    });
    if (c.native) for (const message of NATIVE.world(S, this, c.native, gateOrbit)) send(c, message);
    if (this.sector) mmoSendWorldEventSnapshot(c, this.sector);
  }
  bc() {
    return this.beacons.map(b => [b.own, r2(b.prog), b.st || 0]);
  }
  humans() {
    return this.ships.filter(s => s.human);
  }
  bcast(o, team) {
    const m = JSON.stringify(o);
    for (const s of this.ships)
      if (s.human && (!this.gardenOwner || ownsGarden(s.human, this)) && (team === undefined || s.team === team)) {
        const o2 = NATIVE.actorSnapshot(o, this.ships, s.human.native, S);
        const scoped = !this.sector && NATIVE.competitive(s.human.native) && (o.t === 's' || o.t === 'e');
        const published = o.t === 'e' && NATIVE.salvage(s.human.native) ? { ...o2, mid: this.id } : o2;
        wsSend(
          s.human.ws,
          scoped ? JSON.stringify({ ...published, mid: this.id }) : published === o ? m : JSON.stringify(published),
        );
      }
  }
  // a cloaked ship's row goes to the other team blanked out (flag 128 and no position), so a modded client can't see it
  sendSnap(sn) {
    const ck = this.ships.filter(s => s.alive && s.ckT > 0),
      ob = (this.objs && this.objs.length) || this.ships.some(s => s.thTo),
      vis = (x, t) => x.team === t || (x.scT > 0 && x.scTeam === t);
    if (!ck.length && !ob) return this.bcast(sn);
    const hide = ids =>
      ids.size
        ? Object.assign({}, sn, {
            s: sn.s.map(a =>
              ids.has(a[0])
                ? [a[0], 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, a[11], a[12], a[13], 0, 0, a[16], a[17], a[18], 0, a[20], a[21]]
                : a,
            ),
          })
        : sn;
    if (this.ffa) {
      for (const s of this.ships)
        if (s.human) {
          const o = hide(new Set(ck.filter(x => x !== s && !vis(x, s.team)).map(x => x.id)));
          wsSend(
            s.human.ws,
            JSON.stringify(
              NATIVE.actorSnapshot(
                ob ? Object.assign({}, o, { ob: this.objSnap(s.team) }) : o,
                this.ships,
                s.human.native,
                S,
              ),
            ),
          );
        }
      return;
    } // Black Rim: every pilot is on their own
    for (const t of [0, 1]) {
      const ids = new Set(ck.filter(s => !vis(s, t)).map(s => s.id)),
        o = hide(ids);
      this.bcast(ob ? Object.assign({}, o, { ob: this.objSnap(t) }) : o, t);
    }
  }
  spawn(s, first) {
    if (s.npcKind) return this.spawnWorld(s);
    const resume = s.resumeAt;
    s.resumeAt = null;
    s.barkLow = false;
    s.barkTgt = null;
    let gardenArrival = null;
    if (this.sector === 'hub' && s.human && !resume && s.via === 'greenhouse' && this.gardenGate) {
      const gate = this.gardenGate.p;
      const radius = Math.hypot(gate.x, gate.z);
      const ux = gate.x / radius,
        uz = gate.z / radius;
      gardenArrival = {
        p: [gate.x - 70 * ux, gate.y, gate.z - 70 * uz],
        look: [gate.x - 600 * ux, gate.y, gate.z - 600 * uz],
        spread: 20,
      };
    }
    S.spawnAt(
      s,
      Math.random,
      this.sector
        ? s.human
          ? resume
            ? { p: resume, look: [0, 0, 0], spread: 0.01 }
            : gardenArrival || S.sectorSpot(this.sector, s.via)
          : s.rangeHome
            ? { p: s.rangeHome.toArray(), look: this.gates[0].p.toArray(), spread: 8, stationary: true }
            : this.botSpot()
        : null,
    );
    // A saved Hub position can be clear at logout but inside the moving
    // entrance on resume. Place only affected resumes above its exterior;
    // only overlapping saved resumes move above it. Ordinary Garden returns
    // already follow the ring's current position.
    if (
      resume &&
      this.gardenGate &&
      orbitRollout.epoch !== null &&
      s.pos.distanceToSquared(this.gardenGate.p) < (S.GATE_R + s.r + 8) ** 2
    ) {
      s.pos.copy(this.gardenGate.p);
      s.pos.y += 195;
    }
    if (this.tut) {
      s.thr = 0;
      s.vel.set(0, 0, 0);
      s.av.set(0, 0, 0);
      s.q.identity();
      s.pos.set(s.human ? 0 : (s.id - 3) * 45, 200, s.human ? 300 : -120);
    }
    if (s.carry) s.carry = {};
    s.inQ = [];
    s.overloadSince = null;
    if (s.human && s.human.native) {
      s.inLast = 0;
      s.ack = 0;
    }
    s.inBud = 0;
    s.qHi = 0;
    s.spawnMs = Date.now();
    if (s.hist) for (const h of s.hist) h.t = -1;
    histPush(s, s.spawnMs - 200, [s.pos.x, s.pos.y, s.pos.z], [0, 0, 0]);
    s.pp = (s.pp || new T.Vector3()).copy(s.pos);
    if (first) s.prot = this.cd + 1.5;
    if (this.sector && s.human) s.prot = this.cfg.pve ? 10 : 0;
    this.ev.push([
      'sp',
      s.id,
      ...v3(s.pos),
      r4(s.q.x),
      r4(s.q.y),
      r4(s.q.z),
      r4(s.q.w),
      s.spawnN,
      s.prot,
      s.thr,
      ...v3(s.vel),
    ]);
  }
  inLoadout() {
    return this.cd > S.COUNTDOWN;
  }
  // the Hub only: switch ship or fit on the spot (it's safe, so this heals nothing that matters)
  reship(s) {
    this.refit(s);
    s.hp = s.st.hp;
    s.sh = s.st.sh;
    this.ev.push(['lo', s.id, s.lo, s.up, s.mount, { hp: s.st.hp, sh: s.st.sh }]);
    this.cargo(s);
  }
  setLo(s, lo) {
    S.setLoadout(s, lo);
    s.hp = s.st.hp;
    s.sh = s.st.sh;
    this.ev.push(['lo', s.id, s.lo, s.up]);
  }
  // bots counter the other wing's damage mix once loadouts lock in
  botShields() {
    for (const t of [0, 1]) {
      const mix = { l: 0, k: 0, x: 0 };
      for (const e of this.ships)
        if (e.team !== t)
          for (const w of [S.WEAPONS[e.lo.wep], S.WEAPONS[e.lo.wep2]])
            for (const d of S.DT) mix[d] += (w.mix[d] * w.dmg) / w.rof;
      const best = S.bestShield(mix);
      for (const b of this.ships)
        if (!b.human && !b.passive && b.team === t && Math.random() < 0.35 + b.skill * 0.6 && b.lo.shd !== best)
          this.setLo(b, Object.assign({}, b.lo, { shd: best }));
    }
  }
  objective(b) {
    const ai = b.ai;
    ai.ot = (ai.ot || 0) - 1 / 30;
    if (ai.ot <= 0 || ai.obj === undefined) {
      ai.ot = 2.5 + Math.random();
      let best = -1,
        bs = 1e9;
      this.beacons.forEach((bc, i) => {
        const mine = bc.own === b.team && Math.abs(bc.prog) >= 0.99;
        let threat = 0;
        for (const e of this.ships)
          if (e.alive && e.team !== b.team && e.pos.distanceTo(bc.p) < S.BEACON_R * 2.5) threat++;
        let sc =
          b.pos.distanceTo(bc.p) + (mine && !threat ? 900 : 0) - (bc.own === 1 - b.team ? 200 : 0) - threat * 120;
        for (const o of this.ships) if (o !== b && o.team === b.team && o.ai && o.ai.obj === i) sc += 220;
        if (b.lo.hull === 'frigate' && mine) sc -= 300;
        if (sc < bs) {
          bs = sc;
          best = i;
        }
      });
      ai.obj = best;
    }
    const bc = this.beacons[ai.obj];
    if (!bc) return null;
    if (bc.own === b.team && Math.abs(bc.prog) >= 0.99 && b.lo.hull !== 'frigate') return null;
    return bc.p;
  }
  join(c) {
    if (this.humanOnly || this.practice || this.tut) return false;
    const hc = [0, 1].map(t => this.ships.filter(s => s.human && s.team === t).length);
    const order = hc[0] <= hc[1] ? [0, 1] : [1, 0];
    for (const t of order) {
      const bots = this.ships.filter(s => !s.human && !s.decoy && s.team === t);
      if (!bots.length) continue;
      const b = bots.find(x => x.lo.hull === c.prof.lo.hull) || bots[0];
      this.ships.splice(this.ships.indexOf(b), 1);
      for (const o of this.ships) if (o.tgt === b) o.tgt = null;
      this.ev.push(['rem', b.id]);
      outOfSector(c, 'match');
      const s = this.addHuman(c, t);
      s.alive = false;
      s.respawn = this.inLoadout() ? 0 : 1.2;
      if (this.inLoadout()) this.spawn(s, true);
      this.ev.push(['add', this.info(s)]);
      this.sendStart(c);
      log(`match ${this.id}: ${c.prof.callsign} joined in progress`);
      return true;
    }
    return false;
  }
  leave(c, why) {
    if (this.gardenOwner && !ownsGarden(c, this)) return;
    clearDuel(c, 'Challenge cancelled: a pilot left the Hub.');
    const s = c.ship;
    c.match = null;
    c.ship = null;
    partyPing(c);
    if (!s || this.done) return;
    this.ownerGone(s);
    if (this.sector) {
      s.hack = null;
      if (s.fish) this.fishEnd(s, null);
      this.flushMined(s);
      const p = DB.players[s.tok];
      if (this.gardenOwner) {
        // Nothing in the world registry persists. Only this pilot's own save can resume it.
        if (why === 'disconnect' || why === 'replaced') p.loc = { s: this.sector, docked: !!s.park };
        else delete p.loc;
        this.ships.length = 0;
        this.done = true;
        matches.delete(this.id);
        save(s.tok);
        return;
      }
      // Black Rim: leaving any way but the gate (menu, quit, disconnect) leaves the ship in space for 60 s, still killable
      if (this.ffa && why !== 'gate' && why !== 'dead' && s.alive) {
        s.human = null;
        s.ghost = GHOST_T;
        // Ghosts use botThink below; human ships have no AI skill until this transition.
        // Match the existing ordinary AI handoff, without changing legacy browser behavior.
        if (c.native && !Number.isFinite(s.skill)) s.skill = S.skillOf(s.rating);
        s.inQ = [];
        s.lk = s.lkTo = null;
        s.lkT = 0;
        s.spool = 0;
        if (p) {
          p.loc = { s: this.sector, p: v3(s.pos) };
          save();
        }
        this.ev.push(['gh', s.id, 1]);
        log(`${this.sector}: ${s.name} logged off in space (${why})`);
        return;
      }
      // v29: leaving the Drift mid-fight no longer drops cargo (nothing is at risk there)
      if (p) {
        if (this.cfg.pve && why !== 'gate' && why !== 'dead' && s.alive) {
          p.loc = { s: this.sector, p: v3(s.pos) };
          save();
        } else if (this.cfg.pve && why !== 'gate' && why !== 'dead' && !this.ffa) {
          p.loc = { s: this.sector, p: null };
          save();
        } else {
          delete p.loc;
          save();
        }
      }
      this.ships.splice(this.ships.indexOf(s), 1);
      for (const o of this.ships) if (o.tgt === s) o.tgt = null;
      this.ev.push(['rem', s.id]);
      log(`${this.sector}: ${s.name} left (${why})`);
      return;
    }
    if (this.humanOnly) {
      if (!this.end) {
        this.result = s.team === 0 ? 0 : 1;
        this.forfeit = true;
      }
      this.finish();
      return;
    }
    if (!this.end && !this.practice) {
      const E = this.teamE(s.team);
      const d = Math.min(Math.round(32 * (0 - E)), -4);
      applyResult(c.tok, 0, d, s);
      log(`match ${this.id}: ${s.name} left (${why}), ${d}`);
    }
    s.human = null;
    S.setLoadout(s, s.lo);
    s.ref = null;
    s.skill = S.skillOf(s.rating);
    s.name = s.name + ' (AI)';
    this.ev.push(['bot', s.id, s.name]);
    if (!this.humans().length) {
      this.done = true;
      matches.delete(this.id);
      log(`match ${this.id} closed: no humans left`);
    }
  }
  teamE(team) {
    const avg = t => {
      const a = this.ships.filter(s => s.team === t && !s.decoy);
      return a.length ? a.reduce((x, s) => x + s.rating, 0) / a.length : 1000;
    };
    const e = S.expected(avg(0), avg(1));
    return team ? 1 - e : e;
  }
  // damage multiplier of one shot or beam tick: crafted gun tier and fit, Siege, cloak ambush, Spectrum Shift, Furnace heat
  dmulOf(s, slot) {
    return (
      (s.fb ? s.fb.dmg * ((slot ? s.fb.g2 : s.fb.g1) || 1) : 1) *
      (s.sgT > 0 ? S.SG_DMG : 1) *
      (s.ambT > 0 ? S.AMB_X : 1) *
      (s.lo.hull === 'prism' && s.actT > 0 ? S.PS_DMG : 1) *
      (s.lo.hull === 'furnace' && (s.heat > 0.6 || s.heat2 > 0.6) ? 1.1 : 1)
    );
  }
  fire(s, dir, slot, rand, off, sq) {
    const w = S.gunFire(s, dir, slot, rand || Math.random, _mo, _mv);
    if (!w) return;
    if (s.capital) _mo.copy(s.pos).addScaledVector(dir, s.r + 2);
    // Beams follow the submitted muzzle ray, matching retained native/browser prediction.
    // Applying projectile convergence here bends only the authoritative ray and invalidates hits.
    if (w.beam) return this.beamTick(s, dir, slot, w, off, sq);
    // Converge wing-mounted weapon fire onto the aim line (at locked/selected target range or 250m default)
    // so left/right wing mounts hit dead-center on the crosshair/lead pip instead of firing parallel off-center.
    const aimTgt = s.lk && s.lk.alive ? s.lk : s.tgt && s.tgt.alive ? s.tgt : null;
    const convD = aimTgt ? S.clamp(s.pos.distanceTo(aimTgt.pos), 30, 800) : 250;
    const cdir = s.capital ? dir.clone() : s.pos.clone().addScaledVector(dir, convD).sub(_mo).normalize();
    const dmul = this.dmulOf(s, slot);
    const pellets = w.pellets > 1 ? w.pellets : 1;
    const vels = [];
    const rfn = rand || Math.random;
    const spd = w.spd * (s.sgT > 0 ? S.SG_PROJ : 1);
    for (let p = 0; p < pellets; p++) {
      const pv = cdir.clone();
      const sp = w.spread || (p > 0 ? 0.04 : 0);
      if (sp) {
        pv.x += (rfn() * 2 - 1) * sp;
        pv.y += (rfn() * 2 - 1) * sp;
        pv.z += (rfn() * 2 - 1) * sp;
        pv.normalize();
      }
      pv.multiplyScalar(spd).add(s.vel);
      this.projs.push({
        p: _mo.clone(),
        q: _mo.clone(),
        v: pv,
        life: w.life,
        lo: s.lo,
        slot,
        own: s,
        team: s.team,
        splash: w.splash || 0,
        chain: w.chain || null,
        prox: w.rocket ? 3 : w.splash ? 3.5 : 0.9,
        t0: off ? Date.now() - off : 0,
        age: 0,
        sq: sq || 0,
        hm: w.rocket && S.targetable(s.lk) ? s.lk : null,
        hA: 0,
        dmul,
      });
      vels.push(v3(pv));
    }
    if (s.ghosts && s.ghosts.length) this.ghostFire(s, w, slot);
    this.ev.push(['f', s.id, v3(_mo), vels, slot, w.rocket && S.targetable(s.lk) ? s.lk.id : 0]);
  }
  // Pulse Laser: one damage tick of a held beam (gunFire already applied the tick rate and heat). Instant hit along the aim from the
  // muzzle: rocks first, then enemy ships where they were on the shooter's screen (rewound by off, capped at MAXREW like bolts),
  // then Barrier Walls, turrets and mines on the way. 'bz' tells clients to draw the beam: dir, length, ship hit.
  beamTick(s, dir, slot, w, off, sq) {
    const o = _mo,
      d = _bd.copy(dir).normalize(),
      shooterProf = s.tok ? DB.players[s.tok] : null,
      healingMods = w.heal > 0 && shooterProf ? computeHealingModifiers(shooterProf) : null,
      range = w.range * (s.sgT > 0 ? S.SG_PROJ : 1) * (healingMods ? healingMods.beamRangeMult : 1),
      at = off ? Date.now() - off : 0;
    if (w.heal > 0 && healingMods && healingMods.beamHeatMult < 1) {
      const heatRefund = w.heat * (1 - healingMods.beamHeatMult);
      if (slot) s.heat2 = Math.max(0, (s.heat2 || 0) - heatRefund);
      else s.heat = Math.max(0, (s.heat || 0) - heatRefund);
    }
    let L = S.beamWorld(o, d, range, this.rocks, this.mined);
    if (w.heal > 0) {
      const isAllyShip = x => {
        if (x === s || !x.alive) return false;
        if (this.cfg && this.cfg.pve && !this.cfg.teamWarfront && !this.ffa) {
          return !!(x.human || x.tok || x.team === s.team);
        }
        return !this.ffa && x.team === s.team;
      };
      let bestAlly = null;
      let bestAllyT = L;
      for (const x of this.ships) {
        if (!isAllyShip(x)) continue;
        const pos = at ? posAt(x, at, _tA) : x.pos;
        if (!pos) continue;
        const t = x.capital
          ? capitalRayHit(x, pos, o, d, bestAllyT, 4)
          : S.beamSphere(o, d, pos, (x.r || 4) * 1.35, bestAllyT);
        if (t < bestAllyT) {
          bestAllyT = t;
          bestAlly = x;
        }
      }
      if (bestAlly) {
        const allowStats = !!(
          this.sector &&
          this.cfg &&
          (this.cfg.pve || this.cfg.teamWarfront || this.sector === 'crucible')
        );
        const gearMods = allowStats && shooterProf ? computeGearModifiers(shooterProf) : { healMult: 1 };
        const bioHealMult =
          allowStats && shooterProf ? BIO.buffMultiplier(shooterProf, 'heal', !BIO.canUseRations(this)) : 1;
        if (bioHealMult > 1) gearMods.healMult = (gearMods.healMult || 1) * bioHealMult;
        const hMods = healingMods || {
          healOutputMult: 1,
          triageMult: 1,
          emergencyOverheal: false,
          combatMendRatio: 0,
          revivalPulseRatio: 0,
          revivalPulseRadius: 0,
        };
        const lowHp = bestAlly.st && bestAlly.st.hp > 0 && bestAlly.hp / bestAlly.st.hp < 0.5;
        const craftMult = s.fb ? (slot ? s.fb.g2 : s.fb.g1) || 1 : 1;
        const healAmt =
          w.heal * craftMult * (gearMods.healMult || 1) * hMods.healOutputMult * (lowHp ? hMods.triageMult : 1);

        let totalHealed = 0;
        const maxHp = bestAlly.st ? bestAlly.st.hp : bestAlly.hp;
        const maxSh = bestAlly.st ? bestAlly.st.sh : bestAlly.sh;
        const hullMissing = Math.max(0, maxHp - bestAlly.hp);
        const shMissing = Math.max(0, maxSh - bestAlly.sh);

        if (hullMissing > 0 && shMissing > 0) {
          const hullShare = healAmt * 0.6;
          const shShare = healAmt * 0.4;
          const hpAdd = Math.min(hullMissing, hullShare);
          bestAlly.hp = Math.min(maxHp, bestAlly.hp + hpAdd);
          totalHealed += hpAdd;
          const excessHull = Math.max(0, hullShare - hpAdd);
          const shAdd = Math.min(shMissing, shShare + (hMods.emergencyOverheal ? excessHull : 0));
          bestAlly.sh = Math.min(maxSh, bestAlly.sh + shAdd);
          totalHealed += shAdd;
        } else if (hullMissing > 0) {
          const hpAdd = Math.min(hullMissing, healAmt);
          bestAlly.hp = Math.min(maxHp, bestAlly.hp + hpAdd);
          totalHealed += hpAdd;
          if (hMods.emergencyOverheal) {
            const excess = Math.max(0, healAmt - hpAdd);
            const shAdd = Math.min(Math.max(0, maxSh - bestAlly.sh), excess);
            bestAlly.sh = Math.min(maxSh, bestAlly.sh + shAdd);
            totalHealed += shAdd;
          }
        } else if (shMissing > 0) {
          const shAdd = Math.min(shMissing, healAmt);
          bestAlly.sh = Math.min(maxSh, bestAlly.sh + shAdd);
          totalHealed += shAdd;
        }

        if (hMods.combatMendRatio > 0 && s.st && s.st.sh > 0) {
          const selfSh = (totalHealed > 0 ? totalHealed : healAmt) * hMods.combatMendRatio;
          s.sh = Math.min(s.st.sh, s.sh + selfSh);
        }

        if (hMods.revivalPulseRatio > 0 && hMods.revivalPulseRadius > 0) {
          const splashHeal = healAmt * hMods.revivalPulseRatio;
          for (const n of this.ships) {
            if (n === bestAlly || !isAllyShip(n)) continue;
            if (n.pos.distanceTo(bestAlly.pos) <= hMods.revivalPulseRadius) {
              const nMaxHp = n.st ? n.st.hp : n.hp;
              const nMaxSh = n.st ? n.st.sh : n.sh;
              if (n.hp < nMaxHp) {
                const hpGain = Math.min(nMaxHp - n.hp, splashHeal);
                n.hp = Math.min(nMaxHp, n.hp + hpGain);
                if (hMods.emergencyOverheal && splashHeal > hpGain) {
                  n.sh = Math.min(nMaxSh, n.sh + (splashHeal - hpGain));
                }
              } else {
                n.sh = Math.min(nMaxSh, n.sh + splashHeal);
              }
            }
          }
        }

        if (s.human && s.human.prof && !this.cfg?.gravityLab) {
          const hRes = grantHealingXp(s.human.prof, 8);
          awardPilotXp(s.human, 4, 'healing');
          if (hRes.leveledUp) {
            save(s.tok);
            send(s.human, { t: 'healing', ok: true, op: 'levelup', healing: hRes.snapshot });
          }
        }

        _be.copy(o).addScaledVector(d, bestAllyT);
        this.ev.push(['b', s.id, v3(o), v3(_be), slot]);
        this.ev.push(['bz', s.id, slot, r4(d.x), r4(d.y), r4(d.z), Math.round(bestAllyT * 10) / 10, bestAlly.id]);
        if (s.ghosts && s.ghosts.length) this.ghostFire(s, w, slot);
        return;
      }
    }
    // Resolve the nearest surface before applying any damage. A full-length ray
    // must not inherit the projectile helpers' first-array-entry ordering.
    let obstacle = null,
      tgt = null;
    const damageObjects = !this.sector || this.cfg.pve;
    for (const item of this.objs || []) {
      if (item.team === s.team || item.hp <= 0) continue;
      const t =
        item.k === 'w'
          ? S.beamWall(o, d, item, L)
          : damageObjects
            ? S.beamSphere(o, d, item.p, item.k === 'm' ? 2.5 : 3.5, L)
            : Infinity;
      if (t < L) {
        L = t;
        obstacle = item;
        tgt = null;
      }
    }
    if (damageObjects)
      for (const item of this.tur || []) {
        if (item.team === s.team || item.hp <= 0) continue;
        const t = S.beamSphere(o, d, item.p, S.TUR_SIZE, L);
        if (t < L) {
          L = t;
          obstacle = item;
          tgt = null;
        }
      }
    // Keep the world/object/turret limit while refining each ship. A capital's
    // sphere entry is only broadphase, not a bound on its compound hull entry.
    // Compare actual surfaces for every ship so gaps and overlapping spheres
    // cannot hide a nearer ordinary ship or a second capital.
    for (const ship of this.ships) {
      if (ship === s || !ship.alive || ship.team === s.team) continue;
      const pos = at ? posAt(ship, at, _tA) : ship.pos;
      if (!pos) continue;
      let t = S.beamSphere(o, d, pos, ship.r, L);
      if (ship.capital && t < L) t = capitalRayHit(ship, pos, o, d, L, 2);
      if (t < L) {
        L = t;
        tgt = ship;
        obstacle = null;
      }
    }
    const packet = S.packet(s.lo, this.dmulOf(s, slot), slot);
    if (obstacle) {
      _be.copy(o).addScaledVector(d, L);
      if (obstacle.k === 'm') {
        this.dropObj(obstacle);
        this.ev.push(['b', 0, ...v3(_be), 4]);
      } else {
        obstacle.hp -= (packet.l + packet.k + packet.x) * (obstacle.k === 'w' ? 0.67 : 1);
        if (obstacle.k === 'w') this.ev.push(['b', 0, ...v3(_be), 2]);
      }
    }
    if (tgt) {
      if (HITLOG && sq && s.human && tgt.prot <= 0) this.ev.push(['bh', s.id, sq]);
      this.damage(tgt, packet, s, slot);
    }
    this.ev.push(['bz', s.id, slot, r4(d.x), r4(d.y), r4(d.z), Math.round(L * 10) / 10, tgt ? tgt.id : 0]);
    if (s.ghosts && s.ghosts.length) this.ghostFire(s, w, slot);
  }
  // ---------- Haven
  // sector stats: the pilot's loadout plus their crafted fit (armor plating, shield booster...)
  refit(s) {
    const p = DB.players[s.tok];
    if (!p) return;
    s.mount = p.mounts[p.lo.hull] || S.DEFAULT_MOUNT;
    s.cargoUnits = cargoUsed(p);
    const fb = S.fitBonus(p.fit, s.mount);
    S.setLoadout(s, S.fitLo(p.lo, p.fit));
    s.fb = fb;
    // Absolute timer survives reconnects. Cached ship stats must also stop while idle.
    const rationAllowed = BIO.canUseRations(this);
    s.rationUntil = rationAllowed ? BIO.getActiveBuff(p)?.expiresAt || 0 : 0;
    s.rationRecovery = 1;
    let hpMult = fb.hp;
    let shMult = fb.sh;
    let spdMult = 1;
    if (
      this.sector &&
      this.cfg &&
      (this.cfg.pve || this.cfg.teamWarfront || this.sector === 'crucible' || this.sector === 'rim')
    ) {
      const gMods = computeGearModifiers(p);
      const bioDef = BIO.buffMultiplier(p, 'def', !rationAllowed);
      const bioAgi = BIO.buffMultiplier(p, 'agi', !rationAllowed);
      const bioRof = BIO.buffMultiplier(p, 'rof', !rationAllowed);
      const bioDmg = BIO.buffMultiplier(p, 'dmg', !rationAllowed);
      const bioHeal = BIO.buffMultiplier(p, 'heal', !rationAllowed);
      hpMult *= (gMods.hullCapMult || 1) * bioDef;
      shMult *= (gMods.shieldCapMult || 1) * bioDef;
      spdMult *= (gMods.speedMult || 1) * bioAgi;
      s.rofMult = (gMods.rofMult || 1) * bioRof;
      s.rationRecovery = bioAgi;
      s.heatVentMult = gMods.heatVentMult || 1;
      s.boostEffMult = gMods.boostEffMult || 1;
      s.gearShieldRegenMult = gMods.shieldRegenMult || 1;
      s.bioDmgMult = bioDmg;
      s.bioHealMult = bioHeal;
    } else {
      s.rofMult = 1;
      s.heatVentMult = 1;
      s.boostEffMult = 1;
      s.gearShieldRegenMult = 1;
      s.bioDmgMult = 1;
      s.bioHealMult = 1;
    }
    s.st = Object.assign({}, s.st, {
      hp: s.st.hp * hpMult,
      sh: s.st.sh * shMult,
      spd: s.st.spd * spdMult,
    });
  }
  refreshRation(s) {
    this.refit(s);
    // Changing meals never repairs the ship. Removing capacity clamps the old totals.
    s.hp = Math.min(s.hp, s.st.hp);
    s.sh = Math.min(s.sh, s.st.sh);
  }
  enter(c, via, at, teamOverride) {
    if (
      this.gardenOwner &&
      (this.done ||
        this.gardenOwner !== c.tok ||
        c.prof !== DB.players[c.tok] ||
        c.match ||
        this.ships.length ||
        !['hub', 'resume'].includes(via) ||
        !gardenClient(c))
    )
      return;
    // v29: a ranked search carries on into the Drift and Black Rim; the match pulls the pilot out (Match constructor -> outOfSector)
    const block = flightBlock(c);
    if (block) return send(c, { t: 'note', msg: block });
    // Black Rim: a pilot who logged off less than 60 s ago gets their ship back, wherever it drifted
    const g = this.ffa && this.ships.find(x => x.ghost > 0 && x.tok === c.tok && x.alive);
    if (g) {
      g.ghost = 0;
      g.human = c;
      const livery = pilotLivery(c);
      if (g.livery !== livery) {
        g.livery = livery;
        this.ev.push(['livery', g.id, livery]);
      }
      this.syncPilotLook(g, c.prof.pilotLook);
      c.match = this;
      c.ship = g;
      g.inQ = [];
      g.overloadSince = null;
      g.inLast = 0;
      // Native reconnect starts a new input sequence; retain browser acknowledgement behavior.
      if (c.native) g.ack = 0;
      g.inBud = 0;
      this.ev.push(['gh', g.id, 0]);
      this.sendStart(c);
      this.cargo(g);
      this.note(g, 'Back in your ship. It held its spot while you were away.');
      log(`${this.sector}: ${g.name} reclaimed their ship`);
      return;
    }
    const initTeam = Number.isInteger(teamOverride) ? teamOverride : 0;
    const s = this.addHuman(c, initTeam);
    if (this.ffa) s.team = 100 + s.id;
    if (this.teamWarfront && (initTeam === 1 || initTeam === 2)) {
      s.wvwFaction = initTeam === 1 ? 'solaris' : 'obsidian';
    }
    s.via = via;
    s.rimOk = 0;
    s.resumeAt = at || null;
    this.refit(s);
    s.alive = false;
    this.spawn(s, true);
    if (this.gardenOwner) {
      s.privateGarden = true;
      unqueue(c);
      if (via === 'resume' && c.prof.loc?.docked) this.berth(s);
      c.prof.loc = { s: this.sector, docked: !!s.park };
      save(c.tok);
    }
    this.ev.push(['add', this.info(s)]);
    this.sendStart(c);
    if (this.sector === 'quarry')
      this.note(
        s,
        'Haven · Hack the wrecks ahead for seeds. Save room in your hold. H2O clouds supply the greenhouse.',
      );
    if (this.gardenOwner) {
      sendBio(c);
      this.note(
        s,
        s.park ? 'Greenhouse docked · hold intact' : 'Private Greenhouse · Fly straight to the centre to auto-dock.',
      );
    }
    if (this.sector === 'drift' && c.prof.wreckTrip) {
      delete c.prof.wreckTrip;
      const pos = s.pos.clone().addScaledVector(S.fwdOf(s, _x1), 180);
      this.wreck(pos, { ...contRoll(), mineralCase: 1 }, null, null, true);
      this.note(s, 'Coordinates resolved · a salvage wreck lies 180 m ahead. Approach and hack its cargo.');
      save(c.tok);
    }
    this.cargo(s);
    const band = sectorLevelBand(this.sector);
    if (band) {
      const pLv = pilotLevelOf(c.tok);
      if (pLv < band.min) {
        this.note(
          s,
          `DANGER: ${band.name} is a Lv ${band.min}-${band.max} sector (you are Lv ${pLv}). Enemies hit much harder and resist your weapons!`,
        );
      }
    }
    log(`${this.sector}: ${s.name} entered (${this.humans().length} here)`);
  }
  note(s, msg) {
    if (!s.human) return;
    const now = Date.now();
    if (s.noteMsg === msg && now - (s.noteAt || 0) < 2500) return;
    s.noteMsg = msg;
    s.noteAt = now;
    send(s.human, { t: 'note', msg });
  }
  cargo(s, receipt) {
    const p = DB.players[s.tok];
    if (!p) return;
    refreshCosmetics(p, s.tok);
    s.cargoUnits = cargoUsed(p);
    if (s.human)
      send(s.human, Object.assign(cgMsg(p, s.lo.hull, s.cargoUnits), { receipt, st: { hp: s.st.hp, sh: s.st.sh } }));
  }
  fleetAuraFor(s) {
    if (!s || !this.ships || !this.ships.length) {
      return { miningBonus: 0, fishingBonus: 0, miningMult: 1, fishingMult: 1, sources: [] };
    }
    const auraShips = [];
    for (const sh of this.ships) {
      if (!sh || !sh.alive || !sh.tok) continue;
      const sp = DB.players[sh.tok];
      const mods = [];
      if (Array.isArray(sh.modules)) mods.push(...sh.modules);
      if (sp && sp.fit) {
        if (typeof sp.fit.support === 'string' && sp.fit.support) mods.push(sp.fit.support);
        if (typeof sp.fit.tool === 'string' && sp.fit.tool) mods.push(sp.fit.tool);
        if (typeof sp.fit.mod === 'string' && sp.fit.mod) mods.push(sp.fit.mod);
        if (Array.isArray(sp.fit.modules)) mods.push(...sp.fit.modules);
      }
      const partyCode = sh.human && sh.human.party ? sh.human.party.code : null;
      const g = guildService.getGuildByPilot(pidOf(sh.tok));
      const fleetId = partyCode || (g ? `guild:${g.id}` : null);
      auraShips.push({
        id: sh.id,
        alive: sh.alive,
        hp: sh.hp,
        pos: sh.pos,
        hull: sh.lo ? sh.lo.hull : null,
        fleetId,
        team: this.ffa ? null : sh.team,
        modules: mods,
        auraActive: sh.auraActive !== false,
      });
    }
    const auras = roles.computeFleetAuras(auraShips, { includeSelf: false });
    return auras[s.id] || { miningBonus: 0, fishingBonus: 0, miningMult: 1, fishingMult: 1, sources: [] };
  }
  mine(s, dir) {
    s.mineT = 0.1;
    const h = S.rayVoxel(this.field, this.mined, s.pos, dir, S.MINE_RANGE);
    _be.copy(s.pos).addScaledVector(dir, h ? h.t : S.MINE_RANGE);
    this.ev.push(['mb', s.id, ...v3(_be), h ? 1 : 0]);
    if (process.env.MINEDBG)
      log(
        'mine',
        s.pos.toArray().map(Math.round) + '',
        dir.toArray().map(x => x.toFixed(2)) + '',
        h ? h.a.id + ':' + h.vi : 'miss',
      );
    if (!h) return;
    const p = DB.players[s.tok];
    if (!p) return;
    const ore = S.voxelMaterial(this.sector, h.a.id, h.vi, h.ore),
      special = { aetherium: [15, 24], solarium: [25, 36], qubite: [S.ORE_LVL[3], S.ORE_XP[3]], voidstone: [40, 52] },
      reqMineLvl = special[ore]?.[0] ?? S.ORE_LVL[h.ore],
      oreXp = special[ore]?.[1] ?? S.ORE_XP[h.ore];
    const lvl = S.levelOf(p.skills.mining);
    if (!this.cfg.gravityLab && lvl < reqMineLvl)
      return this.note(s, `${ore[0].toUpperCase() + ore.slice(1)} needs Mining level ${reqMineLvl} (you're ${lvl})`);
    const used = cargoUsed(p),
      cap = S.cargoCap(s.lo.hull, p.skills.hauling, p.fit, s.mount);
    if (!this.cfg.gravityLab && used >= cap)
      return this.note(
        s,
        this.cfg.station
          ? 'Cargo hold full: dock on the Hub ring to unload'
          : 'Cargo hold full: take the gate back to the Hub and unload at the station',
      );
    s.mineT = s.fb ? s.fb.mine : S.MINE_T;
    let gone = this.mined.get(h.a.id);
    if (!gone) {
      gone = new Map();
      this.mined.set(h.a.id, gone);
    }
    gone.set(h.vi, Date.now());
    S.gravityEdit(h.a, h.vi, true, this.sector);
    const x = h.a.vox[h.vi * 4],
      y = h.a.vox[h.vi * 4 + 1],
      z = h.a.vox[h.vi * 4 + 2];
    if ((Math.hypot(x, y, z) + 0.6) * S.AST_V >= h.a.r - S.AST_V) S.astRadius(h.a, gone);
    // Test cuts affect the shared field immediately, even for a beginner or a full hold.
    if (this.cfg.gravityLab) {
      this.ev.push(['vx', h.a.id, h.vi, s.id]);
      if (!s.lastRangeCut || this.t - s.lastRangeCut >= 12) {
        s.lastRangeCut = this.t;
        this.note(s, 'Practice cut · ' + ore + ' removed. Gravity updated. No cargo or XP.');
      }
      return;
    }
    p.cargo[ore]++;
    let minedCount = 1;
    const mmoPid = pidOf(s.tok);
    const qMods = questEngine.activeModifiers(mmoPid);
    const secMods = worldEventDirector.getSectorModifiers(this.sector);
    const fleetAura = this.fleetAuraFor(s);
    const gearMods = computeGearModifiers(p);
    const guildBuffs = getPilotGuildBuffs(mmoPid);
    const foundryYieldBonus = this.sector === 'foundry' ? 1.25 : 1;
    const yieldMult =
      (qMods.miningYield || 1) *
      (secMods.miningYieldMultiplier || 1) *
      BIO.buffMultiplier(p, 'gather', this.cfg.gravityLab || this.tut) *
      (fleetAura.miningMult || 1) *
      (gearMods.miningYieldMult || 1) *
      (guildBuffs.miningYieldMult || 1) *
      foundryYieldBonus;
    if (yieldMult > 1) {
      const extraFrac = yieldMult - 1;
      const bonusOre = Math.floor(extraFrac) + (Math.random() < extraFrac % 1 ? 1 : 0);
      const room = Math.max(0, cap - cargoUsed(p));
      const add = Math.min(bonusOre, room);
      if (add > 0) {
        p.cargo[ore] += add;
        minedCount += add;
      }
    }
    MILESTONES.mine(p, this.sector, ore);
    (s.minedAcc || (s.minedAcc = {}))[ore] = (s.minedAcc[ore] || 0) + minedCount;
    if (
      (ore === 'qubite' || ore === 'voidstone') &&
      (this.cfg.pvp || this.sector === 'rim') &&
      lvl >= S.PRISM_LVL &&
      used + 1 < cap &&
      Math.random() < S.PRISM_P
    ) {
      p.cargo.prism++;
      MILESTONES.collect(p, this.sector, 'mine', 'prism', 1);
      s.minedAcc.prism = (s.minedAcc.prism || 0) + 1;
      this.note(s, 'Prismatic Qubite! A legendary find, now in your hold.');
      log(`${this.sector}: ${s.name} found Prismatic Qubite`);
    }
    if (cargoUsed(p) < cap) {
      const roll = Math.random();
      const bonus = roll < 0.012 ? 'mineralCase' : roll < 0.042 ? 'mineralPigment' : null;
      if (bonus) {
        p.cargo[bonus]++;
        MILESTONES.collect(p, this.sector, 'mine', bonus, 1);
        s.minedAcc[bonus] = (s.minedAcc[bonus] || 0) + 1;
        this.note(s, S.NAMES2[bonus] + ' recovered.');
      }
    }
    const before = S.levelOf(p.skills.mining);
    p.skills.mining += Math.round(oreXp * (qMods.xpMult || 1));
    const after = S.levelOf(p.skills.mining);
    this.ev.push(['vx', h.a.id, h.vi, s.id]);
    if (after > before) {
      this.ev.push(['lvl', s.id, 'mining', after]);
      this.note(s, `Mining level ${after}!` + (after === S.ORE_LVL[1] ? ' You can mine Lumen now.' : ''));
    }
    mmoRecordActivity(s.tok, this.sector, 'mine', minedCount, { target: ore });
    if (s.human) awardPilotXp(s.human, this.sector === 'foundry' ? Math.round(15 * 1.25) : 15, 'mine');
    const rock = h.a;
    if (s.human && !rock.coreSearched && rock.coreRadiusSq > 0 && x * x + y * y + z * z <= rock.coreRadiusSq) {
      rock.coreSearched = true;
      discoverSeed(s, 'core');
    }
    this.cargo(s);
    save();
  }
  // ---------- fishing (v30). s.fish: {ph:'wait'|'bite'|'reel', b bobber, at next phase time, id creature, tn, pg, rt, k}
  // Server-side throughout: the client only says whether tool fire is held (from its input stream); bites, the creature and
  // the fight are all decided here. A press (fire going from released to held) casts, hooks a bite, or reels in an empty line.
  fishIn(s, c, rig, held) {
    const was = s.fHeld;
    s.fHeld = held;
    s.fInputT = this.t;
    const F = s.fish,
      press = held && !was;
    if (!F) {
      if (press && !s.hack && s.alive) this.fishCast(s, S.cmdAim(s, c, 10, _aim), rig);
      return;
    }
    if (F.ph === 'retrieve') {
      if (press) this.fishEnd(s, 'reel');
      return;
    }
    if (F.ph === 'wait') {
      if (press && this.t > F.t0 + 0.4) {
        F.ph = 'retrieve';
        F.length = F.ropeLength || rig.range * 0.6;
        F.retrieveT = this.t;
        this.fishSend(s);
      }
      return;
    }
    if (F.ph === 'bite') {
      if (press && this.t < F.at) this.fishHook(s, rig);
      return;
    }
  }
  fishSend(s) {
    const F = s.fish;
    if (!s.human) return;
    if (!F) return send(s.human, { t: 'fs', ph: null });
    send(s.human, {
      t: 'fs',
      ph: F.ph,
      tracked: !!F.site,
      firstCatchHelp: !!F.firstCatchHelp,
      id: F.ph === 'reel' ? F.id : undefined,
      b: v3(F.b),
      line: S.fishRopePack(F),
      snag: !!F.snagged,
      len: +(F.ropeLength || 0).toFixed(2),
      gas: !!F.gas,
      drag: !!F.drag,
      r: F.id ? S.FISH[F.id].r : null,
      tn: F.tn !== undefined ? +F.tn.toFixed(3) : 0,
      pg: F.pg !== undefined ? +F.pg.toFixed(3) : 0,
      p: +(F.p || 0).toFixed(2),
      w: F.ph === 'bite' ? +(F.at - this.t).toFixed(2) : 0,
    });
  }
  fishWait(rig) {
    return (
      (rig.waitScale || 1) *
      (S.FISH_WAIT[0] + Math.random() * (S.FISH_WAIT[1] - S.FISH_WAIT[0])) *
      (1 - 0.04 * (rig.t - 1))
    );
  }
  fishCast(s, dir, rig) {
    const p = DB.players[s.tok];
    if (!p) return;
    if (this.cfg.gravityLab) return this.note(s, 'Fishing is unavailable on the practice range.');
    if (this.sector === 'hub') return this.note(s, 'Fishing lines stay stowed in the Hub. Take a gate out to cast.');
    s.peachOffer = null;
    rig = S.baitedRig(rig, p.bait?.item);
    const anchor = S.fishAnchor(s),
      reach = rig.range * 0.6,
      lvl = S.levelOf(p.skills.fishing),
      min = S.fishMin(this.sector);
    const target = S.peachCastSite(this.peachSites, anchor, dir, reach, this.rocks, this.mined, this.ships, s);
    const tracked = target && lvl >= S.FISH.haven_peachskip.l;
    const b = tracked
      ? target.b
      : S.fishMove(anchor, anchor.clone().addScaledVector(dir, reach), this.rocks, this.mined, this.ships, s);
    s.fish = {
      ph: 'wait',
      b,
      site: tracked ? target.site : null,
      t0: this.t,
      bait: p.bait?.item,
      rig,
      wait: tracked ? rig.waitScale || 1 : this.fishWait(rig),
      gas: !!S.gasAt(this.clouds, b),
      drag: false,
      n: 0,
    };
    if (!S.fishRope(s.fish, anchor, b, this.rocks, this.mined, this.ships, s, rig.range * S.FISH_SNAP))
      return this.fishEnd(s, 'snag');
    this.ev.push(['fl', s.id, ...v3(b), S.fishRopePack(s.fish)]);
    this.fishSend(s);
    if (target && !tracked)
      this.note(
        s,
        'That sideways dust trail belongs to a Peachskip. It takes Fishing ' +
          S.FISH.haven_peachskip.l +
          ' to hook one.',
      );
    else if (lvl < min && Number.isFinite(min))
      this.note(
        s,
        'Creatures here need Fishing ' + min + " (you're " + lvl + "). You'll only snag junk in these clouds.",
      );
  }
  fishHook(s, rig) {
    const F = s.fish;
    if (!F || F.ph !== 'bite' || this.t >= F.at || s.pos.distanceTo(F.b) > rig.range * S.FISH_SNAP) return;
    const p = DB.players[s.tok];
    if (!p) return this.fishEnd(s, null);
    const lvl = S.levelOf(p.skills.fishing),
      mmoPid = pidOf(s.tok),
      qMods = questEngine.activeModifiers(mmoPid),
      secMods = worldEventDirector.getSectorModifiers(this.sector),
      qPilot = questEngine.resolvePilot(mmoPid);
    let rareBaitBonus = 1;
    if (qPilot.rareBaitCharges > 0) {
      qPilot.rareBaitCharges -= 1;
      mmoDb.set('quests', mmoPid, qPilot);
      rareBaitBonus = 1.5;
    }
    const fleetAura = this.fleetAuraFor(s);
    const gearMods = computeGearModifiers(p);
    const guildBuffs = getPilotGuildBuffs(mmoPid);
    const abyssLuckBonus = this.sector === 'abyss' ? 1.25 : 1;
    const effectiveLuck =
      ((F.rig || rig).luck || 1) *
      (qMods.fishRarity || 1) *
      (secMods.rareBiteMultiplier || 1) *
      (fleetAura.fishingMult || 1) *
      (gearMods.fishingLuckMult || 1) *
      (guildBuffs.fishingLuckMult || 1) *
      rareBaitBonus *
      abyssLuckBonus;
    const id = F.site ? 'haven_peachskip' : S.baitedCatch(this.sector, lvl, effectiveLuck, F.bait, Math.random);
    if (!id) return this.fishEnd(s, null);
    Object.assign(F, {
      ph: 'reel',
      reelLength: F.ropeLength || rig.range * 0.6,
      id,
      tn: 0.2,
      pg: 0.15,
      rt: Math.random() * 10,
      k: S.fishEase(id, lvl),
      t0: this.t,
      n: 0,
    });
    this.ev.push(['fb', s.id, 1]);
    this.fishSend(s);
  }
  // r: 1 landed, -1 the line snapped
  fishDone(s, r) {
    const F = s.fish,
      p = DB.players[s.tok];
    if (!F || !p) return this.fishEnd(s, null);
    s.fish = null;
    s.winchLoad = null;
    this.ev.push(['fl', s.id]);
    if (r < 0) {
      if (s.human) send(s.human, { t: 'fs', ph: null, why: 'snap' });
      return;
    }
    const f = S.FISH[F.id],
      junk = f.r === 'junk',
      xp = S.fishXP(F.id),
      before = S.levelOf(p.skills.fishing);
    let kept = false;
    if (!junk && cargoUsed(p) < S.cargoCap(s.lo.hull, p.skills.hauling, p.fit, s.mount)) {
      p.cargo[F.id]++;
      MILESTONES.collect(p, this.sector, 'fish', F.id, 1);
      kept = true;
      ledger(s.tok, 'fish', { cargo: { [F.id]: 1 } });
    }
    if (F.bait && p.bait?.item === F.bait) {
      if (--p.bait.n === 0) p.bait = null;
      ledger(s.tok, 'bait-used', { item: F.bait, n: 1 });
    }
    if (!junk && kept && cargoUsed(p) < S.cargoCap(s.lo.hull, p.skills.hauling, p.fit, s.mount)) {
      const roll = Math.random();
      const bonus = roll < 0.08 ? 'pearlCase' : roll < 0.22 ? 'pearlPigment' : null;
      if (bonus) {
        p.cargo[bonus]++;
        MILESTONES.collect(p, this.sector, 'fish', bonus, 1);
        ledger(s.tok, 'fishing-bonus', { cargo: { [bonus]: 1 } });
        this.note(s, S.NAMES2[bonus] + ' recovered with the catch.');
      }
    }
    const first = !p.flog[F.id];
    p.flog[F.id] = (p.flog[F.id] || 0) + 1;
    const fishXpMult = questEngine.activeModifiers(pidOf(s.tok)).xpMult || 1;
    const gainedFishXp = Math.round(xp * fishXpMult);
    p.skills.fishing += gainedFishXp;
    const after = S.levelOf(p.skills.fishing);
    this.ev.push(['fc', s.id, F.id, +F.b.x.toFixed(1), +F.b.y.toFixed(1), +F.b.z.toFixed(1)]);
    if (after > before) this.ev.push(['lvl', s.id, 'fishing', after]);
    if (f.r === 'legendary' || f.r === 'rare') log(`${this.sector}: ${s.name} caught a ${f.r} ${f.n}`);
    if (!junk) {
      mmoRecordActivity(s.tok, this.sector, 'fish', 1, { rarity: f.r, fishId: F.id });
      if (s.human) {
        const baseFishPilotXp = f.r === 'legendary' ? 60 : f.r === 'rare' ? 45 : f.r === 'uncommon' ? 35 : 25;
        const fishPilotXp = this.sector === 'abyss' ? Math.round(baseFishPilotXp * 1.25) : baseFishPilotXp;
        awardPilotXp(s.human, fishPilotXp, 'fish');
        if ((f.r === 'rare' || f.r === 'legendary') && Math.random() < 0.4) {
          tryAwardLootDrop(s.human, this.sector, 'fishing_rare', f.r === 'legendary' ? 0.35 : 0.15);
        }
      }
    }
    // Tracked Peachskips can still be released. Wait for the pilot's keep decision.
    if (F.site && F.id === 'haven_peachskip') s.peachOffer = { tag: ++this.peachSeq, site: F.site, kept };
    else if (kept && s.human && !this.cfg.gravityLab) discoverSeed(s, 'fish');
    if (s.human) {
      send(s.human, { t: 'fs', ph: null });
      send(s.human, {
        t: 'fcatch',
        id: F.id,
        xp: gainedFishXp,
        kept,
        junk,
        first,
        lvl: after > before ? after : 0,
        n: p.flog[F.id],
        tag: s.peachOffer?.tag,
      });
    }
    this.cargo(s);
    save();
  }
  // why: 'reel' (reeled in empty), 'hit', 'gun', 'far', 'late', 'miss' or null (quietly)
  fishEnd(s, why) {
    if (!s.fish) return;
    s.fish = null;
    s.winchLoad = null;
    this.ev.push(['fl', s.id]);
    if (s.human) send(s.human, { t: 'fs', ph: null, why });
  }
  fishStep(dt) {
    for (const s of this.ships) {
      const F = s.fish;
      if (!F) continue;
      const rig = s.fb?.fish && (F.rig || s.fb.fish);
      if (!s.alive || !rig || this.sector === 'hub') {
        this.fishEnd(s, null);
        continue;
      }
      if (s.pos.distanceTo(F.b) > rig.range * S.FISH_SNAP) {
        this.fishEnd(s, 'far');
        continue;
      }
      const exposure = S.fishTow(F, S.fishAnchor(s), rig.range, dt, this.clouds, this.rocks, this.mined, this.ships, s);
      s.winchLoad = S.winchLoad(F);
      if (F.ropeBlocked) {
        this.fishEnd(s, 'snag');
        continue;
      }
      if (F.ph === 'retrieve') {
        if (F.ropeLength <= 3) {
          this.fishEnd(s, 'reel');
          continue;
        }
        if (this.t - F.retrieveT > 15) {
          this.fishEnd(s, 'snag');
          continue;
        }
      }
      if (
        F.ph === 'wait' &&
        F.site &&
        (this.mined?.get(F.site.rock)?.has(F.site.support) || F.b.distanceToSquared(new T.Vector3(...F.site.aim)) > 16)
      ) {
        F.site = null;
        F.wait = this.fishWait(rig);
      }
      if (this.sector !== 'hub' && F.ph === 'wait' && this.t >= F.t0 + S.FISH_CAST_TIME && (F.site || exposure > 0)) {
        F.wait -= F.site ? dt : exposure;
        if (F.wait <= 0) {
          F.ph = 'bite';
          F.firstCatchHelp = !S.FISH_KEYS.some(k => (DB.players[s.tok]?.flog || {})[k] > 0);
          F.at = this.t + S.fishHookWindow(rig, DB.players[s.tok]?.flog);
          this.ev.push(['fb', s.id, 0]);
          this.fishSend(s);
        }
      } else if (F.ph === 'bite' && this.t >= F.at) {
        F.ph = 'wait';
        F.t0 = this.t - S.FISH_CAST_TIME;
        F.wait = F.site ? 1.5 * (rig.waitScale || 1) : this.fishWait(rig) * 0.6;
        this.fishSend(s);
        if (s.human)
          send(s.human, { t: 'fs', ph: 'wait', tracked: !!F.site, b: v3(F.b), gas: F.gas, drag: F.drag, why: 'miss' });
      } else if (F.ph === 'reel') {
        if (this.t > F.t0 + S.FISH_TIMEOUT) {
          this.fishEnd(s, 'late');
          continue;
        }
        const held = !!s.fHeld && this.t - s.fInputT < 0.3,
          pg = F.pg;
        let r = S.fishReel(F, held, dt, rig);
        if (F.snagged && held) {
          F.pg = Math.min(pg, F.pg);
          F.tn += dt * 0.25;
          if (F.tn >= 1) r = -1;
          else if (r > 0) r = 0;
        }
        if (r > 0) {
          S.fishTow(F, S.fishAnchor(s), rig.range, 0, this.clouds, this.rocks, this.mined, this.ships, s);
          if (F.ropeBlocked) {
            this.fishEnd(s, 'snag');
            continue;
          }
          if (F.snagged || F.ropeStale) {
            F.pg = Math.min(pg, 0.99);
            r = 0;
          }
        }
        if (r) this.fishDone(s, r);
      }
      if (s.fish && this.t - (F.netT || 0) >= 0.15) {
        F.netT = this.t;
        this.ev.push(['fl', s.id, ...v3(F.b), S.fishRopePack(F)]);
        this.fishSend(s);
      }
    }
  }
  peachDecision(s, tag, release) {
    const offer = s.peachOffer;
    if (!s.alive || !s.human || !offer || offer.tag !== tag) return;
    if (!release) {
      s.peachOffer = null;
      if (offer.kept && DB.players[s.tok]?.cargo.haven_peachskip > 0 && discoverSeed(s, 'fish')) this.cargo(s);
      return;
    }
    const p = DB.players[s.tok],
      site = offer.site,
      start = S.fishAnchor(s),
      mouth = new T.Vector3(...site.aim);
    const budget = (s.fb?.fish?.range || 0) * S.FISH_SNAP;
    if (!p || !budget || start.distanceTo(mouth) > budget)
      return this.note(s, 'Return to the catch site to tag this Peachskip.');
    if (offer.retryAt > this.t) return;
    offer.retryAt = this.t + 1;
    const route = {};
    if (!S.fishRope(route, start, mouth, this.rocks, this.mined, [], null, budget) || route.ropeStale)
      return this.note(s, 'The route back to the overhang is blocked. Move closer and try again.');
    if (offer.kept && !(p.cargo.haven_peachskip > 0)) return;
    s.peachOffer = null;
    if (offer.kept) {
      p.cargo.haven_peachskip--;
      MILESTONES.releaseFish(p, this.sector, 'haven_peachskip');
      ledger(s.tok, 'fishrelease', { cargo: { haven_peachskip: -1 } });
      this.cargo(s);
      save();
    }
    const pocket = new T.Vector3(...site.pocket);
    route.rope.push(pocket);
    const speed = 16,
      arrival = this.t + S.fishRopeLength(route.rope) / speed;
    s.peachTrail = { tag, site, pocket, arrival };
    send(s.human, { t: 'peachTrail', tag, path: S.fishRopePack(route), speed });
  }
  peachFollows() {
    for (const s of this.ships) {
      const trail = s.peachTrail;
      if (!trail || !s.alive || !s.human || this.t < trail.arrival || s.pos.distanceToSquared(trail.pocket) > 26 * 26)
        continue;
      s.peachTrail = null;
      s.peachDiscovery = { tag: trail.tag, site: trail.site };
      send(s.human, { t: 'peachPocket', tag: trail.tag, p: trail.site.pocket });
    }
  }
  peachMark(s, tag) {
    const discovery = s.peachDiscovery;
    if (!s.alive || !s.human || !discovery || discovery.tag !== tag || discovery.marked) return;
    discovery.marked = true;
    if (this.peachMarks.has(discovery.site.rock)) {
      send(s.human, this.peachMarks.get(discovery.site.rock));
      return;
    }
    const mark = {
      t: 'peachMark',
      p: discovery.site.pocket,
      rock: discovery.site.rock,
      support: discovery.site.support,
      by: s.name,
    };
    this.peachMarks.set(discovery.site.rock, mark);
    this.bcast(mark);
  }
  // ---------- hacking wrecks and containers (the puzzle is hackGen in shared.js; the server keeps the seed and checks the answer)
  lootable(id) {
    return this.wrecks.find(w => w.id === id) || (this.conts || []).find(k => k.id === id && wN(k));
  }
  hackStart(s, id) {
    const p = DB.players[s.tok];
    if (!p || !s.alive || s.hack) return;
    const L = this.lootable(id);
    if (!L) return this.note(s, 'Nothing to hack there.');
    if (L.kind === 'drop') {
      if (s.pos.distanceTo(L.p) > S.HACK_R + 12)
        return this.note(s, `Get within ${S.HACK_R} m to collect ${L.lootItem?.name || 'that drop'}.`);
      if (L.dropOwner && L.dropOwner !== s.tok && this.t < (L.publicAt || 0))
        return this.note(s, 'That drop is reserved for the pilot who scored the kill.');
      const idx = this.wrecks.indexOf(L);
      if (idx >= 0) this.wrecks.splice(idx, 1);
      this.ev.push(['wr', L.id]);
      if (s.human && L.lootItem) {
        grantLootItemToConn(s.human, L.lootItem, this.sector || 'haven');
        this.note(s, `Collected ${L.lootItem.name}.`);
      }
      return;
    }
    if (L.owner === s.tok) return this.note(s, 'That is your own wreck: fly through it to scoop it up.');
    if (s.pos.distanceTo(L.p) > S.HACK_R + 8) return this.note(s, `Get within ${S.HACK_R} m to hack it.`);
    const cont = L.kind === 'cont',
      lvl = S.levelOf(p.skills.hacking),
      stacks = Object.entries(L.items)
        .filter(([k, n]) => n > 0)
        .map(([k, n]) => [k, n]),
      seed = crypto.randomInt(1, 2147483646),
      pz = S.hackGen(seed, cont, lvl, stacks.length);
    if (s.fish) this.fishEnd(s, 'reel');
    s.hack = { id, seed, cont, stacks, pz, start: Date.now(), limit: pz.time * 1000 };
    send(s.human, { t: 'hk', id, seed, cont, lvl, stacks, time: pz.time });
  }
  // clicks: the player's rotations per tile (null + why: interrupted, nothing happens; a missing or late answer counts as a failure)
  hackEnd(s, clicks, why) {
    const h = s.hack;
    if (!h) return;
    s.hack = null;
    const c = s.human;
    if (why) {
      if (c) send(c, { t: 'hkr', stop: why });
      return;
    }
    const p = DB.players[s.tok],
      L = this.lootable(h.id);
    if (!p || !L) {
      if (c) send(c, { t: 'hkr', stop: 'gone' });
      return;
    }
    const N = h.pz.w * h.pz.h,
      late = Date.now() > h.start + h.limit + 4000,
      valid = Array.isArray(clicks) && clicks.length === N && clicks.every(x => Number.isInteger(x) && x >= 0 && x < 4),
      on = valid && !late ? S.hackEval(h.pz, clicks) : [];
    if (this.cfg.gravityLab) {
      // Reusable practice wreck. Evaluate the same puzzle without granting loot or progress.
      if (c)
        send(c, {
          t: 'hkr',
          ok: on.length > 0,
          got: {},
          lost: {},
          late,
          nodes: on.length,
          of: h.pz.nodes.length,
          full: false,
          sxp: 0,
          xp: 0,
          lvl: 0,
        });
      this.note(s, on.length ? 'Practice hack complete. No loot or XP.' : 'Practice hack failed. Try again.');
      return;
    }
    const kind = L.kind === 'cont' ? 'cont' : 'wreck',
      before = S.levelOf(p.skills.hacking);
    let xp, res;
    if (!on.length) {
      // failed: part of what's on board burns
      const pct = S.HACK_FAIL[kind],
        lost = {};
      for (const k in L.items) {
        const n = L.items[k],
          x = n * pct,
          d = Math.min(n, Math.floor(x) + (Math.random() < x % 1 ? 1 : 0));
        if (d > 0) {
          MILESTONES.takeWreckField(L, k, d);
          L.items[k] -= d;
          lost[k] = d;
        }
        if (!L.items[k]) delete L.items[k];
      }
      xp = 3;
      res = { ok: false, lost, late };
      ledger(s.tok, 'hackfail', { from: kind, id: L.id, destroyed: lost });
    } else {
      let room = S.cargoCap(s.lo.hull, p.skills.hauling, p.fit, s.mount) - cargoUsed(p);
      const got = {};
      let sxp = 0,
        fresh = 0;
      const slv = S.levelOf(p.skills.salvage);
      let held = false;
      h.stacks.forEach(([k], i) => {
        if (!on.includes(S.hackNodeOf(h.pz, i))) return;
        if (k === 'hcore' && slv < S.HCORE_LVL) {
          held = true;
          return;
        }
        const n = Math.min(L.items[k] || 0, room);
        if (n > 0) {
          const driftBonusMat =
            this.sector === 'drift' && room > n ? Math.min(room - n, Math.max(1, Math.floor(n * 0.25))) : 0;
          const totalAdd = n + driftBonusMat;
          p.cargo[k] += totalAdd;
          const recovered = MILESTONES.takeWreckField(L, k, n);
          fresh += recovered;
          MILESTONES.collect(p, this.sector, 'salvage', k, recovered);
          L.items[k] -= n;
          room -= totalAdd;
          got[k] = (got[k] || 0) + totalAdd;
          sxp += (S.SALV_XP[k] || 0) * totalAdd;
        }
        if (!L.items[k]) delete L.items[k];
      });
      MILESTONES.hack(p);
      const hackXpMult = questEngine.activeModifiers(pidOf(s.tok)).xpMult || 1;
      const salvSecMods = worldEventDirector.getSectorModifiers(this.sector);
      xp = Math.round((kind === 'cont' ? 22 : 9) * on.length * hackXpMult);
      if (sxp) {
        const sb = S.levelOf(p.skills.salvage);
        p.skills.salvage += Math.round(sxp * hackXpMult);
        const sa = S.levelOf(p.skills.salvage);
        if (sa > sb) this.ev.push(['lvl', s.id, 'salvage', sa]);
      }
      if (this.sector === 'drift' && Object.keys(got).length) PROG.event(p, 'hacks');
      mmoRecordActivity(s.tok, this.sector, 'salvage', 1, {
        eventAmount: Math.max(15, Math.round(on.length * 15 * (salvSecMods.salvageBonusMultiplier || 1))),
        items: got,
      });
      if (c) {
        const driftSalvXp = this.sector === 'drift' ? Math.round(45 * 1.25) : 45;
        if (this.sector === 'drift' && Object.keys(got).length) {
          let salvVal = 0;
          for (const [mk, mn] of Object.entries(got)) salvVal += (S.VALUE[mk] || 4) * mn;
          const bonusCr = Math.max(10, Math.round(salvVal * 0.25));
          p.credits += bonusCr;
        }
        // Only fresh salvage counts, never a hunter's stolen cargo. A miss also exhausts this wreck.
        if (fresh && L.naturalWreck && !L.seedSearched) {
          L.seedSearched = true;
          if (discoverSeed(s, 'wreck')) room--;
        }
        awardPilotXp(c, driftSalvXp, 'salvage');
        // Containers never hold weapons; non-weapon modules only inside salvage containers.
        if (Math.random() < 0.5) tryAwardLootDrop(c, this.sector, 'salvage', 0, { excludeSlot: 'weapon' });
      }
      res = { ok: true, got, nodes: on.length, of: h.pz.nodes.length, full: room <= 0, sxp };
      if (held)
        this.note(
          s,
          `There's a Hunter command core in there, but pulling it out intact needs Salvage ${S.HCORE_LVL} (you're ${slv}).`,
        );
      ledger(s.tok, 'hack', { from: kind, id: L.id, cargo: got });
    }
    p.skills.hacking += xp;
    const after = S.levelOf(p.skills.hacking);
    if (after > before) this.ev.push(['lvl', s.id, 'hacking', after]);
    res.xp = xp;
    res.lvl = after > before ? after : 0;
    // update or clear the wreck / container
    if (!wN(L)) {
      if (this.conts?.includes(L)) {
        L.respawn = this.t + 480 + Math.random() * 240;
      } else this.wrecks.splice(this.wrecks.indexOf(L), 1);
      this.ev.push(['wr', L.id]);
    } else this.ev.push(wkEv(L));
    if (c) send(c, Object.assign({ t: 'hkr' }, res));
    this.cargo(s);
    save();
  }
  // mined ore is logged in batches (one line per unload, leave or minute), not per cube
  flushMined(s) {
    if (s.minedAcc && Object.keys(s.minedAcc).length) {
      ledger(s.tok, 'mine', { cargo: s.minedAcc });
      s.minedAcc = {};
    }
  }
  botSpot() {
    const hs = this.ships.filter(x => x.human && x.alive);
    for (let i = 0; i < 40; i++) {
      const p = new T.Vector3(Math.random() * 2 - 1, (Math.random() * 2 - 1) * 0.4, Math.random() * 2 - 1)
        .normalize()
        .multiplyScalar(((320 + Math.random() * 560) * (this.bound || S.ARENA)) / S.ARENA);
      if (hs.length && i < 30) {
        const h = pick(hs);
        p.copy(h.pos).add(
          new T.Vector3(Math.random() * 2 - 1, (Math.random() * 2 - 1) * 0.4, Math.random() * 2 - 1)
            .normalize()
            .multiplyScalar(700 + Math.random() * 900),
        );
        if (p.length() > (this.bound || S.ARENA) - 80) continue;
      }
      if (
        hs.every(h => h.pos.distanceTo(p) > 380) &&
        this.gates.every(g => p.distanceTo(g.p) > 260) &&
        !this.rocks.some(a => a.r && a.c.distanceTo(p) < a.r + 25)
      )
        return { p: [p.x, p.y, p.z], look: [0, 0, 0], spread: 4 };
    }
    return { p: [0, -200, 0], look: [0, 0, 0], spread: 30 };
  }
  rangeSafe(s) {
    return s.pos.distanceToSquared(this.gates[0].p) < 320 ** 2;
  }
  rangeThink(b, dt) {
    // Use normal gravity, obstacle avoidance and aim error. Break contact on
    // retreat rather than pursuing a pilot to the exit or across the sector.
    const hunting = b.prot <= 0 && b.pos.distanceToSquared(b.rangeHome) < 180 ** 2 && !this.rangeSafe(b);
    const ships = this.ships.filter(
      s =>
        s.team === b.team ||
        (hunting && s.prot <= 0 && !this.rangeSafe(s) && s.pos.distanceToSquared(b.rangeHome) < 390 ** 2),
    );
    if (b.tgt && !ships.includes(b.tgt)) b.tgt = null;
    const c = S.botThink(b, dt, { ...this.M, ships, obj: () => b.rangeHome });
    b.thr = Math.min(b.thr, 0.32);
    c.boost = c.fire2 = false;
    c.sk = c.strafe = c.lift = 0;
    return c;
  }
  // pirates roam the rocks near pilots (the Drift is big; empty space far from anyone is wasted)
  patrol(b) {
    if (!b.patrolP || b.patrolP.distanceTo(b.pos) < 70) {
      const hs = this.ships.filter(x => x.human && x.alive),
        h = hs.length && Math.random() < 0.5 ? pick(hs) : null,
        near = h ? this.field.filter(r => r.c.distanceTo(h.pos) < 1500 && r.c.distanceTo(h.pos) > 350) : [];
      const a = near.length ? pick(near) : pick(this.field);
      b.patrolP = a.c
        .clone()
        .add(
          new T.Vector3(Math.random() * 2 - 1, Math.random() * 2 - 1, Math.random() * 2 - 1)
            .normalize()
            .multiplyScalar(a.r0 + 45),
        );
    }
    return b.patrolP;
  }
  addPirate() {
    const isHaven = this.sector === 'haven';
    const band = sectorLevelBand(this.sector) || { min: 10, max: 20, hpMult: 1.2, dmgMult: 1.0 };
    const elite = isHaven ? false : Math.random() < 0.15;
    const npcLv = elite ? band.max : band.min + Math.floor(Math.random() * Math.max(1, band.max - band.min + 1));
    const ref = {
      name: `[Lv ${npcLv}] ` + pick(PIRATE_NAMES) + (elite ? ' (elite)' : ''),
      rating: isHaven ? 520 : elite ? 1450 : pick([760, 820, 880, 950]),
    };
    const b = this.addBot(
      ref,
      1,
      pick(
        isHaven
          ? ['interceptor', 'recon', 'fighter']
          : elite
            ? ['fighter', 'frigate', 'lancer']
            : ['interceptor', 'fighter', 'fighter', 'frigate', 'interceptor', 'recon'],
      ),
    );
    b.pirate = true;
    b.elite = elite;
    b.npcLevel = npcLv;
    if (isHaven) b.skill = 0.2;
    b.carry = {};
    b.bTier = 0;
    // Scale hostile pirates cleanly by the sector's level band (Lv 10-20 Abyss -> Lv 40-50 Reach)
    const k = (elite ? 1.15 : 0.85) * band.hpMult;
    b.fb = { dmg: (elite ? 0.95 : 0.72) * band.dmgMult, mine: S.MINE_T };
    b.st = Object.assign({}, b.st, { hp: Math.round(b.st.hp * k), sh: Math.round(b.st.sh * k) });
    this.spawn(b, true);
    this.ev.push(['add', this.info(b)]);
    return b;
  }
  // ---------- Black Rim
  // hunters: player-grade ships and upgrades, scaled to Lv 50-60 endgame threat.
  addHunter() {
    const band = sectorLevelBand(this.sector) || { min: 50, max: 60, hpMult: 5.5, dmgMult: 3.6 };
    const npcLv = band.min + Math.floor(Math.random() * Math.max(1, band.max - band.min + 1));
    const ref = { name: `[Lv ${npcLv}] ` + pick(HUNTER_NAMES), rating: pick([1150, 1250, 1350, 1450, 1550]) };
    const b = this.addBot(
      ref,
      1,
      pick(['interceptor', 'fighter', 'fighter', 'frigate', 'lancer', 'recon', 'engineer']),
    );
    b.hunter = true;
    b.npcLevel = npcLv;
    b.carry = {};
    b.bTier = 0;
    b.fb = { dmg: 0.95 * band.dmgMult, mine: S.MINE_T };
    b.st = Object.assign({}, b.st, {
      hp: Math.round(b.st.hp * band.hpMult),
      sh: Math.round(b.st.sh * band.hpMult),
    });
    this.spawn(b, true);
    this.ev.push(['add', this.info(b)]);
    return b;
  }
  hunterRoll() {
    const R2 = (a, c) => a + Math.floor(Math.random() * (c - a + 1)),
      it = { scrap: R2(4, 8), circuitry: R2(2, 4), pyrene: R2(0, 12) };
    if (Math.random() < 0.2) it.core = 1;
    if (Math.random() < 0.35) it.qubite = R2(3, 8);
    if (Math.random() < S.HCORE_P) it.hcore = 1;
    return it;
  }
  hunterObj(b) {
    if (b.leaving) return this.gates[0].p;
    return this.patrol(b);
  }
  hunterStep() {
    for (const b of this.ships.slice()) {
      if (!b.hunter || !b.alive) continue;
      if (!b.leaving && Object.values(b.carry).reduce((a, n) => a + n, 0) >= HUNTER_HOLD) {
        b.leaving = true;
        b.tgt = null;
        b.barkAt = -99;
        this.bark(b, 'leave');
      }
      if (b.leaving) {
        if (b.pos.distanceTo(this.gates[0].p) < S.GATE_R + 20) {
          const v = Math.round(S.carryValue(b.carry));
          this.ships.splice(this.ships.indexOf(b), 1);
          for (const o of this.ships) if (o.tgt === b) o.tgt = null;
          this.ev.push(['rem', b.id]);
          if (v) this.sectorAll(`${b.name} jumped out of Black Rim with ${v} cr of loot.`);
        }
        continue;
      }
    }
  }
  // pirate and hunter radio lines (BARKS in shared.js), shown in sector chat to pilots within 1.5 km. Each bot speaks at most
  // once every 20 s and the sector at most once every 5 s, so comms stay readable. to: a pilot who must hear it (a kill).
  bark(b, kind, to) {
    const pool = S.BARKS[b.hunter ? 'hunters' : 'pirates'][kind];
    if (!pool || !pool.length) return;
    if (this.t - (b.barkAt ?? -99) < 20 || this.t - (this.barkAt ?? -99) < 5) return;
    b.barkAt = this.t;
    this.barkAt = this.t;
    const out = { t: 'chat', from: b.name, id: b.id, msg: pick(pool), bot: 1 };
    for (const x of this.ships)
      if (x.human && (x === to || (x.alive && x.pos.distanceTo(b.pos) < 1500))) send(x.human, out);
  }
  // Show the hold contents and their value before the pilot confirms the jump.
  rimWarn(s, to) {
    const p = DB.players[s.tok];
    if (!p || !s.human) return;
    const cg = {};
    for (const k of S.VAULT_KEYS) if (p.cargo[k]) cg[k] = p.cargo[k];
    send(s.human, {
      t: 'rimwarn',
      to,
      cargo: cg,
      v: Math.round(S.carryValue(cg)),
      ...(s.human.native?.minor >= 3 && s.human.native.features.includes('sector-travel') ? { mid: this.id } : {}),
    });
  }
  salvageRoll(b) {
    const R2 = (a, c) => a + Math.floor(Math.random() * (c - a + 1)),
      it = { scrap: R2(3, 6) + (b.elite ? 3 : 0) };
    if (b.elite || Math.random() < 0.35) it.circuitry = b.elite ? R2(2, 3) : R2(1, 2);
    if (Math.random() < (b.elite ? 0.3 : 0.04)) it.core = 1;
    return it;
  }
  // wrecks: a pilot's own drop scoops up by flying through it; anything else has to be hacked
  wreck(p, items, looter, owner, naturalWreck = false) {
    for (const k in items) if (!items[k]) delete items[k];
    if (!Object.keys(items).length) return null;
    const w = {
      id: this.wid++,
      kind: 'wreck',
      naturalWreck,
      p: p.clone(),
      items,
      until: this.t + (this.cfg.wreckT || 180),
      looter,
      lootAt: this.t + 8,
      owner: owner || null,
    };
    this.wrecks.push(w);
    this.ev.push(wkEv(w));
    return w;
  }
  // Floating 3D world loot drop (weapons & gear): floats in space beside the wreck/canister, collected instantly with [X].
  spawnLootDrop(pos, item, dropOwner = null, offsetBeside = true) {
    if (!item || !pos) return null;
    const p = pos.clone();
    if (offsetBeside) {
      const ang = Math.random() * Math.PI * 2;
      const dist = 16 + Math.random() * 8;
      p.x += Math.cos(ang) * dist;
      p.y += (Math.random() - 0.5) * 8;
      p.z += Math.sin(ang) * dist;
    }
    const w = {
      id: this.wid++,
      kind: 'drop',
      p,
      items: { [item.id || 'drop']: 1 },
      lootItem: item,
      until: this.t + 240,
      owner: null,
      dropOwner: dropOwner || null,
      publicAt: this.t + 45,
    };
    this.wrecks.push(w);
    this.ev.push(wkEv(w));
    return w;
  }
  // Black Rim wrecks are open to other pilots and hunters.
  dropCargo(s, looter) {
    const p = DB.players[s.tok];
    if (!p) return;
    this.flushMined(s);
    const cargo = {};
    for (const k of S.VAULT_KEYS) {
      if (!p.cargo[k]) continue;
      cargo[k] = p.cargo[k];
      p.cargo[k] = 0;
    }
    p.haulAcc = 0;
    delete p.fieldCargo;
    const wreck = this.wreck(s.pos, cargo, looter, null);
    if (wreck) wreck.fieldItems = {};
    s.dropped = !!wreck;
    const kept = {};
    for (const slot of S.FIT_SLOTS) {
      const item = p.fit[slot];
      if (item) kept[item] = (kept[item] || 0) + 1;
    }
    if (p.bait) kept[p.bait.item] = (kept[p.bait.item] || 0) + p.bait.n;
    p.lastRimLoss = { dropped: { ...cargo }, kept };
    if (wreck) {
      ledger(s.tok, 'drop', { cargo: neg(cargo), wreck: wreck.id });
      log(`${this.sector}: ${s.name} lost ${Math.round(S.carryValue(cargo))} cr of cargo`);
    }
    if (s.human) this.cargo(s);
    save(s.tok);
  }
  // time trials: fly through the start ring to begin; gates in order; back through the start ring to finish. The run is
  // abandoned by a death, leaving the sector or taking too long. No protection of any kind: the sector's rules apply.
  raceBoard(tok) {
    const c = this.mode,
      p = DB.players[tok],
      me = p && p.race && p.race[c];
    return {
      t: 'rboard',
      c,
      top: ((DB.races || {})[c] || []).map(e => [e.name, e.hull, e.t]),
      pb: me ? me.best : null,
      medal: me ? me.medal : -1,
    };
  }
  raceTick(dt) {
    const R = S.RACES[this.mode],
      tr = this.track,
      N = tr.gates.length,
      t1 = this.t,
      t0 = t1 - dt;
    for (const s of this.ships) {
      if (!s.human || s.decoy) {
        s.race = null;
        continue;
      }
      const r = s.race;
      if (r && (!s.alive || t1 - r.st.lapStart > R.par[2] * 2.5)) {
        s.race = null;
        send(s.human, {
          t: 'race',
          k: 'off',
          why: s.alive ? 'Time trial abandoned: out of time.' : 'Time trial abandoned: your ship was destroyed.',
        });
        continue;
      }
      if (!s.alive || !s.pp) continue;
      const p0 = s.pp.toArray(),
        p1 = s.pos.toArray();
      // server time: the crossing point inside this step is interpolated, so the clock doesn't depend on tick timing
      if (!r) {
        const f = RC.gateCrossing(p0, p1, tr.gates[0]);
        if (f === null) continue;
        const st = RC.newRacer(1);
        st.lapStart = t0 + dt * f;
        s.race = { st, hull: s.lo.hull };
        send(s.human, { t: 'race', k: 'go', n: N, next: 1 });
        continue;
      }
      const st = RC.raceStep(r.st, p0, p1, t0, t1, tr);
      if (st.next === r.st.next && !st.finished) continue;
      r.st = st;
      if (!st.finished) {
        send(s.human, { t: 'race', k: 'gate', next: st.next, at: +(this.t - st.lapStart).toFixed(3) });
        continue;
      }
      s.race = null;
      this.raceDone(s, +(st.finishTime - st.lapStart).toFixed(3), r.hull);
    }
  }
  raceDone(s, time, hull) {
    const c = this.mode,
      R = S.RACES[c],
      p = DB.players[s.tok];
    if (!p) return;
    // a lap this short can't be flown (boost the whole way in the fastest hull): don't count it
    const L = this.track.gates.reduce(
      (a, g, i, G) => a + Math.hypot(...g.c.map((x, j) => x - G[(i + 1) % G.length].c[j])),
      0,
    );
    if (time < L / (92 * 1.65 * 1.2)) {
      log(`race ${c}: rejected ${s.name} ${time}s`);
      return send(s.human, { t: 'race', k: 'off', why: 'Time trial not counted.' });
    }
    const rec = (p.race || (p.race = {}))[c] || (p.race[c] = { best: null, medal: -1, runs: 0 });
    rec.runs++;
    const pb = rec.best === null || time < rec.best;
    if (pb) rec.best = time;
    // medals pay once each, the first time you reach them (a gold run also pays any silver and bronze not yet earned)
    const m = S.medalOf(c, time);
    let cr = 0;
    if (m >= 0 && (rec.medal < 0 || m < rec.medal)) {
      for (let i = m; i <= 2; i++) if (rec.medal < 0 || i < rec.medal) cr += R.pay[i];
      rec.medal = m;
    }
    if (cr) {
      p.credits += cr;
      ledger(s.tok, 'race', { cr, course: c, time, medal: S.RACE_MEDALS[m] });
      send(s.human, { t: 'prof', prof: pubProf(p) });
    }
    const B = (DB.races || (DB.races = {}))[c] || (DB.races[c] = []),
      pid = pidOf(s.tok),
      was = B.length ? B[0].t : null,
      i = B.findIndex(e => e.pid === pid);
    if (i < 0 || time < B[i].t) {
      if (i >= 0) B.splice(i, 1);
      B.push({ pid, name: s.name, hull, t: time, at: new Date().toISOString() });
      B.sort((a, b) => a.t - b.t);
      B.length = Math.min(B.length, 10);
    }
    const rank = B.findIndex(e => e.pid === pid) + 1;
    mmoRecordActivity(s.tok, this.sector, 'race', 1);
    if (s.human) awardPilotXp(s.human, 60, 'race');
    refreshCosmetics(p, s.tok);
    save();
    log(`race ${c}: ${s.name} ${time}s in ${hull}${cr ? ` +${cr} cr` : ''}`);
    send(s.human, { t: 'race', k: 'end', time, pb, best: rec.best, medal: m, cr, rank });
    send(s.human, this.raceBoard(s.tok));
    if (rank === 1 && (was === null || time < was))
      this.sectorAll(
        `${s.name} set a new ${R.name} record: ${RC.formatRaceTime(time)} in ${/^[AEIOU]/.test(S.HULLS[hull].name) ? 'an' : 'a'} ${S.HULLS[hull].name}.`,
      );
  }
  sectorAll(msg) {
    for (const x of this.ships) if (x.human) send(x.human, { t: 'note', msg });
  }
  bounty(b) {
    const v = Math.round(S.carryValue(b.carry));
    for (const tier of [1000, 400, 150])
      if (v >= tier && b.bTier < tier) {
        b.bTier = tier;
        this.sectorAll(`Bounty: ${b.name} is carrying ${v} cr of loot. Hunt it down!`);
        break;
      }
  }
  berth(s) {
    if (!ownsGarden(s.human, this)) return;
    s.park = 1;
    s.pos.set(0, 0, 0);
    s.q.set(0, 1, 0, 0);
    s.vel.set(0, 0, 0);
    s.av.set(0, 0, 0);
    s.thr = 0;
    s.human.prof.loc = { s: this.sector, docked: true };
    save(s.tok);
  }
  jump(s, to) {
    const c = s.human,
      from = this.sector;
    if (!c || c.match !== this || c.ship !== s || !s.alive) return;
    if (this.gardenOwner && (to !== 'hub' || !ownsGarden(c, this))) return;
    if (to === 'greenhouse' && (from !== 'hub' || !gardenClient(c) || flightBlock(c))) {
      this.note(s, 'Use a Greenhouse-capable client to enter.');
      return;
    }
    this.leave(c, 'gate');
    if (to === 'greenhouse') enterGarden(c, from);
    else sector(to).enter(c, from);
    if (from === 'greenhouse') {
      sendBio(c);
      this.note(c.ship, 'Back at the Hub · Dock on a landing disc to unload your hold.');
    }
    log(`${c.prof.callsign} jumped ${this.sector} -> ${to}`);
  }
  unstuck(s) {
    // A recovery repositions the existing ship. It must not call spawnAt:
    // that would heal, refill boost and grant fresh spawn protection.
    const spot = S.sectorSpot(this.sector, 'menu');
    if (!spot || !vec(spot.p, 3)) return false;
    s.pos.set(...spot.p);
    if (vec(spot.look, 3)) s.q.setFromRotationMatrix(_mLook.lookAt(s.pos, _vNext.fromArray(spot.look), _vUp));
    s.vel.set(0, 0, 0);
    s.av.set(0, 0, 0);
    s.thr = 0;
    s.park = 0;
    s.engineOff = false;
    s.gearDown = false;
    s.gravityCarry = false;
    s.spool = 0;
    s.gateAt = null;
    s.rimOk = 0;
    s.inQ = [];
    s.inBud = 0;
    s.overloadSince = null;
    if (s.human?.dockQuote) s.human.dockQuote = null;
    if (s.pp) s.pp.copy(s.pos);
    if (s.hist) for (const h of s.hist) h.t = -1;
    histPush(s, Date.now(), [s.pos.x, s.pos.y, s.pos.z], [0, 0, 0]);
    this.ev.push(['tp', s.id, ...v3(s.pos), r4(s.q.x), r4(s.q.y), r4(s.q.z), r4(s.q.w)]);
    return true;
  }
  sectorIdle(dt) {
    this.regrow(dt);
    for (let i = this.wrecks.length - 1; i >= 0; i--)
      if (!this.cfg.gravityLab && this.t > this.wrecks[i].until) {
        this.ev.push(['wr', this.wrecks[i].id]);
        this.wrecks.splice(i, 1);
      }
    this.ev = [];
  }
  regrow(dt) {
    if ((this.regrowT = (this.regrowT || 0) - dt) <= 0) {
      this.regrowT = 5;
      const old = Date.now() - (this.cfg.gravityLab ? 180 : HAVEN_REGROW) * 1000;
      for (const [aid, gone] of this.mined) {
        let ch = false;
        for (const [vi, at] of gone)
          if (at < old) {
            gone.delete(vi);
            S.gravityEdit(this.field[aid], vi, false, this.sector);
            this.ev.push(['vr', aid, vi]);
            ch = true;
          }
        if (ch) S.astRadius(this.field[aid], gone);
        if (!gone.size) {
          this.mined.delete(aid);
          this.field[aid].coreSearched = false; // Only a fully regrown rock gets another roll.
        }
      }
    }
  }
  sectorStep(dt) {
    if (this.cfg.gravity)
      for (const w of this.wrecks) {
        // Hold steady while a pilot solves a hack; do not move the goalposts.
        if (this.ships.some(s => s.hack?.id === w.id)) continue;
        S.gravityDebris(w.p, w.v || (w.v = new T.Vector3()), dt, this);
        if (this.tick % 12 === 0) this.ev.push(wkEv(w));
      }
    if (this.gardenOwner) {
      const pilot = this.ships[0];
      if (!pilot?.alive || !ownsGarden(pilot.human, this)) return;
      if (!pilot.park && pilot.pos.lengthSq() <= 65 ** 2) {
        this.berth(pilot);
        this.note(pilot, 'Greenhouse docked · Hold intact · Open Bio-Lab to tend pods or return.');
        sendBio(pilot.human);
      } else if (pilot.park && this.t >= (this.nextCareCheck || 0)) {
        this.nextCareCheck = this.t + 5;
        // Refresh even without a click: a visible pod can ripen or run dry at the console.
        if (pilot.human.prof.bio.plots.some(Boolean)) sendBio(pilot.human, false);
      }
    }
    this.fishStep(dt);
    if (this.peachSites) this.peachFollows();
    if (this.track) this.raceTick(dt);
    // gates: the Hub's and Haven's are instant; the Drift and Black Rim spool 3 s, and any hit restarts the spool (Piloting 20/40 shortens it)
    for (const s of this.ships.slice()) {
      if (!s.human || !s.alive) continue;
      const g = this.gates.find(
        x =>
          (x.to !== 'greenhouse' || gardenClient(s.human)) &&
          (x === this.gardenGate && orbitRollout.epoch !== null
            ? S.movingGateCrossing(s.pos, s.pp, x.p, this.previousGardenGate)
            : s.pos.distanceTo(x.p) <= (x.to === 'quarry' ? S.GATE_R * 2.1 : S.GATE_R)),
      );
      if (!g) {
        s.spool = 0;
        s.gateAt = null;
        if (s.human?.native) s.rimOk = 0; // native consent applies only to this encounter
        continue;
      }
      if (s.gateAt !== g.to) {
        s.gateAt = g.to;
        s.spool = 0;
        s.rimOk = 0;
        s.warned = -99;
      }
      // Native <=1.2 was Hub-only; automatic gate traversal must obey the same boundary
      // as explicit sector/resume requests. Browser pilots are unchanged.
      if (s.human.native && !(s.human.native.minor >= 3 && s.human.native.features.includes('sector-travel'))) {
        s.spool = 0;
        s.rimOk = 0;
        this.note(s, 'Sector travel requires the negotiated native 1.3 client.');
        continue;
      }
      // the jump into Black Rim lists what you'd lose and waits for a confirm, every time
      if (S.SECTORS[g.to].pvp && !s.rimOk) {
        if (this.t - s.warned > 3) {
          s.warned = this.t;
          this.rimWarn(s, g.to);
        }
        continue;
      }
      const p = DB.players[s.tok],
        pl = p ? S.levelOf(p.skills.piloting) : 1,
        T0 = (this.cfg.spool || 0) * (pl >= 40 ? 0.67 : pl >= 20 ? 0.83 : 1);
      if (!T0) {
        this.jump(s, g.to);
        continue;
      }
      if (this.t - s.lastHit < 0.5) {
        if (s.spool > 0.4) this.note(s, 'Jump interrupted: you took damage');
        s.spool = 0;
      }
      s.spool = (s.spool || 0) + dt;
      if (s.spool >= T0) this.jump(s, g.to);
      else if (s.spool > 0.4 || this.t - s.lastHit >= 0.5)
        this.note(s, `Jump drive spooling to ${S.SECTORS[g.to].name}: ${Math.ceil(T0 - s.spool)} s`);
    }
    if (this.ffa || this.sector === 'rim') this.hunterStep();
    if (this.cfg.pve)
      for (const b of this.ships)
        if ((b.pirate || b.hunter) && b.alive && b.tgt && b.tgt.human && b.tgt !== b.barkTgt) {
          b.barkTgt = b.tgt;
          this.bark(b, 'spot');
        }
    // wrecks: expire or get scooped by pilots (NPCs no longer loot wrecks)
    for (const w of this.wrecks.slice()) {
      let gone = this.t > w.until;
      if (!gone)
        for (const s of this.ships) {
          if (!s.human || !s.alive || w.owner !== s.tok || s.pos.distanceTo(w.p) > S.WRECK_R) continue;
          const p = DB.players[s.tok];
          if (!p) continue;
          let room = S.cargoCap(s.lo.hull, p.skills.hauling, p.fit, s.mount) - cargoUsed(p),
            xp = 0;
          const got = [];
          const gotN = {};
          for (const k of Object.keys(w.items)) {
            const n = Math.min(w.items[k], room);
            if (n <= 0) continue;
            p.cargo[k] += n;
            MILESTONES.collect(p, this.sector, 'salvage', k, MILESTONES.takeWreckField(w, k, n));
            w.items[k] -= n;
            room -= n;
            gotN[k] = n;
            got.push(`${n} ${itemName(k)}`);
            if (!w.items[k]) delete w.items[k];
          }
          if (got.length) ledger(s.tok, 'pickup', { cargo: gotN, wreck: w.id });
          if (got.length) {
            this.note(s, `Recovered ${got.join(', ')} from your wreck`);
            this.cargo(s);
            save();
          } else if (room <= 0) this.note(s, 'Cargo hold full');
          if (!Object.keys(w.items).length) {
            gone = true;
            break;
          } else this.ev.push(wkEv(w));
        }
      if (gone) {
        this.wrecks.splice(this.wrecks.indexOf(w), 1);
        this.ev.push(['wr', w.id]);
      }
    }
    for (const k of this.conts || [])
      if (!wN(k) && k.respawn && this.t >= k.respawn) {
        k.items = k.kind === 'wreck' ? { scrap: 2 } : contRoll();
        // A delayed answer from the last puzzle must not touch the next generation.
        k.id = this.wid++;
        k.seedSearched = false;
        k.respawn = 0;
        this.ev.push(wkEv(k));
      }
    if (++this.mineLogT % 1800 === 0) for (const s of this.ships) if (s.human) this.flushMined(s); // once a minute
    for (const s of this.ships) {
      const h = s.hack;
      if (!h || !s.human) continue;
      const L = this.lootable(h.id);
      if (!L) this.hackEnd(s, null, 'gone');
      else if (s.pos.distanceTo(L.p) > S.HACK_R * 2.2) this.hackEnd(s, null, 'moved');
      else if (Date.now() > h.start + h.limit + 5000) this.hackEnd(s, [], null);
    }
    // pirates: about 6 in the sector, one fewer per pilot present (at least 3)
    // Black Rim: about 6 hunters, one fewer per pilot present (at least 2)
    if (this.cfg.pve && !this.cfg.instancedArena && !this.cfg.gravityLab) {
      const want =
          this.ffa || this.sector === 'rim'
            ? RIM_HUNTERS >= 0
              ? RIM_HUNTERS
              : Math.max(2, 6 - this.humans().length)
            : TESTHOOK && process.env.PIRATES !== undefined
              ? +process.env.PIRATES
              : this.sector === 'haven'
                ? 3
                : Math.max(3, 6 - this.humans().length),
        bots = this.ships.filter(x => !x.human && !x.tok && !x.decoy && !x.npcKind);
      if (bots.length < want) this.ffa || this.sector === 'rim' ? this.addHunter() : this.addPirate();
      else if (bots.length > want) {
        const d = bots.find(x => !x.alive);
        if (d) {
          this.ships.splice(this.ships.indexOf(d), 1);
          this.ev.push(['rem', d.id]);
        }
      }
    }
    if (!this.cfg.station) {
      this.regrow(dt);
      return;
    }
    for (const s of this.ships) {
      if (!s.human || !dockedAtHub(s.human)) continue;
      const p = DB.players[s.tok];
      if (!p) continue;
      // The whole hold unloads, including skimmed materials and bonus seeds.
      const moved = S.VAULT_KEYS.filter(k => p.cargo[k] > 0);
      if (!moved.length) continue;
      const km = p.haulAcc,
        xp = Math.round(km * S.HAUL_K),
        parts = [];
      p.haulAcc = 0;
      this.flushMined(s);
      const mv = {};
      for (const k of moved) {
        const n = p.cargo[k];
        p.vault[k] += n;
        parts.push(`${n} ${itemName(k)}`);
        p.cargo[k] = 0;
        mv[k] = n;
      }
      MILESTONES.unload(p, mv);
      ledger(s.tok, 'unload', { cargo: neg(mv), vault: mv });
      PROG.event(
        p,
        'fish',
        S.FISH_KEYS.reduce((n, k) => n + (S.FISH[k].r !== 'junk' ? mv[k] || 0 : 0), 0),
      );
      PROG.event(
        p,
        'salvage',
        ['scrap', 'circuitry', 'core'].reduce((n, k) => n + (mv[k] || 0), 0),
      );
      const before = S.levelOf(p.skills.hauling);
      p.skills.hauling += xp;
      const after = S.levelOf(p.skills.hauling);
      this.note(
        s,
        `Unloaded ${parts.join(', ')} into your vault: +${xp} Hauling XP (${km.toFixed(1)} item-km)` +
          (after > before ? ` · Hauling level ${after}!` : '') +
          ' · Receipt on flight deck.',
      );
      if (after > before) this.ev.push(['lvl', s.id, 'hauling', after]);
      this.cargo(s, { items: mv, xp });
      if (moved.some(k => BIO.ALL_BIO_ITEMS.includes(k))) sendBio(s.human);
      save(s.tok);
    }
    this.regrow(dt);
  }
  skill(s, i) {
    const k = S.useSkill(s, i);
    if (!k) return;
    this.ev.push(['sk', s.id, k]);
    if (k === 'flare' || k === 'cloak') {
      for (const o of this.ships) {
        if (o.lkTo === s) {
          o.lkTo = o.lk = null;
          o.lkT = 0;
        }
        if (k === 'cloak' && !o.human && o.tgt === s) o.tgt = null;
      }
    } else if (k === 'deploy') this.deploy(s);
    else if (k === 'bulwark') {
      for (const o of this.ships)
        if (o.alive && o.team === s.team && o.pos.distanceTo(s.pos) < S.BW_R)
          o.sh = Math.min(o.st.sh, o.sh + o.st.sh * S.BW_SH);
    } else this.skill2(s, k);
  }
  // ---------- the ten newer hull skills. World objects (this.objs): k = 'w' Aegis wall, 'm' Sapper mine, 'b' Anchor beacon
  skill2(s, k) {
    const L = this.ships,
      en = o => o.alive && o.team !== s.team;
    if (k === 'tether') {
      let t = S.targetable(s.lk) && en(s.lk) && s.lk.pos.distanceTo(s.pos) < S.TH_R ? s.lk : null;
      if (!t) {
        S.fwdOf(s, _x1);
        let bd = S.TH_R;
        for (const o of L) {
          if (!en(o) || !S.targetable(o)) continue;
          const d = o.pos.distanceTo(s.pos);
          if (
            d < bd &&
            _x2
              .subVectors(o.pos, s.pos)
              .divideScalar(d || 1)
              .dot(_x1) > 0.99
          ) {
            bd = d;
            t = o;
          }
        }
      }
      if (!S.targetable(t) || t.flareT > 0) {
        s.cd[2] = 0.5;
        s.actT = 0;
        return this.note(s, 'Tether Line needs a target within 300 m, close to your nose.');
      }
      if (t.decoy) {
        this.ghostPop(t);
        return;
      }
      if (t.thBy && t.thBy.thTo === t) {
        t.thBy.thTo = null;
        t.thBy.actT = 0;
      }
      const dur = S.TH_T * (t.lo.hull === 'breaker' ? 0.5 : 1);
      t.thT = dur;
      t.thBy = s;
      s.thTo = t;
      s.actT = dur;
      this.ev.push(['th', s.id, t.id]);
    } else if (k === 'phantom') this.phantom(s);
    else if (k === 'wall') this.wall(s);
    else if (k === 'mines') this.mines(s);
    else if (k === 'emp') this.emp(s);
    else if (k === 'recall') this.recall(s);
    else if (k === 'scan') this.scan(s);
    else if (k === 'vent') {
      const h = Math.min(2, s.ventH || 0);
      s.ventH = 0;
      if (h > 0.05)
        for (const o of L.slice()) {
          if (!en(o)) continue;
          const d = o.pos.distanceTo(s.pos) - o.r;
          if (d < S.VT_R) this.damage(o, { x: S.VT_DMG * h * (1 - 0.5 * S.clamp(d / S.VT_R, 0, 1)) }, s);
        }
      this.ev.push(['vt', s.id, r2(h)]);
    }
  }
  addObj(o) {
    (this.objs || (this.objs = [])).push(Object.assign(o, { id: (this.oid = (this.oid || 0) + 1) }));
    return o;
  }
  dropObj(o) {
    const i = this.objs ? this.objs.indexOf(o) : -1;
    if (i >= 0) this.objs.splice(i, 1);
    if (o.k === 'b' && o.own.rcB === o) {
      o.own.rcB = null;
      if (o.own.rcT > 0) {
        o.own.rcT = 0;
        o.own.actT = 0;
        o.own.cd[2] = S.SKILLS.recall.cd;
      }
    }
  }
  // Mirage: two decoys that copy (one mirrored) the owner's last inputs. They look like real ships to everyone but the owner's team.
  phantom(s) {
    this.ghostClear(s);
    s.ghosts = [];
    _x2.set(1, 0, 0).applyQuaternion(s.q);
    for (const side of [-1, 1]) {
      const g = S.newShip({
        id: this.nid++,
        name: s.name,
        team: s.team,
        lo: s.lo,
        up: s.up,
        rating: s.rating,
        human: null,
        decoy: true,
        livery: s.livery,
        pilotLook: s.pilotLook,
        owner: s,
        side,
        skill: 0,
      });
      g.st = Object.assign({}, s.st);
      g.pos.copy(s.pos).addScaledVector(_x2, side * S.PH_OFF);
      g.q.copy(s.q);
      g.vel.copy(s.vel);
      g.hp = s.hp;
      g.sh = s.sh;
      g.alive = true;
      g.prot = 0;
      g.ghT = S.PH_T;
      g.kills = s.kills;
      g.deaths = s.deaths;
      g.assists = s.assists;
      g.caps = s.caps;
      g.thr = s.thr;
      g.spawnN = 1;
      g.pp = g.pos.clone();
      this.ships.push(g);
      s.ghosts.push(g);
      histPush(g, Date.now() - 150, [g.pos.x, g.pos.y, g.pos.z], [g.vel.x, g.vel.y, g.vel.z]);
      this.ev.push(['add', this.info(g)]);
    }
    this.bcast({ t: 'e', e: [['dc', s.ghosts.map(g => g.id)]] }, s.team);
    for (const o of this.ships) {
      if (o.lkTo === s || o.lk === s) {
        o.lk = o.lkTo = null;
        o.lkT = 0;
      }
      if (!o.human && o.tgt === s) o.tgt = pick(s.ghosts);
    }
    for (const b of this.projs) if (b.hm === s) b.hm = pick(s.ghosts);
  }
  ghostStep(g, dt) {
    const s = g.owner;
    g.ghT -= dt;
    if (g.ghT <= 0 || !s || !s.alive || !this.ships.includes(s) || this.end) {
      this.ghostPop(g);
      return;
    }
    const c = s.lastC || ZERO,
      m = g.side < 0 ? -1 : 1;
    g.thr = s.thr;
    S.fly(g, dt, {
      yaw: c.yaw * m,
      pitch: c.pitch,
      roll: c.roll * m,
      strafe: (c.strafe || 0) * m,
      lift: c.lift || 0,
      boost: c.boost,
    });
    S.collide(g, this.rocks, () => {}, this.bound || S.ARENA, this.mined);
    g.hp = s.hp;
    g.sh = s.sh;
    g.kills = s.kills;
    g.deaths = s.deaths;
    g.assists = s.assists;
    g.caps = s.caps;
  }
  ghostFire(s, w, slot) {
    for (const g of s.ghosts) {
      if (!g.alive) continue;
      if (w.beam) {
        S.fwdOf(g, _x4);
        this.ev.push(['bz', g.id, slot, r4(_x4.x), r4(_x4.y), r4(_x4.z), w.range, 0]);
        continue;
      }
      const gm = (slot ? S.GUNS2 : S.GUNS)[g.lo.hull];
      _x3
        .set(gm[0] * S.VOX, gm[1] * S.VOX, gm[2] * S.VOX)
        .applyQuaternion(g.q)
        .add(g.pos);
      S.fwdOf(g, _x4).multiplyScalar(w.spd).add(g.vel);
      this.ev.push(['f', g.id, v3(_x3), [v3(_x4)], slot, 0]);
    }
  }
  ghostPop(g) {
    const i = this.ships.indexOf(g);
    if (i < 0) return;
    this.ships.splice(i, 1);
    g.alive = false;
    if (g.owner && g.owner.ghosts) {
      const j = g.owner.ghosts.indexOf(g);
      if (j >= 0) g.owner.ghosts.splice(j, 1);
    }
    for (const o of this.ships) {
      if (o.tgt === g) o.tgt = null;
      if (o.lk === g || o.lkTo === g) {
        o.lk = o.lkTo = null;
        o.lkT = 0;
      }
    }
    for (const b of this.projs) if (b.hm === g) b.hm = null;
    this.ev.push(['gx', g.id, ...v3(g.pos)], ['rem', g.id]);
  }
  ghostClear(s) {
    if (s.ghosts) for (const g of s.ghosts.slice()) this.ghostPop(g);
  }
  // a ship leaving play (dead or gone) takes its decoys, tether, wall and beacon with it; its mines stay armed
  ownerGone(s) {
    this.ghostClear(s);
    if (s.thTo) {
      const t = s.thTo;
      t.thT = 0;
      t.thBy = null;
      s.thTo = null;
      this.ev.push(['thx', s.id]);
    }
    if (s.thBy) {
      if (s.thBy.thTo === s) {
        s.thBy.thTo = null;
        s.thBy.actT = 0;
        this.ev.push(['thx', s.thBy.id]);
      }
      s.thBy = null;
      s.thT = 0;
    }
    if (this.objs) for (const o of this.objs.slice()) if (o.own === s && o.k !== 'm') this.dropObj(o);
  }
  // Aegis: a one-way wall ahead of the ship, fixed in space
  wall(s) {
    if (this.objs) for (const o of this.objs.slice()) if (o.k === 'w' && o.own === s) this.dropObj(o);
    S.fwdOf(s, _x1);
    const up = new T.Vector3(0, 1, 0).applyQuaternion(s.q);
    this.addObj({
      k: 'w',
      own: s,
      team: s.team,
      p: s.pos.clone().addScaledVector(_x1, S.WL_D),
      n: _x1.clone(),
      u: up,
      r: new T.Vector3().crossVectors(_x1, up).normalize(),
      hp: S.WL_HP,
      t: S.WL_T,
    });
  }
  wallHit(b) {
    for (const o of this.objs) {
      if (o.k !== 'w' || o.team === b.team || o.hp <= 0) continue;
      const d0 = _x1.subVectors(b.q, o.p).dot(o.n),
        d1 = _x2.subVectors(b.p, o.p).dot(o.n);
      if (d0 * d1 > 0 || d0 === d1) continue;
      const ip = _x3.copy(b.q).lerp(b.p, d0 / (d0 - d1));
      _x1.subVectors(ip, o.p);
      if (Math.abs(_x1.dot(o.r)) > S.WL_W / 2 || Math.abs(_x1.dot(o.u)) > S.WL_H / 2) continue;
      const k = S.packet(b.lo, b.dmul || 1, b.slot);
      o.hp -= (k.l + k.k + k.x) * 0.67;
      this.ev.push(['b', 0, ...v3(ip), b.splash ? b.splash : 2]);
      return true;
    }
    return false;
  }
  // Sapper: a trail of mines behind the ship; enemies only see them up close
  mines(s) {
    S.fwdOf(s, _x1);
    for (let i = 0; i < S.MN_N; i++)
      this.addObj({
        k: 'm',
        own: s,
        team: s.team,
        p: s.pos.clone().addScaledVector(_x1, -(s.r + 8 + i * 12)),
        arm: S.MN_ARM + i * 0.2,
        t: S.MN_T,
        hp: 1,
        rev: [0, 0],
      });
    const mine = this.objs.filter(o => o.k === 'm' && o.own === s);
    while (mine.length > S.MN_MAX) this.dropObj(mine.shift());
  }
  mineBoom(o) {
    for (const e of this.ships.slice()) {
      if (!e.alive || e.team === o.team) continue;
      const d = e.pos.distanceTo(o.p) - e.r;
      if (d < S.MN_SPL) this.damage(e, { x: S.MN_DMG * (1 - 0.5 * S.clamp(d / S.MN_SPL, 0, 1)) }, o.own);
    }
    this.ev.push(['b', 0, ...v3(o.p), S.MN_SPL]);
  }
  // Breaker: switch off enemy hull skills and deployables nearby
  emp(s) {
    const R = S.EMP_R;
    for (const o of this.ships.slice()) {
      if (!o.alive || o.team === s.team || o.pos.distanceTo(s.pos) > R + o.r) continue;
      if (o.decoy) {
        this.ghostPop(o);
        continue;
      }
      o.ckT = 0;
      o.sgT = 0;
      o.bwT = 0;
      o.ocT = 0;
      o.dashT = 0;
      o.rmT = 0;
      o.actT = 0;
      this.ghostClear(o);
      if (o.thTo) {
        const t = o.thTo;
        t.thT = 0;
        t.thBy = null;
        o.thTo = null;
        this.ev.push(['thx', o.id]);
      }
      if (o.rcB) this.dropObj(o.rcB);
      if (this.objs) for (const w of this.objs.slice()) if (w.k === 'w' && w.own === o) this.dropObj(w);
      o.cd[2] = Math.max(0, o.cd[2]) + S.EMP_CD * (o.lo.hull === 'breaker' ? 0.5 : 1);
      o.spool = 0;
      if (o.hack) this.hackEnd(o, null, 'hit');
    }
    for (const u of this.tur || []) if (u.team !== s.team && u.p.distanceTo(s.pos) < R) u.off = S.EMP_OFF;
    if (this.objs)
      for (const o of this.objs.slice()) if (o.team !== s.team && o.p.distanceTo(s.pos) < R) this.dropObj(o);
    this.ev.push(['emp', s.id]);
  }
  // Anchor: first press drops the beacon (useSkill set rcT), second press snaps back to it
  recall(s) {
    if (s.rcT > 0) {
      if (s.rcB) this.dropObj(s.rcB);
      s.rcB = this.addObj({
        k: 'b',
        own: s,
        team: s.team,
        p: s.pos.clone(),
        q: s.q.clone(),
        sh: s.sh,
        hp: S.RC_HP,
        t: S.RC_T,
      });
      return;
    }
    const o = s.rcB;
    s.rcB = null;
    if (!o || !this.objs.includes(o)) return;
    this.objs.splice(this.objs.indexOf(o), 1);
    s.pos.copy(o.p);
    s.q.copy(o.q);
    S.fwdOf(s, _x1);
    s.vel.copy(_x1).multiplyScalar(s.st.spd * 0.5);
    s.av.set(0, 0, 0);
    s.sh = Math.max(s.sh, o.sh);
    if (s.pp) s.pp.copy(s.pos);
    if (s.hist) for (const h of s.hist) h.t = -1;
    histPush(s, Date.now(), [s.pos.x, s.pos.y, s.pos.z], [s.vel.x, s.vel.y, s.vel.z]);
    this.ev.push(['tp', s.id, ...v3(s.pos), r4(s.q.x), r4(s.q.y), r4(s.q.z), r4(s.q.w)]);
  }
  // Oracle: reveal and mark every enemy in range for the scanning team
  scan(s) {
    const gh = [];
    for (const o of this.ships) {
      if (!o.alive || o.team === s.team || o.pos.distanceTo(s.pos) > S.SC_R) continue;
      if (o.decoy) {
        gh.push(o.id);
        continue;
      }
      o.scT = S.SC_T;
      o.scTeam = s.team;
    }
    if (this.objs)
      for (const o of this.objs)
        if (o.k === 'm' && o.team !== s.team && o.p.distanceTo(s.pos) < S.SC_R) o.rev[s.team] = this.t + S.SC_T;
    if (gh.length) this.bcast({ t: 'e', e: [['dc', gh]] }, s.team);
    this.ev.push(['sc', s.id]);
  }
  ramHit(r, t, dir) {
    this.damage(t, { k: S.RM_DMG, hull: true }, r);
    if (t.alive) t.vel.addScaledVector(dir, S.RM_KNOCK);
    r.rmT = 0;
    r.actT = 0;
    this.ev.push(['rm', r.id, t.id]);
  }
  objStep(dt) {
    for (const s of this.ships) {
      const t = s.thTo;
      if (!t) continue;
      if (
        !s.alive ||
        !t.alive ||
        !this.ships.includes(t) ||
        s.actT <= 0 ||
        t.flareT > 0 ||
        !S.targetable(t) ||
        t.pos.distanceTo(s.pos) > S.TH_BREAK
      ) {
        t.thT = 0;
        if (t.thBy === s) t.thBy = null;
        s.thTo = null;
        s.actT = 0;
        this.ev.push(['thx', s.id]);
      }
    }
    for (const g of this.ships.filter(x => x.decoy)) this.ghostStep(g, dt);
    if (!this.objs || !this.objs.length) return;
    for (const o of this.objs.slice()) {
      o.t -= dt;
      let gone = o.t <= 0 || o.hp <= 0 || this.end;
      if (!gone && o.k === 'm') {
        if (o.arm > 0) o.arm -= dt;
        else
          for (const e of this.ships) {
            if (!e.alive || e.team === o.team || e.prot > 0) continue;
            if (e.pos.distanceTo(o.p) < S.MN_TRIG + e.r) {
              if (e.decoy) {
                this.ghostPop(e);
                break;
              }
              this.mineBoom(o);
              gone = true;
              break;
            }
          }
      }
      if (gone) this.dropObj(o);
    }
  }
  // a bolt that reaches an enemy mine (destroyed, no blast) or beacon (damaged)
  hitObj(b) {
    if (!this.objs) return false;
    for (const o of this.objs) {
      if (o.team === b.team || o.k === 'w') continue;
      if (S.segDist(b.q, b.p, o.p) < (o.k === 'm' ? 2.5 : 3.5) + b.prox) {
        if (o.k === 'm') {
          this.dropObj(o);
          this.ev.push(['b', 0, ...v3(o.p), 4]);
        } else {
          const k = S.packet(b.lo, b.dmul || 1, b.slot);
          o.hp -= k.l + k.k + k.x;
        }
        return true;
      }
    }
    return false;
  }
  objSnap(t) {
    const out = [],
      eyes = this.ships.filter(s => s.alive && !s.decoy && s.team === t);
    for (const s of this.ships) if (s.thTo && s.alive) out.push(['t', s.id, s.thTo.id]);
    for (const o of this.objs || []) {
      if (o.k === 'w')
        out.push([
          'w',
          o.id,
          ...v3(o.p),
          r4(o.n.x),
          r4(o.n.y),
          r4(o.n.z),
          r4(o.u.x),
          r4(o.u.y),
          r4(o.u.z),
          o.team,
          r2(Math.max(0, o.hp) / S.WL_HP),
        ]);
      else if (o.k === 'b') out.push(['b', o.id, ...v3(o.p), o.team, r2(Math.max(0, o.hp) / S.RC_HP)]);
      else if (
        o.k === 'm' &&
        (o.team === t ||
          o.rev[t] > this.t ||
          eyes.some(s => s.pos.distanceTo(o.p) < S.MN_VIS * (s.lo.hull === 'sapper' ? 2 : 1)))
      )
        out.push(['m', o.id, ...v3(o.p), o.team, o.arm > 0 ? 0 : 1]);
    }
    return out;
  }
  // ---------- Engineer turrets: guard a spot for TUR_T seconds, shoot the nearest visible enemy, repair allies nearby
  deploy(s) {
    const L = this.tur || (this.tur = []);
    for (let i = L.length - 1; i >= 0; i--)
      if (L[i].own === s) {
        this.ev.push(['tx', L[i].id, 0]);
        L.splice(i, 1);
      }
    if (this.sector && !this.cfg.pve) return;
    S.fwdOf(s, _mo);
    const u = {
      id: (this.tid = (this.tid || 0) + 1),
      own: s,
      team: s.team,
      p: s.pos.clone().addScaledVector(_mo, s.r + 6),
      hp: S.TUR_HP,
      t: S.TUR_T,
      fireT: 0.4,
    };
    L.push(u);
    this.ev.push(['tu', u.id, s.id, ...v3(u.p)]);
  }
  turretStep(dt) {
    const L = this.tur;
    if (!L || !L.length) return;
    for (let i = L.length - 1; i >= 0; i--) {
      const u = L[i];
      u.t -= dt;
      if (u.t <= 0 || u.hp <= 0 || !this.ships.includes(u.own) || this.end) {
        this.ev.push(['tx', u.id, u.hp <= 0 ? 1 : 0]);
        L.splice(i, 1);
        continue;
      }
      let best = null,
        bd = S.TUR_R;
      for (const o of this.ships) {
        if (!o.alive) continue;
        const d = o.pos.distanceTo(u.p);
        if (o.team === u.team) {
          if (d < S.TUR_HR && this.cd <= 0) o.hp = Math.min(o.st.hp, o.hp + o.st.hp * S.TUR_HEAL * dt);
        } else if (S.targetable(o) && o.prot <= 0 && d < bd) {
          bd = d;
          best = o;
        }
      }
      u.fireT -= dt;
      if (u.off > 0) u.off -= dt;
      if (best && u.fireT <= 0 && this.cd <= 0 && !(u.off > 0)) {
        u.fireT = 0.32;
        S.leadPt({ pos: u.p, vel: TZERO }, best, TUR_W.spd, _mv);
        _mv.sub(u.p).normalize();
        _mv.x += (Math.random() * 2 - 1) * 0.012;
        _mv.y += (Math.random() * 2 - 1) * 0.012;
        _mv.z += (Math.random() * 2 - 1) * 0.012;
        _mv.normalize().multiplyScalar(TUR_W.spd);
        this.projs.push({
          p: u.p.clone(),
          q: u.p.clone(),
          v: _mv.clone(),
          life: 1.1,
          lo: TUR_LO,
          slot: 0,
          own: u.own,
          team: u.team,
          splash: 0,
          prox: 0,
          t0: 0,
          age: 0,
          sq: 0,
          hm: null,
          hA: 0,
          dmul: TUR_DMUL,
        });
        this.ev.push(['tf', u.id, v3(u.p), v3(_mv)]);
      }
    }
  }
  // a bolt or splash that reaches an enemy turret
  hitTurret(b) {
    if (!this.tur) return false;
    for (const u of this.tur)
      if (u.team !== b.team && u.hp > 0 && S.segDist(b.q, b.p, u.p) < S.TUR_SIZE + b.prox) {
        const k = S.packet(b.lo, b.dmul || 1, b.slot);
        u.hp -= k.l + k.k + k.x;
        return true;
      }
    return false;
  }
  heal(s, dt) {
    if (s.repT > 0 && s.alive)
      s.hp = Math.min(s.st.hp, s.hp + ((s.st.hp * S.REPAIR) / S.REPAIR_T) * Math.min(dt, s.repT));
  }
  damage(s, pkt, src, slot) {
    if (this.tut && s.human) return;
    if (this.sector && !this.cfg.pve) return;
    // Include stray shots already in flight when a pilot returns to the gate.
    if (this.cfg?.gravityLab && (src?.team === s.team || (src?.rangeHome && this.rangeSafe(s)))) return;
    if (s.decoy) {
      if (
        s.alive &&
        !this.end &&
        this.cd <= 0 &&
        (pkt.l || 0) + (pkt.k || 0) + (pkt.x || 0) > 0 &&
        !(src && src.team === s.team)
      )
        this.ghostPop(s);
      return;
    }
    if (pkt.hull && s.lo.hull === 'breacher') {
      if (s.rmT > 0) return;
      pkt = { k: (pkt.k || 0) * 0.5, hull: true };
    }
    if (src && src.lo && src.lo.hull === 'prism' && src.actT > 0 && !pkt.hull) {
      const tot = (pkt.l || 0) + (pkt.k || 0) + (pkt.x || 0),
        r = s.st.res;
      let bt = 'l';
      for (const t of S.DT) if (r[t] < r[bt]) bt = t;
      pkt = { [bt]: tot };
    }
    if (s.scT > 0 && src && src.team === s.scTeam) {
      const m = S.SC_X;
      pkt = { l: (pkt.l || 0) * m, k: (pkt.k || 0) * m, x: (pkt.x || 0) * m, hull: pkt.hull };
    }
    if (s.hack && s.alive && !(s.prot > 0) && !this.end) this.hackEnd(s, null, 'hit');
    if (s.bwT > 0) {
      const m = 1 - S.BW_RES;
      pkt = { l: (pkt.l || 0) * m, k: (pkt.k || 0) * m, x: (pkt.x || 0) * m, hull: pkt.hull };
    }
    if (
      this.sector &&
      this.cfg &&
      (this.cfg.pve || this.cfg.teamWarfront) &&
      src &&
      src.tok &&
      (!s.tok || this.cfg.teamWarfront) &&
      !pkt.hull
    ) {
      const sp = DB.players[src.tok];
      if (sp) {
        const gMods = computeGearModifiers(sp);
        const isBossTgt = s.npcKind === 'dreadnought' || s.isWorldBoss;
        const gBuffs = isBossTgt ? getPilotGuildBuffs(pidOf(src.tok)) : DEFAULT_GUILD_BUFFS;
        const dm =
          (gMods.weaponDmgMult || 1) *
          (isBossTgt ? gBuffs.bossDamageMult || 1 : 1) *
          BIO.buffMultiplier(sp, 'dmg', !BIO.canUseRations(this));
        if (dm > 1) pkt = { l: (pkt.l || 0) * dm, k: (pkt.k || 0) * dm, x: (pkt.x || 0) * dm, hull: pkt.hull };
      }
    }
    // Zone level-gap combat scaling: under-leveled pilots take heavier damage and deal reduced damage in higher gates.
    if (this.sector && this.cfg && this.cfg.pve && !this.cfg.teamWarfront && !pkt.hull) {
      const band = sectorLevelBand(this.sector);
      if (band) {
        if (s.tok && src && !src.tok) {
          const pLv = pilotLevelOf(s.tok);
          const gap = band.min - pLv;
          if (gap > 0) {
            const inMult = Math.min(3.5, 1 + gap * 0.16);
            pkt = { l: (pkt.l || 0) * inMult, k: (pkt.k || 0) * inMult, x: (pkt.x || 0) * inMult, hull: pkt.hull };
          }
        } else if (src && src.tok && !s.tok) {
          const pLv = pilotLevelOf(src.tok);
          const gap = band.min - pLv;
          if (gap > 0) {
            const outMult = Math.max(0.2, 1 - gap * 0.08);
            pkt = { l: (pkt.l || 0) * outMult, k: (pkt.k || 0) * outMult, x: (pkt.x || 0) * outMult, hull: pkt.hull };
          }
        }
      }
    }
    const amt = (pkt.l || 0) + (pkt.k || 0) + (pkt.x || 0);
    if (!s.alive || s.prot > 0 || !(amt > 0) || this.end || this.cd > 0) return;
    if (src && src.team === s.team) return;
    if (s.fish) this.fishEnd(s, 'hit');
    const before = s.hp + s.sh;
    s.lastHit = this.t;
    if (pkt.hull) s.hp -= amt;
    else S.absorb(s, pkt);
    const dealt = before - Math.max(0, s.hp) - s.sh; // impacts skip shields: straight to hull
    if (src) {
      s.dmgBy.set(src, this.t);
      src.dmgDone += dealt;
      s.lastSlot = slot || 0;
      if (src.human) this.ev.push(['dm', src.id, s.id, Math.round(dealt), slot || 0]);
      if (
        this.sector &&
        META_SECTOR_IDS.includes(this.sector) &&
        src.tok &&
        !s.tok &&
        (s.isWorldBoss || s.npcKind === 'dreadnought') &&
        dealt > 0
      ) {
        const mState = metaDirector.getState(this.sector);
        if (mState && mState.stage === 3) {
          const bRes = metaDirector.damageBoss(this.sector, pidOf(src.tok), src.name || 'Pilot', Math.round(dealt));
          if (s.isWorldBoss && bRes && bRes.ok) {
            s.hp = bRes.defeated ? 0 : bRes.bossHp;
            mmoBroadcastMeta(this.sector);
          }
        }
      }
      if (this.sector === 'strike' && s.isStrikeBoss && s.strikeInstanceId && src.tok && !s.tok && dealt > 0) {
        const bRes = instanceManager.damageBoss(s.strikeInstanceId, pidOf(src.tok), Math.round(dealt));
        if (bRes && bRes.ok) {
          s.hp = bRes.encounterCleared ? 0 : bRes.bossHp;
          if (bRes.phaseTransitions && bRes.phaseTransitions.length > 0 && !bRes.encounterCleared) {
            this.onStrikeBossPhase(s, bRes.phase);
          }
          mmoBroadcastInstance(s.strikeInstanceId, {
            ...(bRes.clearResult ? { clearResult: bRes.clearResult } : {}),
            encounterCleared: !!bRes.encounterCleared,
            instanceCompleted: !!bRes.instanceCompleted,
          });
          if (bRes.encounterCleared) {
            this.despawnStrikeBoss(true);
            const clearBanner = bRes.instanceCompleted
              ? `★ ${bRes.instance.catalogName} CLEARED! Rewards distributed — fly through the Hub Return Gate [0, 60, -1650] to extract.`
              : `★ Wing Cleared! Next encounter ready: ${bRes.instance.encounter.name}. Deploy to engage the next wing or fly through the Hub Return Gate [0, 60, -1650].`;
            this.bcast({ t: 'note', msg: clearBanner });
            return;
          }
        }
      }
    }
    if ((s.pirate || s.hunter) && s.hp > 0 && src && src.tok) {
      if (s.hp < s.st.hp * 0.3 && !s.barkLow) {
        s.barkLow = true;
        this.bark(s, S.BARKS[s.hunter ? 'hunters' : 'pirates'].low ? 'low' : 'hurt');
      } else if (Math.random() < 0.15) this.bark(s, 'hurt');
    }
    if (s.hp <= 0) this.kill(s, src);
  }
  splash(p, rad, lo, slot, k, src, team, at) {
    if (this.tur)
      for (const u of this.tur)
        if (u.team !== team) {
          const d = u.p.distanceTo(p) - S.TUR_SIZE;
          if (d < rad) {
            const q = S.packet(lo, k * (1 - S.clamp(d / rad, 0, 1) * 0.6), slot);
            u.hp -= q.l + q.k + q.x;
          }
        }
    for (const s of this.ships) {
      if (!s.alive || s.team === team) continue;
      const tp = at ? posAt(s, at, _tp) : s.pos;
      if (!tp) continue;
      const d = tp.distanceTo(p) - s.r;
      if (d < rad) this.damage(s, S.packet(lo, k * (1 - S.clamp(d / rad, 0, 1) * 0.6), slot), src, slot);
    }
  }
  kill(s, src, cause) {
    if (!s.alive) return;
    if (s.fish) this.fishEnd(s, null);
    s.fHeld = false;
    this.ownerGone(s);
    let k = src;
    if (!k && !cause) {
      let lt = -1;
      for (const [x, t] of s.dmgBy)
        if (t > lt && this.t - t < 8) {
          lt = t;
          k = x;
        }
    }
    s.peachOffer = null;
    s.peachTrail = null;
    s.peachDiscovery = null;
    if (this.sector) {
      s.alive = false;
      s.hp = 0;
      s.deaths++;
      s.respawn = s.human ? S.RESPAWN : 15 + Math.random() * 10;
      if (k && k.team !== s.team && this.ships.includes(k)) k.kills++;
      else k = null;
      s.dmgBy.clear();
      for (const e of this.ships) if (e.tgt === s) e.tgt = null;
      const event = ['k', k ? k.id : 0, s.id, ...v3(s.pos), ...v3(s.vel), s.lastSlot || 0];
      if (cause) event.push(cause);
      this.ev.push(event);
      // Keep kill feedback local to this encounter, with no wreck, drops,
      // bounty, contract progress, pilot XP or skill XP for practice targets.
      if (s.rangeHome) {
        s.respawn = 12;
        return;
      }
      if (s.tok && k && (k.pirate || k.hunter)) {
        k.barkAt = -99;
        this.bark(k, 'kill', s);
      }
      if (s.tok) {
        if (s.hack) this.hackEnd(s, null, 'dead');
        if (this.ffa) this.dropCargo(s, k && !k.tok ? k : null);
        else s.dropped = false;
        if (this.teamWarfront) {
          s.homeDead = false;
          s.resumeAt =
            s.team === 1
              ? [-750 + (Math.random() - 0.5) * 60, 40, -500 + (Math.random() - 0.5) * 60]
              : [750 + (Math.random() - 0.5) * 60, 40, 500 + (Math.random() - 0.5) * 60];
        } else if (this.sector === 'strike') {
          s.homeDead = false;
          s.resumeAt = [(Math.random() - 0.5) * 140, 40, -720 + (Math.random() - 0.5) * 80];
        } else {
          s.homeDead = true; // v29 (Yanni): only Black Rim risks what you carry; a Drift death costs nothing
        }
        {
          const p = DB.players[s.tok];
          if (p && p.loc) {
            delete p.loc;
            save();
          }
        }
      } // s.tok: a pilot, or a logged-off pilot's ship
      else {
        const it =
          s.npcKind === 'dreadnought'
            ? { hcore: 2, prism: 2, core: 8, qubite: 40, lattice: 6, circuitry: 20 }
            : s.hunter
              ? this.hunterRoll()
              : this.salvageRoll(s);
        const hostile = s.hunter || s.pirate || s.npcKind === 'dreadnought' || s.isWorldBoss;
        if (hostile) {
          if (Math.random() < (s.hunter ? 0.18 : 0.07)) it.salvageCase = 1;
          if (Math.random() < 0.04) it.wreckLead = 1;
          if (s.hunter && Math.random() < 0.05) it[Math.random() < 0.5 ? 'squadStencil' : 'hunterGlow'] = 1;
          // Higher-level zone crafting drops (Flux Coil, Solar Capacitor, Void Singularity Core)
          if (this.sector === 'abyss' || this.sector === 'drift') {
            if (Math.random() < (s.elite || s.isWorldBoss ? 0.9 : 0.55))
              it.fluxCore = (it.fluxCore || 0) + (s.isWorldBoss ? 3 : 1);
          } else if (this.sector === 'foundry' || this.sector === 'reach') {
            if (Math.random() < (s.elite || s.isWorldBoss ? 0.9 : 0.55))
              it.plasmaCell = (it.plasmaCell || 0) + (s.isWorldBoss ? 3 : 1);
          } else if (this.sector === 'rim') {
            if (Math.random() < (s.npcKind === 'dreadnought' || s.isWorldBoss ? 1.0 : 0.6))
              it.voidHeart = (it.voidHeart || 0) + (s.npcKind === 'dreadnought' || s.isWorldBoss ? 3 : 1);
          }
        }
        const fieldItems = { ...it };
        for (const key in s.carry || {}) it[key] = (it[key] || 0) + s.carry[key];
        s.carry = {};
        s.bTier = 0;
        s.leaving = false;
        // Elites, hunters, dreadnoughts, and world bosses ALWAYS drop a hackable salvage canister;
        // regular PvE NPCs have a 25% chance to drop a canister (and still award direct salvage loot otherwise).
        const guaranteedCanister = !!(s.elite || s.hunter || s.isWorldBoss || s.npcKind === 'dreadnought');
        const spawnCanister = guaranteedCanister || Math.random() < 0.25;
        let w = null;
        if (spawnCanister) {
          w = this.wreck(s.pos, it, null, null, hostile);
          if (w) w.fieldItems = fieldItems;
        } else if (k && k.tok && DB.players[k.tok]) {
          // Direct salvage pickup so every NPC kill always drops loot even without a hackable canister.
          const kp = DB.players[k.tok];
          let room = Math.max(0, S.cargoCap(k.lo.hull, kp.skills.hauling, kp.fit, k.mount) - cargoUsed(kp));
          const got = {},
            salvage = { items: it, fieldItems };
          let bonusCr = 0;
          for (const [key, qty] of Object.entries(it)) {
            if (!qty || qty <= 0) continue;
            const take = Math.min(room, qty);
            if (take > 0) {
              kp.cargo[key] = (kp.cargo[key] || 0) + take;
              room -= take;
              got[key] = take;
              // Like a wreck pickup, only the fresh share of retained cargo counts toward delivery milestones.
              MILESTONES.collect(kp, this.sector, 'salvage', key, MILESTONES.takeWreckField(salvage, key, take));
            }
            const overflow = qty - take;
            if (overflow > 0) bonusCr += Math.max(2, Math.round((S.VALUE[key] || 4) * 0.35 * overflow));
          }
          if (bonusCr > 0) kp.credits = (kp.credits || 0) + bonusCr;
          const kept = Object.keys(got).length > 0;
          if (kept || bonusCr > 0)
            ledger(k.tok, 'pickup', { from: 'npc', cargo: got, ...(bonusCr > 0 ? { cr: bonusCr } : {}) });
          if (k.human) {
            this.cargo(k);
            if (bonusCr > 0) send(k.human, { t: 'prof', prof: pubProf(kp) });
            if (kept || bonusCr > 0) {
              const parts = Object.entries(got).map(([key, qty]) => `${qty} ${itemName(key)}`);
              if (bonusCr > 0) parts.push(`+${bonusCr} cr`);
              this.note(k, `Salvage recovered: ${parts.join(', ')}.`);
            }
          }
        }
        if (s.isWorldBoss) {
          const idx = this.ships.indexOf(s);
          if (idx >= 0) this.ships.splice(idx, 1);
          this.ev.push(['rem', s.id]);
        } else if (s.npcKind === 'dreadnought') {
          s.returnAt = this.t + 900;
          if (w) w.until = this.t + 900;
          this.bcast({
            t: 'note',
            msg: 'The Black Crown has fallen. Its command cores and Prismatic Qubite are in the wreck. Reinforcements arrive in 15 minutes.',
          });
          log('Black Crown destroyed');
        }
      }
      // Piloting XP for pirate and hunter kills (never for killing pilots, so alts can't be farmed)
      if (k && k.tok && !s.tok) {
        const p = DB.players[k.tok];
        if (p) {
          const killXpMult = questEngine.activeModifiers(pidOf(k.tok)).xpMult || 1;
          const xp = Math.round((s.npcKind === 'dreadnought' ? 600 : s.hunter ? 120 : s.elite ? 80 : 30) * killXpMult),
            before = S.levelOf(p.skills.piloting);
          p.skills.piloting += xp;
          const after = S.levelOf(p.skills.piloting);
          if (after > before) this.ev.push(['lvl', k.id, 'piloting', after]);
          if (k.human) this.cargo(k);
          mmoRecordActivity(k.tok, this.sector, 'kill', 1, {
            isBoss: s.npcKind === 'dreadnought' || !!s.isWorldBoss,
            damage: s.st ? s.st.hp + s.st.sh : 2500,
            target: s.hunter ? 'hunter' : 'pirate',
          });
          if (k.human) {
            const isBoss = s.npcKind === 'dreadnought' || !!s.isWorldBoss;
            const isElite = !!(s.elite || s.hunter);
            const pilotXpAmt = isBoss ? 120 : s.hunter ? 85 : s.elite ? 60 : 35;
            awardPilotXp(k.human, pilotXpAmt, isBoss ? 'boss' : 'npc');
            // Weapons and gear drop as 3D translucent items floating in space beside the wreck/canister (never inside a container).
            if (isBoss) {
              const bossWeapon = rollLootForConn(k.human, this.sector, 'boss', 0.25, { forceSlot: 'weapon' });
              if (bossWeapon) this.spawnLootDrop(s.pos, bossWeapon, k.tok, true);
            } else if (isElite && Math.random() < 0.72) {
              const eliteDrop = rollLootForConn(k.human, this.sector, 'npc', 0.2);
              if (eliteDrop) this.spawnLootDrop(s.pos, eliteDrop, k.tok, true);
            } else if (Math.random() < 0.48) {
              const npcDrop = rollLootForConn(k.human, this.sector, 'npc', 0);
              if (npcDrop) this.spawnLootDrop(s.pos, npcDrop, k.tok, true);
            }
          }
          save(k.tok); // a credited ghost can leave the sector before the delayed write
        }
      }
      // Player bounty settlement on PvP kills
      if (k && k.tok && s.tok && k.tok !== s.tok) {
        const killerPid = pidOf(k.tok);
        const victimPid = pidOf(s.tok);
        const killerName = DB.players[k.tok]?.callsign || k.name || killerPid;
        const victimName = DB.players[s.tok]?.callsign || s.name || victimPid;
        if (this.sector === 'crucible' || this.teamWarfront) {
          const killerFaction = k.wvwFaction || (k.team === 1 ? 'solaris' : k.team === 2 ? 'obsidian' : null);
          const victimFaction = s.wvwFaction || (s.team === 1 ? 'solaris' : s.team === 2 ? 'obsidian' : null);
          if (killerFaction && victimFaction && killerFaction !== victimFaction) {
            const wvwKill = wvwEngine.recordPvpKill(killerPid, killerFaction, victimPid, victimFaction);
            if (wvwKill && wvwKill.ok) {
              const pts = Math.max(10, (wvwKill.warfrontPointsAwarded || 0) + (wvwKill.warfrontXpAwarded || 0));
              try {
                seasonalLeaderboards.recordScore(
                  'wvw_score',
                  killerPid,
                  killerName,
                  mmoGuildTagOfPilot(killerPid),
                  pts,
                  'add',
                );
              } catch (e) {}
              if (k.human) {
                send(k.human, {
                  t: 'wvw',
                  ok: true,
                  op: 'kill',
                  result: wvwKill,
                  state: wvwEngine.snapshot(killerPid),
                  notice: `Warfront Kill on ${victimName}: +${wvwKill.warfrontXpAwarded || 35} Warfront XP!`,
                });
              }
            }
          }
        }
        const bRes = contractBoard.claimBountiesForKill(killerPid, killerName, victimPid);
        if (bRes && bRes.claimed && bRes.claimed.length > 0) {
          const kSnap = contractBoard.snapshotBoard(killerPid);
          for (const kc of mmoConnsByPid(killerPid)) {
            send(kc, { t: 'contracts', ...kSnap });
            send(kc, {
              t: 'note',
              msg: `Bounty claimed on ${victimName}: +${bRes.totalCredits} cr (${bRes.claimed.length} bounty${bRes.claimed.length === 1 ? '' : 's'}).`,
            });
          }
          const vSnap = contractBoard.snapshotBoard(victimPid);
          for (const vc of mmoConnsByPid(victimPid)) {
            send(vc, { t: 'contracts', ...vSnap });
            send(vc, { t: 'note', msg: `${killerName} claimed a ${bRes.totalCredits} cr bounty on you!` });
          }
        }
      }
      return;
    }
    s.alive = false;
    s.hp = 0;
    s.deaths++;
    s.respawn = s.passive ? 3 : S.RESPAWN;
    if (k && k.team !== s.team && this.ships.includes(k)) {
      k.kills++;
      this.score[k.team] += this.def.kill;
      for (const [x, t] of s.dmgBy) {
        if (x === k || x.team !== k.team || this.t - t >= 10) continue;
        x.assists++;
        if (MILESTONES.ranked(this, x, 'assists')) refreshCosmetics(x.human.prof, x.tok);
      }
    } else {
      k = null;
      this.score[1 - s.team] += this.def.kill;
    }
    s.dmgBy.clear();
    for (const e of this.ships) if (e.tgt === s) e.tgt = null;
    const event = ['k', k ? k.id : 0, s.id, ...v3(s.pos), ...v3(s.vel), s.lastSlot || 0];
    if (cause) event.push(cause);
    this.ev.push(event);
  }
  // ships collide: pushed apart by mass (the heavier hull moves less) with a damped bounce. Ramming an enemy hurts both hulls,
  // straight to hull like any impact, and the lighter ship takes more. Teammates and pilots in safe space only bounce.
  shipBump() {
    const L = this.ships,
      safe = this.sector && !this.cfg.pve;
    for (let i = 0; i < L.length; i++) {
      const a = L[i];
      if (!a.alive || a.decoy) continue;
      for (let j = i + 1; j < L.length; j++) {
        const b = L[j];
        if (!b.alive || b.decoy) continue;
        const m = a.r + b.r;
        _bn.subVectors(a.pos, b.pos);
        const dd = _bn.lengthSq();
        if (dd >= m * m) continue;
        let pen;
        const capContact = (a.capital ? 1 : 0) ^ (b.capital ? 1 : 0);
        if (capContact) {
          const cap = a.capital ? a : b,
            other = a.capital ? b : a;
          pen = capitalSphereContact(cap, other.pos, other.r, _bn);
          if (pen <= 0) continue;
          if (cap === a) _bn.negate();
        } else {
          let d = Math.sqrt(dd);
          if (d < 1e-3) {
            _bn.set(0, 1, 0);
            d = 0;
          } else _bn.divideScalar(d);
          pen = m - d;
        }
        const ma = S.massOf(a),
          mb = S.massOf(b),
          ia = 1 / ma,
          ib = 1 / mb,
          w = ia + ib;
        a.pos.addScaledVector(_bn, (pen * ia) / w);
        b.pos.addScaledVector(_bn, (-pen * ib) / w);
        const vr = _bv.subVectors(a.vel, b.vel).dot(_bn);
        if (vr >= 0) continue;
        const J = (-1.5 * vr) / w;
        a.vel.addScaledVector(_bn, J * ia);
        b.vel.addScaledVector(_bn, -J * ib);
        const cl = -vr;
        if (cl < 8) continue;
        if (capContact) {
          const other = a.capital ? b : a;
          _bv.copy(other.pos).addScaledVector(_bn, a.capital ? other.r : -other.r);
        } else {
          _bv.addVectors(a.pos, b.pos).multiplyScalar(0.5);
        }
        this.ev.push(['bm', ...v3(_bv), Math.round(cl), a.id, b.id]);
        if (safe || a.team === b.team) continue;
        if (a.rmT > 0 || b.rmT > 0) {
          const r = a.rmT > 0 ? a : b;
          this.ramHit(r, r === a ? b : a, _x4.copy(_bn).multiplyScalar(r === a ? -1 : 1));
          continue;
        }
        if (cl < S.RAM_MIN) continue;
        // Light Interceptor contacts lose less energy to hull damage. Keep mass weighting,
        // bounce and other hull pairs unchanged; active Breacher Ram is handled above.
        const k = S.RAM_K * (a.lo.hull === 'interceptor' || b.lo.hull === 'interceptor' ? 0.5 : 1),
          ka = (cl * k * mb) / (ma + mb),
          kb = (cl * k * ma) / (ma + mb);
        this.damage(a, { k: ka, hull: true }, b);
        if (b.alive) this.damage(b, { k: kb, hull: true }, a);
      }
    }
  }
  beaconStep(dt) {
    this.beacons.forEach((b, i) => {
      const n = [0, 0];
      for (const s of this.ships) if (s.alive && !s.decoy && s.pos.distanceTo(b.p) < S.BEACON_R) n[s.team]++;
      b.st = n[0] && n[1] ? 2 : (n[0] || n[1]) && !(b.own === (n[0] ? 0 : 1) && Math.abs(b.prog) >= 1) ? 1 : 0;
      if (n[0] > 0 !== n[1] > 0) {
        const t = n[0] ? 0 : 1,
          dir = t ? -1 : 1,
          rate = 0.2 * (1 + 0.4 * (Math.min(n[t], 3) - 1));
        const before = b.prog;
        b.prog = S.clamp(b.prog + dir * rate * dt, -1, 1);
        if (b.own === 1 - t && Math.sign(b.prog) !== Math.sign(before) && before !== 0) {
          b.own = -1;
          this.ev.push(['neu', i]);
        }
        if (Math.abs(b.prog) >= 1 && b.own !== t) {
          b.own = t;
          this.ev.push(['cap', i, t]);
          for (const s of this.ships) {
            if (!s.alive || s.team !== t || s.pos.distanceTo(b.p) >= S.BEACON_R) continue;
            s.caps++;
            if (MILESTONES.ranked(this, s, 'captures')) refreshCosmetics(s.human.prof, s.tok);
          }
        }
      }
      if (b.own >= 0) this.acc[b.own] += dt;
    });
    for (const t of [0, 1])
      while (this.acc[t] >= 1) {
        this.acc[t] -= 1;
        this.score[t]++;
      }
  }
  step(dt) {
    if (this.gardenGate) this.syncGardenGate(ORBIT.clock());
    if (this.sector && !this.ships.some(x => x.human || x.ghost > 0)) {
      this.t += dt;
      this.sectorIdle(dt);
      return;
    }
    this.t += dt;
    this.M.t = this.t;
    for (const s of this.ships) if (s.alive) (s.pp || (s.pp = new T.Vector3())).copy(s.pos);
    // Keep a separate start position: recall resets pp, but hauling must reject the whole teleport tick.
    if (this.sector && !this.cfg.gravityLab && !this.gardenOwner)
      for (const s of this.ships) {
        if (s.human && s.alive) (s.haulPos || (s.haulPos = new T.Vector3())).copy(s.pos);
        else s.haulPos = null;
      }
    if (this.cd > 0) {
      this.cd -= dt;
      if (!this.picked && !this.inLoadout()) {
        this.picked = true;
        this.botShields();
      }
    } else if (!this.end) this.time -= dt;
    if (this.cfg?.station) {
      this.hubSeconds = S.hubClockSeconds();
      S.syncHubDiscs(this.rocks, this.hubSeconds);
    }
    const out = []; // pilots whose ship was lost in a sector (back to the Hub's station), and Black Rim ships that were logged off and timed out or died
    for (const s of this.ships) {
      if (s.isWorldBoss) {
        this.worldBossStep(s, dt);
        continue;
      }
      if (s.npcKind) {
        this.worldStep(s, dt);
        continue;
      }
      if (!s.alive) {
        s.respawn -= dt;
        if (s.respawn <= 0 && !this.end) {
          if (
            s.rangeHome &&
            this.ships.some(p => p.human && p.alive && p.pos.distanceToSquared(s.rangeHome) < 90 ** 2)
          ) {
            s.respawn = 1;
            continue;
          }
          if (s.homeDead) out.push(s);
          else this.spawn(s);
        }
        continue;
      }
      if (s.tok && s.rationUntil && Date.now() >= s.rationUntil) {
        BIO.expireRation(DB.players[s.tok], Date.now(), () => save(s.tok));
        this.refreshRation(s);
        if (s.human) sendBio(s.human, false);
      }
      if (!s.human && s.ghost > 0) {
        s.ghost -= dt;
        S.fly(s, dt, ZERO, this);
        S.collide(s, this.rocks, a => this.damage(s, { k: a, hull: true }, null), this.bound || S.ARENA, this.mined);
        S.gunCool(s, dt);
        if (s.ghost <= 0) out.push(s);
      } else if (s.decoy) continue;
      if (!s.human) {
        const c =
          this.cd > 0 || (this.tut && s.passive)
            ? ZERO
            : s.rangeHome
              ? this.rangeThink(s, dt)
              : S.botThink(s, dt, this.M);
        if (c.sk) for (let i = 0; i < 3; i++) if (c.sk & (1 << i)) this.skill(s, i);
        S.fly(s, dt, c, this);
        s.lastC = c;
        if (!s.passive) {
          if (c.fire) this.fire(s, c.aim, 0);
          if (c.fire2) this.fire(s, c.aim2, 1);
        }
        S.collide(s, this.rocks, a => this.damage(s, { k: a, hull: true }, null), this.bound || S.ARENA, this.mined);
        S.gunCool(s, dt);
        this.heal(s, dt);
        S.skillTick(s, dt);
      } else {
        if (this.cd > 0) s.prot = Math.max(s.prot, this.cd);
        // a client's inputs are spent against a real-time budget: sending them faster (a speed hack) only fills the queue
        s.inBud = Math.min(0.25, (s.inBud || 0) + dt);
        // a clock running fast keeps the queue long: past 1 s of that, drop the oldest input (the client gets corrected)
        if (s.inQ && s.inQ.length > 10) {
          s.qHi = (s.qHi || 0) + dt;
          if (s.qHi > 1) {
            s.inQ.shift();
            s.qHi = 0;
          }
        } else s.qHi = 0;
        while (s.alive && s.inBud >= STEP && s.inQ && s.inQ.length) {
          const c = s.inQ.shift();
          s.inBud -= STEP;
          if (c[0] !== s.ack + 1) s.overloadSince = null;
          s.ack = c[0];
          if (this.cd > 0 || (this.gardenOwner && (!ownsGarden(s.human, this) || s.park))) continue;
          // No tools, abilities, overload or fish in a private berth. Flight and braking still work.
          if (this.gardenOwner) {
            c[8] &= 64 | 128 | 256 | S.THROTTLE_STOP_FLAG;
            if (c[8] & 64) c[7] = false;
          }
          // Time the held controls on the server, independent of the pilot's frame rate and available boost.
          if (c[7] && c[8] & 64) {
            const now = performance.now();
            if (s.overloadSince == null || now - s.overloadLastInput > 1000) s.overloadSince = now;
            const elapsed = now - s.overloadSince;
            if (elapsed > OVERLOAD_MS) {
              this.kill(s, null, 'overload');
              break;
            }
            if (elapsed >= OVERLOAD_MS - 5000 && s.overloadLastInput - s.overloadSince < OVERLOAD_MS - 5000)
              this.note(s, 'Engine overload in 5 seconds. Release boost or air brake.');
            s.overloadLastInput = now;
          } else s.overloadSince = null;
          if (c[8] & 28) for (let i = 0; i < 3; i++) if (c[8] & (4 << i)) this.skill(s, i);
          if (
            !this.sector &&
            !this.tut &&
            !this.trial &&
            (Math.abs(c[6]) > 0.1 || c.slice(1, 6).some(x => Math.abs(x) > 0.1) || c[8] & 3)
          )
            s.activeTime = (s.activeTime || 0) + STEP;
          s.thr = c[6];
          // Measure only this input's free flight. Warps, collision corrections and docking move the ship separately.
          const flying = this.sector && !this.cfg.gravityLab && !s.park;
          if (flying) _flightStart.copy(s.pos);
          const odActive = !!(s.overdriveUntil && this.t < s.overdriveUntil);
          const prevBoostE = s.boostE;
          const baseSpd = s.st.spd;
          if (odActive) s.st.spd = baseSpd * 1.25;
          S.fly(
            s,
            STEP,
            (s.lastC = {
              yaw: c[1],
              pitch: c[2],
              roll: c[3],
              strafe: c[4],
              lift: c[5],
              boost: c[7],
              brake: !!(c[8] & 64),
              engineOff: !!(c[8] & 128),
              gearDown: !!(c[8] & 256),
              throttleStop: !!(c[8] & S.THROTTLE_STOP_FLAG),
            }),
            this,
          );
          if (!s.park && s.human?.dockQuote) s.human.dockQuote = null;
          if (odActive) s.st.spd = baseSpd;
          if (s.rationRecovery > 1 && s.boostE > prevBoostE)
            s.boostE = Math.min(1, prevBoostE + (s.boostE - prevBoostE) * s.rationRecovery);
          if (s.boostEffMult > 1 && s.boostE < prevBoostE) {
            s.boostE = Math.min(1, s.boostE + (prevBoostE - s.boostE) * (1 - 1 / s.boostEffMult));
          }
          if (flying) _flightEnd.copy(s.pos);
          S.collide(s, this.rocks, a => this.damage(s, { k: a, hull: true }, null), this.bound || S.ARENA, this.mined);
          if (flying && s.alive && !s.park && _flightEnd.equals(s.pos)) {
            const p = s.human.prof;
            if (MILESTONES.flight(p, _flightStart.distanceTo(s.pos))) refreshCosmetics(p, s.tok);
          }
          S.gunCool(
            s,
            STEP * (s.rofMult || 1) * (s.heatVentMult || 1) * (s.coolUntil && this.t < s.coolUntil ? 2.6 : 1),
          );
          if (odActive) {
            s.boostE = Math.min(1, (s.boostE || 0) + STEP * 0.45);
          }
          this.heal(s, STEP);
          S.skillTick(s, STEP);
          if (this.sector) {
            // Haven signature zone mechanic: Solaris Slipstream near Solaris Relay Spire (0, 120, -420)
            if (this.sector === 'haven' && s.alive && !s.park) {
              const dx = s.pos.x;
              const dy = s.pos.y - 120;
              const dz = s.pos.z + 420;
              if (dx * dx + dy * dy + dz * dz <= 220 * 220) {
                s.boostE = Math.min(1, (s.boostE || 0) + STEP * 0.65);
                if (s.thr > 0.05) {
                  s.vel.addScaledVector(S.fwdOf(s, _x1), STEP * 22);
                }
              }
            }
            if (s.mineT > 0) s.mineT -= STEP;
            if (this.gardenOwner) continue;
            const rig = s.fb && s.fb.fish;
            const scoop = s.fb && s.fb.scoop;
            if (rig) this.fishIn(s, c, rig, !!(c[8] & 32 && c[8] & 3));
            else if (s.fish) this.fishEnd(s, null);
            if (c[8] & 32) {
              if (!rig && !scoop && c[8] & 3 && !(s.mineT > 0) && !s.hack) this.mine(s, S.cmdAim(s, c, 10, _aim));
            } else if ((this.cfg.pve || this.cfg.gravity) && c[8] & 3 && s.alive) {
              if (s.fish) this.fishEnd(s, 'gun');
              const off = S.clamp(Date.now() - c[9], 0, MAXREW);
              for (const sl of [0, 1])
                if (c[8] & (1 << sl))
                  this.fire(s, S.cmdAim(s, c, 10 + sl * 3, _aim), sl, S.shotRand(c[0], sl), off, c[0] * 2 + sl);
            }
          } else if (c[8] & 3 && s.alive) {
            const off = S.clamp(Date.now() - c[9], 0, MAXREW);
            for (const sl of [0, 1])
              if (c[8] & (1 << sl))
                this.fire(s, S.cmdAim(s, c, 10 + sl * 3, _aim), sl, S.shotRand(c[0], sl), off, c[0] * 2 + sl);
          }
        }
      }
      s.prot -= dt;
      if (this.t - s.lastHit > (s.def.rdelay || 4)) {
        let shMult = s.tok ? questEngine.activeModifiers(pidOf(s.tok)).shieldRegen || 1 : 1;
        if (
          this.sector &&
          this.cfg &&
          (this.cfg.pve || this.cfg.teamWarfront || this.sector === 'crucible' || this.sector === 'rim')
        ) {
          shMult *= (s.gearShieldRegenMult || 1) * (s.bioHealMult || 1);
        }
        s.sh = Math.min(s.st.sh, s.sh + s.st.sh * s.st.regen * shMult * dt);
      }
      if (s.lo.hull === 'frigate')
        for (const o of this.ships)
          if (o.alive && o.team === s.team && o.pos.distanceToSquared(s.pos) < 14400)
            o.hp = Math.min(o.st.hp, o.hp + o.st.hp * (o === s ? 0.01 : 0.025) * dt);
    }
    if (!this.tut) this.shipBump();
    if (this.sector)
      for (const s of this.ships)
        if (s.human && s.alive && s.haulPos) {
          const p = DB.players[s.tok],
            d = s.pos.distanceTo(s.haulPos);
          if (p && d <= 200) p.haulAcc += (d / 1000) * cargoUsed(p);
        }
    for (const s of out) {
      if (!this.ships.includes(s)) continue;
      if (s.human) {
        const c = s.human,
          where = this.cfg.name,
          wr = !this.ffa && s.dropped;
        this.leave(c, 'dead');
        sector('hub').enter(c, 'dead');
        send(c, {
          t: 'note',
          loss: this.ffa ? c.prof.lastRimLoss : undefined,
          msg: this.ffa
            ? 'Your ship was lost in Black Rim. You returned to the Hub with your fitted modules.'
            : `Your ship was destroyed in ${where}. You're back at the Hub${wr ? `. Half your cargo is in your wreck in ${where} for ${Math.round(this.cfg.wreckT / 60)} minutes, and the rest is still in your hold` : ''}.`,
        });
      } else {
        const p = DB.players[s.tok];
        if (p) {
          if (s.alive) p.loc = { s: this.sector, p: v3(s.pos) };
          else delete p.loc;
          save();
        }
        this.ships.splice(this.ships.indexOf(s), 1);
        for (const o of this.ships) if (o.tgt === s) o.tgt = null;
        this.ev.push(['rem', s.id]);
        log(`${this.sector}: ${s.name}'s ship ${s.alive ? 'left space' : 'was destroyed while logged off'}`);
      }
    }
    if (this.sector) this.sectorStep(dt);
    this.turretStep(dt);
    this.objStep(dt);
    {
      let hasOracle = false;
      for (let i = 0; i < this.ships.length; i++) {
        const o = this.ships[i];
        if (o.alive && !o.decoy && o.lo.hull === 'oracle') {
          hasOracle = true;
          break;
        }
      }
      if (!hasOracle) {
        for (let i = 0; i < this.ships.length; i++) this.ships[i].lockX = 1;
      } else {
        for (let i = 0; i < this.ships.length; i++) {
          const s = this.ships[i];
          let boosted = false;
          for (let j = 0; j < this.ships.length; j++) {
            const o = this.ships[j];
            if (
              o !== s &&
              o.alive &&
              !o.decoy &&
              o.lo.hull === 'oracle' &&
              o.team === s.team &&
              o.pos.distanceToSquared(s.pos) < 90000
            ) {
              boosted = true;
              break;
            }
          }
          s.lockX = boosted ? 1.15 : 1;
        }
      }
    }
    // locks (server truth: humans' targets come from their inputs) and threat awareness for bots and HUDs
    for (const s of this.ships) {
      s.lockedN = 0;
      s.missileIn = false;
      if (s.alive && !s.passive) S.lockStep(s, dt);
      else {
        s.lk = s.lkTo = null;
        s.lkT = 0;
      }
    }
    for (const s of this.ships) if (s.lk) s.lk.lockedN++;
    for (const b of this.projs) if (S.targetable(b.hm) && b.hm.pos.distanceTo(b.p) < 350) b.hm.missileIn = true;
    for (let i = this.projs.length - 1; i >= 0; i--) {
      const b = this.projs[i];
      if (b.hm) {
        b.hA += dt;
        if (!S.targetable(b.hm) || b.hm.flareT > 0) b.hm = null;
        else if (b.hA > S.HOME_DELAY) {
          const tp = b.t0 ? posAt(b.hm, b.t0 + b.age * 1000, _tH) : b.hm.pos;
          if (!tp || !S.homeStep(b, tp, dt)) b.hm = null;
        }
      }
      b.q.copy(b.p);
      S.gravityKick(b.p, b.v, dt, this);
      b.p.addScaledVector(b.v, dt);
      b.life -= dt;
      let hit = false;
      const own = this.ships.includes(b.own) ? b.own : null,
        ta = b.t0 + b.age * 1000;
      b.age += dt;
      const at = b.t0 ? ta + dt * 1000 : 0;
      if (this.objs && this.objs.length && this.wallHit(b)) {
        this.projs.splice(i, 1);
        continue;
      }
      for (const s of this.ships) {
        if (!s.alive || s.team === b.team) continue;
        let A, B;
        if (b.t0) {
          A = posAt(s, ta, _tA);
          B = posAt(s, at, _tB);
          if (!A || !B) continue;
        } else {
          A = s.pp || s.pos;
          B = s.pos;
        }
        if (S.segDist(_u.subVectors(b.q, A), _w.subVectors(b.p, B), _O) < s.r + b.prox) {
          if (s.capital && !capitalSegHit(s, B, b.q, b.p, b.prox)) continue;
          if (HITLOG && b.sq && own && s.prot <= 0) this.ev.push(['bh', own.id, b.sq]);
          this.damage(s, S.packet(b.lo, b.dmul || 1, b.slot), own, b.slot);
          if (b.chain && b.chain.jumps > 0 && (!this.sector || this.cfg.pve)) {
            const cRange = b.chain.range || 180;
            const cFalloff = b.chain.falloff || 0.65;
            const candidates = [];
            for (const o of this.ships) {
              if (o === s || !o.alive || o.team === b.team || o.prot > 0) continue;
              if (this.sector && !this.cfg.pvp && own && own.tok && o.tok) continue;
              const dist = o.pos.distanceTo(s.pos);
              if (dist <= cRange) candidates.push({ ship: o, dist });
            }
            candidates.sort((a, c) => a.dist - c.dist);
            const maxJumps = Math.min(b.chain.jumps, candidates.length);
            for (let j = 0; j < maxJumps; j++) {
              const ct = candidates[j].ship;
              this.damage(ct, S.packet(b.lo, (b.dmul || 1) * cFalloff, b.slot), own, b.slot);
              this.ev.push(['b', 0, ...v3(ct.pos), 6]);
              this.ev.push(['x', s.id, ct.id, ...v3(ct.pos)]);
            }
          }
          hit = true;
          break;
        }
      }
      if (!hit && (!this.sector || this.cfg.pve)) hit = this.hitTurret(b) || this.hitObj(b);
      if (!hit) hit = S.hitsWorld(b.p, this.rocks, this.mined, b.q);
      if (hit && b.splash) {
        this.splash(b.p, b.splash, b.lo, b.slot, 0.5 * (b.dmul || 1), own, b.team, at);
        this.ev.push(['b', 0, ...v3(b.p), b.splash]);
      }
      if (hit || b.life <= 0) this.projs.splice(i, 1);
    }
    if (this.beacons.length && this.cd <= 0 && !this.end) this.beaconStep(dt);
    if (
      !this.end &&
      !this.tut &&
      (this.score[0] >= this.def.score || this.score[1] >= this.def.score || this.time <= 0)
    ) {
      this.end = 3;
      this.result = this.score[0] > this.score[1] ? 1 : this.score[0] < this.score[1] ? 0 : 0.5;
      this.ev.push(['over', this.result]);
    }
    if (this.tut && this.time <= 0 && !this.done) {
      for (const s of this.humans()) {
        const c = s.human;
        c.match = null;
        c.ship = null;
        send(c, { t: 'left', prof: pubProf(DB.players[s.tok]) });
      }
      this.done = true;
      matches.delete(this.id);
    }
    if (this.end) {
      this.end -= dt;
      if (this.end <= 0 && !this.done) this.finish();
    }
    if (this.ev.length) {
      this.bcast({ t: 'e', e: this.ev });
      this.ev = [];
    }
    if (++this.tick % 2 === 0) {
      const sn = this.snap();
      this.sendSnap(sn);
      // sn.s maps 1:1 with this.ships in exact index order (O(N) instead of O(N^2))
      for (let i = 0; i < sn.s.length && i < this.ships.length; i++) {
        const a = sn.s[i],
          x = this.ships[i];
        if (x && x.id === a[0] && x.alive) histPush(x, sn.ts, [a[1], a[2], a[3]], [a[8], a[9], a[10]]);
      }
      // Precompute incoming lock lists once per snapshot tick
      const lockedBy = new Map();
      for (let i = 0; i < this.ships.length; i++) {
        const o = this.ships[i];
        if (o.lk) {
          let arr = lockedBy.get(o.lk.id);
          if (!arr) {
            arr = [];
            lockedBy.set(o.lk.id, arr);
          }
          arr.push(o.id);
        }
      }
      for (const s of this.ships)
        if (s.human && s.alive)
          send(s.human, {
            t: 'm',
            gravity: s.gravity ? s.gravity.toArray() : [0, 0, 0],
            nativeFlight: s.human.native ? NATIVE.flight(S, s, s.human.native) : undefined,
            ack: s.ack || 0,
            sp: s.spawnN,
            p: [s.pos.x, s.pos.y, s.pos.z],
            q: [s.q.x, s.q.y, s.q.z, s.q.w],
            v: [s.vel.x, s.vel.y, s.vel.z],
            av: [s.av.x, s.av.y, s.av.z],
            be: s.boostE,
            bcd: s.boostCooldown || 0,
            winchLoad: s.winchLoad || undefined,
            cargoUnits: s.mount ? s.cargoUnits : undefined,
            thr: s.thr,
            eo: !!s.engineOff,
            ...(s.gravityCarry ? { gravityCarry: true } : {}),
            gd: !!s.gearDown,
            park: s.park || 0,
            w: [s.heat, s.heat2, (s.oh ? 1 : 0) | (s.oh2 ? 2 : 0), s.fireT, s.fireT2, s.side, s.side2],
            sk: S.skillState(s),
            lk: lockedBy.get(s.id) || [],
            my: s.lk ? s.lk.id : 0,
          });
    }
  }
  snap() {
    return {
      t: 's',
      ts: Date.now(),
      cd: r2(Math.max(0, this.cd)),
      tm: Math.max(0, Math.ceil(this.time)),
      sc: this.score,
      bc: this.bc(),
      tu:
        this.tur && this.tur.length
          ? this.tur.map(u => [u.id, ...v3(u.p), u.team, r2(Math.max(0, u.hp) / S.TUR_HP), r2(u.t), u.own.id])
          : undefined,
      s: this.ships.map(s => [
        s.id,
        ...v3(s.pos),
        r4(s.q.x),
        r4(s.q.y),
        r4(s.q.z),
        r4(s.q.w),
        ...v3(s.vel),
        Math.round(Math.max(0, s.hp)),
        Math.round(s.sh),
        (s.alive ? 1 : 0) |
          (s.boosting ? 2 : 0) |
          (s.prot > 0 ? 4 : 0) |
          (s.flareT > 0 ? 8 : 0) |
          (s.bwT > 0 ? 16 : 0) |
          (s.ocT > 0 ? 32 : 0) |
          (s.repT > 0 ? 64 : 0) |
          (s.ckT > 0 ? 128 : 0) |
          (s.sgT > 0 ? 256 : 0) |
          (s.scT > 0 ? 512 : 0) |
          (s.rmT > 0 ? 1024 : 0) |
          (s.thT > 0 ? 2048 : 0) |
          (s.engineOff ? 4096 : 0) |
          (s.gearDown ? 8192 : 0),
        r2(s.thr),
        s.alive ? 0 : r2(Math.max(0, s.respawn)),
        s.kills,
        s.assists,
        s.deaths,
        s.tgt && !s.human ? s.tgt.id : 0,
        s.caps,
        s.carry ? Math.round(S.carryValue(s.carry)) : 0,
      ]),
    };
  }
  finish() {
    if (this.done) return;
    this.done = true;
    matches.delete(this.id);
    const r0 = this.result,
      E0 = this.teamE(0),
      bd = Math.round(28 * (r0 - E0));
    const rows = this.ships.filter(s => !s.decoy).map(s => this.info(s));
    for (const s of this.ships) {
      if (s.human) {
        const res = s.team ? 1 - r0 : r0,
          E = s.team ? 1 - E0 : E0,
          perf = S.clamp(Math.round((s.kills + s.assists * 0.5 + s.caps - s.deaths * 0.6) * 1.2), -6, 8);
        let d = 0;
        if (!this.practice) {
          d = Math.round(32 * (res - E)) + perf;
          if (res === 1) d = Math.max(d, 6);
          if (res === 0) d = Math.min(d, -4);
          if (this.mode === 'solo') {
            d = Math.round(32 * (res - E));
            applySolo(s.tok, res, d, s);
          } else applyResult(s.tok, res, d, s);
        }
        const p = DB.players[s.tok],
          cr =
            this.trial || this.mode === 'duel' || this.forfeit
              ? 0
              : S.reward(res, s.kills, s.assists, s.caps, this.practice);
        if (p) {
          if (
            !this.trial &&
            !this.tut &&
            !this.humanOnly &&
            (s.activeTime || 0) >= 60 &&
            (s.dmgDone >= 200 || s.caps > 0)
          )
            PROG.event(p, 'arena');
          p.credits += cr;
          save();
          ledger(s.tok, 'reward', { cr, match: this.id, mode: this.mode, practice: this.practice || undefined, res });
        }
        const c = s.human;
        c.match = null;
        c.ship = null;
        partyPing(c);
        send(c, {
          t: 'end',
          ...(NATIVE.competitive(c.native) ? { mid: this.id } : {}),
          res,
          d,
          cr,
          practice: this.practice,
          trial: this.trial,
          forfeit: !!this.forfeit,
          skirmish: !!this.skirmish,
          mode: this.mode,
          rows,
          sc: this.score,
          prof: pubProf(p),
        });
      } else if (s.ref) {
        const res = s.team ? 1 - r0 : r0;
        s.ref.rating = S.clamp(s.ref.rating + (s.team ? -bd : bd), 600, 2600);
        if (res === 1) s.ref.w++;
        else if (res === 0) s.ref.l++;
      }
    }
    save();
    log(`match ${this.id} over ${this.score.join('-')}`);
  }
}
function applySolo(tok, res, d, s) {
  const p = DB.players[tok];
  if (!p) return;
  const r = p.solo;
  r.rating = Math.max(100, r.rating + d);
  r.matches++;
  r[res === 1 ? 'w' : res === 0 ? 'l' : 'd']++;
  r.kills += s.kills;
  r.deaths += s.deaths;
  refreshCosmetics(p, tok);
  save(tok); // the pilot may have left before the match ended
}
function applyResult(tok, res, d, s) {
  const p = DB.players[tok];
  if (!p) return;
  p.rating = Math.max(100, p.rating + d);
  p.matches++;
  if (res === 1) p.w++;
  else if (res === 0) p.l++;
  else p.d++;
  p.kills += s.kills;
  p.deaths += s.deaths;
  p.last = Date.now();
  refreshCosmetics(p, tok);
  save(tok); // the pilot may have left before the match ended
}

// ---------- lobby (ranked); practice and tutorial start at once
const CHAT_MAX = 140,
  SECT = {},
  sector = n => {
    if (n === 'greenhouse') throw Error('No shared greenhouse');
    if (!SECT[n] || SECT[n].done) SECT[n] = new Match([], { mode: n });
    return SECT[n];
  };
// Never use a client-specified instance, target, coordinates or owner. The Match exists
// only while its authenticated pilot is present; its token never goes on the wire.
const gardenClient = c => (c.native ? c.native.features.includes('greenhouse') : c.greenhouse === true);
function enterGarden(c, via) {
  if (!c.tok || c.prof !== DB.players[c.tok] || c.match || !gardenClient(c) || flightBlock(c)) return;
  new Match([], { mode: 'greenhouse', owner: c.tok }).enter(c, via);
}
function ownsGarden(c, match) {
  return !!(
    c &&
    match?.gardenOwner &&
    match === c.match &&
    match.gardenOwner === c.tok &&
    c.prof === DB.players[c.tok] &&
    !match.done &&
    match.ships.length === 1 &&
    match.ships[0] === c.ship &&
    c.ship.tok === c.tok &&
    c.ship.human === c
  );
}
function dockedInGarden(c) {
  return ownsGarden(c, c.match) && c.ship.alive && c.ship.park === 1 && c.ship.pos.lengthSq() < 1;
}
function sendBio(c, catalog = true) {
  if (c.match?.gardenOwner && !ownsGarden(c, c.match)) return;
  send(
    c,
    BIO.buildBioSnapshot(c.prof, S, Date.now(), {
      docked: dockedInGarden(c),
      catalog,
      save: () => save(c.tok),
    }),
  );
}
function discoverSeed(s, source) {
  const c = s.human,
    match = c?.match;
  if (
    !s.alive ||
    !match?.sector ||
    match.cfg.gravityLab ||
    match.tut ||
    c.ship !== s ||
    s.tok !== c.tok ||
    DB.players[s.tok] !== c.prof ||
    !match.ships.includes(s)
  )
    return null;
  const p = c.prof;
  if (cargoUsed(p) >= S.cargoCap(s.lo.hull, p.skills.hauling, p.fit, s.mount)) return null;
  const id = BIO.findSeed(p, S, match.sector, source);
  if (id) {
    match.note(s, `Seed found · ${S.NAMES2[id]} in hold. Unload at the Hub, then fly to the green Greenhouse gate.`);
    save(s.tok);
  }
  return id;
}
const wN = w => Object.values(w.items).reduce((a, b) => a + b, 0);
// a loot container: materials, sometimes a pirate core, and now and then one Tier 1 module
function contRoll() {
  const R2 = (a, c) => a + Math.floor(Math.random() * (c - a + 1)),
    it = { scrap: R2(4, 8), circuitry: R2(2, 4) };
  if (Math.random() < 0.6) it.plate = R2(3, 6);
  if (Math.random() < 0.35) it.lens = R2(2, 4);
  if (Math.random() < 0.15) it.charge = R2(1, 3);
  if (Math.random() < 0.1) it.core = 1;
  if (Math.random() < 0.25) it[pick(T1_MODS)] = 1;
  return it;
}
const T1_MODS = Object.keys(S.CRAFT).filter(
  k => S.CRAFT[k].tier === 1 && ['tool', 'util', 'mod'].includes(S.CRAFT[k].slot),
); // containers only ever hold Tier I modules (never weapons)
const wkEv = w =>
  w.kind === 'drop'
    ? [
        'wk',
        w.id,
        ...v3(w.p),
        1,
        '',
        2,
        w.lootItem?.rarity || 'common',
        w.lootItem?.weaponFamily || w.lootItem?.slot || 'weapon',
        w.lootItem?.slot || 'weapon',
        w.lootItem?.name || 'Loot Drop',
      ]
    : ['wk', w.id, ...v3(w.p), wN(w), w.owner ? pidOf(w.owner) : '', w.kind === 'cont' ? 1 : 0];
const HUNTER_NAMES = [
    'Red Wake',
    'Ashgrave',
    'Null Choir',
    'Vanta',
    'Scour',
    'Harrow',
    'Kill Ledger',
    'Grimlight',
    'Last Rite',
    'Bonefire',
    'Cold Tithe',
    'Rimward',
  ],
  GHOST_T = +process.env.GHOST_T || 60,
  HUNTER_HOLD = 120,
  RIM_HUNTERS = process.env.RIM_HUNTERS !== undefined ? +process.env.RIM_HUNTERS : -1; // RIM_HUNTERS/GHOST_T: for tests
const PIRATE_NAMES = [
  'Rustjaw',
  'Black Fen',
  'Kessler',
  'Gutter Saint',
  'Hollow Vex',
  'Marrow',
  'Sable Tooth',
  'Cinderkin',
  'Grey Widow',
  'Lockjaw',
];
function cgMsg(p, hull = p.lo.hull, used = cargoUsed(p)) {
  return {
    t: 'cg',
    project: PROG.status(p),
    cargo: p.cargo,
    vault: p.vault,
    bait: p.bait,
    finishes: p.finishes,
    tradeSeq: p.tradeSeq,
    wreckTrip: !!p.wreckTrip,
    skills: p.skills,
    fit: p.fit,
    toolRarities: p.toolRarities || {},
    flog: p.flog,
    credits: p.credits,
    mounts: p.mounts,
    used,
    cap: S.cargoCap(hull, p.skills.hauling, p.fit, p.mounts[hull]),
  };
}
const avgR = g => g.reduce((x, c) => x + c.prof.rating, 0) / g.length;
const lobby = { conns: new Set(), at: 0 },
  soloQueue = new Set();
function unqueue(c) {
  soloQueue.delete(c);
  return lobby.conns.delete(c);
}
function clearDuel(c, msg) {
  const d = c.duel;
  if (!d) return;
  for (const x of [d.from, d.to]) {
    if (x.duel === d) x.duel = null;
    send(x, { t: 'dueloffer', offer: null, msg: msg || '' });
  }
}
function hubFree(c) {
  return (
    c &&
    c.ws.readyState === 1 &&
    c.match &&
    c.match.sector === 'hub' &&
    c.ship &&
    c.ship.alive &&
    !lobby.conns.has(c) &&
    !soloQueue.has(c) &&
    !flightBlock(c)
  );
}
function queueSolo(c) {
  if (inMatch(c)) return;
  if (c.party && c.party.members.size > 1)
    return send(c, { t: 'note', msg: 'Leave your party to search for ranked 1v1.' });
  clearDuel(c, 'Challenge cancelled: ranked search started.');
  unqueue(c);
  ready(c);
  soloQueue.add(c);
  sendSolo();
}
function sendSolo() {
  for (const c of [...soloQueue])
    if (c.ws.readyState !== 1 || !c.prof || inMatch(c) || (c.party && c.party.members.size > 1)) {
      soloQueue.delete(c);
      send(c, { t: 'lobby', n: 0, in: 0, cancel: true });
    }
  while (soloQueue.size >= 2) {
    const a = [...soloQueue][0],
      b = [...soloQueue]
        .slice(1)
        .sort(
          (x, y) =>
            Math.abs(x.prof.solo.rating - a.prof.solo.rating) - Math.abs(y.prof.solo.rating - a.prof.solo.rating),
        )[0];
    soloQueue.delete(a);
    soloQueue.delete(b);
    new Match([a, b], { mode: 'solo' });
  }
  for (const c of soloQueue) send(c, { t: 'lobby', n: soloQueue.size, in: null, mode: 'solo', online: conns.size });
}
function socialTick() {
  sendSolo();
  for (const c of conns) {
    if (c.duel && Date.now() >= c.duel.expires) clearDuel(c, 'Challenge expired.');
    if (c.match && c.match.sector === 'hub')
      send(c, {
        t: 'hubpilots',
        pilots: c.match
          .humans()
          .filter(s => s.human !== c)
          .map(s => ({ id: s.id, name: s.name, available: !!hubFree(s.human) && !s.human.duel })),
      });
  }
}

// ---------- parties: share a code to fly together; the leader starts ranked and practice for everyone
const parties = new Map(),
  PARTY_MAX = 10,
  PARTY_RANKED = 5;
function partyCode() {
  let k;
  do {
    k = Array.from({ length: 5 }, () => 'ABCDEFGHJKLMNPQRSTUVWXYZ23456789'[Math.floor(Math.random() * 32)]).join('');
  } while (parties.has(k));
  return k;
}
function partyState(pt) {
  const members = [...pt.members].map(c => ({
    pid: pidOf(c.tok),
    name: c.prof.callsign,
    rating: c.prof.rating,
    hull: c.prof.lo.hull,
    lo: S.cleanLo(c.prof.lo),
    livery: pilotLivery(c),
    pilotLook: c.prof.pilotLook,
    leader: c === pt.leader,
    busy: c.match ? (c.match.sector ? 'in ' + c.match.cfg.name : 'in a match') : lobby.conns.has(c) ? 'searching' : '',
  }));
  for (const c of pt.members) send(c, { t: 'party', code: pt.code, members, lead: c === pt.leader, max: PARTY_MAX });
}
const partyDirty = new Set();
function partyPing(c) {
  if (c && c.party) {
    partyDirty.add(c.party);
    if (partyDirty.size === 1)
      setImmediate(() => {
        for (const pt of partyDirty) if (parties.has(pt.code)) partyState(pt);
        partyDirty.clear();
      });
  }
}
function partyLeave(c) {
  const pt = c.party;
  if (!pt) return;
  pt.members.delete(c);
  c.party = null;
  if (c.ws.readyState === 1) send(c, { t: 'party', code: null });
  if (!pt.members.size) {
    parties.delete(pt.code);
    return;
  }
  if (pt.leader === c) pt.leader = [...pt.members][0];
  partyState(pt);
}
// who a party action applies to: the members sitting in the menu (all of them must be free for ranked)
const partyFree = pt =>
  [...pt.members].filter(c => !inMatch(c) && !c.match?.gardenOwner && c.ws.readyState === 1 && c.prof); // v29: pilots in the Drift or Black Rim may queue for ranked
function sendLobby() {
  const left = lobby.at ? Math.max(0, Math.ceil((lobby.at - Date.now()) / 1000)) : 0;
  for (const c of lobby.conns) send(c, { t: 'lobby', n: lobby.conns.size, in: left, online: conns.size, mode: c.pref });
}
function ready(c) {
  if (!c.prof.owned.hull.length) {
    c.prof.owned.hull = ['fighter'];
    c.prof.picked = true;
  }
  c.prof.lo = S.ownedLo(c.prof.lo, c.prof.owned, c.prof.cosmetics, c.prof.finishes);
}
// a pilot flying in a sector is free to queue: the sector lets go of them when the match starts
function outOfSector(c, why) {
  if (c.match && c.match.sector) c.match.leave(c, why);
}
const inMatch = c => !!(c.match && !c.match.sector),
  inDrift = c => !!(c.match && c.match.sector && c.match.cfg.pve);
function queue(c, pref, grp) {
  const block = flightBlock(c);
  if (block) return send(c, { t: 'note', msg: block });
  if (inMatch(c) || lobby.conns.has(c)) return;
  clearDuel(c, 'Challenge cancelled: arena search started.');
  soloQueue.delete(c);
  ready(c);
  c.pref = ['tdm', 'dom'].includes(pref) ? pref : 'any';
  c.grp = grp || null;
  lobby.conns.add(c);
  if (!lobby.at) lobby.at = Date.now() + LOBBY_MS;
  if (grp) return;
  if (lobby.conns.size >= 10) startLobby();
  else sendLobby();
}
function startLobby() {
  // whole parties only: fill up to 10 seats in queue order, never splitting a group
  const groups = [],
    seen = new Set();
  for (const c of lobby.conns) {
    if (c.ws.readyState !== 1 || seen.has(c)) continue;
    const g = c.grp ? [...lobby.conns].filter(x => x.grp === c.grp && x.ws.readyState === 1) : [c];
    g.forEach(x => seen.add(x));
    groups.push(g);
  }
  const pick2 = [],
    room = [5, 5];
  for (const g of groups) {
    const t = room[0] >= room[1] ? 0 : 1;
    if (g.length <= room[t]) {
      room[t] -= g.length;
      pick2.push(g);
    } else if (g.length <= room[1 - t]) {
      room[1 - t] -= g.length;
      pick2.push(g);
    }
  }
  const cs = pick2.flat();
  for (const c of cs) unqueue(c);
  lobby.at = lobby.conns.size ? Date.now() + LOBBY_MS : 0;
  if (cs.length) {
    const votes = { tdm: 0, dom: 0 };
    for (const c of cs) if (votes[c.pref] !== undefined) votes[c.pref]++;
    const mode = votes.tdm === votes.dom ? pick(['tdm', 'dom']) : votes.tdm > votes.dom ? 'tdm' : 'dom';
    new Match(cs, { mode, groups: pick2 });
  }
  if (lobby.conns.size) sendLobby();
}

// ---------- sockets
const conns = new Set();
const market = require('./trading').tradingPost(S, DB, save, ledger);
const { dockbot, craftSalvageLimit, ownsPilot } = require('./dockbot');
const hubMarket = dockbot(S, DB, save, ledger, ACCOUNTS);
function currentPilot(c) {
  return conns.has(c) && c.ws.readyState === 1 && ownsPilot(DB, c, ACCOUNTS, Date.now());
}
// A client with a v32.5 catalog may not approve a different bill. Keep legacy
// manufacturing separate from tradeSeq (which older clients use for Exchange only).
const revisedWorkshop = new Set([
  'liquidNitrogen',
  'mlaser3',
  'cargo2',
  'cargo3',
  'cargo4',
  'cargo5',
  'sboost2',
  'rig2',
  'rig3',
  'rig4',
  'rig5',
  'scoop2',
  'scoop3',
  'scoop4',
  'scoop5',
]);
const dockServices = new Set([
  'starter',
  'buy',
  'upgrade',
  'lo',
  'mount',
  'craft',
  'fit',
  'sell',
  'refine',
  'postBook',
  'postOrder',
  'workshopItem',
]);
function dockedAtHub(c) {
  return c.match?.sector === 'hub' && c.ship?.alive && c.ship.park > 0;
}
// currentPilot requires an attached ship. Before first launch there is none,
// so verify the live account, session and profile independently of docking.
// Match.enter can reclaim an exposed ship after a disconnect. Don't delay
// its rejoin, permit preflight edits, or instantiate a sector for this check.
function hasPilotToReclaim(c) {
  const resume = own(SECT, c.prof.loc?.s);
  return resume?.ffa && !resume.done && resume.ships.some(s => s.ghost > 0 && s.tok === c.tok && s.alive);
}
function pilotStyleCommand(c, m) {
  const note = msg => send(c, { t: 'note', msg });
  if (!NATIVE.allows(c.native, m.t)) return note('Pilot customization requires a supported native client.');
  const a = c.acct,
    p = c.prof,
    session = DB.sessions[c.sess];
  if (
    c.refused ||
    !conns.has(c) ||
    c.ws.readyState !== 1 ||
    !a ||
    a.disabled ||
    DB.accounts[a.id] !== a ||
    !c.sess ||
    !session ||
    session.a !== a.id ||
    !Number.isSafeInteger(session.exp) ||
    session.exp <= Date.now() ||
    !c.tok ||
    a.pilot !== c.tok ||
    DB.players[c.tok] !== p
  )
    return note('Sign in again with your current pilot.');
  if (a.named !== true || p.named !== true) return note('Choose a pilot name first.');
  const preflight = m.t === 'setPilot' && !c.match && !c.ship && !hasPilotToReclaim(c);
  if (
    !preflight &&
    (!dockedAtHub(c) || c.match.done || c.ship.human !== c || c.ship.tok !== c.tok || !c.match.ships.includes(c.ship))
  )
    return note('Dock on the Hub ring to customize your pilot or dashboard.');

  // handle() validated the cid. Reject extra fields, including attempted grants.
  if (m.t === 'setPilot') {
    if (Object.keys(m).length !== 3 || !validPilotLook(m.look)) return note('Choose a valid pilot appearance.');
    if (!p.pilotConfirmed || p.pilotLook !== m.look) {
      p.pilotLook = m.look;
      p.pilotConfirmed = true;
      save(c.tok);
      if (c.ship) c.match.syncPilotLook(c.ship, m.look);
      partyPing(c);
    }
  } else {
    if (m.hull !== p.lo.hull || m.hull !== c.ship.lo.hull || !p.owned.hull.includes(m.hull))
      return note('Choose your currently docked hull.');
    if (Object.keys(m).length !== 4 || (m.id !== 'none' && !p.dashboardOwned.includes(m.id)))
      return note('Choose a dashboard figure you own, or none.');
    if (p.dashboardByHull[m.hull] !== m.id) {
      p.dashboardByHull[m.hull] = m.id;
      save(c.tok);
    }
  }
  return send(c, { t: 'prof', prof: pubProf(p) });
}
function flushMarketChanges() {
  if (!market.changed.size) return;
  for (const conn of conns) {
    if (market.changed.has(conn.tok)) send(conn, cgMsg(conn.prof));
    if (conn.bookQuery && dockedAtHub(conn)) send(conn, { t: 'orderBook', ...market.book(conn.tok, conn.bookQuery) });
  }
  market.changed.clear();
}
setInterval(() => {
  market.expire();
  flushMarketChanges();
}, 60000).unref();
function unloadBait(p) {
  p.vault[p.bait.item] += p.bait.n;
  p.bait = null;
}
function workshopItem(tok, p, m) {
  const { item, action, n } = m;
  if (action === 'unloadBait' && p.bait) {
    ledger(tok, 'bait-unload', { vault: { [p.bait.item]: p.bait.n } });
    unloadBait(p);
    return 'Unused bait returned to your vault.';
  }
  if (action === 'loadBait') {
    if (S.CRAFT[p.fit.tool]?.fam !== 'rig') return 'Equip a fishing rig first.';
    if (!own(S.BAITS, item) || !Number.isInteger(n) || n < 1 || n > S.BAIT_CAP || n > p.vault[item])
      return 'Choose an available quantity of bait.';
    if (p.bait && p.bait.item !== item) return 'Unload the current bait before switching types.';
    if ((p.bait?.n || 0) + n > S.BAIT_CAP) return 'The rig holds 50 pieces in total.';
    p.vault[item] -= n;
    p.bait = { item, n: n + (p.bait?.n || 0) };
    ledger(tok, 'bait-load', { vault: { [item]: -n } });
    return 'Loaded ' + n + ' × ' + itemName(item) + '.';
  }
  if (!S.VAULT_KEYS.includes(item) || !p.vault[item]) return 'That item is unavailable in your vault.';
  if (action === 'identify' && own(S.PAINT_CASES, item)) {
    const key = S.rollPaint(item);
    p.vault[item]--;
    p.vault[key]++;
    ledger(tok, 'identify', { vault: { [item]: -1, [key]: 1 } });
    return 'Revealed ' + itemName(key) + ' · ' + S.PAINT_TIERS[S.FINISHES[key].tier].slice(0, 2).join(' ') + '.';
  }
  if (action === 'unlock' && (own(S.FINISHES, item) || item === 'hunterGlow')) {
    if (p.finishes.includes(item)) return 'Already collected. You can sell the spare.';
    p.vault[item]--;
    p.finishes.push(item);
    ledger(tok, 'finish-unlock', { vault: { [item]: -1 } });
    return 'Unlocked ' + itemName(item) + ' in your Hangar.';
  }
  if (action === 'plot' && item === 'wreckLead') {
    if (p.wreckTrip) return 'A wreck is already plotted for your next visit to the Drift.';
    p.vault[item]--;
    p.wreckTrip = true;
    ledger(tok, 'plot-wreck', { vault: { wreckLead: -1 } });
    return 'Route plotted. Enter the Drift to reach the wreck.';
  }
  return 'Choose an available Workshop action.';
}
function wsSend(ws, m) {
  if (LAG_MS)
    setTimeout(() => {
      if (ws.readyState === 1) ws.send(m);
    }, LAG_MS);
  else if (ws.readyState === 1) ws.send(m);
}
// Chat permission is server-owned and sticky on accounts and pilots, across reconnects and code changes.
function chatAllowed(c) {
  const denied =
    c.chatDisabled ||
    (c.acct && c.acct.chatDisabled) ||
    (c.prof && c.prof.chatDisabled) ||
    (SITE.tester &&
      SITE.tester.chatAllowed &&
      [c.testerId, c.acct && c.acct.tester].filter(Boolean).some(id => !SITE.tester.chatAllowed(id)));
  if (!denied) return true;
  c.chatDisabled = true;
  let changed = false;
  for (const record of [c.acct, c.prof])
    if (record && !record.chatDisabled) {
      record.chatDisabled = true;
      changed = true;
    }
  if (changed) save();
  return false;
}
function send(c, o) {
  if (o.t === 'chat' && !chatAllowed(c)) return;
  if (c.cid !== undefined && o.t !== 'cdone') o = { ...o, cid: c.cid };
  const scoped =
    (o.t === 'hk' || o.t === 'hkr') && NATIVE.salvage(c.native) && c.match && c.ship
      ? NATIVE.salvageReceipt(c.native, c.match, c.ship, o)
      : o;
  wsSend(
    c.ws,
    JSON.stringify(NATIVE.bioPublication(c.native, NATIVE.racePublication(c.native, c.match, c.ship, scoped))),
  );
}
const num = x => typeof x === 'number' && isFinite(x);
const vec = (a, n) => Array.isArray(a) && a.length === n && a.every(num);
const wss = new WebSocketServer({ server, path: '/ws', maxPayload: 16 * 1024 });

// ---------- Steam sign-in: the desktop app sends a ticket from GetAuthTicketForWebApi; Valve tells us whose it is
const STEAM_KEY = process.env.STEAM_KEY || '',
  STEAM_APP = +process.env.STEAM_APP || 480,
  playtestId = Number(process.env.QUB3_STEAM_PLAYTEST_APP_ID),
  testerGrantsOpen =
    Number.isSafeInteger(playtestId) && playtestId > 0 && playtestId !== 480 && playtestId === STEAM_APP,
  STEAM_IDENTITY = 'qub3',
  STEAM_API =
    process.env.STEAM_API ||
    (process.env.STEAM_PUBLISHER ? 'https://partner.steam-api.com' : 'https://api.steampowered.com'),
  REQUIRE_STEAM = !!process.env.REQUIRE_STEAM; // once QUB3 ships on Steam: no guest pilots
async function steamVerify(ticket) {
  if (!STEAM_KEY) return { err: 'Steam sign-in is not set up on this server' };
  if (typeof ticket !== 'string' || !/^[0-9a-f]{64,4096}$/i.test(ticket)) return { err: 'bad ticket' };
  try {
    const r = await fetch(
      `${STEAM_API}/ISteamUserAuth/AuthenticateUserTicket/v1/?key=${encodeURIComponent(STEAM_KEY)}&appid=${STEAM_APP}&ticket=${ticket}&identity=${STEAM_IDENTITY}`,
      { signal: AbortSignal.timeout(8000) },
    );
    const j = await r.json().catch(() => null),
      p = j && j.response && j.response.params;
    if (r.ok && p && p.result === 'OK' && /^\d{17}$/.test(String(p.steamid)))
      return { id: String(p.steamid), owner: String(p.ownersteamid || p.steamid), pubBan: !!p.publisherbanned };
    return { err: (j && j.response && j.response.error && j.response.error.errordesc) || `Steam answered ${r.status}` };
  } catch (e) {
    return { err: 'Steam did not answer (' + e.message + ')' };
  }
}

// ---------- bans: by Steam account, or by pilot id for guests. Managed with admin.js (localhost only).
function banOf(keys) {
  const now = Date.now();
  for (const k of keys) {
    const b = k && DB.bans[k];
    if (!b) continue;
    if (b.until && b.until < now) {
      delete DB.bans[k];
      save();
      continue;
    }
    return b;
  }
  return null;
}
function refuse(c, msg, ban, kind) {
  c.refused = true; // The socket can still receive commands during the close delay.
  send(c, {
    t: 'refused',
    msg,
    kind: kind || undefined,
    ban: ban ? { reason: ban.reason || '', until: ban.until || 0 } : null,
  });
  setTimeout(() => {
    try {
      c.ws.close(4003, 'refused');
    } catch (e) {}
  }, 300);
}
const banMsg = b =>
  `This pilot is banned${b.until ? ' until ' + new Date(b.until).toUTCString() : ''}${b.reason ? ': ' + b.reason : ''}.`;

function ownsFleetLivery(c, id) {
  return (
    (ACC.SKILL_LIVERIES.some(entry => entry.id === id) && c.prof.skillLiveries?.includes(id)) ||
    (c.acct &&
      !c.acct.disabled &&
      c.acct.pilot === c.tok &&
      DB.accounts[c.acct.id] === c.acct &&
      ACC.ownsLivery(c.acct, id))
  );
}
function pilotLivery(c) {
  const id = c.prof.equippedLivery ?? ACC.equippedLivery(c.acct);
  return id && ownsFleetLivery(c, id) ? id : '';
}
function reconcileTesterLiveries(a) {
  if (!testerGrantsOpen || !a?.tester || a.disabled || DB.accounts[a.id] !== a || a.testerPlaytestApp !== playtestId)
    return;
  const pilot = DB.players[a.pilot];
  if (!a.steam || pilot?.steam !== a.steam || DB.steam[a.steam] !== a.pilot) return;
  if (!SITE.tester?.active?.(a.tester)) return;
  const added = ACC.grantTesterLiveries(a, pilot.playSec || 0, MONITOR.countSuggestions(a.id));
  if (!added.length) return;
  save(a.pilot);
  const owned = ACC.pub(a).testerLiveries;
  for (const c of conns)
    if (c.acct === a && c.tok === a.pilot) send(c, { t: 'testerLiveries', owned, added: added.map(t => t.name) });
}

function nativeFeeds() {
  const read = name => {
    try {
      return ORBIT.parseFeed(fs.readFileSync(path.join(DLDIR, name), 'utf8'));
    } catch {
      return {};
    }
  };
  const windows = read('native-latest.yml'),
    mac = read('mac-latest.yml');
  const override = process.env.QUB3_MIN_CLIENT_VERSION;
  return {
    requiredVer: override || windows.version || '',
    retainedMacVersion: override ? '' : mac.version || '',
    paired: ORBIT.pairedFeeds(windows, mac),
  };
}
function orbitUpdateMessage(c, draining = false) {
  const action = c.native ? 'close QUB3 and relaunch via the Launcher' : 'reload this page to update QUB3';
  return draining
    ? `Greenhouse update ready. This older session will close within five minutes. Please finish your activity, then ${action}.`
    : `Greenhouse update ready. Please ${action}.`;
}
function greenhouseCutover() {
  if (orbitRollout.epoch === null) {
    if (!nativeFeeds().paired) {
      orbitPairedSince = null;
      return;
    }
    const now = ORBIT.clock();
    if (orbitPairedSince === null) orbitPairedSince = now;
    let draining = false;
    for (const c of conns)
      if (c.orbitAccepted && !c.orbitCapable) {
        draining = true;
        if (c.prof && !c.orbitNotified) {
          send(c, { t: 'note', msg: orbitUpdateMessage(c, true) });
          c.orbitNotified = true;
        }
        if (now - orbitPairedSince >= ORBIT_DRAIN_GRACE_MS) {
          if (!c.orbitCloseRequestedAt) {
            c.orbitCloseRequestedAt = now;
            try {
              c.ws.close(1012, 'QUB3 update available');
            } catch (error) {
              c.ws.terminate();
            }
          } else if (now - c.orbitCloseRequestedAt >= 10000) {
            c.ws.terminate();
          }
        }
      }
    try {
      if (!orbitRollout.advance(true, draining)) return;
      log('Greenhouse orbit scheduled at', new Date(orbitRollout.epoch).toISOString());
    } catch (error) {
      log('Greenhouse orbit remains static: could not persist activation epoch:', error.message);
      return;
    }
  }
  const hub = SECT.hub;
  if (!hub) return;
  const frame = { t: 'gateOrbit', ...orbitRollout.frame(hub.id) };
  for (const s of hub.ships) if (s.human?.orbitCapable) send(s.human, frame);
}

async function hello(c, m) {
  const negotiation = NATIVE.negotiate(m.protocol, process.env.QUB3_NATIVE === '1');
  if (negotiation.error) return refuse(c, negotiation.error, null, 'protocol');
  // Native preview uses the real account path; guest/tester tokens are not a native credential.
  if (negotiation.protocol && !c.acct) return refuse(c, 'Sign in to play.', null, 'signin');
  // Read the same feed directory the HTTP download routes serve. Refuse
  // incompatible new sessions once the pair is published, not after motion starts.
  const { requiredVer, retainedMacVersion, paired } = nativeFeeds();
  const clientVer = typeof m.clientVersion === 'string' ? m.clientVersion.trim() : '';
  if (negotiation.protocol && !NATIVE.clientVersionAllowed(clientVer, requiredVer, retainedMacVersion)) {
    return refuse(
      c,
      `A new QUB3 update (${requiredVer}) is available! Please close the game and relaunch via the QUB3 Launcher to update.`,
      null,
      'update',
    );
  }
  c.native = negotiation.protocol || null;
  c.orbitCapable = c.native
    ? c.native.features.includes(ORBIT.CAPABILITY)
    : Array.isArray(m.capabilities) && m.capabilities.includes(ORBIT.CAPABILITY);
  if (orbitRollout.blocksLegacy(paired) && !c.orbitCapable) return refuse(c, orbitUpdateMessage(c), null, 'update');
  // Register the blocker before Steam/auth can yield. Closed/refused sessions
  // remain blockers until the normal disconnect cleanup runs.
  c.orbitAccepted = true;
  c.workshopSeq = m.workshopSeq === true;
  c.greenhouse = !c.native && Array.isArray(m.capabilities) && m.capabilities.includes('greenhouse');
  let sid = null,
    sname = null,
    serr = null,
    owner = null;
  if (m.steam && typeof m.steam === 'object') {
    const v = await steamVerify(m.steam.ticket);
    if (v.id) {
      sid = v.id;
      owner = v.owner;
      sname = cleanName(m.steam.name);
      if (v.pubBan)
        DB.bans['steam:' + sid] = DB.bans['steam:' + sid] || { reason: 'Steam game ban', at: Date.now(), by: 'steam' };
    } else serr = v.err;
  }
  if (c.ws.readyState !== 1) return;
  let tok = typeof m.token === 'string' && /^[a-f0-9]{48}$/.test(m.token) && DB.players[m.token] ? m.token : null;
  const A = c.acct;
  if (A) {
    if (A.disabled || !DB.accounts[A.id]) return refuse(c, 'Sign in again.', null, 'signin');
    tok = ACC.ensurePilot(A); // an account always flies its own pilot; a browser's old token is ignored
    if (sid) {
      const linked = DB.steam[sid];
      if (linked && linked !== tok && DB.players[linked]) {
        const o = ACC.ownerOf(linked);
        sid = null;
        serr = `this Steam account belongs to ${o ? 'another account' : 'another pilot'}`;
      }
    }
  } // Steam later: one Steam id per account
  else if (ACCOUNTS && !sid)
    return refuse(c, serr ? `Steam sign-in failed: ${serr}` : 'Sign in to play.', null, 'signin');
  if (REQUIRE_STEAM && !sid)
    return refuse(c, serr ? `Steam sign-in failed: ${serr}` : 'Open QUB3 through Steam to play.');
  if (A) {
  } // (an account's Steam link is checked above)
  else if (sid) {
    const linked = DB.steam[sid];
    if (linked && DB.players[linked])
      tok = linked; // this Steam account already has a pilot
    else if (!(tok && !DB.players[tok].steam)) tok = null;
  } // else the pilot this install was flying gets linked below (unless it's someone else's)
  else if (tok && DB.players[tok].steam)
    return refuse(c, 'This pilot is linked to a Steam account. Start Steam, then open QUB3 again.');
  const ban = banOf([sid && 'steam:' + sid, owner && owner !== sid && 'steam:' + owner, tok && 'pid:' + pidOf(tok)]);
  if (ban) {
    log(`refused banned pilot ${sid || pidOf(tok)}`);
    return refuse(c, banMsg(ban), ban);
  }
  if (!tok) tok = newPilot(cleanName(m.callsign) || sname || 'Pilot', m.lo);
  const p = DB.players[tok];
  if (A) p.named = !!A.named;
  if (sid && !p.steam) {
    p.steam = sid;
    DB.steam[sid] = tok;
    if (A) A.steam = sid;
    log(`pilot ${pidOf(tok)} linked to Steam ${sid}`);
  }
  if (sid) p.steamName = sname || p.steamName;
  if (
    testerGrantsOpen &&
    A?.tester &&
    sid &&
    sid === p.steam &&
    DB.steam[sid] === tok &&
    (!A.steam || A.steam === sid)
  ) {
    A.steam = sid;
    A.testerPlaytestApp = playtestId;
  }
  PROG.awardCosmetics(p);
  save(tok); // not in play yet: c.tok is set below
  for (const o of conns)
    if (o !== c && o.tok === tok) {
      if (o.match) o.match.leave(o, 'replaced');
      unqueue(o);
      partyLeave(o);
      o.tok = null;
      o.prof = null;
      refuse(o, 'You signed in from another window or computer, so this one was closed.');
    }
  c.tok = tok;
  c.prof = p;
  c.steam = sid;
  const welcomePid = pidOf(tok);
  mmoPidToTok.set(welcomePid, tok);
  ensureProgression(p);
  ensureGear(p);
  ensureHealing(p);
  send(c, {
    t: 'welcome',
    pilotResume: (NATIVE.allows(c.native, 'setPilot') && hasPilotToReclaim(c)) || undefined,
    protocol: c.native || undefined,
    chatDisabled: !chatAllowed(c),
    token: A ? null : tok,
    acct: A ? ACC.pub(A) : null,
    liveryCatalog: [...ACC.TESTER_LIVERIES, ...ACC.SKILL_LIVERIES],
    pid: welcomePid,
    prof: pubProf(p),
    progression: progressionSnapshot(p),
    gear: gearSnapshot(p),
    healing: healingSnapshot(p),
    todo: DB.todo,
    online: conns.size,
    b: build(),
    steam: sid ? { ok: true, name: sname || p.steamName || '' } : m.steam ? { ok: false, err: serr } : null,
  });
  send(c, { t: 'guild', ...guildService.getClientSnapshot(welcomePid) });
  send(c, { t: 'quests', ...questEngine.buildClientSnapshot(welcomePid) });
  sendBio(c);
  mmoSendWorldEventSnapshot(c, c.match && c.match.sector ? c.match.sector : 'haven');
  reconcileTesterLiveries(A);
}

// ---------- flood control: a token bucket per connection; normal play sends ~32 messages a second
const RATE = 120,
  BURST = 240;
function allow(c) {
  const now = Date.now();
  c.bk = Math.min(BURST, (c.bk === undefined ? BURST : c.bk) + ((now - (c.bkT || now)) / 1000) * RATE);
  c.bkT = now;
  if (c.bk >= 1) {
    c.bk -= 1;
    return true;
  }
  c.drops = (c.drops || 0) + 1;
  if (c.drops % 200 === 1) log(`rate limit: ${c.tok ? pidOf(c.tok) : 'unknown'} dropped ${c.drops} messages`);
  if (c.drops > 2000 && !c.flooded) {
    c.flooded = true;
    log(`flood: closing ${c.tok ? pidOf(c.tok) : 'unknown'}`);
    try {
      c.ws.close(4008, 'flood');
    } catch (e) {}
  }
  return false;
}
wss.on('connection', (ws, req) => {
  const acct = ACCOUNTS ? ACC.account(req) : null;
  if (!acct && !SITE.authed(req)) {
    try {
      ws.send(JSON.stringify({ t: 'refused', msg: 'Please sign in with your QUB3 account to fly.' }));
    } catch (e) {}
    setTimeout(() => {
      try {
        ws.close(4003, 'refused');
      } catch (e) {}
    }, 300);
    return;
  }
  const gateTester = SITE.tester && SITE.tester.fromReq(req);
  const c = {
    ws,
    tok: null,
    prof: null,
    match: null,
    ship: null,
    alive: true,
    pref: 'any',
    testerId: gateTester && gateTester.id,
    chatDisabled: !!(gateTester && gateTester.chatDisabled),
    acct,
    sess: acct ? ACC.sessionKey(req) : null,
    monitorStart: Date.now(),
  };
  conns.add(c);
  if (acct && SITE.tester && SITE.tester.startSession) SITE.tester.startSession(req, acct.tester, acct.user); // playtime: logged per account, under the tester password that opened it
  ws.on('pong', () => (c.alive = true));
  ws.on('message', raw => {
    if (!allow(c)) return;
    let m;
    try {
      m = JSON.parse(raw);
    } catch (e) {
      return;
    }
    if (!m || typeof m.t !== 'string') return;
    const run = () => {
      try {
        handle(c, m);
      } catch (e) {
        log('handler error', m.t, e.stack);
      }
    };
    if (LAG_MS) setTimeout(run, LAG_MS);
    else run();
  });
  ws.on('close', () => {
    store.touch(c.tok); // changes made while connected are saved even if the next write comes after this
    conns.delete(c);
    unqueue(c);
    if (c.tok) {
      const pid = pidOf(c.tok);
      const activeTrade = tradeManager.getPilotTrade(pid);
      if (activeTrade) {
        const cancelRes = tradeManager.cancelTrade(activeTrade.id, pid, 'pilot_disconnected');
        if (cancelRes.ok) mmoPushDirectTrade(cancelRes.trade, { op: 'cancel' });
      }
    }
    if (c.match) c.match.leave(c, 'disconnect');
    partyLeave(c);
  });
});
// Station correlation (native 'station-correlation' only): every reply sent while a station command is
// handled carries its client id as `cid`, then a final {t:'cdone',cid} marks the command finished.
function handle(c, m) {
  if (
    !c.native ||
    !NATIVE.correlation(c.native) ||
    !(NATIVE.serviceOperations.has(m.t) || NATIVE.marketOperations.has(m.t) || NATIVE.pilotOperations.has(m.t))
  )
    return handleCommand(c, m);
  const cid = NATIVE.commandId(m.cid);
  if (cid === undefined)
    return send(c, { t: 'note', msg: 'Station command needs a valid command id.', err: 'bad-cid', op: m.t });
  c.cid = cid;
  let failed = false;
  try {
    return handleCommand(c, m);
  } catch (e) {
    failed = true;
    throw e;
  } finally {
    c.cid = undefined;
    send(c, { t: 'cdone', cid, ...(failed ? { err: true } : {}) });
  }
}
function handleCommand(c, m) {
  if (m.t === 'ping') return send(c, { t: 'pong', c: m.c });
  if (m.t === 'hello') {
    if (c.prof || c.helloing || c.refused) return;
    c.helloing = true;
    hello(c, m)
      .catch(e => log('hello error', e.stack))
      .finally(() => (c.helloing = false));
    return;
  }
  if (!c.prof) return;
  if (c.match?.gardenOwner && !ownsGarden(c, c.match)) return;
  if (NATIVE.pilotOperations.has(m.t)) return pilotStyleCommand(c, m);
  // Additive native capabilities only. Combat 1.4 is input-only; respawn stays server-timed.
  const isMmoOp =
    m.t === 'guild' ||
    m.t === 'quest' ||
    m.t === 'worldEvent' ||
    m.t === 'contract' ||
    m.t === 'starmap' ||
    m.t === 'roles' ||
    m.t === 'directTrade' ||
    m.t === 'inspect' ||
    m.t === 'mmoChat' ||
    m.t === 'progression' ||
    m.t === 'gear' ||
    m.t === 'healing' ||
    m.t === 'bio' ||
    m.t === 'metaEvent' ||
    m.t === 'wvw' ||
    m.t === 'instances' ||
    m.t === 'instance' ||
    m.t === 'gearExchange' ||
    m.t === 'guildHall' ||
    m.t === 'mmoLeaderboard';
  if (c.native && !isMmoOp && !(m.t === 'tp' && TESTHOOK) && !NATIVE.allows(c.native, m.t))
    return send(c, { t: 'note', msg: 'This native preview supports Hub flight only, plus negotiated Hub services.' });
  if (NATIVE.marketOperations.has(m.t)) {
    if (!dockedAtHub(c) || !currentPilot(c)) {
      c.dockQuote = null;
      return send(c, {
        t: 'dockMarket',
        op: m.t === 'dockQuote' ? 'quote' : 'trade',
        ok: false,
        msg: 'Dock on the Hub ring with your current pilot.',
      });
    }
    const response = hubMarket(c, m);
    if (m.t === 'dockTrade') {
      if (response.ok) refreshCosmetics(c.prof, c.tok);
      send(c, cgMsg(c.prof));
    }
    return send(c, response);
  }
  const plottingRoute =
    m.t === 'workshopItem' && m.action === 'plot' && m.item === 'wreckLead' && c.match?.sector && c.ship?.alive;
  if (c.native && NATIVE.serviceOperations.has(m.t) && !plottingRoute && !dockedAtHub(c))
    return send(c, { t: 'note', msg: 'Dock on the Hub ring to use station services.' });
  const p = c.prof,
    prof = () => send(c, { t: 'prof', prof: pubProf(p) });

  // ---------- MMO handlers: Guilds, Wizard's Vault Quests & Dynamic World Events
  if (m.t === 'guild') {
    if (!allowMmo(c)) return send(c, { t: 'guild', ok: false, error: 'RATE_LIMITED', msg: 'Slow down a moment.' });
    const pid = pidOf(c.tok);
    mmoPidToTok.set(pid, c.tok);
    const op = typeof m.op === 'string' ? m.op : 'snapshot';
    try {
      if (op === 'snapshot') {
        return send(c, { t: 'guild', ok: true, op, ...guildService.getClientSnapshot(pid) });
      }
      if (op === 'create') {
        const g = guildService.create(pid, p.callsign, {
          name: m.name,
          tag: m.tag,
          crestColor: m.crestColor !== undefined ? m.crestColor : m.crest,
          motd: m.motd,
        });
        prof();
        if (c.match && c.ship) c.match.cargo(c.ship);
        send(c, { t: 'guild', ok: true, op, ...guildService.getClientSnapshot(pid) });
        return send(c, { t: 'note', msg: `Guild [${g.tag}] ${g.name} founded!` });
      }
      if (op === 'invite') {
        let targetPid = typeof m.targetPilotId === 'string' ? m.targetPilotId.trim() : '';
        let targetCallsign = typeof m.targetCallsign === 'string' ? m.targetCallsign.trim() : '';
        if (!targetPid && typeof m.callsign === 'string' && m.callsign.trim()) {
          const matches = findPilots(m.callsign.trim());
          if (matches.length === 1) {
            targetPid = pidOf(matches[0]);
            targetCallsign = DB.players[matches[0]].callsign || targetPid;
          }
        }
        if (!targetPid && typeof m.target === 'string' && m.target.trim()) {
          const matches = findPilots(m.target.trim());
          if (matches.length === 1) {
            targetPid = pidOf(matches[0]);
            targetCallsign = DB.players[matches[0]].callsign || targetPid;
          } else {
            targetPid = m.target.trim();
          }
        }
        const inv = guildService.invite(pid, targetPid, targetCallsign);
        send(c, { t: 'guild', ok: true, op, invite: inv, ...guildService.getClientSnapshot(pid) });
        for (const tc of mmoConnsByPid(targetPid)) {
          send(tc, { t: 'guild', ...guildService.getClientSnapshot(targetPid) });
          send(tc, { t: 'note', msg: `Guild invite from [${inv.guildTag}] ${inv.guildName}.` });
        }
        return;
      }
      if (op === 'accept') {
        const g = guildService.accept(pid, typeof m.guildId === 'string' ? m.guildId : '', p.callsign);
        mmoSendGuildSnapshotToMembers(g.id, [pid]);
        return send(c, { t: 'note', msg: `Joined guild [${g.tag}] ${g.name}.` });
      }
      if (op === 'decline') {
        const res = guildService.decline(pid, typeof m.guildId === 'string' ? m.guildId : '');
        return send(c, { t: 'guild', ok: true, op, result: res, ...guildService.getClientSnapshot(pid) });
      }
      if (op === 'leave') {
        const prev = guildService.getGuildByPilot(pid);
        const res = guildService.leave(pid);
        mmoSendGuildSnapshotToMembers(res.disbanded ? null : res.guildId, [
          pid,
          ...(prev ? Object.keys(prev.members) : []),
        ]);
        return send(c, { t: 'note', msg: res.disbanded ? 'Guild disbanded.' : 'You left the guild.' });
      }
      if (op === 'kick') {
        const targetPid = typeof m.targetPilotId === 'string' ? m.targetPilotId.trim() : String(m.target || '').trim();
        const g = guildService.kick(pid, targetPid);
        mmoSendGuildSnapshotToMembers(g.id, [targetPid]);
        for (const tc of mmoConnsByPid(targetPid)) {
          send(tc, { t: 'note', msg: `You were removed from [${g.tag}] ${g.name}.` });
        }
        return;
      }
      if (op === 'promote') {
        const targetPid = typeof m.targetPilotId === 'string' ? m.targetPilotId.trim() : String(m.target || '').trim();
        const g = guildService.promote(pid, targetPid);
        return mmoSendGuildSnapshotToMembers(g.id);
      }
      if (op === 'demote') {
        const targetPid = typeof m.targetPilotId === 'string' ? m.targetPilotId.trim() : String(m.target || '').trim();
        const g = guildService.demote(pid, targetPid);
        return mmoSendGuildSnapshotToMembers(g.id);
      }
      if (op === 'motd') {
        const g = guildService.setMotd(pid, m.motd);
        return mmoSendGuildSnapshotToMembers(g.id);
      }
      if (op === 'disband') {
        const prev = guildService.getGuildByPilot(pid);
        const memberPids = prev ? Object.keys(prev.members) : [pid];
        guildService.disband(pid);
        mmoSendGuildSnapshotToMembers(null, memberPids);
        return send(c, { t: 'note', msg: 'Guild disbanded.' });
      }
      if (op === 'depositCredits') {
        const amount = Number(m.amount);
        const res = guildService.depositCredits(pid, amount);
        prof();
        if (c.match && c.ship) c.match.cargo(c.ship);
        const g = guildService.getGuildByPilot(pid);
        mmoSendGuildSnapshotToMembers(g && g.id, [pid]);
        return send(c, { t: 'guild', ok: true, op, result: res, ...guildService.getClientSnapshot(pid) });
      }
      if (op === 'withdrawCredits') {
        const amount = Number(m.amount);
        const res = guildService.withdrawCredits(pid, amount);
        prof();
        if (c.match && c.ship) c.match.cargo(c.ship);
        const g = guildService.getGuildByPilot(pid);
        mmoSendGuildSnapshotToMembers(g && g.id, [pid]);
        return send(c, { t: 'guild', ok: true, op, result: res, ...guildService.getClientSnapshot(pid) });
      }
      if (op === 'depositItem') {
        const itemId = typeof m.itemId === 'string' ? m.itemId.trim() : typeof m.item === 'string' ? m.item.trim() : '';
        const qty = m.qty === undefined ? 1 : Number(m.qty);
        const res = guildService.depositItem(pid, {
          itemId,
          name: itemName(itemId),
          kind: typeof m.kind === 'string' ? m.kind : 'cargo',
          qty,
        });
        prof();
        if (c.match && c.ship) c.match.cargo(c.ship);
        const g = guildService.getGuildByPilot(pid);
        mmoSendGuildSnapshotToMembers(g && g.id, [pid]);
        return send(c, { t: 'guild', ok: true, op, result: res, ...guildService.getClientSnapshot(pid) });
      }
      if (op === 'withdrawItem') {
        const itemId = typeof m.itemId === 'string' ? m.itemId.trim() : typeof m.item === 'string' ? m.item.trim() : '';
        const qty = m.qty === undefined ? 1 : Number(m.qty);
        const res = guildService.withdrawItem(pid, itemId, qty);
        prof();
        if (c.match && c.ship) c.match.cargo(c.ship);
        const g = guildService.getGuildByPilot(pid);
        mmoSendGuildSnapshotToMembers(g && g.id, [pid]);
        return send(c, { t: 'guild', ok: true, op, result: res, ...guildService.getClientSnapshot(pid) });
      }
      if (op === 'chat') {
        if (!chatAllowed(c))
          return send(c, {
            t: 'guild',
            ok: false,
            op,
            error: 'CHAT_DISABLED',
            msg: 'Chat is unavailable for this account.',
          });
        const msg = guildService.postChat(pid, m.text !== undefined ? m.text : m.msg);
        const g = guildService.getGuildByPilot(pid);
        if (g) {
          const payload = { t: 'guildChat', guildId: g.id, tag: g.tag, msg };
          for (const memberPid of Object.keys(g.members)) {
            for (const mc of mmoConnsByPid(memberPid)) send(mc, payload);
          }
        }
        return;
      }
      return send(c, { t: 'guild', ok: false, op, error: 'UNKNOWN_OP', msg: `Unknown guild op: ${op}` });
    } catch (err) {
      const code = err instanceof GuildError ? err.code : 'GUILD_ERROR';
      return send(c, {
        t: 'guild',
        ok: false,
        op,
        error: code,
        msg: err && err.message ? err.message : 'Guild operation failed.',
        ...guildService.getClientSnapshot(pid),
      });
    }
  }

  if (m.t === 'quest') {
    if (!allowMmo(c)) return send(c, { t: 'quests', ok: false, error: 'RATE_LIMITED', msg: 'Slow down a moment.' });
    const pid = pidOf(c.tok);
    mmoPidToTok.set(pid, c.tok);
    const op = typeof m.op === 'string' ? m.op : 'snapshot';
    const id = typeof m.id === 'string' ? m.id.trim() : '';
    try {
      if (op === 'snapshot') {
        return send(c, { t: 'quests', ok: true, op, ...questEngine.buildClientSnapshot(pid) });
      }
      if (op === 'claim') {
        const res = questEngine.claimQuest(pid, id);
        if (res.ok) {
          p.credits += res.rewardCredits;
          ledger(c.tok, 'quest_claim', { questId: res.questId, cr: res.rewardCredits, tokens: res.rewardTokens });
          save(c.tok);
          prof();
          if (c.match && c.ship) c.match.cargo(c.ship);
          const isWeekly = typeof res.questId === 'string' && res.questId.startsWith('weekly_');
          awardPilotXp(c, isWeekly ? 250 : 100, 'quest');
        }
        return send(c, { t: 'quests', ok: res.ok, op, result: res, ...questEngine.buildClientSnapshot(pid) });
      }
      if (op === 'buy') {
        const res = questEngine.purchaseShopItem(pid, id);
        return send(c, { t: 'quests', ok: res.ok, op, result: res, ...questEngine.buildClientSnapshot(pid) });
      }
      if (op === 'activateBoon') {
        const res = questEngine.activateBoon(pid, id);
        return send(c, { t: 'quests', ok: res.ok, op, result: res, ...questEngine.buildClientSnapshot(pid) });
      }
      if (op === 'useItem') {
        const M = c.match;
        const s = c.ship;
        const inCombat = !!(M && s && M.t - (s.lastHit || -99) < 8);
        const res = questEngine.useConsumable(pid, id, {
          inCombat,
          hull: s ? s.hp : 0,
          maxHull: s && s.st ? s.st.hp : 0,
        });
        if (res.ok) {
          if (id === 'item_nanites' && s && s.alive && s.st) {
            const heal = Math.round(s.st.hp * 0.5);
            s.hp = Math.min(s.st.hp, s.hp + heal);
            send(c, { t: 'note', msg: `Instant Hull Nanites restored +${heal} hull.` });
          } else if (id === 'item_warp_core') {
            if (M && M.sector && M.sector !== 'hub' && s && s.alive) {
              M.jump(s, 'hub');
              send(c, { t: 'note', msg: 'Emergency Hub Recall engaged — warped to Hub.' });
            } else {
              send(c, { t: 'note', msg: 'Emergency Hub Recall cycled (already in Hub).' });
            }
          } else if (id === 'item_rare_crate') {
            send(c, {
              t: 'note',
              msg: `Exotic Bait Crate opened: +${res.effect.grantedCharges} rare bait charges (${res.effect.rareBaitCharges} total).`,
            });
          } else if (id === 'item_deep_probe') {
            let rockMsg = 'no rich asteroid detected';
            let cloudMsg = 'no gas cloud detected';
            if (M && s) {
              if (Array.isArray(M.field) && M.field.length) {
                let bestRock = null;
                let bestDist = Infinity;
                for (const a of M.field) {
                  if (!a || !a.c) continue;
                  const d = a.c.distanceTo(s.pos);
                  if (d < bestDist) {
                    bestDist = d;
                    bestRock = a;
                  }
                }
                if (bestRock) rockMsg = `rich asteroid at ${Math.round(bestDist)} m`;
              }
              if (Array.isArray(M.clouds) && M.clouds.length) {
                let bestCloud = null;
                let bestDist = Infinity;
                for (const cl of M.clouds) {
                  const cp = cl && (cl.p || cl.c);
                  if (!cp) continue;
                  const d = typeof cp.distanceTo === 'function' ? cp.distanceTo(s.pos) : Infinity;
                  if (d < bestDist) {
                    bestDist = d;
                    bestCloud = cl;
                  }
                }
                if (bestCloud) {
                  const gas = BIO.gasForCloud(M.sector, bestCloud.id);
                  cloudMsg = `${gas?.name || 'Gas cloud'} at ${Math.round(bestDist)} m`;
                }
              }
            }
            send(c, { t: 'note', msg: `Deep-Scan Probe: ${rockMsg}; ${cloudMsg}.` });
          }
        }
        return send(c, { t: 'quests', ok: res.ok, op, result: res, ...questEngine.buildClientSnapshot(pid) });
      }
      return send(c, { t: 'quests', ok: false, op, error: 'UNKNOWN_OP', msg: `Unknown quest op: ${op}` });
    } catch (err) {
      return send(c, {
        t: 'quests',
        ok: false,
        op,
        error: 'QUEST_ERROR',
        msg: err && err.message ? err.message : 'Quest operation failed.',
      });
    }
  }

  if (m.t === 'progression') {
    if (!allowMmo(c))
      return send(c, { t: 'progression', ok: false, error: 'RATE_LIMITED', msg: 'Slow down a moment.' });
    const op = typeof m.op === 'string' ? m.op : 'snapshot';
    try {
      ensureProgression(p);
      if (op === 'snapshot') {
        return send(c, { t: 'progression', ok: true, op, progression: progressionSnapshot(p) });
      }
      if (op === 'alloc') {
        const res = allocateStatPoint(p, m.stat, m.amount);
        if (res.ok) {
          if (c.match && c.match.sector && c.ship) {
            c.match.refit(c.ship);
            c.ship.hp = Math.min(c.ship.hp, c.ship.st.hp);
            c.ship.sh = Math.min(c.ship.sh, c.ship.st.sh);
          }
          save(c.tok);
          send(c, { t: 'gear', ok: true, op: 'snapshot', gear: gearSnapshot(p) });
        }
        return send(c, {
          t: 'progression',
          ok: res.ok,
          op,
          progression: progressionSnapshot(p),
          ...(res.ok ? { notice: `+${res.amount} ${res.stat.toUpperCase()} allocated.` } : { error: res.error }),
        });
      }
      if (op === 'resetStats') {
        const res = resetStatPoints(p);
        if (res.ok) {
          if (c.match && c.match.sector && c.ship) {
            c.match.refit(c.ship);
            c.ship.hp = Math.min(c.ship.hp, c.ship.st.hp);
            c.ship.sh = Math.min(c.ship.sh, c.ship.st.sh);
          }
          save(c.tok);
          prof();
          send(c, { t: 'gear', ok: true, op: 'snapshot', gear: gearSnapshot(p) });
        }
        return send(c, {
          t: 'progression',
          ok: res.ok,
          op,
          progression: progressionSnapshot(p),
          ...(res.ok ? { notice: `Stat points reset (-${res.cost} cr).` } : { error: res.error }),
        });
      }
      return send(c, { t: 'progression', ok: false, op, error: 'UNKNOWN_OP' });
    } catch (err) {
      return send(c, {
        t: 'progression',
        ok: false,
        op,
        error: err && err.message ? err.message : 'PROGRESSION_ERROR',
      });
    }
  }

  if (m.t === 'gear') {
    if (!allowMmo(c)) return send(c, { t: 'gear', ok: false, error: 'RATE_LIMITED', msg: 'Slow down a moment.' });
    const op = typeof m.op === 'string' ? m.op : 'snapshot';
    try {
      ensureProgression(p);
      ensureGear(p);
      if (op === 'snapshot') {
        return send(c, { t: 'gear', ok: true, op, gear: gearSnapshot(p) });
      }
      if (op === 'equip') {
        const res = equipGear(p, m.itemId);
        if (res.ok) {
          const eqWep = res.gear && res.gear.equipped && res.gear.equipped.weapon;
          if (
            eqWep &&
            eqWep.id === m.itemId &&
            eqWep.weaponFamily &&
            S.WEAPONS[eqWep.weaponFamily] &&
            p.lo &&
            p.lo.wep !== eqWep.weaponFamily
          ) {
            if (!p.owned.wep.includes(eqWep.weaponFamily)) p.owned.wep.push(eqWep.weaponFamily);
            p.lo.wep = eqWep.weaponFamily;
            if (p.los && p.los[p.lo.hull]) p.los[p.lo.hull].wep = eqWep.weaponFamily;
          }
          if (c.match && c.match.sector && c.ship) {
            c.match.reship ? c.match.reship(c.ship) : c.match.refit(c.ship);
            c.ship.hp = Math.min(c.ship.hp, c.ship.st.hp);
            c.ship.sh = Math.min(c.ship.sh, c.ship.st.sh);
          }
          save(c.tok);
          prof();
        }
        return send(c, {
          t: 'gear',
          ok: res.ok,
          op,
          gear: gearSnapshot(p),
          ...(res.ok ? { notice: 'Gear equipped. Previous item returned to vault.' } : { error: res.error }),
        });
      }
      if (op === 'unequip') {
        const res = unequipSlot(p, m.slot);
        if (res.ok) {
          if (c.match && c.match.sector && c.ship) {
            c.match.refit(c.ship);
            c.ship.hp = Math.min(c.ship.hp, c.ship.st.hp);
            c.ship.sh = Math.min(c.ship.sh, c.ship.st.sh);
          }
          save(c.tok);
        }
        return send(c, {
          t: 'gear',
          ok: res.ok,
          op,
          gear: gearSnapshot(p),
          ...(res.ok ? { notice: `Unequipped ${m.slot}.` } : { error: res.error }),
        });
      }
      if (op === 'salvage') {
        const res = salvageGear(p, m.itemId);
        if (res.ok) {
          if (res.novaTokens > 0) {
            questEngine.grantTokens(pidOf(c.tok), res.novaTokens);
            send(c, { t: 'quests', ...questEngine.buildClientSnapshot(pidOf(c.tok)) });
          }
          ledger(c.tok, 'gear_salvage', { itemId: m.itemId, cr: res.credits, novaTokens: res.novaTokens });
          save(c.tok);
          prof();
          const notice = `Salvaged gear for +${res.credits} cr${res.novaTokens > 0 ? ` and +${res.novaTokens} Nova Token` : ''}.`;
          return send(c, {
            t: 'gear',
            ok: true,
            op,
            credits: res.credits,
            novaTokens: res.novaTokens,
            gear: gearSnapshot(p),
            notice,
          });
        }
        return send(c, { t: 'gear', ok: false, op, error: res.error, gear: gearSnapshot(p) });
      }
      return send(c, { t: 'gear', ok: false, op, error: 'UNKNOWN_OP' });
    } catch (err) {
      return send(c, {
        t: 'gear',
        ok: false,
        op,
        error: err && err.message ? err.message : 'GEAR_ERROR',
      });
    }
  }

  if (m.t === 'bio') {
    if (!allowMmo(c)) return send(c, { t: 'bio_state', ok: false, note: 'Slow down a moment.' });
    try {
      if (['cook', 'compostFish', 'eatBuff', 'sellCrop', 'useConsumable'].includes(m.action) && !currentPilot(c))
        return send(c, { t: 'bio_state', ok: false, note: 'Reconnect with your current pilot.' });
      BIO.handleBioAction(c, m, {
        S,
        send,
        save,
        cgMsg,
        cargoUsed,
        dockedAtHub,
        dockedInGarden,
        ledger,
        refreshRation: () => c.match.refreshRation(c.ship),
      });
    } catch (err) {
      send(c, { t: 'bio_state', ok: false, note: err.message || 'Bio action failed.' });
    }
    return;
  }

  if (m.t === 'healing') {
    if (!allowMmo(c)) return send(c, { t: 'healing', ok: false, error: 'RATE_LIMITED', msg: 'Slow down a moment.' });
    const op = typeof m.op === 'string' ? m.op : 'snapshot';
    try {
      ensureHealing(p);
      if (op === 'snapshot') {
        return send(c, { t: 'healing', ok: true, op, healing: healingSnapshot(p) });
      }
      if (op === 'unlock') {
        const res = unlockHealingTalent(p, m.talentId);
        if (res.ok) save(c.tok);
        return send(c, {
          t: 'healing',
          ok: res.ok,
          op,
          healing: res.snapshot,
          ...(res.ok ? { talent: res.talent, notice: `Unlocked ${res.talent.name}.` } : { error: res.error }),
        });
      }
      return send(c, { t: 'healing', ok: false, op, error: 'UNKNOWN_OP' });
    } catch (err) {
      return send(c, {
        t: 'healing',
        ok: false,
        op,
        error: err && err.message ? err.message : 'HEALING_ERROR',
      });
    }
  }

  if (m.t === 'worldEvent') {
    if (!allowMmo(c)) return send(c, { t: 'worldEvent', ok: false, error: 'RATE_LIMITED', msg: 'Slow down a moment.' });
    const pid = pidOf(c.tok);
    mmoPidToTok.set(pid, c.tok);
    const op = typeof m.op === 'string' ? m.op : 'snapshot';
    try {
      if (op === 'snapshot') {
        const sec =
          typeof m.sector === 'string' && MMO_EVENT_SECTORS.includes(m.sector)
            ? m.sector
            : c.match && c.match.sector && MMO_EVENT_SECTORS.includes(c.match.sector)
              ? c.match.sector
              : 'haven';
        const snap = worldEventDirector.snapshotForSector(sec, { pilotId: pid });
        return send(c, {
          t: 'worldEvent',
          ok: true,
          op,
          event: snap.events[0] || null,
          ...snap,
          global: worldEventDirector.snapshotGlobal({ pilotId: pid }),
        });
      }
      if (op === 'claim') {
        const eventId = typeof m.eventId === 'string' ? m.eventId.trim() : '';
        const res = worldEventDirector.claimReward(eventId, pid);
        if (!res.ok) {
          return send(c, { t: 'worldEvent', ok: false, op, eventId, error: res.error });
        }
        mmoGrantWorldEventPayout(res.payout);
        return send(c, {
          t: 'worldEvent',
          ok: true,
          op,
          eventId,
          payout: res.payout,
          global: worldEventDirector.snapshotGlobal({ pilotId: pid }),
        });
      }
      return send(c, { t: 'worldEvent', ok: false, op, error: 'UNKNOWN_OP' });
    } catch (err) {
      return send(c, { t: 'worldEvent', ok: false, op, error: err && err.message ? err.message : 'WORLD_EVENT_ERROR' });
    }
  }

  // ---------- Phases 2-5 MMO handlers: Meta-Events, WvW Crucible, Instances, Gear Exchange, Guild Hall, Seasonal Leaderboards
  if (m.t === 'metaEvent') {
    if (!allowMmo(c)) return send(c, { t: 'metaEvent', ok: false, error: 'RATE_LIMITED', msg: 'Slow down a moment.' });
    const pid = pidOf(c.tok);
    mmoPidToTok.set(pid, c.tok);
    const op = typeof m.op === 'string' ? m.op : 'snapshot';
    const reqSec = typeof m.sector === 'string' && META_SECTOR_IDS.includes(m.sector) ? m.sector : null;
    const matchSec = c.match && c.match.sector && META_SECTOR_IDS.includes(c.match.sector) ? c.match.sector : null;
    const sector = reqSec || matchSec || 'haven';
    try {
      if (op === 'snapshot') {
        return send(c, {
          t: 'metaEvent',
          ok: true,
          op,
          sector,
          meta: metaDirector.sectorSnapshot(sector),
          global: metaDirector.globalSnapshot(),
        });
      }
      if (op === 'contribute') {
        const displayName = mmoDisplayName(c.tok, p.callsign);
        const amt = Math.max(1, Number(m.amount) || 25);
        const res = metaDirector.recordContribution(sector, pid, displayName, amt, m.kind || 'combat');
        return send(c, {
          t: 'metaEvent',
          ok: !!res.ok,
          op,
          sector,
          result: res,
          meta: metaDirector.sectorSnapshot(sector),
          global: metaDirector.globalSnapshot(),
          ...(res.ok ? {} : { error: res.error }),
        });
      }
      if (op === 'damageBoss') {
        const displayName = mmoDisplayName(c.tok, p.callsign);
        const gBuffs = getPilotGuildBuffs(pid);
        const baseDmg = Math.max(1, Number(m.damage) || 500);
        const scaledDmg = Math.round(baseDmg * (gBuffs.bossDamageMult || 1));
        const res = metaDirector.damageBoss(sector, pid, displayName, scaledDmg);
        return send(c, {
          t: 'metaEvent',
          ok: !!res.ok,
          op,
          sector,
          result: res,
          meta: metaDirector.sectorSnapshot(sector),
          global: metaDirector.globalSnapshot(),
          ...(res.ok ? {} : { error: res.error }),
        });
      }
      if (op === 'start' && TESTHOOK) {
        const res = metaDirector.startMeta(sector);
        return send(c, {
          t: 'metaEvent',
          ok: !!res.ok,
          op,
          sector,
          meta: metaDirector.sectorSnapshot(sector),
          global: metaDirector.globalSnapshot(),
          ...(res.ok ? {} : { error: res.error }),
        });
      }
      return send(c, { t: 'metaEvent', ok: false, op, sector, error: 'UNKNOWN_OP' });
    } catch (err) {
      return send(c, {
        t: 'metaEvent',
        ok: false,
        op,
        sector,
        error: err && err.message ? err.message : 'META_EVENT_ERROR',
      });
    }
  }

  if (m.t === 'wvw') {
    if (!allowMmo(c)) return send(c, { t: 'wvw', ok: false, error: 'RATE_LIMITED', msg: 'Slow down a moment.' });
    const pid = pidOf(c.tok);
    mmoPidToTok.set(pid, c.tok);
    const op = typeof m.op === 'string' ? m.op : 'snapshot';
    try {
      if (op === 'snapshot') {
        return send(c, { t: 'wvw', ok: true, op, state: wvwEngine.snapshot(pid) });
      }
      if (op === 'enter') {
        const seenSolaris = new Set();
        const seenObsidian = new Set();
        for (const oc of conns) {
          if (!oc.tok) continue;
          const opid = pidOf(oc.tok);
          const pst = wvwEngine.getPilotState(opid);
          if (pst && pst.faction === 'solaris') seenSolaris.add(opid);
          else if (pst && pst.faction === 'obsidian') seenObsidian.add(opid);
        }
        const activeCounts = { solaris: seenSolaris.size, obsidian: seenObsidian.size };
        const partyId = (c.party && c.party.code) || c.partyId || null;
        const res = wvwEngine.assignBalancedTeam(pid, activeCounts, partyId);
        if (!res.ok) {
          return send(c, { t: 'wvw', ok: false, op, error: res.error, state: wvwEngine.snapshot(pid) });
        }
        const faction =
          (res.team && res.team.id) ||
          (typeof res.faction === 'string' ? res.faction : res.faction && res.faction.id) ||
          'solaris';
        const teamNum = faction === 'solaris' ? 1 : 2;
        const homeSpawn =
          faction === 'solaris'
            ? [-750 + (Math.random() - 0.5) * 80, 40, -500 + (Math.random() - 0.5) * 80]
            : [750 + (Math.random() - 0.5) * 80, 40, 500 + (Math.random() - 0.5) * 80];
        if (!c.match || c.match.sector !== 'crucible') {
          if (c.match) outOfSector(c, 'gate');
          sector('crucible').enter(c, 'wvw', homeSpawn, teamNum);
        } else if (c.ship) {
          c.ship.team = teamNum;
          c.ship.wvwFaction = faction;
          c.match.refit(c.ship);
        }
        return send(c, {
          t: 'wvw',
          ok: true,
          op,
          sector: 'crucible',
          team: teamNum,
          assignment: res,
          state: wvwEngine.snapshot(pid),
          notice: `Assigned to ${res.team.name} — Warping into The Crucible!`,
        });
      }
      if (op === 'claimTrack') {
        const tier = Math.floor(Number(m.tier));
        const res = wvwEngine.claimTrackReward(pid, tier);
        if (!res.ok) {
          return send(c, { t: 'wvw', ok: false, op, error: res.error, state: wvwEngine.snapshot(pid) });
        }
        const reward = res.reward;
        if (reward.credits > 0) p.credits += reward.credits;
        if (reward.novaTokens > 0) {
          questEngine.grantTokens(pid, reward.novaTokens);
          send(c, { t: 'quests', ...questEngine.buildClientSnapshot(pid) });
        }
        if (reward.gearBox) {
          const rolls = Math.max(1, Math.floor(Number(reward.gearBox.count) || 1));
          for (let i = 0; i < rolls; i++) {
            tryAwardLootDrop(c, 'rim', 'boss', 0.5, { guaranteedRarity: reward.gearBox.rarity || 'exotic' });
          }
        }
        ledger(c.tok, 'wvw_track_claim', { tier, cr: reward.credits || 0, tokens: reward.novaTokens || 0 });
        save(c.tok);
        prof();
        return send(c, {
          t: 'wvw',
          ok: true,
          op,
          reward,
          state: wvwEngine.snapshot(pid),
          notice: `Claimed Warfront Track Tier ${tier}: ${reward.label}!`,
        });
      }
      if (op === 'captureStep' || op === 'skirmishAction') {
        const pState = wvwEngine.getPilotState(pid);
        const faction = pState && pState.faction ? pState.faction : null;
        if (!faction) {
          return send(c, { t: 'wvw', ok: false, op, error: 'not_assigned', state: wvwEngine.snapshot(pid) });
        }
        const action = typeof m.action === 'string' ? m.action : 'capture';
        if (op === 'skirmishAction' && action === 'spawnConvoy') {
          const res = wvwEngine.spawnConvoy(m.fromDepotId || 'alpha_refinery', m.toKeepId || 'central_spire', faction);
          if (res.ok) {
            seasonalLeaderboards.recordScore('wvw_score', pid, p.callsign, mmoGuildTagOfPilot(pid), 10, 'add');
          }
          return send(c, {
            t: 'wvw',
            ok: !!res.ok,
            op,
            result: res,
            state: wvwEngine.snapshot(pid),
            ...(res.ok ? { notice: 'Supply convoy dispatched!' } : { error: res.error }),
          });
        }
        if (op === 'skirmishAction' && action === 'interceptConvoy') {
          const res = wvwEngine.interceptConvoy(m.convoyId, faction, pid);
          if (res.ok) {
            const pts = (res.warfrontPointsAwarded || 0) + (res.warfrontXpAwarded || 0);
            seasonalLeaderboards.recordScore(
              'wvw_score',
              pid,
              p.callsign,
              mmoGuildTagOfPilot(pid),
              Math.max(1, pts),
              'add',
            );
          }
          return send(c, {
            t: 'wvw',
            ok: !!res.ok,
            op,
            result: res,
            state: wvwEngine.snapshot(pid),
            ...(res.ok ? { notice: 'Enemy convoy intercepted!' } : { error: res.error }),
          });
        }
        const objectiveId = typeof m.objectiveId === 'string' && m.objectiveId ? m.objectiveId : 'central_spire';
        const delta = Math.max(
          1,
          Math.min(100, Number(m.progressDelta !== undefined ? m.progressDelta : m.delta) || 25),
        );
        const res = wvwEngine.captureStep(objectiveId, faction, pid, delta);
        if (res.ok) {
          const pts = (res.factionPointsAwarded || 0) + (res.warfrontXpAwarded || 0) || Math.round(delta);
          seasonalLeaderboards.recordScore('wvw_score', pid, p.callsign, mmoGuildTagOfPilot(pid), pts, 'add');
        }
        return send(c, {
          t: 'wvw',
          ok: !!res.ok,
          op,
          result: res,
          state: wvwEngine.snapshot(pid),
          ...(res.ok ? (res.flipped ? { notice: `Objective ${objectiveId} captured!` } : {}) : { error: res.error }),
        });
      }
      return send(c, { t: 'wvw', ok: false, op, error: 'UNKNOWN_OP', state: wvwEngine.snapshot(pid) });
    } catch (err) {
      return send(c, { t: 'wvw', ok: false, op, error: err && err.message ? err.message : 'WVW_ERROR' });
    }
  }

  if (m.t === 'instances' || m.t === 'instance') {
    const replyType = m.t;
    if (!allowMmo(c)) return send(c, { t: replyType, ok: false, error: 'RATE_LIMITED', msg: 'Slow down a moment.' });
    const pid = pidOf(c.tok);
    mmoPidToTok.set(pid, c.tok);
    const op = (typeof m.op === 'string' && m.op) || (typeof m.action === 'string' && m.action) || 'list';
    try {
      ensureProgression(p);
      ensureGear(p);
      if (op === 'list') {
        return send(c, { t: replyType, ok: true, op, action: op, data: instanceManager.listPublic(pid) });
      }
      if (op === 'deploy' || op === 'launch' || op === 'enter' || op === 'nextWing') {
        const targetId =
          (typeof m.instanceId === 'string' && m.instanceId.trim()) ||
          instanceManager.getActiveInstanceForPilot(pid)?.id ||
          '';
        let inst = targetId ? instanceManager.getInstance(targetId) : null;
        if (!inst) {
          return send(c, {
            t: replyType,
            ok: false,
            op,
            action: op,
            data: instanceManager.listPublic(pid),
            error: 'Instance not found',
          });
        }
        const isMember = Array.isArray(inst.members) && inst.members.some(mem => mem.pilotId === pid);
        if (!isMember) {
          return send(c, {
            t: replyType,
            ok: false,
            op,
            action: op,
            data: instanceManager.listPublic(pid),
            error: 'Pilot is not a member of this instance',
          });
        }
        if (inst.status === 'forming') {
          const started = instanceManager.startInstance(inst.id, pid);
          if (!started.ok) {
            return send(c, {
              t: replyType,
              ok: false,
              op,
              action: op,
              data: instanceManager.listPublic(pid),
              error: started.message || started.error,
            });
          }
          inst = started.instance;
        }
        if (inst.status !== 'active' || !inst.encounter) {
          return send(c, {
            t: replyType,
            ok: false,
            op,
            action: op,
            data: instanceManager.listPublic(pid),
            error: 'Instance has no active encounter',
          });
        }
        const strikeSec = sector('strike');
        const bossShip = strikeSec.spawnStrikeBoss(inst, inst.encounter);
        if (!c.match || c.match.sector !== 'strike') {
          if (c.match) outOfSector(c, 'gate');
          const spawnPos = [(Math.random() - 0.5) * 120, 40, -680 + (Math.random() - 0.5) * 80];
          strikeSec.enter(c, 'strike', spawnPos, 0);
        }
        const bossSummary = bossShip
          ? {
              id: bossShip.id,
              name: bossShip.name,
              hull: bossShip.bossHull,
              hp: bossShip.hp,
              maxHp: bossShip.st.hp,
              phase: bossShip.bossPhase,
              pos: { x: +bossShip.pos.x.toFixed(1), y: +bossShip.pos.y.toFixed(1), z: +bossShip.pos.z.toFixed(1) },
            }
          : null;
        return send(c, {
          t: replyType,
          ok: true,
          op,
          action: op,
          sector: 'strike',
          instance: inst,
          boss: bossSummary,
          data: instanceManager.listPublic(pid),
          notice: `Deployed to Strike Arena — Engaging ${inst.encounter.bossName || inst.encounter.name}!`,
        });
      }
      let res = null;
      let notice = null;
      if (op === 'create') {
        res = instanceManager.createListing({
          catalogId: m.catalogId,
          leaderId: pid,
          leaderName: p.callsign,
          leaderLevel: p.pilotLevel || 1,
          role: m.role,
          title: m.title,
        });
        if (res.ok) notice = `Created instance group: ${res.instance.title}`;
      } else if (op === 'join') {
        res = instanceManager.joinListing(m.instanceId, {
          pilotId: pid,
          pilotName: p.callsign,
          pilotLevel: p.pilotLevel || 1,
          role: m.role,
        });
        if (res.ok) notice = `Joined instance group: ${res.instance.title}`;
      } else if (op === 'leave') {
        res = instanceManager.leaveListing(m.instanceId, pid);
        if (res.ok) notice = 'Left instance group.';
      } else if (op === 'ready') {
        res = instanceManager.setReady(m.instanceId, pid, !!m.ready);
        if (res.ok) notice = res.ready ? 'Marked ready.' : 'Marked not ready.';
      } else if (op === 'start') {
        res = instanceManager.startInstance(m.instanceId, pid);
        if (res.ok) notice = `Instance launched: ${res.instance.catalogName}!`;
      } else if (op === 'attack') {
        const gMods = computeGearModifiers(p);
        const gBuffs = getPilotGuildBuffs(pid);
        const baseDmg = Math.max(1, Number(m.damage) || 500);
        const scaledDmg = Math.round(baseDmg * (gMods.weaponDmgMult || 1) * (gBuffs.bossDamageMult || 1));
        res = instanceManager.damageBoss(m.instanceId, pid, scaledDmg);
        if (res.ok) {
          const strikeSec = SECT['strike'];
          const liveBoss =
            strikeSec && strikeSec.ships.find(x => x.isStrikeBoss && x.alive && x.strikeInstanceId === m.instanceId);
          if (liveBoss) {
            liveBoss.hp = res.encounterCleared ? 0 : res.bossHp;
            if (res.phaseTransitions && res.phaseTransitions.length > 0 && !res.encounterCleared) {
              strikeSec.onStrikeBossPhase(liveBoss, res.phase);
            }
            if (res.encounterCleared) {
              strikeSec.despawnStrikeBoss(true);
              const clearBanner = res.instanceCompleted
                ? `★ ${res.instance.catalogName} CLEARED! Rewards distributed — fly through the Hub Return Gate [0, 60, -1650] to extract.`
                : `★ Wing Cleared! Next encounter ready: ${res.instance.encounter.name}. Deploy to engage the next wing or fly through the Hub Return Gate [0, 60, -1650].`;
              strikeSec.bcast({ t: 'note', msg: clearBanner });
            }
          }
          if (res.instanceCompleted) notice = `Instance cleared: ${res.instance.catalogName}!`;
          else if (res.encounterCleared) notice = 'Encounter cleared! Advancing to next encounter.';
        }
      } else {
        return send(c, {
          t: replyType,
          ok: false,
          op,
          action: op,
          data: instanceManager.listPublic(pid),
          error: 'UNKNOWN_OP',
        });
      }
      return send(c, {
        t: replyType,
        ok: !!(res && res.ok),
        op,
        action: op,
        data: instanceManager.listPublic(pid),
        ...(res && res.instance ? { instance: res.instance } : {}),
        ...(res && res.clearResult ? { clearResult: res.clearResult } : {}),
        ...(notice ? { notice } : {}),
        ...(res && !res.ok ? { error: res.message || res.error } : {}),
      });
    } catch (err) {
      return send(c, {
        t: replyType,
        ok: false,
        op,
        action: op,
        data: instanceManager.listPublic(pid),
        error: err && err.message ? err.message : 'INSTANCE_ERROR',
      });
    }
  }

  if (m.t === 'gearExchange') {
    if (!allowMmo(c))
      return send(c, { t: 'gearExchange', ok: false, error: 'RATE_LIMITED', msg: 'Slow down a moment.' });
    const pid = pidOf(c.tok);
    mmoPidToTok.set(pid, c.tok);
    const op = typeof m.op === 'string' ? m.op : 'browse';
    try {
      ensureGear(p);
      if (op === 'browse') {
        return send(c, { t: 'gearExchange', ok: true, op, listings: gearExchange.browse(m) });
      }
      if (op === 'list') {
        const itemId = typeof m.itemId === 'string' ? m.itemId.trim() : '';
        const idx = p.gear.inventory.findIndex(it => it && it.id === itemId);
        if (idx < 0) {
          return send(c, {
            t: 'gearExchange',
            ok: false,
            op,
            error: 'Item not found in gear inventory',
            listings: gearExchange.browse(),
          });
        }
        const item = p.gear.inventory[idx];
        const price = Math.floor(Number(m.price));
        const res = gearExchange.listItem({ sellerId: pid, sellerName: p.callsign, item, price });
        if (!res.ok) {
          return send(c, { t: 'gearExchange', ok: false, op, error: res.error, listings: gearExchange.browse() });
        }
        p.gear.inventory.splice(idx, 1);
        save(c.tok);
        send(c, { t: 'gear', gear: gearSnapshot(p) });
        return send(c, {
          t: 'gearExchange',
          ok: true,
          op,
          listing: res.listing,
          listings: gearExchange.browse(),
          notice: `Listed ${item.name} for ${res.listing.price} cr.`,
        });
      }
      if (op === 'buy') {
        const res = gearExchange.buyItem({
          listingId: m.listingId,
          buyerId: pid,
          buyerCredits: p.credits,
        });
        if (!res.ok) {
          return send(c, { t: 'gearExchange', ok: false, op, error: res.error, listings: gearExchange.browse() });
        }
        p.credits -= res.price;
        p.gear.inventory.push(res.item);
        ledger(c.tok, 'gear_exchange_buy', { listingId: m.listingId, cr: -res.price, itemId: res.item.id });
        save(c.tok);

        const sellerTok = mmoTokOfPid(res.listing.sellerId);
        const sellerProf = sellerTok && DB.players[sellerTok];
        if (sellerProf) {
          sellerProf.credits += res.sellerProceeds;
          ledger(sellerTok, 'gear_exchange_sell', {
            listingId: m.listingId,
            cr: res.sellerProceeds,
            fee: res.fee,
            itemId: res.item.id,
          });
          save(sellerTok);
          for (const sc of mmoConnsByPid(res.listing.sellerId)) {
            send(sc, { t: 'prof', prof: pubProf(sellerProf) });
            send(sc, {
              t: 'note',
              msg: `Gear Exchange sold ${res.item.name} for +${res.sellerProceeds} cr (5% market fee).`,
            });
          }
        }

        send(c, { t: 'gear', gear: gearSnapshot(p) });
        prof();
        return send(c, {
          t: 'gearExchange',
          ok: true,
          op,
          purchase: res,
          listings: gearExchange.browse(),
          notice: `Purchased ${res.item.name} for ${res.price} cr.`,
        });
      }
      if (op === 'cancel') {
        const res = gearExchange.cancelListing({ listingId: m.listingId, sellerId: pid });
        if (!res.ok) {
          return send(c, { t: 'gearExchange', ok: false, op, error: res.error, listings: gearExchange.browse() });
        }
        p.gear.inventory.push(res.item);
        save(c.tok);
        send(c, { t: 'gear', gear: gearSnapshot(p) });
        return send(c, {
          t: 'gearExchange',
          ok: true,
          op,
          listings: gearExchange.browse(),
          notice: `Cancelled listing for ${res.item.name}.`,
        });
      }
      return send(c, { t: 'gearExchange', ok: false, op, error: 'UNKNOWN_OP', listings: gearExchange.browse() });
    } catch (err) {
      return send(c, {
        t: 'gearExchange',
        ok: false,
        op,
        error: err && err.message ? err.message : 'GEAR_EXCHANGE_ERROR',
      });
    }
  }

  if (m.t === 'guildHall') {
    if (!allowMmo(c)) return send(c, { t: 'guildHall', ok: false, error: 'RATE_LIMITED', msg: 'Slow down a moment.' });
    const pid = pidOf(c.tok);
    mmoPidToTok.set(pid, c.tok);
    const op = typeof m.op === 'string' ? m.op : 'snapshot';
    try {
      const guild = guildService.getGuildByPilot(pid);
      if (op === 'snapshot') {
        if (!guild) {
          return send(c, {
            t: 'guildHall',
            ok: true,
            op,
            hall: null,
            buffs: null,
            vaultCredits: 0,
            catalog: GUILD_HALL_UPGRADES,
          });
        }
        return send(c, {
          t: 'guildHall',
          ok: true,
          op,
          hall: guildHallService.getHall(guild.id),
          buffs: guildHallService.getGuildBuffs(guild.id),
          vaultCredits: guild.vault ? guild.vault.credits : 0,
          catalog: GUILD_HALL_UPGRADES,
        });
      }
      if (op === 'upgrade') {
        if (!guild) {
          return send(c, {
            t: 'guildHall',
            ok: false,
            op,
            error: 'You must be in a guild to upgrade a Guild Hall.',
            hall: null,
            buffs: null,
            catalog: GUILD_HALL_UPGRADES,
          });
        }
        const member = guild.members && guild.members[pid];
        if (!member || (member.rank !== 'leader' && member.rank !== 'officer')) {
          return send(c, {
            t: 'guildHall',
            ok: false,
            op,
            error: 'Only guild leader or officers can upgrade Guild Hall facilities.',
            hall: guildHallService.getHall(guild.id),
            buffs: guildHallService.getGuildBuffs(guild.id),
            vaultCredits: guild.vault ? guild.vault.credits : 0,
            catalog: GUILD_HALL_UPGRADES,
          });
        }
        const vaultCredits = (guild.vault && guild.vault.credits) || 0;
        const res = guildHallService.upgradeFacility(guild.id, m.facilityId, vaultCredits);
        if (!res.ok) {
          return send(c, {
            t: 'guildHall',
            ok: false,
            op,
            error: res.error,
            hall: res.hall,
            buffs: res.buffs,
            vaultCredits,
            catalog: GUILD_HALL_UPGRADES,
          });
        }
        mmoDb.transaction(tx => {
          const gRow = tx.get('guilds', guild.id);
          if (gRow && gRow.vault) {
            gRow.vault.credits = Math.max(0, (gRow.vault.credits || 0) - res.cost);
            if (!Array.isArray(gRow.vault.ledger)) gRow.vault.ledger = [];
            gRow.vault.ledger.push({
              id: `vlg_${Date.now().toString(36)}_${crypto.randomBytes(3).toString('hex')}`,
              ts: Date.now(),
              pilotId: pid,
              callsign: member.callsign,
              action: 'guild_hall_upgrade',
              facilityId: m.facilityId,
              tier: res.newTier,
              amount: res.cost,
              balanceAfter: gRow.vault.credits,
            });
            tx.set('guilds', guild.id, gRow);
            tx.appendLedger(pid, 'guild_hall_upgrade', {
              guildId: guild.id,
              facilityId: m.facilityId,
              tier: res.newTier,
              cost: res.cost,
            });
          }
        });
        seasonalLeaderboards.recordScore('guild_prestige', guild.id, guild.name, guild.tag, res.buffs.prestige, 'max');
        mmoSendGuildSnapshotToMembers(guild.id);
        const facDef = GUILD_HALL_UPGRADES[m.facilityId];
        return send(c, {
          t: 'guildHall',
          ok: true,
          op,
          hall: res.hall,
          buffs: res.buffs,
          vaultCredits: res.remainingVaultCredits,
          catalog: GUILD_HALL_UPGRADES,
          notice: `Upgraded ${facDef ? facDef.name : m.facilityId} to Tier ${res.newTier}!`,
        });
      }
      return send(c, {
        t: 'guildHall',
        ok: false,
        op,
        error: 'UNKNOWN_OP',
        catalog: GUILD_HALL_UPGRADES,
      });
    } catch (err) {
      return send(c, {
        t: 'guildHall',
        ok: false,
        op,
        error: err && err.message ? err.message : 'GUILD_HALL_ERROR',
      });
    }
  }

  if (m.t === 'mmoLeaderboard') {
    if (!allowMmo(c))
      return send(c, { t: 'mmoLeaderboard', ok: false, error: 'RATE_LIMITED', msg: 'Slow down a moment.' });
    const pid = pidOf(c.tok);
    mmoPidToTok.set(pid, c.tok);
    const op = typeof m.op === 'string' ? m.op : 'snapshot';
    try {
      ensureProgression(p);
      if (op === 'snapshot') {
        seasonalLeaderboards.recordScore(
          'pilot_level',
          pid,
          p.callsign,
          mmoGuildTagOfPilot(pid),
          p.pilotLevel || 1,
          'max',
        );
        return send(c, {
          t: 'mmoLeaderboard',
          ok: true,
          op,
          data: seasonalLeaderboards.snapshot(20),
        });
      }
      return send(c, { t: 'mmoLeaderboard', ok: false, op, error: 'UNKNOWN_OP' });
    } catch (err) {
      return send(c, {
        t: 'mmoLeaderboard',
        ok: false,
        op,
        error: err && err.message ? err.message : 'LEADERBOARD_ERROR',
      });
    }
  }

  // ---------- MMO Wave 2 handlers: Contracts & Bounties, Star Map, Co-op Roles, Social Hub 2.0
  if (m.t === 'contract') {
    if (!allowMmo(c)) return send(c, { t: 'contracts', ok: false, error: 'RATE_LIMITED', msg: 'Slow down a moment.' });
    const pid = pidOf(c.tok);
    mmoPidToTok.set(pid, c.tok);
    const op = typeof m.op === 'string' ? m.op : 'snapshot';
    const id = typeof m.id === 'string' ? m.id.trim() : typeof m.contractId === 'string' ? m.contractId.trim() : '';
    try {
      if (op === 'snapshot') {
        return send(c, { t: 'contracts', ok: true, op, ...contractBoard.snapshotBoard(pid) });
      }
      if (op === 'accept') {
        const res =
          id.startsWith('haul_') || m.kind === 'hauling'
            ? contractBoard.acceptHaulingContract(pid, id, p.callsign)
            : contractBoard.acceptNpcContract(pid, id);
        return send(c, {
          t: 'contracts',
          ok: res.ok,
          op,
          result: res,
          ...(res.ok ? {} : { error: res.error }),
          ...contractBoard.snapshotBoard(pid),
        });
      }
      if (op === 'abandon') {
        const res = contractBoard.abandonNpcContract(pid, id);
        return send(c, {
          t: 'contracts',
          ok: res.ok,
          op,
          result: res,
          ...(res.ok ? {} : { error: res.error }),
          ...contractBoard.snapshotBoard(pid),
        });
      }
      if (op === 'complete') {
        let res;
        if (id.startsWith('haul_') || m.kind === 'hauling') {
          const hc = contractBoard.getHaulingContract(id);
          if (!hc) {
            res = { ok: false, error: 'Hauling contract not found' };
          } else if (S.VAULT_KEYS.includes(hc.item) && (p.vault[hc.item] || 0) < hc.qty) {
            res = { ok: false, error: `Insufficient ${hc.item} in vault (${p.vault[hc.item] || 0}/${hc.qty})` };
          } else {
            res = contractBoard.completeHaulingContract(pid, id, { item: hc.item, qty: hc.qty });
            if (res.ok && S.VAULT_KEYS.includes(hc.item)) {
              p.vault[hc.item] = Math.max(0, (p.vault[hc.item] || 0) - hc.qty);
              ledger(c.tok, 'hauling_deliver', { contractId: id, vault: { [hc.item]: -hc.qty } });
              save(c.tok);
              prof();
              const posterTok = mmoTokOfPid(hc.posterId);
              const posterP = posterTok && DB.players[posterTok];
              if (posterP) {
                posterP.vault[hc.item] = (posterP.vault[hc.item] || 0) + hc.qty;
                ledger(posterTok, 'hauling_receive', { contractId: id, vault: { [hc.item]: hc.qty } });
                save(posterTok);
                for (const pc of mmoConnsByPid(hc.posterId)) {
                  send(pc, { t: 'prof', prof: pubProf(posterP) });
                  send(pc, {
                    t: 'note',
                    msg: `${p.callsign} delivered ${hc.qty} × ${hc.item} for your hauling contract.`,
                  });
                }
              }
            }
          }
        } else {
          res = contractBoard.completeNpcContract(pid, id);
        }
        return send(c, {
          t: 'contracts',
          ok: res.ok,
          op,
          result: res,
          ...(res.ok ? {} : { error: res.error }),
          ...contractBoard.snapshotBoard(pid),
        });
      }
      if (op === 'postHaul') {
        const item = typeof m.item === 'string' ? m.item.trim() : '';
        const qty = Number(m.qty);
        const rewardCredits = Number(m.rewardCredits !== undefined ? m.rewardCredits : m.reward);
        const deadlineMs = m.deadlineMs !== undefined ? Number(m.deadlineMs) : 24 * 60 * 60 * 1000;
        const originSector = typeof m.originSector === 'string' ? m.originSector.trim() : 'hub';
        const destSector = typeof m.destSector === 'string' ? m.destSector.trim() : 'hub';
        const res = contractBoard.postHaulingContract({
          posterId: pid,
          posterName: p.callsign,
          item,
          qty,
          rewardCredits,
          deadlineMs,
          originSector,
          destSector,
        });
        return send(c, {
          t: 'contracts',
          ok: res.ok,
          op,
          result: res,
          ...(res.ok ? {} : { error: res.error }),
          ...contractBoard.snapshotBoard(pid),
        });
      }
      if (op === 'postBounty') {
        const targetPilotId = mmoResolvePilotId(m.targetPilotId !== undefined ? m.targetPilotId : m.target, m.callsign);
        const targetTok = mmoTokOfPid(targetPilotId);
        const targetName =
          (targetTok && DB.players[targetTok] && DB.players[targetTok].callsign) ||
          (typeof m.targetName === 'string' ? m.targetName.trim() : targetPilotId);
        const rewardCredits = Number(m.rewardCredits !== undefined ? m.rewardCredits : m.reward);
        const reason = typeof m.reason === 'string' ? m.reason : '';
        const deadlineMs = m.deadlineMs !== undefined ? Number(m.deadlineMs) : 24 * 60 * 60 * 1000;
        const res = contractBoard.postBounty({
          posterId: pid,
          posterName: p.callsign,
          targetPilotId,
          targetName,
          rewardCredits,
          reason,
          deadlineMs,
        });
        return send(c, {
          t: 'contracts',
          ok: res.ok,
          op,
          result: res,
          ...(res.ok ? {} : { error: res.error }),
          ...contractBoard.snapshotBoard(pid),
        });
      }
      if (op === 'cancel') {
        const res =
          id.startsWith('bty_') || m.kind === 'bounty'
            ? contractBoard.cancelBounty(pid, id)
            : contractBoard.cancelHaulingContract(pid, id);
        return send(c, {
          t: 'contracts',
          ok: res.ok,
          op,
          result: res,
          ...(res.ok ? {} : { error: res.error }),
          ...contractBoard.snapshotBoard(pid),
        });
      }
      return send(c, { t: 'contracts', ok: false, op, error: 'UNKNOWN_OP', msg: `Unknown contract op: ${op}` });
    } catch (err) {
      return send(c, {
        t: 'contracts',
        ok: false,
        op,
        error: 'CONTRACT_ERROR',
        msg: err && err.message ? err.message : 'Contract operation failed.',
      });
    }
  }

  if (m.t === 'starmap') {
    if (!allowMmo(c)) return send(c, { t: 'starmap', ok: false, error: 'RATE_LIMITED', msg: 'Slow down a moment.' });
    const pid = pidOf(c.tok);
    mmoPidToTok.set(pid, c.tok);
    if (m.op === 'route') {
      const from = typeof m.from === 'string' ? m.from.trim() : (c.match && c.match.sector) || 'hub';
      const to = typeof m.to === 'string' ? m.to.trim() : '';
      const route = galaxy.findRoute(from, to, {
        avoidPvp: Boolean(m.avoidPvp),
        minSecurity: typeof m.minSecurity === 'number' ? m.minSecurity : undefined,
      });
      return send(c, { t: 'starmap', ok: route.ok, op: 'route', route });
    }
    const counts = {};
    for (const match of matches.values()) {
      if (!match || match.done || !match.sector) continue;
      counts[match.sector] = (counts[match.sector] || 0) + match.humans().length;
    }
    const globalSnap = worldEventDirector.snapshotGlobal({ pilotId: pid });
    const events = (globalSnap.activeEvents || []).map(ev => ({
      id: ev.id,
      sector: ev.sector,
      type: ev.archetype || ev.type || 'anomaly',
      title: ev.name || ev.title || 'Sector Event',
      endsAt: ev.endsAt,
    }));
    return send(c, { t: 'starmap', ok: true, ...galaxy.starMapSnapshot(counts, events) });
  }

  if (m.t === 'roles') {
    if (!allowMmo(c)) return send(c, { t: 'roles', ok: false, error: 'RATE_LIMITED', msg: 'Slow down a moment.' });
    const op = typeof m.op === 'string' ? m.op : 'snapshot';
    if (op === 'snapshot') {
      return send(c, { t: 'roles', ok: true, op, hulls: roles.T2_HULLS, modules: roles.SUPPORT_MODULES });
    }
    return send(c, { t: 'roles', ok: false, op, error: 'UNKNOWN_OP' });
  }

  if (m.t === 'directTrade') {
    if (!allowMmo(c))
      return send(c, { t: 'directTrade', ok: false, error: 'RATE_LIMITED', msg: 'Slow down a moment.' });
    const pid = pidOf(c.tok);
    mmoPidToTok.set(pid, c.tok);
    const op = typeof m.op === 'string' ? m.op : 'snapshot';
    try {
      if (op === 'snapshot') {
        return send(c, { t: 'directTrade', ok: true, op, trade: tradeManager.getPilotTrade(pid) });
      }
      if (op === 'propose') {
        if (!dockedAtHub(c)) {
          return send(c, {
            t: 'directTrade',
            ok: false,
            op,
            error: 'NOT_DOCKED_AT_HUB',
            msg: 'Dock at the Hub to trade.',
          });
        }
        const targetPid = mmoResolvePilotId(
          m.targetPilotId !== undefined ? m.targetPilotId : m.pid !== undefined ? m.pid : m.target,
          m.callsign,
        );
        const tc = mmoOnlineHubConn(targetPid);
        if (!tc || !dockedAtHub(tc)) {
          return send(c, {
            t: 'directTrade',
            ok: false,
            op,
            error: 'TARGET_NOT_DOCKED_AT_HUB',
            msg: 'Both pilots must be docked at the Hub to trade.',
          });
        }
        const res = tradeManager.proposeTrade(pid, targetPid);
        if (!res.ok) return send(c, { t: 'directTrade', ok: false, op, error: res.error });
        mmoPushDirectTrade(res.trade, { op });
        send(tc, { t: 'note', msg: `${p.callsign} opened a direct trade with you.` });
        return;
      }
      const existing =
        typeof m.tradeId === 'string' && m.tradeId.trim()
          ? tradeManager.getTrade(m.tradeId.trim())
          : tradeManager.getPilotTrade(pid);
      const tradeId = existing ? existing.id : '';
      if (op === 'cancel') {
        const res = tradeManager.cancelTrade(
          tradeId,
          pid,
          typeof m.reason === 'string' ? m.reason : 'cancelled_by_pilot',
        );
        if (!res.ok) return send(c, { t: 'directTrade', ok: false, op, error: res.error });
        mmoPushDirectTrade(res.trade, { op });
        return;
      }
      if (!existing) {
        return send(c, { t: 'directTrade', ok: false, op, error: 'trade_not_found' });
      }
      const [pA, pB] = existing.pilots;
      const cA = mmoOnlineHubConn(pA);
      const cB = mmoOnlineHubConn(pB);
      if (!cA || !dockedAtHub(cA) || !cB || !dockedAtHub(cB)) {
        return send(c, {
          t: 'directTrade',
          ok: false,
          op,
          error: 'NOT_DOCKED_AT_HUB',
          msg: 'Both pilots must remain docked at the Hub during direct trade.',
        });
      }
      if (op === 'offer') {
        const rawOffer = m.offer && typeof m.offer === 'object' ? m.offer : { credits: m.credits, items: m.items };
        if (rawOffer.items && typeof rawOffer.items === 'object' && !Array.isArray(rawOffer.items)) {
          for (const itemKey of Object.keys(rawOffer.items)) {
            if (!S.VAULT_KEYS.includes(itemKey)) {
              return send(c, { t: 'directTrade', ok: false, op, error: 'INVALID_ITEM', itemId: itemKey });
            }
          }
        }
        const res = tradeManager.setOffer(tradeId, pid, rawOffer);
        if (!res.ok) return send(c, { t: 'directTrade', ok: false, op, error: res.error });
        mmoPushDirectTrade(res.trade, { op });
        return;
      }
      if (op === 'lock') {
        const res = tradeManager.toggleLock(tradeId, pid);
        if (!res.ok) return send(c, { t: 'directTrade', ok: false, op, error: res.error });
        mmoPushDirectTrade(res.trade, { op, locked: res.locked });
        return;
      }
      if (op === 'confirm') {
        const tokA = mmoTokOfPid(pA);
        const tokB = mmoTokOfPid(pB);
        const profA = tokA && DB.players[tokA];
        const profB = tokB && DB.players[tokB];
        if (!profA || !profB) {
          return send(c, { t: 'directTrade', ok: false, op, error: 'missing_account' });
        }
        const accounts = {
          [pA]: { credits: profA.credits, inventory: { ...profA.vault } },
          [pB]: { credits: profB.credits, inventory: { ...profB.vault } },
        };
        const res = tradeManager.confirmTrade(tradeId, pid, accounts);
        if (!res.ok) {
          return send(c, { t: 'directTrade', ok: false, op, error: res.error, detail: res.detail, trade: res.trade });
        }
        if (res.executed) {
          profA.credits = accounts[pA].credits;
          profB.credits = accounts[pB].credits;
          for (const k of S.VAULT_KEYS) {
            profA.vault[k] = Number(accounts[pA].inventory[k]) || 0;
            profB.vault[k] = Number(accounts[pB].inventory[k]) || 0;
          }
          ledger(tokA, 'direct_trade', { tradeId, partner: pB, offer: res.trade.sides[pA].offer });
          ledger(tokB, 'direct_trade', { tradeId, partner: pA, offer: res.trade.sides[pB].offer });
          save(tokA);
          save(tokB);
          for (const rc of mmoConnsByPid(pA)) {
            send(rc, { t: 'prof', prof: pubProf(profA) });
            if (rc.match && rc.ship) rc.match.cargo(rc.ship);
          }
          for (const rc of mmoConnsByPid(pB)) {
            send(rc, { t: 'prof', prof: pubProf(profB) });
            if (rc.match && rc.ship) rc.match.cargo(rc.ship);
          }
        }
        mmoPushDirectTrade(res.trade, { op, executed: !!res.executed, waitingFor: res.waitingFor || null });
        return;
      }
      return send(c, { t: 'directTrade', ok: false, op, error: 'UNKNOWN_OP' });
    } catch (err) {
      return send(c, {
        t: 'directTrade',
        ok: false,
        op,
        error: 'DIRECT_TRADE_ERROR',
        msg: err && err.message ? err.message : 'Direct trade failed.',
      });
    }
  }

  if (m.t === 'inspect') {
    if (!allowMmo(c)) return send(c, { t: 'inspect', ok: false, error: 'RATE_LIMITED', msg: 'Slow down a moment.' });
    const selfPid = pidOf(c.tok);
    mmoPidToTok.set(selfPid, c.tok);
    const targetPid = mmoResolvePilotId(m.pid !== undefined ? m.pid : m.targetPilotId, m.callsign) || selfPid;
    const targetTok = mmoTokOfPid(targetPid);
    const tp = targetTok && DB.players[targetTok];
    if (!tp) {
      return send(c, { t: 'inspect', ok: false, pid: targetPid, error: 'PILOT_NOT_FOUND' });
    }
    const tc = mmoConnsByPid(targetPid)[0] || null;
    const g = guildService.getGuildByPilot(targetPid);
    const qSnap = questEngine.buildClientSnapshot(targetPid);
    const hullId = (tp.lo && tp.lo.hull) || 'fighter';
    const t2Def = roles.getT2Hull(hullId);
    const card = socialHub.buildInspectCard(
      {
        id: targetPid,
        callsign: tp.callsign,
        sector: (tc && tc.match && tc.match.sector) || 'hub',
        status: tc ? 'online' : 'offline',
        hull: hullId,
        role: t2Def ? t2Def.role : 'general',
        hullTier: t2Def ? t2Def.tier : 1,
        modules: tp.fit ? Object.values(tp.fit).filter(v => typeof v === 'string' && v) : [],
        skills: {
          mining: S.levelOf(tp.skills?.mining || 0),
          salvage: S.levelOf(tp.skills?.salvage || 0),
          combat: S.levelOf(tp.skills?.piloting || 0),
          engineering: S.levelOf(tp.skills?.hacking || 0),
          fishing: S.levelOf(tp.skills?.fishing || 0),
          hauling: S.levelOf(tp.skills?.hauling || 0),
        },
        stats: {
          kills: tp.kills || 0,
          deaths: tp.deaths || 0,
          minedCubes: tp.milestones?.mined || 0,
          fishCaught: Object.values(tp.flog || {}).reduce((a, b) => a + (Number(b) || 0), 0),
          playHours: (tp.playSec || 0) / 3600,
        },
      },
      g ? g.tag : null,
      qSnap.activeBoons || [],
    );
    return send(c, { t: 'inspect', ok: true, pid: targetPid, card });
  }

  if (m.t === 'mmoChat') {
    if (!allowMmo(c)) return send(c, { t: 'mmoChat', ok: false, error: 'RATE_LIMITED', msg: 'Slow down a moment.' });
    const pid = pidOf(c.tok);
    mmoPidToTok.set(pid, c.tok);
    const channel = typeof m.channel === 'string' ? m.channel.trim() : 'global';
    const g = guildService.getGuildByPilot(pid);
    const scopeId =
      channel === 'sector'
        ? (c.match && c.match.sector) || 'hub'
        : channel === 'guild'
          ? (g && g.id) || null
          : channel === 'party'
            ? (c.party && c.party.code) || null
            : null;
    if (m.op === 'history') {
      return send(c, {
        t: 'mmoChat',
        ok: true,
        op: 'history',
        channel,
        scopeId,
        messages: chatRouter.getHistory(channel, scopeId, m.limit),
      });
    }
    if (!chatAllowed(c)) {
      return send(c, {
        t: 'mmoChat',
        ok: false,
        channel,
        error: 'CHAT_DISABLED',
        msg: 'Chat is unavailable for this account.',
      });
    }
    const res = chatRouter.sendMessage({
      channel,
      senderId: pid,
      senderName: p.callsign,
      guildTag: g ? g.tag : null,
      text: m.text !== undefined ? m.text : m.msg,
      scopeId,
    });
    if (!res.ok) {
      return send(c, { t: 'mmoChat', ok: false, channel, error: res.error, retryAfterMs: res.retryAfterMs });
    }
    const payload = { t: 'mmoChat', ok: true, channel, message: res.message };
    if (channel === 'global' || channel === 'trade') {
      for (const rc of conns) if (rc.prof) send(rc, payload);
    } else if (channel === 'sector') {
      for (const rc of conns) {
        if (rc.prof && ((rc.match && rc.match.sector) || 'hub') === scopeId) send(rc, payload);
      }
    } else if (channel === 'guild' && g) {
      for (const memberPid of Object.keys(g.members)) {
        for (const rc of mmoConnsByPid(memberPid)) send(rc, payload);
      }
    } else if (channel === 'party' && c.party) {
      for (const rc of c.party.members) if (rc.prof) send(rc, payload);
    }
    return;
  }
  // every sign-in path chooses a pilot name with the account path's validation
  if (m.t === 'pname') {
    let err;
    if (c.acct) err = ACC.setName(c.acct, m.callsign);
    else {
      const n = cleanName(m.callsign);
      err = !n
        ? 'Choose a pilot name (letters, numbers, spaces, . or -).'
        : nameTaken(n, c.tok)
          ? `The pilot name ${n} is taken.`
          : null;
      if (!err) {
        p.callsign = n;
        p.named = true;
        save();
      }
    }
    send(c, { t: 'pname', ok: !err, err, acct: c.acct ? ACC.pub(c.acct) : null, prof: pubProf(p) });
    return prof();
  }
  if (m.t === 'tutoffer') {
    p.tutOffer = false;
    save();
    return prof();
  }
  if (m.t === 'tutdone') {
    // Browser's unscoped request stays original; native must bind the accepted lesson and spawn.
    if (
      c.native &&
      (!NATIVE.tutorial(c.native) ||
        !c.match ||
        !c.ship ||
        !Number.isSafeInteger(m.mid) ||
        m.mid !== c.match.id ||
        !Number.isSafeInteger(m.sp) ||
        m.sp !== c.ship.spawnN)
    )
      return send(c, { t: 'tutdone', ok: false, msg: 'Finish the tutorial first.' });
    if (!c.match || !c.match.tut || Date.now() - c.match.tutAt < TUT.min * 1000)
      return send(c, { t: 'tutdone', ok: false, msg: 'Finish the tutorial first.' });
    p.tutDone = true;
    p.tutOffer = false;
    save();
    return send(c, { t: 'tutdone', ok: true, prof: pubProf(p) });
  }
  if (['queue', 'practice', 'tutorial', 'sector', 'trial', 'duelchallenge', 'duelaccept'].includes(m.t)) {
    const block = flightBlock(c, m.t === 'tutorial');
    if (block) return send(c, { t: 'note', msg: block });
  }
  if (m.t === 'project') {
    if (m.key === null || own(S.PROJECTS, m.key)) {
      p.project.selected = m.key;
      save();
    }
    return prof();
  }
  if (m.t === 'license') {
    if (!PROJECT_REWARDS) return send(c, { t: 'note', msg: 'Project rewards are temporarily unavailable.' });
    try {
      if (PROG.claim(p, m.hull, saveNow)) {
        refreshCosmetics(p, c.tok);
        ledger(c.tok, 'license', { hull: m.hull });
      } else send(c, { t: 'note', msg: 'Complete a project and choose one unowned license hull.' });
    } catch (e) {
      log('license save failed', e.message);
      send(c, { t: 'note', msg: 'Could not save the license. Please try again.' });
    }
    return prof();
  }
  if (m.t === 'trial') {
    if (c.native && !NATIVE.trialAction(c.native, m))
      return send(c, { t: 'note', msg: 'Choose a catalog ship to start a trial.' });
    if (!['fighter', 'interceptor', 'frigate'].includes(m.hull) || inMatch(c)) return;
    if (inDrift(c)) return send(c, { t: 'note', msg: 'Return to the Hub to try a ship.' });
    if (c.party && c.party.members.size > 1)
      return send(c, { t: 'note', msg: 'Leave your party to start a private ship trial.' });
    ready(c);
    new Match([c], { mode: 'tdm', practice: true, trial: m.hull });
    return;
  }
  if (m.t === 'queue' && m.mode === 'solo') return queueSolo(c);
  if (m.t === 'duelchallenge') {
    if (!hubFree(c) || c.duel)
      return send(c, {
        t: 'note',
        msg: 'Duels need two free pilots in the Hub. Cancel your search or pending challenge first.',
      });
    const s = c.match.ships.find(s => s.id === m.id && s.human && s.human !== c),
      other = s && s.human;
    if (!hubFree(other) || other.duel) return send(c, { t: 'note', msg: 'That pilot is no longer available.' });
    if (Date.now() - (c.duelAt || 0) < 5000)
      return send(c, { t: 'note', msg: 'Wait a moment before challenging again.' });
    c.duelAt = Date.now();
    const d = { id: crypto.randomBytes(12).toString('hex'), from: c, to: other, expires: Date.now() + 30000 };
    c.duel = other.duel = d;
    for (const x of [c, other])
      send(x, {
        t: 'dueloffer',
        offer: { id: d.id, from: c.prof.callsign, to: other.prof.callsign, incoming: x === other, expires: d.expires },
      });
    return;
  }
  if (m.t === 'duelcancel') {
    if (c.duel && c.duel.id === m.id) clearDuel(c, 'Challenge declined or cancelled.');
    return;
  }
  if (m.t === 'duelaccept') {
    const d = c.duel;
    if (!d || d.to !== c || d.id !== m.id) return;
    if (Date.now() >= d.expires || !hubFree(c) || !hubFree(d.from) || d.from.match !== c.match) {
      clearDuel(c, 'Challenge is no longer available.');
      return;
    }
    const a = d.from;
    clearDuel(c);
    ready(a);
    ready(c);
    new Match([a, c], { mode: 'duel', practice: true });
    return;
  }
  if (m.t === 'name') {
    const n = cleanName(m.callsign);
    if (n && nameTaken(n, c.tok)) send(c, { t: 'note', msg: `The callsign ${n} is taken.` });
    else if (n) {
      p.callsign = n;
      save();
    }
    return prof();
  }
  if (dockServices.has(m.t) && !plottingRoute && !dockedAtHub(c))
    return send(c, { t: 'note', msg: 'Dock on the Hub ring to use station services.' });
  if (m.t === 'starter') {
    if (!p.picked && S.STARTERS.includes(m.hull)) {
      p.owned.hull = [m.hull];
      p.lo.hull = m.hull;
      p.picked = true;
      save();
    }
    return prof();
  }
  if (m.t === 'buy') {
    const cat = m.cat,
      price = own(S.PRICES, cat) && own(S.PRICES[cat], m.key);
    if (!p.owned[cat]) return prof();
    if (typeof price === 'number' && !p.owned[cat].includes(m.key) && p.credits >= price) {
      p.credits -= price;
      p.owned[cat].push(m.key);
      refreshCosmetics(p, c.tok);
      save();
      ledger(c.tok, 'buy', { cr: -price, item: cat + ':' + m.key });
    }
    return prof();
  }
  if (m.t === 'upgrade') {
    const k = m.k,
      l = p.up[k];
    if (own(S.UPGRADES, k) && Number.isInteger(l) && l < S.UP_MAX && p.credits >= S.upCost(l)) {
      const cost = S.upCost(l);
      p.credits -= cost;
      p.up[k] = l + 1;
      save();
      ledger(c.tok, 'upgrade', { cr: -cost, item: k + ':' + (l + 1) });
    }
    return prof();
  }
  if (m.t === 'equipLivery') {
    const current = pilotLivery(c);
    if (!dockedAtHub(c))
      return send(c, { t: 'liveryEquipped', id: current, error: 'Dock on the Hub ring to change your fleet livery.' });
    if (m.id !== '' && !ownsFleetLivery(c, m.id))
      return send(c, { t: 'liveryEquipped', id: current, error: 'Choose a livery you own.' });
    if (m.id !== current) {
      p.equippedLivery = m.id;
      save(c.tok);
      if (c.match && c.ship) {
        for (const ship of [c.ship, ...(c.ship.ghosts || [])]) {
          ship.livery = m.id;
          c.match.ev.push(['livery', ship.id, m.id]);
        }
      }
      partyPing(c);
    }
    return send(c, { t: 'liveryEquipped', id: m.id });
  }
  if (m.t === 'lo') {
    if (p.owned.hull.length) {
      let lo = S.cleanLo(m.lo);
      if (m.lo?.trail === undefined) lo.trail = p.lo.trail;
      if (lo.hull !== p.lo.hull) Object.assign(lo, { gearPaint: S.DEFLO.gearPaint }, p.los[lo.hull]);
      const next = S.ownedLo(lo, p.owned, p.cosmetics, p.finishes);
      if (
        next.hull !== p.lo.hull &&
        cargoUsed(p) > S.cargoCap(next.hull, p.skills.hauling, p.fit, p.mounts[next.hull])
      ) {
        send(c, { t: 'note', msg: 'Unload your cargo before switching to that smaller hull.' });
        return prof();
      }
      p.lo = next;
      p.los[p.lo.hull] = {
        wep: p.lo.wep,
        wep2: p.lo.wep2,
        shd: p.lo.shd,
        paint: p.lo.paint,
        trim: p.lo.trim,
        gearPaint: p.lo.gearPaint,
        eng: p.lo.eng,
      };
    }
    partyPing(c);
    save(); // partyPing: party mates see the new ship in their lobby
    c.match.reship(c.ship);
    return prof();
  }
  if (m.t === 'pcreate') {
    if (!c.party) {
      const pt = { code: partyCode(), leader: c, members: new Set([c]) };
      parties.set(pt.code, pt);
      c.party = pt;
    }
    return partyState(c.party);
  }
  if (m.t === 'pjoin') {
    const pt = parties.get(
      String(m.code || '')
        .toUpperCase()
        .trim(),
    );
    if (!pt) return send(c, { t: 'note', msg: 'No party with that code.' });
    if (pt === c.party) return partyState(pt);
    if (pt.members.size >= PARTY_MAX) return send(c, { t: 'note', msg: 'That party is full.' });
    partyLeave(c);
    unqueue(c);
    pt.members.add(c);
    c.party = pt;
    return partyState(pt);
  }
  if (m.t === 'pleave') {
    unqueue(c);
    return partyLeave(c);
  }
  // sector chat: everyone in the same sector sees it (the Hub is where pilots meet). Short, plain text, rate-limited.
  if (m.t === 'chat') {
    if (!chatAllowed(c)) return send(c, { t: 'note', msg: 'Chat is unavailable for this account.' });
    const M = c.match;
    if (!M || !M.sector) return;
    const now = Date.now();
    if (now - (c.chatAt || 0) < 1200) return send(c, { t: 'note', msg: 'Slow down: one message a second.' });
    const msg = String(m.msg || '')
      .replace(/[\u0000-\u001f\u007f-\u009f\u200b-\u200f\u2028-\u202e\u2066-\u2069]/g, '')
      .replace(/\s+/g, ' ')
      .trim()
      .slice(0, CHAT_MAX);
    if (!msg) return;
    c.chatAt = now;
    const out = { t: 'chat', from: mmoDisplayName(c.tok, c.prof.callsign), id: c.ship ? c.ship.id : 0, msg };
    for (const x of M.ships) if (x.human) send(x.human, out);
    log(`chat ${M.sector} ${c.prof.callsign}: ${msg}`);
    return;
  }
  // party invite: aim at a pilot in your sector and press the invite key. Creates your party if you have none.
  if (m.t === 'pinvite') {
    const M = c.match;
    if (!M || !M.sector) return;
    const now = Date.now();
    if (now - (c.invAt || 0) < 3000) return send(c, { t: 'note', msg: 'Wait a moment before inviting again.' });
    const tg = M.ships.find(x => x.human && x.id === (m.id | 0) && x.human !== c);
    if (!tg) return send(c, { t: 'note', msg: 'No pilot there to invite.' });
    const o = tg.human;
    c.invAt = now;
    if (c.party && o.party === c.party)
      return send(c, { t: 'note', msg: `${o.prof.callsign} is already in your party.` });
    if (!c.party) {
      const pt = { code: partyCode(), leader: c, members: new Set([c]) };
      parties.set(pt.code, pt);
      c.party = pt;
    }
    if (c.party.members.size >= PARTY_MAX) return send(c, { t: 'note', msg: 'Your party is full.' });
    send(o, { t: 'pinv', from: c.prof.callsign, code: c.party.code });
    send(c, { t: 'note', msg: `Party invite sent to ${o.prof.callsign}.` });
    partyState(c.party);
    return;
  }
  if ((m.t === 'practice' || m.t === 'tutorial') && inDrift(c))
    return send(c, { t: 'note', msg: 'Take the gate back to the Hub first.' });
  if (m.t === 'cancel' && soloQueue.has(c)) {
    unqueue(c);
    return send(c, { t: 'lobby', n: 0, in: 0, cancel: true });
  }
  const pt = c.party && c.party.members.size > 1 ? c.party : null;
  if (pt && (m.t === 'queue' || m.t === 'practice') && pt.leader !== c)
    return send(c, { t: 'note', msg: 'Your party leader starts matches.' });
  if (pt && (m.t === 'queue' || m.t === 'practice')) {
    const block = partyFree(pt)
      .map(x => flightBlock(x))
      .find(Boolean);
    if (block) return send(c, { t: 'note', msg: block });
  }
  if (pt && m.t === 'queue') {
    const fr = partyFree(pt);
    if (fr.length !== pt.members.size)
      return send(c, { t: 'note', msg: 'Everyone in the party has to be out of matches first.' });
    if (fr.length > PARTY_RANKED) return send(c, { t: 'note', msg: `Ranked takes parties of up to ${PARTY_RANKED}.` });
    for (const x of fr) queue(x, m.mode, pt.code);
    if (lobby.conns.size >= 10) startLobby();
    else sendLobby();
    partyState(pt);
    return;
  }
  if (pt && m.t === 'practice') {
    const fr = partyFree(pt);
    if (fr.length > PARTY_RANKED)
      return send(c, { t: 'note', msg: `Practice takes parties of up to ${PARTY_RANKED}.` });
    for (const x of fr) {
      unqueue(x);
      ready(x);
    }
    new Match(fr, { mode: ['tdm', 'dom'].includes(m.mode) ? m.mode : 'tdm', practice: true, groups: [fr] });
    partyState(pt);
    return;
  }
  if (pt && m.t === 'cancel') {
    for (const x of pt.members)
      if (lobby.conns.has(x)) {
        unqueue(x);
        send(x, { t: 'lobby', n: 0, in: 0, cancel: true });
      }
    if (!lobby.conns.size) lobby.at = 0;
    partyState(pt);
    return;
  }
  if (m.t === 'queue') return queue(c, m.mode);
  if (m.t === 'sector') {
    if (c.match) return;
    if (p.loc?.s === 'greenhouse' && !gardenClient(c)) {
      delete p.loc; // No client-side exit; return to flight without unloading or changing pods.
      save(c.tok);
    }
    if (c.native && !(c.native.minor >= 3 && c.native.features.includes('sector-travel')) && p.loc && p.loc.s !== 'hub')
      return send(c, { t: 'note', msg: 'This pilot is outside the Hub. Return using the browser client first.' });
    ready(c); // a ranked search keeps running while you fly
    const L = p.loc && own(S.SECTORS, p.loc.s) && p.loc.s !== 'crucible' && p.loc.s !== 'strike' ? p.loc : null;
    if (L?.s === 'greenhouse') return enterGarden(c, 'resume');
    delete p.loc; // left the Drift or Black Rim without the gate last time: back to that spot (or to the ship, if it's still in space)
    return L ? sector(L.s).enter(c, 'resume', L.p) : sector('hub').enter(c, 'menu');
  }
  // the station (from the menu): refine ore, craft modules, fit them for sectors
  if (m.t === 'postBook' || m.t === 'workshopItem' || m.t === 'postOrder') {
    market.expire();
    if (m.t === 'postBook') {
      c.bookQuery = {
        orderId: typeof m.orderId === 'string' ? m.orderId.slice(0, 64) : '',
        item: S.VAULT_KEYS.includes(m.item) ? m.item : '',
        side: ['buy', 'sell'].includes(m.side) ? m.side : '',
        mine: m.mine === true,
        category: typeof m.category === 'string' ? m.category.slice(0, 16) : '',
        search: typeof m.search === 'string' ? m.search.slice(0, 80) : '',
        sort: typeof m.sort === 'string' ? m.sort.slice(0, 12) : '',
        page: Number.isSafeInteger(m.page) ? m.page : 0,
      };
      send(c, { t: 'orderBook', ...market.book(c.tok, c.bookQuery) });
      flushMarketChanges();
      return;
    }
    if (m.seq !== p.tradeSeq + 1) {
      flushMarketChanges();
      return send(c, cgMsg(p));
    }
    p.tradeSeq++;
    const message = m.t === 'postOrder' ? market.act(c.tok, m) : workshopItem(c.tok, p, m);
    save(c.tok);
    send(c, { t: 'note', msg: message });
    if (!market.changed.has(c.tok)) send(c, cgMsg(p));
    flushMarketChanges();
    return;
  }
  if (m.t === 'mount') {
    if (
      (m.hull !== undefined && m.hull !== p.lo.hull) ||
      !['center', 'racks'].includes(m.hold) ||
      !['center', 'port', 'starboard'].includes(m.winch)
    )
      return send(c, { t: 'note', msg: 'Choose a valid hold and winch for your current hull.' });
    const hull = p.lo.hull,
      layout = S.mountLayout(m),
      old = p.mounts[hull] || S.DEFAULT_MOUNT;
    if (layout.hold === old.hold && layout.winch === old.winch) return send(c, cgMsg(p));
    if (cargoUsed(p) > S.cargoCap(hull, p.skills.hauling, p.fit, layout))
      return send(c, { t: 'note', msg: 'Unload at the Hub before fitting this smaller hold.' });
    p.mounts[hull] = layout;
    c.match.reship(c.ship);
    save();
    return;
  }
  if (m.t === 'refine' || m.t === 'craft' || m.t === 'fit' || m.t === 'sell') {
    const note = msg => send(c, { t: 'note', msg });
    // Once a connection uses sequence numbers it can never downgrade to legacy.
    let legacyKey;
    if (m.t === 'craft' || m.t === 'refine') {
      if (!currentPilot(c)) return note('Reconnect with your current pilot.');
      if (m.seq !== undefined) c.workshopSeq = true;
      if (c.workshopSeq) {
        if (!Number.isSafeInteger(m.seq) || m.seq !== p.tradeSeq + 1) {
          note('Workshop request out of date. Check stock and use a current client.');
          return send(c, cgMsg(p));
        }
      } else {
        const id = m.t === 'craft' ? m.item : m.r;
        if (revisedWorkshop.has(id)) return note('This recipe has changed. Review the new costs in a current client.');
        // Without a request id the same intent cannot be distinguished from retry.
        // Bound this compatibility lane per connection. Never guess a fresh sequence.
        c.legacyWorkshop ??= new Set();
        legacyKey = JSON.stringify([m.t, id, m.t === 'refine' ? m.n : 1, c.cid ?? null]);
      }
    }
    const acceptBatch = () => {
      if (!legacyKey) {
        p.tradeSeq++;
        return true;
      }
      if (c.legacyWorkshop.has(legacyKey) || c.legacyWorkshop.size >= 256) {
        note('Repeated legacy request. Check your vault and use a current client.');
        send(c, cgMsg(p));
        return false;
      }
      c.legacyWorkshop.add(legacyKey);
      return true;
    };
    if (m.t === 'refine') {
      const r = own(S.REFINE, m.r);
      if (!r) return;
      const can = m.n;
      if (!Number.isSafeInteger(can) || can < 1 || can > 10000) return note('Refine 1–10,000 whole units.');
      if (!Number.isSafeInteger(p.vault[r.from]) || p.vault[r.from] < can * r.n)
        return note(`Refining needs ${can * r.n} ${S.NAMES2[r.from]} for ${can} ${S.NAMES2[m.r]}.`);
      if (!Number.isSafeInteger(p.vault[m.r] + can) || !Number.isSafeInteger(p.skills.engineering + can * r.xp))
        return note('Refinery stock limit.');
      if (!acceptBatch()) return;
      p.vault[r.from] -= can * r.n;
      p.vault[m.r] += can;
      ledger(c.tok, 'refine', { vault: { [r.from]: -can * r.n, [m.r]: can } });
      const before = S.levelOf(p.skills.engineering);
      p.skills.engineering += can * r.xp;
      const after = S.levelOf(p.skills.engineering);
      note(
        `Refined ${can} ${S.NAMES2[m.r]} (+${can * r.xp} Engineering XP)${after > before ? ` · Engineering level ${after}!` : ''}`,
      );
    }
    if (m.t === 'craft') {
      const trail = own(S.TRAIL_RECIPES, m.item);
      const it = trail || own(S.CRAFT, m.item);
      if (!it) return;
      if (m.n !== undefined || m.qty !== undefined) return note('Craft one batch per request.');
      if (
        !trail &&
        (!Number.isSafeInteger(p.vault[m.item] + (it.yield || 1)) ||
          !Number.isSafeInteger(p.skills.engineering + it.xp))
      )
        return note('Crafting stock limit.');
      if (trail && p.owned.trails.includes(m.item)) return note(`${it.name} is already unlocked.`);
      const lv = S.levelOf(p.skills.engineering);
      if (lv < it.eng) return note(`${it.name} needs Engineering ${it.eng} (you're ${lv}).`);
      for (const [k, n] of Object.entries(it.cost))
        if (!Number.isSafeInteger(p.vault[k]) || p.vault[k] < n)
          return note(
            `${it.name} needs ${Object.entries(it.cost)
              .map(([k2, n2]) => `${n2} ${S.NAMES2[k2]}`)
              .join(', ')}.`,
          );
      if (!acceptBatch()) return;
      for (const [k, n] of Object.entries(it.cost)) p.vault[k] -= n;
      if (trail) {
        p.owned.trails.push(m.item);
        ledger(c.tok, 'craft', { item: m.item, vault: neg(it.cost) });
        save(c.tok);
        note(`Unlocked ${it.name}. Equip your trail in the Hangar.`);
        prof();
        return send(c, cgMsg(p));
      }
      p.vault[m.item] += it.yield || 1;
      MILESTONES.craft(p, it);
      if (it.slot === 'tool') PROG.event(p, 'crafted');
      ledger(c.tok, 'craft', { vault: Object.assign(neg(it.cost), { [m.item]: it.yield || 1 }) });
      const before = lv;
      p.skills.engineering += it.xp;
      const after = S.levelOf(p.skills.engineering);
      // Crafting any weapon, module, or tool (Mining Laser, Fishing Rig, Fuel Scoop) rolls a
      // random-rarity Gear Vault piece (Common -> Legendary), with odds boosted by Engineering skill!
      let craftRollNote = '';
      if (it.slot && !it.part) {
        const gearSlot =
          it.slot === 'gun' ? 'weapon' : it.fam === 'sboost' ? 'shield' : it.fam === 'armor' ? 'thruster' : 'utility';
        const wepFamMap = {
          plaser: 'laser',
          acan: 'kinetic',
          rpod: 'rocket',
          mdrv: 'mag',
          sflak: 'flak',
          pmort: 'plasma',
          aemit: 'arc',
          rgat: 'gatling',
          mbeam: 'medbeam',
        };
        const rolled = rollCraftedGear({
          craftId: m.item,
          name: it.name,
          slot: gearSlot,
          weaponFamily: it.slot === 'gun' ? it.wep || wepFamMap[it.fam] || 'laser' : null,
          toolFamily: it.slot === 'tool' ? it.fam : null,
          tier: it.tier || 1,
          engineeringLevel: lv,
        });
        const limit = craftSalvageLimit(S, it);
        if (limit !== undefined) rolled.salvageLimit = limit;
        const bonus = addLootToProfile(p, rolled);
        if (bonus.autoSalvaged) ledger(c.tok, 'craft-auto-salvage', { item: m.item, cr: bonus.credits });
        if (it.slot === 'tool') {
          if (!p.toolRarities || typeof p.toolRarities !== 'object') p.toolRarities = {};
          const prevRar = p.toolRarities[m.item] || 'common';
          if ((RARITY_RANK[rolled.rarity] ?? 0) >= (RARITY_RANK[prevRar] ?? 0)) {
            p.toolRarities[m.item] = rolled.rarity;
          }
          if (it.fam === 'scoop') {
            sendBio(c);
          }
        }
        send(c, {
          t: 'gear',
          ok: true,
          op: 'snapshot',
          gear: gearSnapshot(p),
          notice: `Rolled [${rolled.rarity.toUpperCase()}] ${rolled.name} (Eng Lv ${lv})!`,
        });
        craftRollNote = ` · Rolled [${rolled.rarity.toUpperCase()}]!`;
        if (bonus.autoSalvaged) craftRollNote += ` Bag full: salvaged for ${bonus.credits} cr.`;
        else if (limit !== undefined) craftRollNote += ` Bonus salvage capped at ${limit} cr.`;
      }
      note(
        `Crafted ${it.yield ? it.yield + ' × ' : ''}${it.name} (+${it.xp} Engineering XP)${after > before ? ` · Engineering level ${after}!` : ''}${craftRollNote}`,
      );
    }
    if (m.t === 'fit') {
      if (!S.FIT_SLOTS.includes(m.slot)) return;
      const want = m.item || null,
        it = want ? own(S.CRAFT, want) : null;
      if (want && !S.fitsSlot(it, m.slot)) return;
      const old = p.fit[m.slot] || null;
      if (want === old) return send(c, cgMsg(p));
      if (want && p.vault[want] < 1) return;
      {
        const f2 = Object.assign({}, p.fit, { [m.slot]: want });
        if (cargoUsed(p) > S.cargoCap(p.lo.hull, p.skills.hauling, f2, p.mounts[p.lo.hull]))
          return note('Unload first: that fit leaves less room than the cargo you are carrying.');
      }
      if (m.slot === 'tool' && p.bait) unloadBait(p);
      if (old) p.vault[old]++;
      if (want) p.vault[want]--;
      p.fit[m.slot] = want;
      if (want && m.slot === 'tool') PROG.event(p, 'fitted');
      if (m.slot === 'tool') sendBio(c);
      ledger(c.tok, 'fit', {
        slot: m.slot,
        vault: Object.assign(old ? { [old]: 1 } : {}, want ? { [want]: -1 } : {}),
        fitted: want,
      });
    }
    // v30: the Hub station buys fish from the vault (k: one creature, or 'all'; n: how many of it)
    if (m.t === 'sell') {
      if (!currentPilot(c)) return note('Sign in again before selling.');
      const all = m.k === 'all';
      if (!all && (!Number.isSafeInteger(m.n) || m.n < 1))
        return note('Choose a positive whole number of fish to sell.');
      const keys = all ? S.FISH_KEYS.filter(k => p.vault[k] > 0) : S.FISH_KEYS.includes(m.k) ? [m.k] : [];
      let cr = 0,
        cnt = 0;
      const mv = {};
      for (const k of keys) {
        const n = all ? p.vault[k] : Math.min(p.vault[k], Math.min(10000, m.n));
        if (!(n > 0)) continue;
        if (!Number.isSafeInteger(p.vault[k])) return note('Check the fish in your vault.');
        mv[k] = -n;
        cr += S.fishPrice(k) * n;
        cnt += n;
      }
      if (!cnt) return note('No fish in your vault to sell.');
      if (cnt > 10_000 || cr > 1_000_000) return note('Sell fewer fish at a time.');
      if (!Number.isSafeInteger(p.credits + cr)) return note('Check your credit balance before selling.');
      for (const [k, delta] of Object.entries(mv)) p.vault[k] += delta;
      p.credits += cr;
      ledger(c.tok, 'sell', { cr, vault: mv });
      note(`Sold ${cnt} ${cnt === 1 ? S.FISH[keys.find(k => mv[k])].n : 'fish'} for ${cr} cr`);
      send(c, { t: 'prof', prof: pubProf(p) });
    }
    refreshCosmetics(p, c.tok);
    if (m.t === 'fit' && c.match && c.ship) c.match.reship(c.ship);
    save(c.tok);
    return send(c, cgMsg(p));
  }
  if (m.t === 'practice' || m.t === 'tutorial') {
    if (inMatch(c)) return;
    unqueue(c);
    ready(c);
    new Match(
      [c],
      m.t === 'tutorial'
        ? { mode: 'tut', practice: true }
        : { mode: ['tdm', 'dom'].includes(m.mode) ? m.mode : 'tdm', practice: true },
    );
    return;
  }
  if (m.t === 'cancel') {
    unqueue(c);
    if (!lobby.conns.size) lobby.at = 0;
    return send(c, { t: 'lobby', n: 0, in: 0, cancel: true });
  }
  const M = c.match,
    s = c.ship;
  if (!M || !s) return;
  if (m.t === 'unstuck') {
    const say = msg => send(c, { t: 'note', msg, unstuck: true, mid: M.id });
    if (m.mid !== M.id || !currentPilot(c) || !s.alive || M.done || !M.sector)
      return say('Unstuck needs your current, living ship.');
    // A private Greenhouse already has a protected return route. Use it even
    // when the berth cannot release the ship, and retain its existing cargo flow.
    if (M.sector === 'greenhouse') {
      if (!ownsGarden(c, M)) return say('Unstuck needs your current Greenhouse.');
      say('Returning to the Hub with your cargo.');
      M.jump(s, 'hub');
      return;
    }
    if (M.cfg.pvp || M.ffa || M.teamWarfront || ['rim', 'crucible', 'strike'].includes(M.sector))
      return say('Unstuck is unavailable in PvP and Warfront sectors.');
    if (!['hub', 'gravlab', 'haven', 'quarry', 'abyss', 'drift', 'foundry', 'reach'].includes(M.sector))
      return say('Unstuck is unavailable in this sector.');
    if (lobby.conns.has(c) || soloQueue.has(c) || s.race || s.fish || s.hack || s.rcB || s.rcT > 0)
      return say('Finish your current activity or match search before using Unstuck.');
    if (s.lastHit >= 0 && M.t - s.lastHit < 15)
      return say('Unstuck is unavailable for 15 seconds after taking damage.');
    if (
      s.lk ||
      s.lkTo ||
      s.lockedN > 0 ||
      s.missileIn ||
      s.fireT > 0 ||
      s.fireT2 > 0 ||
      M.ships.some(o => o !== s && o.alive && o.tgt === s && o.pos.distanceToSquared(s.pos) < 900 * 900)
    )
      return say('Unstuck is unavailable during combat.');
    if (s.vel.lengthSq() > 25 * 25) return say('Slow your ship before using Unstuck.');
    if (
      M.ships.some(
        o =>
          o !== s &&
          o.alive &&
          !o.human &&
          !o.passive &&
          !o.decoy &&
          o.team !== s.team &&
          o.pos.distanceToSquared(s.pos) < 450 * 450,
      )
    )
      return say('Unstuck is unavailable while enemies are nearby.');
    const now = Date.now();
    const wait = Number.isSafeInteger(p.unstuckAtMs) ? p.unstuckAtMs + 300000 - now : 0;
    if (wait > 0) return say(`Unstuck is ready in ${Math.ceil(wait / 1000)} seconds.`);
    if (!M.unstuck(s)) return say('No safe recovery point is available here.');
    delete p.loc; // A reconnect must not restore the position that trapped the pilot.
    p.unstuckAtMs = now;
    save(c.tok);
    return say('Ship moved to a safe entry point. Cargo and ship condition are unchanged.');
  }
  // test servers only (QUB3_TEST=1): put your own ship somewhere, or hurt it
  if (TESTHOOK && m.t === 'worldtest') {
    const b = M.ships.find(x => x.npcKind === 'dreadnought');
    if (b && m.action === 'defeat') M.damage(b, { k: 100000, hull: true }, s);
    if (b && m.action === 'respawn') b.returnAt = M.t;
    return;
  }
  if (TESTHOOK && m.t === 'tp') {
    if (vec(m.p, 3)) {
      s.pos.set(...m.p);
      s.vel.set(0, 0, 0);
      if (s.pp) s.pp.copy(s.pos);
    }
    if (vec(m.q, 4)) s.q.set(...m.q).normalize();
    if (num(m.hurt)) M.damage(s, { k: m.hurt }, null);
    return;
  }
  // the pilot read the Black Rim warning at the gate and confirmed: the spool can start
  if (m.t === 'rimok') {
    if (
      M.sector &&
      s.alive &&
      s.gateAt &&
      own(S.SECTORS, s.gateAt) &&
      S.SECTORS[s.gateAt].pvp &&
      (!c.native ||
        (c.native.minor >= 3 &&
          c.native.features.includes('sector-travel') &&
          m.mid === M.id &&
          M.gates.find(g => s.pos.distanceTo(g.p) <= S.GATE_R)?.to === s.gateAt))
    ) {
      s.rimOk = 1;
      s.spool = 0;
    }
    return;
  }
  if (m.t === 'hack') {
    if (!NATIVE.salvageAction(c.native, m, M, s)) return;
    if (M.sector && Number.isInteger(m.id)) M.hackStart(s, m.id);
    return;
  }
  if (m.t === 'hackdone') {
    if (!NATIVE.salvageAction(c.native, m, M, s)) return;
    if (M.sector) M.hackEnd(s, Array.isArray(m.clicks) ? m.clicks.slice(0, 64) : [], null);
    return;
  }
  if (m.t === 'fishx') {
    if (!NATIVE.fishingAction(c.native, m, M, s)) return;
    if (M.sector) M.fishEnd(s, 'reel');
    return;
  }
  if (m.t === 'fishTag' || m.t === 'fishKeep') {
    if (!NATIVE.fishingAction(c.native, m, M, s)) return;
    if (M.peachSites) M.peachDecision(s, m.tag, m.t === 'fishTag');
    return;
  }
  if (m.t === 'fishMark') {
    if (!NATIVE.fishingAction(c.native, m, M, s)) return;
    if (M.peachSites) M.peachMark(s, m.tag);
    return;
  }
  if (m.t === 'hackx') {
    if (!NATIVE.salvageAction(c.native, m, M, s)) return;
    if (M.sector) M.hackEnd(s, null, 'abort');
    return;
  }
  if (m.t === 'leave') {
    if (NATIVE.competitive(c.native) && (!Number.isSafeInteger(m.mid) || m.mid !== M.id)) return;
    M.leave(c, 'forfeit');
    if (M.humanOnly) return;
    return send(c, { t: 'left', prof: pubProf(p) });
  }
  if (!s.alive || M.end) return;
  if (m.t === 'in') {
    // A gate changes Match on the SAME socket, and spawn numbers/seq can repeat.
    if (c.native?.minor >= 3 && c.native.features.includes('sector-travel') && m.mid !== M.id) return;
    if (!Array.isArray(m.c) || m.sp !== s.spawnN) return;
    const cl = x => (num(x) ? S.clamp(x, -1, 1) : 0);
    for (const c of m.c.slice(0, 40)) {
      if (!Array.isArray(c) || !(s.human.native ? Number.isSafeInteger(c[0]) : num(c[0])) || c[0] <= (s.inLast || 0))
        continue;
      s.inLast = c[0];
      const fb = (s.human.native ? Number.isSafeInteger(c[8]) && c[8] >= 0 : num(c[8]))
          ? c[8] & (s.human.native ? NATIVE.inputMask(s.human.native) : 511 | S.THROTTLE_STOP_FLAG)
          : 0,
        // Native tool intent is never mining or an accidental weapon shot.
        safeFb = s.human.native
          ? NATIVE.miningFlags(s.human.native, fb, s.fb?.fish, M.sector, s.human.prof?.fit, S.CRAFT)
          : fb,
        cmd = [
          c[0],
          cl(c[1]),
          cl(c[2]),
          cl(c[3]),
          cl(c[4]),
          cl(c[5]),
          num(c[6]) ? S.clamp(c[6], S.THR_MIN, 1) : 0.8,
          s.human.native ? c[7] === true : !!c[7],
          safeFb,
        ];
      if (safeFb) {
        cmd.push(num(c[9]) ? c[9] : 0);
        for (let i = 10; i < 16; i++) cmd.push(num(c[i]) ? c[i] : 0);
      }
      s.inQ.push(cmd);
    }
    if (s.inQ.length > 90) s.inQ.splice(0, s.inQ.length - 90);
    if (
      num(m.tg) &&
      (!c.native ||
        c.native.minor < 4 ||
        (c.native.features.includes('combat-fire') && Number.isSafeInteger(m.tg) && m.tg >= 0))
    ) {
      const t = M.ships.find(x => x.id === m.tg);
      s.tgt = S.targetable(t) && t.team !== s.team ? t : null;
    }
    return;
  }
  // shots and hits are no longer reported by clients: the server fires from input commands and decides every hit
}

// ---------- loop
let last = process.hrtime.bigint();
// New fishing-line detours may use at most QUB3_ROPE_MS of each tick (default 6 ms, 0 = no cap); see fishRopeTick in shared.js.
const ROPE_MS = process.env.QUB3_ROPE_MS === undefined ? 6 : +process.env.QUB3_ROPE_MS || 0,
  ROPE_STARVE = +process.env.QUB3_ROPE_STARVE || 0.5;
setInterval(() => {
  const r = S.fishRopeStats(true);
  if (r.deferred || r.forced)
    log(
      `fishing line routing: ${r.routed} routed, ${r.deferred} deferred to a later tick, ${r.forced} forced after waiting (last 60 s)`,
    );
}, 60e3).unref();
setInterval(() => {
  const now = process.hrtime.bigint(),
    dt = Math.min(0.1, Number(now - last) / 1e9);
  last = now;
  S.fishRopeTick(ROPE_MS, ROPE_STARVE);
  for (const m of matches.values()) {
    try {
      m.step(dt);
    } catch (e) {
      log('match step error', e.stack);
      m.done = true;
      matches.delete(m.id);
      for (const s of m.ships)
        if (s.human) {
          s.human.match = null;
          s.human.ship = null;
          send(s.human, { t: 'left', error: true, prof: pubProf(DB.players[s.tok]) });
        }
    }
  }
  if (lobby.at && Date.now() >= lobby.at) startLobby();
}, TICK * 1000);
setInterval(() => {
  sendLobby();
  socialTick();
  mmoWorldEventTick();
  contractBoard.tick();
  greenhouseCutover();
}, 1000);
setInterval(() => {
  let n = 0;
  for (const c of conns) {
    if (!c.alive) {
      c.ws.terminate();
      continue;
    }
    c.alive = false;
    try {
      c.ws.ping();
    } catch (e) {}
    if (c.prof && c.match) {
      c.prof.playSec = (c.prof.playSec || 0) + 15;
      reconcileTesterLiveries(c.acct);
      n++;
    }
  }
  if (n) save();
}, 15000);
const shutdown = sig => {
  let code = 0;
  try {
    flushLedger();
  } catch (e) {
    code = 1;
    log('ledger flush failed', e.message);
  }
  try {
    if (!saveNow()) code = 1;
  } catch (e) {
    code = 1;
    log('save on ' + sig + ' failed', e.message);
  }
  try {
    mmoDb.close();
  } catch (e) {
    log('mmoDb close failed', e.message);
  }
  process.exit(code);
};
process.on('SIGTERM', () => shutdown('SIGTERM'));
process.on('SIGINT', () => shutdown('SIGINT'));
// v29: build every sector at startup. Building one on first entry froze the whole server (~1.2 s for Black Rim since v26).
{
  const t0 = Date.now();
  for (const n of Object.keys(S.SECTORS)) if (!S.SECTORS[n].privateGarden) sector(n);
  log(`sectors built at startup in ${Date.now() - t0} ms: ${Object.keys(SECT).join(', ')}`);
}
// Recover enrolled accounts after a receipt reached disk before its grant was saved.
if (testerGrantsOpen) for (const account of Object.values(DB.accounts)) reconcileTesterLiveries(account);
server.listen(PORT, HOST, () => {
  log(`QUB3 server on ${HOST}:${PORT}`);
  // Open persistent 3D Crucible Warfront sector alongside core sectors
  sector('crucible');
});

// ---------- admin API: localhost only (use admin.js inside the container)
const ADMIN_PORT = +process.env.ADMIN_PORT || 8081;
function findPilots(who) {
  who = String(who || '').trim();
  if (!who) return [];
  if (/^\d{17}$/.test(who)) {
    const t = DB.steam[who];
    return t && DB.players[t] ? [t] : [];
  }
  const byPid = Object.keys(DB.players).filter(t => pidOf(t) === who);
  if (byPid.length) return byPid;
  const q = who.toLowerCase();
  return Object.keys(DB.players).filter(
    t => (DB.players[t].callsign || '').toLowerCase() === q || (DB.players[t].steamName || '').toLowerCase() === q,
  );
}
const pilotRow = t => {
  const p = DB.players[t];
  return {
    pid: pidOf(t),
    name: p.callsign,
    steam: p.steam || null,
    steamName: p.steamName || null,
    rating: p.rating,
    matches: p.matches,
    online: [...conns].some(c => c.tok === t),
    banned: !!banOf([p.steam && 'steam:' + p.steam, 'pid:' + pidOf(t)]),
  };
};
function kick(t, msg) {
  for (const c of conns)
    if (c.tok === t) {
      if (c.match) c.match.leave(c, 'banned');
      refuse(c, msg);
    }
}
http
  .createServer((req, res) => {
    let body = '';
    req.on('data', d => {
      body += d;
      if (body.length > 1e4) req.destroy();
    });
    req.on('end', () => {
      let u;
      try {
        u = new URL(req.url, 'http://x');
      } catch (e) {
        res.writeHead(400, { 'content-type': 'application/json' });
        return res.end('{"error":"bad request"}');
      }
      const out = (code, o) => {
        res.writeHead(code, { 'content-type': 'application/json' });
        res.end(JSON.stringify(o, null, 1));
      };
      let a = {};
      try {
        a = body ? JSON.parse(body) : {};
      } catch (e) {}
      if (u.pathname === '/find') {
        const q = (u.searchParams.get('q') || '').toLowerCase();
        return out(
          200,
          Object.keys(DB.players)
            .filter(t => {
              const p = DB.players[t];
              return (
                pidOf(t) === q ||
                p.steam === q ||
                (p.callsign || '').toLowerCase().includes(q) ||
                (p.steamName || '').toLowerCase().includes(q)
              );
            })
            .slice(0, 50)
            .map(pilotRow),
        );
      }
      if (u.pathname === '/interest') return out(200, SITE.signups());
      if (u.pathname === '/pilot/rename' && req.method === 'POST') {
        const ts = findPilots(a.who);
        if (ts.length !== 1)
          return out(ts.length ? 409 : 404, { error: ts.length ? 'Use a unique pilot id.' : 'No such pilot.' });
        const name = typeof a.to === 'string' ? a.to.trim() : '';
        if (!name || name.length > 16 || cleanName(name) !== name) return out(400, { error: 'Invalid pilot name.' });
        const tok = ts[0],
          p = DB.players[tok];
        if (nameTaken(name, tok)) return out(409, { error: 'Pilot name is taken.' });
        const before = p.callsign;
        p.callsign = name;
        p.named = true;
        const owner = ACC.ownerOf(tok);
        if (owner) owner.named = true;
        save(tok);
        for (const c of conns)
          if (c.tok === tok) {
            if (c.ship) c.ship.name = name;
            send(c, { t: 'prof', prof: pubProf(p) });
            partyPing(c);
          }
        log('admin pilot rename', pidOf(tok), before, 'to', name);
        return out(200, { ok: true, before, pilot: pilotRow(tok) });
      }
      if (u.pathname === '/accounts/transfer' && req.method === 'POST') {
        const from = Object.values(DB.accounts).find(x => x.user === String(a.from || '').toLowerCase()),
          to = Object.values(DB.accounts).find(x => x.user === String(a.to || '').toLowerCase());
        if (!from || !to || from === to) return out(400, { error: 'Choose two different existing accounts.' });
        if (!from.disabled || to.disabled)
          return out(409, { error: 'Source must be disabled and destination must be active.' });
        if (
          !from.pilot ||
          !to.pilot ||
          !DB.players[from.pilot] ||
          !DB.players[to.pilot] ||
          pidOf(from.pilot) !== a.expectedPid
        )
          return out(409, { error: 'Pilot ownership changed. Check the source pilot id.' });
        // Swap ownership atomically. Retain both pilots and the destination account's invite/password.
        const old = from.pilot,
          replaced = to.pilot;
        from.pilot = replaced;
        to.pilot = old;
        from.named = !!DB.players[replaced].named;
        to.named = !!DB.players[old].named;
        for (const h in DB.sessions)
          if (DB.sessions[h].a === from.id || DB.sessions[h].a === to.id) delete DB.sessions[h];
        for (const c of conns)
          if (c.acct && (c.acct.id === from.id || c.acct.id === to.id)) {
            if (c.match) c.match.leave(c, 'account transfer');
            unqueue(c);
            partyLeave(c);
            c.tok = null;
            c.prof = null;
            refuse(c, 'Your pilot was transferred. Sign in again.', null, 'signin');
          }
        save();
        log('admin pilot transfer', a.expectedPid, from.user, 'to', to.user);
        return out(200, { ok: true, user: to.user, pilot: pilotRow(old), retainedPilot: pilotRow(replaced) });
      }
      // accounts (admin.js accounts ...)
      if (u.pathname === '/accounts') return out(200, { accounts: ACC.admin.list(), testers: ACC.admin.byTester() });
      if (u.pathname === '/accounts/link' && req.method === 'POST') {
        const ts = findPilots(a.pilot);
        if (ts.length !== 1)
          return out(ts.length ? 409 : 404, {
            error: ts.length ? 'more than one pilot matches, use the pid' : 'no such pilot',
            matches: ts.map(pilotRow),
          });
        const r = ACC.admin.link(a.user, ts[0]);
        if (!r.error)
          for (const c of conns)
            if (c.acct && c.acct.user === String(a.user).toLowerCase())
              refuse(c, 'Your account now flies a different pilot. Reload the page.');
        return out(r.error ? 400 : 200, r);
      }
      if (u.pathname === '/accounts/reset' && req.method === 'POST') {
        ACC.admin.reset(a.user).then(r => out(r.error ? 400 : 200, r));
        return;
      }
      if (u.pathname === '/accounts/disable' && req.method === 'POST') {
        const r = ACC.admin.disable(a.user, a.off !== false);
        return out(r.error ? 400 : 200, r);
      }
      if (u.pathname === '/accounts/rename' && req.method === 'POST') {
        const r = ACC.admin.rename(a.user, a.to);
        return out(r.error ? 400 : 200, r);
      }
      if (u.pathname === '/bans') return out(200, DB.bans);
      if (u.pathname === '/ban' && req.method === 'POST') {
        const ts = findPilots(a.who);
        if (ts.length !== 1)
          return out(ts.length ? 409 : 404, {
            error: ts.length ? 'more than one pilot matches, use the pid or Steam id' : 'no such pilot',
            matches: ts.map(pilotRow),
          });
        const t = ts[0],
          p = DB.players[t],
          key = p.steam ? 'steam:' + p.steam : 'pid:' + pidOf(t),
          days = +a.days || 0;
        DB.bans[key] = {
          reason: String(a.reason || '').slice(0, 200),
          at: Date.now(),
          until: days > 0 ? Date.now() + days * 864e5 : 0,
          by: 'admin',
          name: p.callsign,
        };
        save();
        kick(t, banMsg(DB.bans[key]));
        log(`banned ${key} (${p.callsign})${days ? ' for ' + days + ' days' : ''}: ${a.reason || ''}`);
        return out(200, { banned: key, pilot: pilotRow(t) });
      }
      if (u.pathname === '/unban' && req.method === 'POST') {
        let keys = Object.keys(DB.bans).filter(k => k === 'steam:' + a.who || k === 'pid:' + a.who);
        if (!keys.length)
          for (const t of findPilots(a.who)) {
            const p = DB.players[t];
            for (const k of [p.steam && 'steam:' + p.steam, 'pid:' + pidOf(t)]) if (k && DB.bans[k]) keys.push(k);
          }
        for (const k of keys) delete DB.bans[k];
        save();
        if (keys.length) log(`unbanned ${keys.join(', ')}`);
        return out(keys.length ? 200 : 404, { unbanned: keys });
      }
      if (u.pathname === '/todo') {
        const T0 = DB.todo,
          L = T0.items,
          i = Math.round(+a.i) - 1;
        if (req.method === 'POST') {
          const txt = String(a.text || '')
            .replace(/\s+/g, ' ')
            .trim()
            .slice(0, 80);
          if (a.op === 'add') {
            if (!txt) return out(400, { error: 'nothing to add' });
            if (L.length >= 20) return out(400, { error: 'the list holds 20 items' });
            L.push({ t: txt, done: false });
          } else if (a.op === 'done' || a.op === 'undo' || a.op === 'rm') {
            if (!(i >= 0 && i < L.length)) return out(400, { error: 'no item ' + (i + 1) });
            if (a.op === 'rm') L.splice(i, 1);
            else L[i].done = a.op === 'done';
          } else if (a.op === 'title') {
            if (!txt) return out(400, { error: 'no title' });
            T0.title = txt;
          } else if (a.op === 'sub') {
            T0.sub = txt;
          } else return out(400, { error: 'unknown op' });
          save();
          const m = JSON.stringify(todoMsg());
          for (const c of conns) wsSend(c.ws, m);
          log(`todo ${a.op} ${txt || i + 1}`);
        }
        return out(200, T0);
      }
      // the transaction log for one pilot (or everyone): newest last
      if (u.pathname === '/log') {
        const who = a.who || u.searchParams.get('who') || '',
          n = Math.min(2000, +(a.n || u.searchParams.get('n')) || 50);
        let pid = null;
        if (who) {
          const ts = findPilots(who);
          if (ts.length !== 1)
            return out(ts.length ? 409 : 404, {
              error: ts.length ? 'more than one pilot matches, use the pid or Steam id' : 'no such pilot',
              matches: ts.map(pilotRow),
            });
          pid = pidOf(ts[0]);
        }
        let lines = store.ledgerLines();
        if (pid) lines = lines.filter(l => l.includes(`"pid":"${pid}"`));
        return out(
          200,
          lines.slice(-n).map(l => {
            try {
              return JSON.parse(l);
            } catch (e) {
              return l;
            }
          }),
        );
      }
      // give (or take, with a negative amount) credits; an online pilot's menu updates at once
      if (u.pathname === '/credits' && req.method === 'POST') {
        const ts = findPilots(a.who),
          n = Math.round(+a.add);
        if (!Number.isFinite(n) || !n || Math.abs(n) > 1e7)
          return out(400, { error: 'add must be a whole number of credits' });
        if (ts.length !== 1)
          return out(ts.length ? 409 : 404, {
            error: ts.length ? 'more than one pilot matches, use the pid or Steam id' : 'no such pilot',
            matches: ts.map(pilotRow),
          });
        const t = ts[0],
          p = DB.players[t],
          was = p.credits || 0;
        p.credits = Math.max(0, was + n);
        save(t);
        ledger(t, 'admin', { cr: p.credits - was });
        for (const c of conns) if (c.tok === t && c.prof) send(c, { t: 'prof', prof: pubProf(p) });
        log(`credits ${n > 0 ? '+' : ''}${n} to ${p.callsign} (now ${p.credits})`);
        return out(200, { pilot: pilotRow(t), credits: p.credits });
      }
      out(404, { error: 'unknown' });
    });
  })
  .listen(ADMIN_PORT, '127.0.0.1', () => log(`admin API on 127.0.0.1:${ADMIN_PORT}`));
