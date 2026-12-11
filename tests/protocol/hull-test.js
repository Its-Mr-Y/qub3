// Headless test pilot for the new hulls: flies a given hull (seeded into the test DB), predicts its own ship like the
// real client, uses its ship skill on a timer, and counts what the bots do with cloak, turrets and siege.
// usage: node hull-test.js [seconds] [hull]   (server started with QUB3_DATA pointing at a DB seeded by this script's --seed)
const fs = require('fs'),
  T = require('three'),
  S = require('./shared.js')(T);
const TOK = 'ab'.repeat(24);
if (process.argv[2] === '--seed') {
  fs.writeFileSync(
    process.argv[3],
    JSON.stringify({
      players: {
        [TOK]: {
          callsign: 'HullTest',
          rating: 1100,
          w: 0,
          l: 0,
          d: 0,
          kills: 0,
          deaths: 0,
          matches: 3,
          credits: 0,
          picked: true,
          owned: { hull: Object.keys(S.HULLS), wep: ['laser', 'kinetic'], shd: ['adaptive'] },
          lo: { hull: process.argv[4] || 'lancer', wep: 'laser', wep2: 'kinetic', shd: 'adaptive', paint: 1 },
          created: Date.now(),
        },
      },
    }),
  );
  process.exit(0);
}
const WebSocket = require('ws');
const SECS = +(process.argv[2] || 40),
  HULL = process.argv[3] || 'lancer',
  URL = process.env.URL || 'ws://localhost:8099/ws';
const ws = new WebSocket(URL);
const send = o => ws.send(JSON.stringify(o));
let you = 0,
  me = null,
  rocks = [],
  off = null,
  seq = 0,
  pend = [],
  out = [],
  cd = 99,
  tgt = null,
  lastSk = 0;
const others = new Map();
const R = {
  corr: 0,
  errSum: 0,
  errMax: 0,
  skills: {},
  turretsSeen: new Set(),
  turretShots: 0,
  turretGone: 0,
  cloakRows: 0,
  cloakHiddenOK: 0,
  cloakLeak: 0,
  siegeRows: 0,
  mySkill: 0,
  mySkillActive: 0,
  siegeSpd: [],
  freeSpd: [],
  dmg: 0,
  kills: 0,
  deaths: 0,
  hullsInMatch: {},
};
const srvNow = () => Date.now() + (off || 0),
  _a = new T.Vector3(),
  _l = new T.Vector3(),
  _o = new T.Vector3(),
  _v = new T.Vector3(),
  _iq = new T.Quaternion();
