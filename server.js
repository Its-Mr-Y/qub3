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
const { startWhale, stepWhale, whaleContact, whaleSnapshot } = require('./hub-whale.js');
const MILESTONES = require('./milestones.js');
const NATIVE = require('./native-protocol.cjs');
const PROG = require('./progression.js')(S),
  PROJECT_REWARDS = process.env.QUB3_PROJECT_REWARDS !== 'off';
const PORT = +process.env.PORT || 8080,
  HOST = process.env.HOST || '0.0.0.0';
const DATA = process.env.QUB3_DATA || path.join(__dirname, 'data', 'qub3.json');
const HAVEN_SEED = +process.env.HAVEN_SEED || 424242,
  HAVEN_REGROW = +process.env.HAVEN_REGROW || 1800; // seconds until a mined cube grows back
// Arena launches after 20 seconds; rating requires at least two humans on each team.
const LOBBY_MS = +process.env.LOBBY_MS || 20000,
  TICK = 1 / 30,
  STEP = S.STEP;
const LAG_MS = +process.env.LAG_MS || 0,
  TESTHOOK = process.env.QUB3_TEST === '1';
// Human beams/bolts use the targets on the shooter's screen. At 150 ms each way,
// 130 ms interpolation + 300 ms transit + up to two 33 ms batching/tick waits needs 496 ms.
// Keep the rewind bounded and inside the 16 snapshots (~1 second) already retained.
const MAXREW = process.env.MAXREW !== undefined ? +process.env.MAXREW : 500,
  HIST = 16,
  HITLOG = !!process.env.HITLOG; // HITLOG: test only
const _bn = new T.Vector3(),
  _bv = new T.Vector3();