function interp(o, rt) {
  const b = o.buf;
  if (!b.length) return;
  const L = b[b.length - 1];
  o.vel.set(...L.v);
  o.pos.set(...L.p).addScaledVector(o.vel, Math.min(0.25, Math.max(0, (rt - L.ts) / 1000)));
}
function apply(c) {
  if (c[8] & 28) for (let i = 0; i < 3; i++) if (c[8] & (4 << i)) S.useSkill(me, i);
  me.thr = c[6];
  S.fly(me, S.STEP, { yaw: c[1], pitch: c[2], roll: c[3], strafe: c[4], lift: c[5], boost: c[7] });
  S.collide(me, rocks, () => {});
  S.gunCool(me, S.STEP);
  S.skillTick(me, S.STEP);
  if (c[8] & 3)
    for (const sl of [0, 1])
      if (c[8] & (1 << sl)) S.gunFire(me, S.cmdAim(me, c, 10 + sl * 3, _a), sl, S.shotRand(c[0], sl), _o, _v);
}
ws.on('open', () => {
  send({ t: 'hello', token: TOK, callsign: 'HullTest' });
  setTimeout(() => send({ t: 'practice', mode: process.env.MODE || 'dom' }), 300);
});
ws.on('message', d => {
  const m = JSON.parse(d);
  if (m.t === 'welcome' || m.t === 'prof') {
  }
  if (m.t === 'match') {
    you = m.you;
    rocks = S.genArena(m.seed);
    for (const i of m.ships) {
      R.hullsInMatch[i.lo.hull] = (R.hullsInMatch[i.lo.hull] || 0) + 1;
      if (i.id === you) {
        me = S.newShip({ id: i.id, team: i.team, lo: i.lo, human: i.human, up: i.up });
        me.pos.set(...i.p);
        me.q.set(...i.q);
        me.spawnN = i.sp;
        me.alive = true;
      } else {
        const o = S.newShip({ id: i.id, team: i.team, lo: i.lo, human: i.human, up: i.up });
        o.buf = [];
        o.alive = i.alive;
        others.set(i.id, o);
      }
    }
  }
  if (m.t === 's') {
    const o = m.ts - Date.now();
    if (off === null || o > off) off = o;
    else off += (o - off) * 0.02;
    cd = m.cd;
    for (const t of m.tu || []) R.turretsSeen.add(t[0]);
    for (const a of m.s) {
      const fl = a[13];
      if (fl & 256) R.siegeRows++;
      const o2 = others.get(a[0]);
      if (!o2) continue;
      o2.alive = !!(fl & 1);
      if (fl & 128) {
        R.cloakRows++;
        if (o2.team !== me.team) {
          if (a[1] === 0 && a[2] === 0 && a[3] === 0) R.cloakHiddenOK++;
          else R.cloakLeak++;
        }
        o2.hid = o2.team !== me.team;
        if (o2.hid) continue;
      } else o2.hid = false;
      o2.buf.push({ ts: m.ts, p: [a[1], a[2], a[3]], v: [a[8], a[9], a[10]] });
      if (o2.buf.length > 40) o2.buf.shift();
    }
  }
  if (m.t === 'e')
    for (const e of m.e) {
      if (e[0] === 'sk') {
        const s = e[1] === you ? 'me:' + e[2] : e[2];
        R.skills[s] = (R.skills[s] || 0) + 1;
      } else if (e[0] === 'tf') R.turretShots++;
      else if (e[0] === 'tx') R.turretGone++;
      else if (e[0] === 'dm' && e[1] === you) R.dmg += e[3];
      else if (e[0] === 'k') {
        if (e[2] === you && me) {
          me.alive = false;
          R.deaths++;
        }
        if (e[1] === you) R.kills++;
      } else if (e[0] === 'sp' && e[1] === you && me) {
        me.pos.set(e[2], e[3], e[4]);
        me.q.set(e[5], e[6], e[7], e[8]);
        me.spawnN = e[9];
        me.vel
          .set(0, 0, -1)
          .applyQuaternion(me.q)
          .multiplyScalar(me.st.spd * 0.6);
        me.av.set(0, 0, 0);
        me.alive = true;
        S.skillReset(me);
        me.heat = me.heat2 = 0;
        me.oh = me.oh2 = false;
        me.fireT = me.fireT2 = 0;
        pend = [];
        out = [];
      } else if (e[0] === 'sp') {
        const o = others.get(e[1]);
        if (o) {
          o.buf = [{ ts: srvNow() - 200, p: [e[2], e[3], e[4]], v: [0, 0, 0] }];
          o.alive = true;
        }
      }
    }
  if (m.t === 'm' && me && me.alive && m.sp === me.spawnN) {
    S.setSkillState(me, m.sk);
    const old = me.pos.clone();
    me.pos.set(...m.p);
    me.q.set(...m.q);
    me.vel.set(...m.v);
    me.av.set(...m.av);
    me.boostE = m.be;
    me.boostCooldown = m.bcd || 0;
    me.thr = m.thr;
    const w = m.w;
    me.heat = w[0];
    me.heat2 = w[1];
    me.oh = !!(w[2] & 1);
    me.oh2 = !!(w[2] & 2);
    me.fireT = w[3];
    me.fireT2 = w[4];
    me.side = w[5];
    me.side2 = w[6];
    while (pend.length && pend[0][0] <= m.ack) pend.shift();
    for (const c of pend) apply(c);
    const e = old.distanceTo(me.pos);
    R.corr++;
    R.errSum += e;
    R.errMax = Math.max(R.errMax, e);
  }
});
let t0 = 0,
  acc = 0,
  last = Date.now();
const iv = setInterval(() => {
  const now = Date.now(),
    dt = (now - last) / 1000;
  last = now;
  if (!me || cd > 0) return;
  if (!t0) t0 = now;
  const rt = srvNow() - 130;
  for (const o of others.values()) if (o.alive && !o.hid) interp(o, rt);
  if (me.alive) acc = Math.min(acc + dt, 0.25);
  while (acc >= S.STEP && me.alive) {
    acc -= S.STEP;
    if (!tgt || !tgt.alive || tgt.hid) {
      tgt = null;
      let bd = 1e9;
      for (const o of others.values())
        if (o.alive && !o.hid && o.team !== me.team) {
          const d = o.pos.distanceTo(me.pos);
          if (d < bd) {
            bd = d;
            tgt = o;
          }
        }
    }
    let c = [++seq, 0, 0, 0, 0, 0, 1, false],
      fb = 0;
    if (tgt) {
      S.leadPt(me, tgt, S.pspd(me, 0), _l);
      _a.subVectors(_l, me.pos).normalize();
      _iq.copy(me.q).invert();
      const loc = _a.clone().applyQuaternion(_iq);
      c[1] = S.clamp(Math.atan2(-loc.x, -loc.z) * 3, -1, 1);
      c[2] = S.clamp(Math.atan2(loc.y, Math.hypot(loc.x, loc.z)) * 3, -1, 1);
      S.fwdOf(me, _o);
      if (_o.dot(_a) > 0.985 && _l.distanceTo(me.pos) < S.srange(me, 0)) fb |= 1;
    }
    if (me.cd[2] <= 0 && now - lastSk > 3000 && tgt) {
      fb |= 16;
      lastSk = now;
      R.mySkill++;
    }
    if (fb) {
      c.push(fb, Math.round(rt), _a.x, _a.y, _a.z, _a.x, _a.y, _a.z);
    }
    pend.push(c);
    out.push(c);
    apply(c);
    if (S.skillAct(me, S.skillKey(me, 2)) > 0) R.mySkillActive++;
    const sp = me.vel.length();
    if (me.sgT > 0 && me.sgT < S.SG_T - 1.5) R.siegeSpd.push(sp);
    else if (!(me.sgT > 0)) R.freeSpd.push(sp);
  }
  if (out.length) {
    send({ t: 'in', sp: me.spawnN, c: out, tg: tgt ? tgt.id : 0 });
    out = [];
  }
  if (now - t0 > SECS * 1000) {
    clearInterval(iv);
    const avg = a => (a.length ? Math.round(a.reduce((x, y) => x + y, 0) / a.length) : null);
    console.log(
      JSON.stringify({
        hull: me.lo.hull,
        hullsInMatch: R.hullsInMatch,
        skills: R.skills,
        turrets: R.turretsSeen.size,
        turretShots: R.turretShots,
        turretGone: R.turretGone,
        cloakRows: R.cloakRows,
        cloakHiddenOK: R.cloakHiddenOK,
        cloakLeak: R.cloakLeak,
        siegeRows: R.siegeRows,
        mySkillUses: R.mySkill,
        mySkillActiveSteps: R.mySkillActive,
        avgSpdSieged: avg(R.siegeSpd),
        avgSpdFree: avg(R.freeSpd),
        predErrAvg: +(R.errSum / Math.max(1, R.corr)).toFixed(3),
        predErrMax: +R.errMax.toFixed(3),
        dmg: R.dmg,
        kills: R.kills,
        deaths: R.deaths,
      }),
    );
    process.exit(0);
  }
}, 1000 / 120);