const _flightStart = new T.Vector3(),
  _flightEnd = new T.Vector3();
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
  if (!p.owned || !Array.isArray(p.owned.hull)) p.owned = { hull: [], wep: ['laser'], shd: ['adaptive'] };
  // weapons and shields cost credits again (they were free for a day; nobody had bought any before that)
  if (!p.priceV) {
    p.owned.wep = ['laser'];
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
  for (const k of ['mining', 'salvage', 'engineering', 'hauling', 'hacking', 'piloting', 'fishing'])
    p.skills[k] = Number.isFinite(sk[k]) && sk[k] > 0 ? sk[k] : 0;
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
const pidOf = tok => crypto.createHash('sha256').update(tok).digest('hex').slice(0, 12);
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
// qub3.dev is a coming-soon page; the game itself lives at /play/ (testing, and what the desktop app loads)
const GAME = [path.join(PUB, 'index.html'), 'text/html; charset=utf-8', 0];
const THREE_VERSION = require('./package.json').dependencies.three,
  THREE_BUILD = path.dirname(require.resolve('three'));
const FILES = {
  '/': [path.join(PUB, 'soon.html'), 'text/html; charset=utf-8', 0],
  '/play': GAME,
  '/play/': GAME,
  '/hulls': [path.join(PUB, 'hulls.html'), 'text/html; charset=utf-8', 0],
  '/hulls/': [path.join(PUB, 'hulls.html'), 'text/html; charset=utf-8', 0],
  '/index.html': GAME,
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
const MONITOR = require('./monitor').create({
  DB,
  ACC,
  S,
  publicDir: PUB,
  dataDir: path.dirname(DATA),
  onSuggestionSaved: reconcileTesterLiveries,
  pidOf,
  log,
  connections: () => [...conns].map(c => ({ ...c, monitorQueued: lobby.conns.has(c) || soloQueue.has(c) })),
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
    for (const k of ['mining', 'salvage', 'engineering', 'hauling', 'hacking', 'piloting', 'fishing'])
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
  if (u.pathname === '/' && /Electron\//.test(req.headers['user-agent'] || '')) f = GAME; // desktop builds from before /play
  if (f === GAME && ACCOUNTS && !ACC.account(req)) {
    res.writeHead(302, { location: '/login', 'cache-control': 'no-store' });
    return res.end();
  } // the game needs an account (made with a tester password)
  if (f === GAME && !ACCOUNTS && !SITE.authed(req)) return SITE.gatePage(res); // accounts off: the tester password alone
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
      const cfg = S.SECTORS[this.mode];
      this.sector = this.mode;
      this.cfg = cfg;
      this.practice = true;
      this.def = { time: 1e12, score: 1e12, kill: 0 };
      this.seed = cfg.seed;
      this.field = S.genField(cfg.seed, cfg);
      this.clouds = S.genGasClouds(this.mode);
      this.hulks = S.genHulks(cfg.seed, cfg, this.field);
      this.rocks = this.field.concat(this.hulks, cfg.station ? S.hubBodies() : []);
      this.gates = cfg.gates.map(g => ({ p: new T.Vector3(...g.p), to: g.to }));
      this.ffa = !!cfg.pvp;
      this.track = S.RACES[this.mode] ? { gates: S.raceGates(this.mode, this.field, this.hulks) } : null;
      this.wrecks = [];
      this.wid = 1;
      this.mined = new Map();
      this.ships = [];
      this.projs = [];
      this.ev = [];
      this.t = 0;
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
        obj: cfg.pvp ? b => this.hunterObj(b) : cfg.pve ? b => this.patrol(b) : null,
      };
      this.conts = [];
      if (cfg.pve) {
        for (const h of this.hulks)
          for (const sp of h.spots)
            if (Math.random() < 0.6)
              this.conts.push({ id: this.wid++, kind: 'cont', p: sp.clone(), items: {}, respawn: 0 });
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
    if (this.sector === 'hub') {
      this.addWorld('guardian', 'QCS Wayfarer', 0);
      for (let i = 0; i < 6; i++)
        this.addWorld(
          'civilian',
          ['Parcel Finch', 'Dawn Commuter', 'Little Voyager', 'Orchard Courier', 'Evening Shuttle', 'Harbor Tender'][i],
          i,
        );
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
    if (s.vel.lengthSq() > 0.01)
      s.q.setFromRotationMatrix(new T.Matrix4().lookAt(s.pos, new T.Vector3(...next.p), new T.Vector3(0, 1, 0)));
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
  // hangar upgrades only count in sectors: ranked and practice are flown on base stats
  addHuman(c, team) {
    const s = S.newShip({
      id: this.nid++,
      name: c.prof.callsign,
      team,
      livery: pilotLivery(c),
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
      livery: s.livery || undefined,
      id: s.id,
      name: s.name,
      team: s.team,
      lo: s.lo,
      up: s.up,
      mount: s.mount,
      cargoUnits: s.mount ? s.cargoUnits : undefined,
      st: s.mount ? { hp: s.st.hp, sh: s.st.sh } : undefined,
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
      gd: !!s.gearDown,
      park: s.park || 0,
      prot: s.prot,
      thr: s.thr,
      v: v3(s.vel),
      p: v3(s.pos),
      q: [r4(s.q.x), r4(s.q.y), r4(s.q.z), r4(s.q.w)],
    };
  }
  sendStart(c) {
    partyPing(c);
    if (this.track)
      setTimeout(() => {
        if (c.match === this) send(c, this.raceBoard(c.tok));
      }, 50);
    send(c, {
      t: 'match',
      nativeFlight: c.native ? NATIVE.flight(S, c.ship, c.native) : undefined,
      mid: this.id,
      mode: this.mode,
      ...(c.native?.features.includes('sector-travel') && c.native.minor >= 3
        ? { sector: this.sector || (NATIVE.competitive(c.native) ? this.mode : undefined) }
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
      whale: this.sector === 'hub' ? whaleSnapshot(this) : undefined,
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
    if (c.native) for (const message of NATIVE.world(S, this, c.native)) send(c, message);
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
      if (s.human && (team === undefined || s.team === team)) {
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
    S.spawnAt(
      s,
      Math.random,
      this.sector
        ? s.human
          ? resume
            ? { p: resume, look: [0, 0, 0], spread: 0.01 }
            : S.sectorSpot(this.sector, s.via)
          : this.botSpot()
        : null,
    );
    if (this.tut) {
      s.thr = 0;
      s.vel.set(0, 0, 0);
      s.av.set(0, 0, 0);
      s.q.identity();
      s.pos.set(s.human ? 0 : (s.id - 3) * 45, 200, s.human ? 300 : -120);
    }
    if (s.carry) s.carry = {};
    s.inQ = [];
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
    if (w.beam) return this.beamTick(s, dir, slot, w, off, sq);
    this.projs.push({
      p: _mo.clone(),
      q: _mo.clone(),
      v: _mv.clone(),
      life: w.life,
      lo: s.lo,
      slot,
      own: s,
      team: s.team,
      splash: w.splash || 0,
      prox: w.rocket ? 3 : 0,
      t0: off ? Date.now() - off : 0,
      age: 0,
      sq: sq || 0,
      hm: w.rocket && S.targetable(s.lk) ? s.lk : null,
      hA: 0,
      dmul: this.dmulOf(s, slot),
    });
    if (s.ghosts && s.ghosts.length) this.ghostFire(s, w, slot);
    this.ev.push(['f', s.id, v3(_mo), [v3(_mv)], slot, w.rocket && S.targetable(s.lk) ? s.lk.id : 0]);
  }
  // Pulse Laser: one damage tick of a held beam (gunFire already applied the tick rate and heat). Instant hit along the aim from the
  // muzzle: rocks first, then enemy ships where they were on the shooter's screen (rewound by off, capped at MAXREW like bolts),
  // then Barrier Walls, turrets and mines on the way. 'bz' tells clients to draw the beam: dir, length, ship hit.
  beamTick(s, dir, slot, w, off, sq) {
    const o = _mo,
      d = _bd.copy(dir).normalize(),
      range = w.range * (s.sgT > 0 ? S.SG_PROJ : 1),
      at = off ? Date.now() - off : 0;
    let L = S.beamWorld(o, d, range, this.rocks, this.mined);
    const h = S.beamShips(o, d, L, this.ships, s.team, s, at ? x => posAt(x, at, _tA) : null);
    let tgt = h.s;
    L = h.t;
    // Resolve the nearest surface before applying any damage. A full-length ray
    // must not inherit the projectile helpers' first-array-entry ordering.
    let obstacle = null;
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
    s.st = Object.assign({}, s.st, { hp: s.st.hp * fb.hp, sh: s.st.sh * fb.sh });
  }
  enter(c, via, at) {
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
      c.match = this;
      c.ship = g;
      g.inQ = [];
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
    const s = this.addHuman(c, 0);
    if (this.ffa) s.team = 100 + s.id;
    s.via = via;
    s.rimOk = 0;
    s.resumeAt = at || null;
    this.refit(s);
    s.alive = false;
    this.spawn(s, true);
    this.ev.push(['add', this.info(s)]);
    this.sendStart(c);
    if (this.sector === 'drift' && c.prof.wreckTrip) {
      delete c.prof.wreckTrip;
      const pos = s.pos.clone().addScaledVector(S.fwdOf(s, _x1), 180);
      this.wreck(pos, { ...contRoll(), mineralCase: 1 }, null, null);
      this.note(s, 'Coordinates resolved · a salvage wreck lies 180 m ahead. Approach and hack its cargo.');
      save(c.tok);
    }
    this.cargo(s);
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
  mine(s, dir) {
    s.mineT = 0.1;
    if (this.sector === 'hub' && this.whale) {
      let reach = S.beamWorld(s.pos, dir, S.MINE_RANGE, this.rocks, this.mined);
      for (const other of this.ships) {
        if (other !== s && other.alive && !other.decoy)
          reach = Math.min(reach, S.beamSphere(s.pos, dir, other.pos, other.r, reach));
      }
      whaleContact(this, s, s.pos, _x1.copy(s.pos).addScaledVector(dir, reach));
    }
    const h = S.rayVoxel(this.field, this.mined, s.pos, dir, S.MINE_RANGE);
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
    const ore = S.ORES[h.ore],
      lvl = S.levelOf(p.skills.mining);
    if (lvl < S.ORE_LVL[h.ore])
      return this.note(
        s,
        `${ore[0].toUpperCase() + ore.slice(1)} needs Mining level ${S.ORE_LVL[h.ore]} (you're ${lvl})`,
      );
    const used = cargoUsed(p),
      cap = S.cargoCap(s.lo.hull, p.skills.hauling, p.fit, s.mount);
    if (used >= cap)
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
    const x = h.a.vox[h.vi * 4],
      y = h.a.vox[h.vi * 4 + 1],
      z = h.a.vox[h.vi * 4 + 2];
    if ((Math.hypot(x, y, z) + 0.6) * S.AST_V >= h.a.r - S.AST_V) S.astRadius(h.a, gone);
    p.cargo[ore]++;
    MILESTONES.mine(p, this.sector, ore);
    (s.minedAcc || (s.minedAcc = {}))[ore] = (s.minedAcc[ore] || 0) + 1;
    if (ore === 'qubite' && this.cfg.pvp && lvl >= S.PRISM_LVL && used + 1 < cap && Math.random() < S.PRISM_P) {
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
    p.skills.mining += S.ORE_XP[h.ore];
    const after = S.levelOf(p.skills.mining);
    this.ev.push(['vx', h.a.id, h.vi, s.id]);
    if (after > before) {
      this.ev.push(['lvl', s.id, 'mining', after]);
      this.note(s, `Mining level ${after}!` + (after === S.ORE_LVL[1] ? ' You can mine Lumen now.' : ''));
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
    if (this.sector === 'hub' && !this.whaleAllowsLines())
      return this.note(s, 'Fishing lines stay stowed in the Hub. Take a gate out to cast.');
    s.peachOffer = null;
    rig = S.baitedRig(rig, p.bait?.item);
    const anchor = S.fishAnchor(s),
      reach = rig.range * 0.6,
      lvl = S.levelOf(p.skills.fishing),
      min = S.fishMin(this.sector);
    const target = S.peachCastSite(this.peachSites, anchor, dir, reach, this.rocks, this.mined, this.ships, s);
    const tracked = target && lvl >= S.FISH.haven_peachskip.l;
    // Observe the hook's actual swept path, including slides on solids, separately from its narrower chain.
    const onHookTravel = this.sector === 'hub' ? (a, b) => whaleContact(this, s, a, b, S.FISH_HOOK_RADIUS) : undefined;
    const b = tracked
      ? target.b
      : S.fishMove(
          anchor,
          anchor.clone().addScaledVector(dir, reach),
          this.rocks,
          this.mined,
          this.ships,
          s,
          false,
          S.FISH_HOOK_RADIUS,
          onHookTravel,
        );
    s.fish = {
      ph: 'wait',
      b,
      site: tracked ? target.site : null,
      onHookTravel,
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
    if (this.sector === 'hub') this.whaleLineContact(s);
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
      id = F.site ? 'haven_peachskip' : S.baitedCatch(this.sector, lvl, (F.rig || rig).luck, F.bait, Math.random);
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
    p.skills.fishing += xp;
    const after = S.levelOf(p.skills.fishing);
    this.ev.push(['fc', s.id, F.id, +F.b.x.toFixed(1), +F.b.y.toFixed(1), +F.b.z.toFixed(1)]);
    if (after > before) this.ev.push(['lvl', s.id, 'fishing', after]);
    if (f.r === 'legendary' || f.r === 'rare') log(`${this.sector}: ${s.name} caught a ${f.r} ${f.n}`);
    if (F.site && F.id === 'haven_peachskip') s.peachOffer = { tag: ++this.peachSeq, site: F.site, kept };
    if (s.human) {
      send(s.human, { t: 'fs', ph: null });
      send(s.human, {
        t: 'fcatch',
        id: F.id,
        xp,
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
  whaleAllowsLines() {
    const phase = this.whale?.phase;
    return phase === 'cruise' || phase === 'chase' || phase === 'cloud';
  }
  whaleLineContact(s) {
    const line = s.fish;
    if (whaleContact(this, s, line.b, line.b, S.FISH_HOOK_RADIUS)) return;
    if (line.ropeStale || line.ropeBlocked) return;
    for (let i = 1; i < line.rope.length; i++) {
      if (whaleContact(this, s, line.rope[i - 1], line.rope[i], S.FISH_CHAIN_RADIUS)) return;
    }
  }
  fishStep(dt) {
    for (const s of this.ships) {
      const F = s.fish;
      if (!F) continue;
      const rig = s.fb?.fish && (F.rig || s.fb.fish);
      if (!s.alive || !rig || (this.sector === 'hub' && !this.whaleAllowsLines())) {
        this.fishEnd(s, null);
        continue;
      }
      if (s.pos.distanceTo(F.b) > rig.range * S.FISH_SNAP) {
        this.fishEnd(s, 'far');
        continue;
      }
      const exposure = S.fishTow(
        F,
        S.fishAnchor(s),
        rig.range,
        dt,
        this.clouds,
        this.rocks,
        this.mined,
        this.ships,
        s,
        F.onHookTravel,
      );
      s.winchLoad = S.winchLoad(F);
      if (F.ropeBlocked) {
        this.fishEnd(s, 'snag');
        continue;
      }
      if (this.sector === 'hub') this.whaleLineContact(s);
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
      let sxp = 0;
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
          p.cargo[k] += n;
          MILESTONES.collect(p, this.sector, 'salvage', k, MILESTONES.takeWreckField(L, k, n));
          L.items[k] -= n;
          room -= n;
          got[k] = (got[k] || 0) + n;
          sxp += (S.SALV_XP[k] || 0) * n;
        }
        if (!L.items[k]) delete L.items[k];
      });
      MILESTONES.hack(p);
      xp = (kind === 'cont' ? 22 : 9) * on.length;
      if (sxp) {
        const sb = S.levelOf(p.skills.salvage);
        p.skills.salvage += sxp;
        const sa = S.levelOf(p.skills.salvage);
        if (sa > sb) this.ev.push(['lvl', s.id, 'salvage', sa]);
      }
      if (this.sector === 'drift' && Object.keys(got).length) PROG.event(p, 'hacks');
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
      if (L.kind === 'cont') {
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
    const elite = Math.random() < 0.15,
      ref = { name: pick(PIRATE_NAMES) + (elite ? ' (elite)' : ''), rating: elite ? 1450 : pick([760, 820, 880, 950]) };
    const b = this.addBot(
      ref,
      1,
      pick(
        elite
          ? ['fighter', 'frigate', 'lancer']
          : ['interceptor', 'fighter', 'fighter', 'frigate', 'interceptor', 'recon'],
      ),
    );
    b.pirate = true;
    b.elite = elite;
    b.carry = {};
    b.bTier = 0;
    // pirates are meant to be beatable: weaker guns and hulls than a pilot (elites less so)
    const k = elite ? 0.95 : 0.75;
    b.fb = { dmg: elite ? 0.85 : 0.6, mine: S.MINE_T };
    b.st = Object.assign({}, b.st, { hp: b.st.hp * k, sh: b.st.sh * k });
    this.spawn(b, true);
    this.ev.push(['add', this.info(b)]);
    return b;
  }
  // ---------- Black Rim
  // hunters: player-grade ships and upgrades, full damage. They attack any pilot, scoop any wreck they reach (half of it is
  // destroyed, half rides in their hold), and jump out through the gate once their hold is full, taking the loot with them.
  addHunter() {
    const ref = { name: pick(HUNTER_NAMES), rating: pick([1150, 1250, 1350, 1450, 1550]) };
    const b = this.addBot(
      ref,
      1,
      pick(['interceptor', 'fighter', 'fighter', 'frigate', 'lancer', 'recon', 'engineer']),
    );
    b.hunter = true;
    b.carry = {};
    b.bTier = 0;
    b.fb = { dmg: 0.9, mine: S.MINE_T };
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
    let best = null,
      bd = 1500;
    for (const w of this.wrecks) {
      const d = w.p.distanceTo(b.pos);
      if (d < bd) {
        bd = d;
        best = w;
      }
    }
    return best ? best.p : this.patrol(b);
  }
  botLoot(b, w) {
    log(`${this.sector}: hunter ${b.name} looted wreck ${w.id} (${wN(w)} items, half destroyed)`);
    for (const k in w.items) {
      const n = Math.floor(w.items[k] / 2);
      if (n) b.carry[k] = (b.carry[k] || 0) + n;
    }
    w.items = {};
    this.wrecks.splice(this.wrecks.indexOf(w), 1);
    this.ev.push(['wr', w.id]);
    this.bounty(b);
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
      const w = this.wrecks.find(x => x.p.distanceTo(b.pos) < S.WRECK_R * 1.6);
      if (w) this.botLoot(b, w);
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
  wreck(p, items, looter, owner) {
    for (const k in items) if (!items[k]) delete items[k];
    if (!Object.keys(items).length) return null;
    const w = {
      id: this.wid++,
      kind: 'wreck',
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
  jump(s, to) {
    const c = s.human,
      from = this.sector;
    this.leave(c, 'gate');
    sector(to).enter(c, from);
    log(`${c.prof.callsign} jumped ${this.sector} -> ${to}`);
  }
  sectorIdle(dt) {
    if (this.sector === 'hub') this.whaleStep(dt);
    this.regrow(dt);
    for (let i = this.wrecks.length - 1; i >= 0; i--)
      if (this.t > this.wrecks[i].until) {
        this.ev.push(['wr', this.wrecks[i].id]);
        this.wrecks.splice(i, 1);
      }
    this.ev = [];
  }
  regrow(dt) {
    if ((this.regrowT = (this.regrowT || 0) - dt) <= 0) {
      this.regrowT = 5;
      const old = Date.now() - HAVEN_REGROW * 1000;
      for (const [aid, gone] of this.mined) {
        let ch = false;
        for (const [vi, at] of gone)
          if (at < old) {
            gone.delete(vi);
            this.ev.push(['vr', aid, vi]);
            ch = true;
          }
        if (ch) S.astRadius(this.field[aid], gone);
        if (!gone.size) this.mined.delete(aid);
      }
    }
  }
  whaleStep(dt) {
    if (this.whale) {
      for (const ship of this.ships) {
        if (ship.human && ship.alive) whaleContact(this, ship, ship.pp || ship.pos, ship.pos, ship.r);
      }
    }
    stepWhale(this, Date.now(), dt, ship => this.kill(ship, null, 'whale'));
  }
  sectorStep(dt) {
    this.fishStep(dt);
    if (this.sector === 'hub') this.whaleStep(dt);
    if (this.peachSites) this.peachFollows();
    if (this.track) this.raceTick(dt);
    // gates: the Hub's and Haven's are instant; the Drift and Black Rim spool 3 s, and any hit restarts the spool (Piloting 20/40 shortens it)
    for (const s of this.ships.slice()) {
      if (!s.human || !s.alive) continue;
      const g = this.gates.find(x => s.pos.distanceTo(x.p) <= S.GATE_R);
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
    if (this.ffa) this.hunterStep();
    if (this.cfg.pve)
      for (const b of this.ships)
        if ((b.pirate || b.hunter) && b.alive && b.tgt && b.tgt.human && b.tgt !== b.barkTgt) {
          b.barkTgt = b.tgt;
          this.bark(b, 'spot');
        }
    // wrecks: expire, get looted by the pirate that made them (half the value survives on it), or get scooped by pilots
    for (const w of this.wrecks.slice()) {
      let gone = this.t > w.until;
      if (!gone && w.looter && this.t >= w.lootAt) {
        const b = w.looter;
        w.looter = null;
        if (b.alive && this.ships.includes(b) && b.pos.distanceTo(w.p) < 500) {
          for (const k in w.items) {
            const n = Math.floor(w.items[k] / 2);
            if (n) b.carry[k] = (b.carry[k] || 0) + n;
          }
          w.items = {};
          gone = true;
          this.bounty(b);
        }
      }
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
        k.items = contRoll();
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
    if (this.cfg.pve) {
      const want = this.ffa
          ? RIM_HUNTERS >= 0
            ? RIM_HUNTERS
            : Math.max(2, 6 - this.humans().length)
          : TESTHOOK && process.env.PIRATES !== undefined
            ? +process.env.PIRATES
            : Math.max(3, 6 - this.humans().length),
        bots = this.ships.filter(x => !x.human && !x.tok && !x.decoy && !x.npcKind);
      if (bots.length < want) this.ffa ? this.addHunter() : this.addPirate();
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
      // everything in the hold unloads: ore and salvage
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
      if (s.tok && k && (k.pirate || k.hunter)) {
        k.barkAt = -99;
        this.bark(k, 'kill', s);
      }
      if (s.tok) {
        if (s.hack) this.hackEnd(s, null, 'dead');
        if (this.ffa) this.dropCargo(s, k && !k.tok ? k : null);
        else s.dropped = false;
        s.homeDead = true; // v29 (Yanni): only Black Rim risks what you carry; a Drift death costs nothing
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
        if (s.hunter || s.pirate || s.npcKind === 'dreadnought') {
          if (Math.random() < (s.hunter ? 0.18 : 0.07)) it.salvageCase = 1;
          if (Math.random() < 0.04) it.wreckLead = 1;
          if (s.hunter && Math.random() < 0.05) it[Math.random() < 0.5 ? 'squadStencil' : 'hunterGlow'] = 1;
        }
        const fieldItems = { ...it };
        for (const key in s.carry || {}) it[key] = (it[key] || 0) + s.carry[key];
        s.carry = {};
        s.bTier = 0;
        s.leaving = false;
        const w = this.wreck(s.pos, it, null, null);
        if (w) w.fieldItems = fieldItems;
        if (s.npcKind === 'dreadnought') {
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
          const xp = s.npcKind === 'dreadnought' ? 600 : s.hunter ? 120 : s.elite ? 80 : 30,
            before = S.levelOf(p.skills.piloting);
          p.skills.piloting += xp;
          const after = S.levelOf(p.skills.piloting);
          if (after > before) this.ev.push(['lvl', k.id, 'piloting', after]);
          if (k.human) this.cargo(k);
          save();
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
    this.ev.push(['k', k ? k.id : 0, s.id, ...v3(s.pos), ...v3(s.vel), s.lastSlot || 0]);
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
        let d = Math.sqrt(dd);
        if (d < 1e-3) {
          _bn.set(0, 1, 0);
          d = 0;
        } else _bn.divideScalar(d);
        const ma = S.massOf(a),
          mb = S.massOf(b),
          ia = 1 / ma,
          ib = 1 / mb,
          w = ia + ib,
          pen = m - d;
        a.pos.addScaledVector(_bn, (pen * ia) / w);
        b.pos.addScaledVector(_bn, (-pen * ib) / w);
        const vr = _bv.subVectors(a.vel, b.vel).dot(_bn);
        if (vr >= 0) continue;
        const J = (-1.5 * vr) / w;
        a.vel.addScaledVector(_bn, J * ia);
        b.vel.addScaledVector(_bn, -J * ib);
        const cl = -vr;
        if (cl < 8) continue;
        this.ev.push(['bm', ...v3(_bv.addVectors(a.pos, b.pos).multiplyScalar(0.5)), Math.round(cl), a.id, b.id]);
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
    if (this.sector && !this.ships.some(x => x.human || x.ghost > 0)) {
      this.t += dt;
      this.sectorIdle(dt);
      return;
    }
    this.t += dt;
    this.M.t = this.t;
    for (const s of this.ships) if (s.alive) (s.pp || (s.pp = new T.Vector3())).copy(s.pos);
    // Keep a separate start position: recall resets pp, but hauling must reject the whole teleport tick.
    if (this.sector)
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
    const out = []; // pilots whose ship was lost in a sector (back to the Hub's station), and Black Rim ships that were logged off and timed out or died
    for (const s of this.ships) {
      if (s.npcKind) {
        this.worldStep(s, dt);
        continue;
      }
      if (!s.alive) {
        s.respawn -= dt;
        if (s.respawn <= 0 && !this.end) {
          if (s.homeDead) out.push(s);
          else this.spawn(s);
        }
        continue;
      }
      if (!s.human && s.ghost > 0) {
        s.ghost -= dt;
        S.fly(s, dt, ZERO);
        S.collide(s, this.rocks, a => this.damage(s, { k: a, hull: true }, null), this.bound || S.ARENA, this.mined);
        S.gunCool(s, dt);
        if (s.ghost <= 0) out.push(s);
      } else if (s.decoy) continue;
      if (!s.human) {
        const c = this.cd > 0 || (this.tut && s.passive) ? ZERO : S.botThink(s, dt, this.M);
        if (c.sk) for (let i = 0; i < 3; i++) if (c.sk & (1 << i)) this.skill(s, i);
        S.fly(s, dt, c);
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
          s.ack = c[0];
          if (this.cd > 0) continue;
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
          const flying = this.sector && !s.park;
          if (flying) _flightStart.copy(s.pos);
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
          );
          if (flying) _flightEnd.copy(s.pos);
          S.collide(s, this.rocks, a => this.damage(s, { k: a, hull: true }, null), this.bound || S.ARENA, this.mined);
          if (flying && s.alive && !s.park && _flightEnd.equals(s.pos)) {
            const p = s.human.prof;
            if (MILESTONES.flight(p, _flightStart.distanceTo(s.pos))) refreshCosmetics(p, s.tok);
          }
          S.gunCool(s, STEP);
          this.heal(s, STEP);
          S.skillTick(s, STEP);
          if (this.sector) {
            if (s.mineT > 0) s.mineT -= STEP;
            const rig = s.fb && s.fb.fish;
            if (rig) this.fishIn(s, c, rig, !!(c[8] & 32 && c[8] & 3));
            else if (s.fish) this.fishEnd(s, null);
            if (c[8] & 32) {
              if (!rig && c[8] & 3 && !(s.mineT > 0) && !s.hack) this.mine(s, S.cmdAim(s, c, 10, _aim));
            } else if (this.cfg.pve && c[8] & 3 && s.alive) {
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
      if (this.t - s.lastHit > (s.def.rdelay || 4)) s.sh = Math.min(s.st.sh, s.sh + s.st.sh * s.st.regen * dt);
      if (s.lo.hull === 'frigate')
        for (const o of this.ships)
          if (o.alive && o.team === s.team && o.pos.distanceTo(s.pos) < 120)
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
      const ors = this.ships.filter(o => o.alive && !o.decoy && o.lo.hull === 'oracle');
      for (const s of this.ships)
        s.lockX = ors.some(o => o !== s && o.team === s.team && o.pos.distanceTo(s.pos) < 300) ? 1.15 : 1;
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
          if (HITLOG && b.sq && own && s.prot <= 0) this.ev.push(['bh', own.id, b.sq]);
          this.damage(s, S.packet(b.lo, b.dmul || 1, b.slot), own, b.slot);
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
      for (const a of sn.s) {
        const x = this.ships.find(y => y.id === a[0]);
        if (x && x.alive) histPush(x, sn.ts, [a[1], a[2], a[3]], [a[8], a[9], a[10]]);
      }
      for (const s of this.ships)
        if (s.human && s.alive)
          send(s.human, {
            t: 'm',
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
            gd: !!s.gearDown,
            park: s.park || 0,
            w: [s.heat, s.heat2, (s.oh ? 1 : 0) | (s.oh2 ? 2 : 0), s.fireT, s.fireT2, s.side, s.side2],
            sk: S.skillState(s),
            lk: this.ships.filter(o => o.lk === s).map(o => o.id),
            my: s.lk ? s.lk.id : 0,
          });
    }
  }
  snap() {
    return {
      t: 's',
      ts: Date.now(),
      whale: this.sector === 'hub' ? whaleSnapshot(this) : undefined,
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
    if (!SECT[n] || SECT[n].done) SECT[n] = new Match([], { mode: n });
    return SECT[n];
  };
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
const wkEv = w => ['wk', w.id, ...v3(w.p), wN(w), w.owner ? pidOf(w.owner) : '', w.kind === 'cont' ? 1 : 0];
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
const partyFree = pt => [...pt.members].filter(c => !inMatch(c) && c.ws.readyState === 1 && c.prof); // v29: pilots in the Drift or Black Rim may queue for ranked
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
  const scoped =
    (o.t === 'hk' || o.t === 'hkr') && NATIVE.salvage(c.native) && c.match && c.ship
      ? NATIVE.salvageReceipt(c.native, c.match, c.ship, o)
      : o;
  wsSend(c.ws, JSON.stringify(NATIVE.racePublication(c.native, c.match, c.ship, scoped)));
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

async function hello(c, m) {
  const negotiation = NATIVE.negotiate(m.protocol, process.env.QUB3_NATIVE === '1');
  if (negotiation.error) return refuse(c, negotiation.error, null, 'protocol');
  // Native preview uses the real account path; guest/tester tokens are not a native credential.
  if (negotiation.protocol && !c.acct) return refuse(c, 'Sign in to play.', null, 'signin');
  c.native = negotiation.protocol || null;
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
  send(c, {
    t: 'welcome',
    protocol: c.native || undefined,
    chatDisabled: !chatAllowed(c),
    token: A ? null : tok,
    acct: A ? ACC.pub(A) : null,
    liveryCatalog: [...ACC.TESTER_LIVERIES, ...ACC.SKILL_LIVERIES],
    pid: pidOf(tok),
    prof: pubProf(p),
    todo: DB.todo,
    online: conns.size,
    b: build(),
    steam: sid ? { ok: true, name: sname || p.steamName || '' } : m.steam ? { ok: false, err: serr } : null,
  });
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
      ws.send(
        JSON.stringify({ t: 'refused', msg: 'Testing needs the tester password. Reload the page and enter it.' }),
      );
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
    if (c.match) c.match.leave(c, 'disconnect');
    partyLeave(c);
  });
});
function handle(c, m) {
  if (m.t === 'ping') return send(c, { t: 'pong', c: m.c });
  if (m.t === 'hello') {
    if (c.prof || c.helloing) return;
    c.helloing = true;
    hello(c, m)
      .catch(e => log('hello error', e.stack))
      .finally(() => (c.helloing = false));
    return;
  }
  if (!c.prof) return;
  // Additive native capabilities only. Combat 1.4 is input-only; respawn stays server-timed.
  if (c.native && !NATIVE.allows(c.native, m.t))
    return send(c, { t: 'note', msg: 'This native preview supports Hub flight only, plus negotiated Hub services.' });
  if (c.native && NATIVE.serviceOperations.has(m.t) && !dockedAtHub(c))
    return send(c, { t: 'note', msg: 'Dock on the Hub ring to use station services.' });
  const p = c.prof,
    prof = () => send(c, { t: 'prof', prof: pubProf(p) });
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
  const plottingRoute =
    m.t === 'workshopItem' && m.action === 'plot' && m.item === 'wreckLead' && c.match?.sector && c.ship?.alive;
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
    const out = { t: 'chat', from: c.prof.callsign, id: c.ship ? c.ship.id : 0, msg };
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
    if (c.native && !(c.native.minor >= 3 && c.native.features.includes('sector-travel')) && p.loc && p.loc.s !== 'hub')
      return send(c, { t: 'note', msg: 'This pilot is outside the Hub. Return using the browser client first.' });
    ready(c); // a ranked search keeps running while you fly
    const L = p.loc && own(S.SECTORS, p.loc.s) ? p.loc : null;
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
    if (m.t === 'refine') {
      const r = own(S.REFINE, m.r);
      if (!r) return;
      const n = Math.max(1, Math.min(10000, m.n | 0)),
        can = Math.min(n, Math.floor(p.vault[r.from] / r.n));
      if (can <= 0) return note(`Refining needs ${r.n} ${S.NAMES2[r.from]} per ${S.NAMES2[m.r]}.`);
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
      if (trail && p.owned.trails.includes(m.item)) return note(`${it.name} is already unlocked.`);
      const lv = S.levelOf(p.skills.engineering);
      if (lv < it.eng) return note(`${it.name} needs Engineering ${it.eng} (you're ${lv}).`);
      for (const [k, n] of Object.entries(it.cost))
        if (p.vault[k] < n)
          return note(
            `${it.name} needs ${Object.entries(it.cost)
              .map(([k2, n2]) => `${n2} ${S.NAMES2[k2]}`)
              .join(', ')}.`,
          );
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
      note(
        `Crafted ${it.yield ? it.yield + ' × ' : ''}${it.name} (+${it.xp} Engineering XP)${after > before ? ` · Engineering level ${after}!` : ''}`,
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
      ledger(c.tok, 'fit', {
        slot: m.slot,
        vault: Object.assign(old ? { [old]: 1 } : {}, want ? { [want]: -1 } : {}),
        fitted: want,
      });
    }
    // v30: the Hub station buys fish from the vault (k: one creature, or 'all'; n: how many of it)
    if (m.t === 'sell') {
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
        p.vault[k] -= n;
        mv[k] = -n;
        cr += S.fishPrice(k) * n;
        cnt += n;
      }
      if (!cnt) return note('No fish in your vault to sell.');
      p.credits += cr;
      ledger(c.tok, 'sell', { cr, vault: mv });
      note(`Sold ${cnt} ${cnt === 1 ? S.FISH[keys.find(k => mv[k])].n : 'fish'} for ${cr} cr`);
      send(c, { t: 'prof', prof: pubProf(p) });
    }
    refreshCosmetics(p, c.tok);
    if (m.t === 'fit' && c.match && c.ship) c.match.reship(c.ship);
    save();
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
  // test servers only (QUB3_TEST=1): put your own ship somewhere, or hurt it
  if (TESTHOOK && m.t === 'worldtest') {
    if (M.sector === 'hub') {
      const elapsed = { whale: 0, 'whale-midpass': 120, 'whale-cloud': 239 };
      if (Object.hasOwn(elapsed, m.action)) return startWhale(M, Date.now(), elapsed[m.action]);
    }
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
  process.exit(code);
};
process.on('SIGTERM', () => shutdown('SIGTERM'));
process.on('SIGINT', () => shutdown('SIGINT'));
// v29: build every sector at startup. Building one on first entry froze the whole server (~1.2 s for Black Rim since v26).
{
  const t0 = Date.now();
  for (const n of Object.keys(S.SECTORS)) sector(n);
  log(`sectors built at startup in ${Date.now() - t0} ms: ${Object.keys(S.SECTORS).join(', ')}`);
}
// Recover enrolled accounts after a receipt reached disk before its grant was saved.
if (testerGrantsOpen) for (const account of Object.values(DB.accounts)) reconcileTesterLiveries(account);
server.listen(PORT, HOST, () => log(`QUB3 server on ${HOST}:${PORT}`));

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
