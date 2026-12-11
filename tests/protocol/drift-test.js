// Headless test pilot: predicts its own ship like the real client, renders targets 130 ms in the past like the real client,
// leads and shoots them, and compares the hits it saw locally with the hits the server confirmed.
// usage: node aim-test.js [seconds] [mode tdm|tut]
const WebSocket = require('ws');
const T = require('three');
const S = require('./shared.js')(T);
const SECS = +(process.argv[2] || 25),
  MODE = process.argv[3] || 'tdm',
  URL = process.env.URL || 'ws://localhost:8099/ws';
const ws = new WebSocket(URL);
const send = o => ws.send(JSON.stringify(o));
let BOUND = 1000,
  you = 0,
  me = null,
  rocks = [],
  off = null,
  seq = 0,
  pend = [],
  out = [],
  cd = 99,
  tgt = null;
const others = new Map();
const st = { shots: 0, local: 0, server: 0, dmg: 0, corr: 0, errSum: 0, errMax: 0, kills: 0 };
const srvNow = () => Date.now() + (off || 0);
function interp(o, rt) {
  const b = o.buf;
  if (!b.length) return false;
  const L = b[b.length - 1];
  if (rt >= L.ts) {
    o.vel.set(...L.v);
    o.pos.set(...L.p).addScaledVector(o.vel, Math.min(0.25, (rt - L.ts) / 1000));
    return true;
  }
  let i = b.length - 1;
  while (i > 0 && b[i - 1].ts > rt) i--;
  if (i === 0) {
    o.pos.set(...b[0].p);
    o.vel.set(...b[0].v);
    return true;
  }
  const a = b[i - 1],
    c = b[i],
    k = S.clamp((rt - a.ts) / Math.max(1, c.ts - a.ts), 0, 1);
  o.pos.set(...a.p).lerp(new T.Vector3(...c.p), k);
  o.vel.set(...a.v).lerp(new T.Vector3(...c.v), k);
  return true;
}
const _a = new T.Vector3(),
  _l = new T.Vector3(),
  _f = new T.Vector3(),
  _o = new T.Vector3(),
  _v = new T.Vector3(),
  _iq = new T.Quaternion();
const WK = new Map(),
  NOTES = [],
  SKC = {},
  TH = { homing: 0, lockMsgs: 0, mMsgs: 0 },
  bolts = [],
  LH = new Set(),
  SH = new Set();
function apply(c, replay) {
  me.thr = c[6];
  S.fly(me, S.STEP, { yaw: c[1], pitch: c[2], roll: c[3], strafe: c[4], lift: c[5], boost: c[7] });
  S.collide(me, rocks, () => {}, BOUND);
  S.gunCool(me, S.STEP);
  if (c[8])
    for (const sl of [0, 1])
      if (c[8] & (1 << sl)) {
        const w = S.gunFire(me, S.cmdAim(me, c, 10 + sl * 3, _a), sl, S.shotRand(c[0], sl), _o, _v);
        if (w && !replay) {
          st.shots++;
          bolts.push({ p: _o.clone(), q: _o.clone(), v: _v.clone(), life: w.life, sq: c[0] * 2 + sl });
        }
      }
}
ws.on('open', () => {
  send(Object.assign({ t: 'hello', callsign: 'AimTest' }, process.env.TOK ? { token: process.env.TOK } : {}));
  setTimeout(() => {
    send({ t: 'starter', hull: 'fighter' });
    send(
      MODE === 'tut'
        ? { t: 'tutorial' }
        : MODE === 'drift'
          ? { t: 'sector', s: 'drift' }
          : { t: 'practice', mode: MODE },
    );
  }, 200);
});
ws.on('message', d => {
  const m = JSON.parse(d);
  if (m.t === 'match') {
    you = m.you;
    const SC = S.SECTORS[m.mode];
    rocks = SC
      ? S.genField(SC.seed, SC).concat(SC.station ? [{ c: new T.Vector3(), r: S.HUB_R }] : [])
      : S.genArena(m.seed);
    BOUND = SC ? SC.size : S.ARENA;
    for (const i of m.ships) {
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
    for (const a of m.s) {
      const o2 = others.get(a[0]);
      if (!o2) continue;
      o2.alive = !!(a[13] & 1);
      o2.prot = !!(a[13] & 4);
      o2.buf.push({ ts: m.ts, p: [a[1], a[2], a[3]], v: [a[8], a[9], a[10]] });
      if (o2.buf.length > 40) o2.buf.shift();
    }
  }
  if (m.t === 'e')
    for (const e of m.e) {
      if (e[0] === 'sp' && e[1] === you && me) {
        me.pos.set(e[2], e[3], e[4]);
        me.q.set(e[5], e[6], e[7], e[8]);
        me.spawnN = e[9];
        me.vel
          .set(0, 0, -1)
          .applyQuaternion(me.q)
          .multiplyScalar(me.st.spd * 0.6);
        me.av.set(0, 0, 0);
        me.alive = true;
        me.heat = me.heat2 = 0;
        me.oh = me.oh2 = false;
        me.fireT = me.fireT2 = 0;
        me.side = me.side2 = 1;
        me.boostE = 1;
        me.thr = 0.8;
        pend = [];
        out = [];
        acc = 0;
      } else if (e[0] === 'sp') {
        const o = others.get(e[1]);
        if (o) {
          o.buf = [{ ts: srvNow() - 200, p: [e[2], e[3], e[4]], v: [0, 0, 0] }];
          o.alive = true;
        }
      } else if (e[0] === 'add') {
        const i = e[1];
        if (i.id !== you && !others.has(i.id)) {
          const o = S.newShip({ id: i.id, team: i.team, lo: i.lo, human: i.human, up: i.up });
          o.buf = [];
          o.alive = false;
          others.set(i.id, o);
        }
      } else if (e[0] === 'rem') {
        others.delete(e[1]);
      } else if (e[0] === 'wk') {
        WK.set(e[1], new T.Vector3(e[2], e[3], e[4]));
      } else if (e[0] === 'wr') {
        WK.delete(e[1]);
      } else if (e[0] === 'k') {
        if (e[2] === you && me) {
          me.alive = false;
          st.deaths = (st.deaths || 0) + 1;
        }
        if (e[1] === you) st.kills++;
      } else if (e[0] === 'dm' && e[1] === you) {
        st.server++;
        st.dmg += e[3];
      } else if (e[0] === 'bh' && e[1] === you) SH.add(e[2]);
      else if (e[0] === 'sk') SKC[e[2]] = (SKC[e[2]] || 0) + 1;
      else if (e[0] === 'f' && e[5]) TH.homing++;
    }
  if (m.t === 'note') NOTES.push(m.msg);
  if (m.t === 'cg') st.cg = m;
  if (m.t === 'm') {
    TH.mMsgs++;
    if (m.lk && m.lk.length) TH.lockMsgs++;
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
    for (const c of pend) apply(c, true);
    const e = old.distanceTo(me.pos);
    if (e > 0.3) console.error('  big correction', e.toFixed(2), 'm, pending', pend.length);
    st.corr++;
    st.errSum += e;
    st.errMax = Math.max(st.errMax, e);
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
  for (const o of others.values()) if (o.alive) interp(o, rt);
  // my bolts vs targets as I see them
  for (let i = bolts.length - 1; i >= 0; i--) {
    const b = bolts[i];
    b.q.copy(b.p);
    b.p.addScaledVector(b.v, dt);
    b.life -= dt;
    let hit = false;
    for (const o of others.values())
      if (o.alive && o.team !== me.team && S.segDist(b.q, b.p, o.pos) < o.r) {
        hit = true;
        if (!o.prot) LH.add(b.sq);
        break;
      }
    if (hit || S.hitsWorld(b.p, rocks) || b.life <= 0) bolts.splice(i, 1);
  }
  if (me.alive) acc = Math.min(acc + dt, 0.25);
  while (acc >= S.STEP && me.alive) {
    acc -= S.STEP;
    if (!tgt || !tgt.alive || tgt.pos.distanceTo(me.pos) > 700) {
      tgt = null;
      let bd = 1e9;
      for (const o of others.values())
        if (o.alive && o.team !== me.team) {
          const d = o.pos.distanceTo(me.pos);
          if (d < bd) {
            bd = d;
            tgt = o;
          }
        }
    }
    let c = [++seq, 0, 0, 0, 0, 0, 0.45, false];
    let wk = null,
      wd = 1e9;
    for (const p of WK.values()) {
      const d = p.distanceTo(me.pos);
      if (d < wd) {
        wd = d;
        wk = p;
      }
    }
    if (MODE === 'drift' && wk && wd < 600 && (!tgt || tgt.pos.distanceTo(me.pos) > 300)) {
      _a.subVectors(wk, me.pos).normalize();
      _iq.copy(me.q).invert();
      const loc = _a.clone().applyQuaternion(_iq);
      c[1] = S.clamp(-loc.x * 5, -1, 1);
      c[2] = S.clamp(loc.y * 5, -1, 1);
      c[6] = wd < 60 ? 0.2 : 0.9;
    } else if (tgt) {
      const w = S.wepOf(me.lo, 0);
      S.leadPt(me, tgt, w.spd, _l);
      _a.subVectors(_l, me.pos).normalize();
      _iq.copy(me.q).invert();
      const loc = _a.clone().applyQuaternion(_iq);
      c[1] = S.clamp(-loc.x * 5, -1, 1);
      c[2] = S.clamp(loc.y * 5, -1, 1);
      const dist = tgt.pos.distanceTo(me.pos);
      c[6] = dist < 160 ? -0.25 : dist < 300 ? 0.3 : 0.8;
      S.fwdOf(me, _f);
      if (_f.dot(_a) > Math.cos(0.045) && dist < S.wrange(me.lo, 0) * 0.9) {
        const q4 = x => Math.round(x * 1e4) / 1e4;
        c.push(1, Math.round(rt), q4(_a.x), q4(_a.y), q4(_a.z), q4(_a.x), q4(_a.y), q4(_a.z));
      }
    }
    pend.push(c);
    out.push(c);
    apply(c, false);
  }
  if (out.length >= 2) {
    send({ t: 'in', sp: me.spawnN, c: out });
    out = [];
  }
  if (now - t0 > SECS * 1000) {
    clearInterval(iv);
    const pct = x => (st.shots ? ((100 * x) / st.shots).toFixed(1) + '%' : '-');
    let both = 0;
    for (const x of LH) if (SH.has(x)) both++;
    if (MODE === 'drift')
      console.log(
        'drift:',
        JSON.stringify({
          kills: st.kills,
          deaths: st.deaths || 0,
          pirates: [...others.values()].filter(o => o.team !== me.team).length,
          wrecksOpen: WK.size,
          cargo: st.cg && st.cg.cargo,
          salvageXP: st.cg && st.cg.skills.salvage,
          notes: [...new Set(NOTES)].slice(0, 6),
        }),
      );
    console.log(
      'bot skills used',
      JSON.stringify(SKC),
      '| homing rockets fired',
      TH.homing,
      '| share of updates with me locked',
      ((TH.lockMsgs / Math.max(1, TH.mMsgs)) * 100).toFixed(0) + '%',
    );
    console.log(
      JSON.stringify({
        seen: LH.size,
        landed: SH.size,
        both,
        seenButMissed: LH.size - both,
        unseenButLanded: SH.size - both,
        agree: LH.size ? ((both / LH.size) * 100).toFixed(0) + '%' : '-',
        rewind: process.env.TAG || '',
        shots: st.shots,
        localHits: st.local,
        serverHits: st.server,
        localRate: pct(st.local),
        serverRate: pct(st.server),
        serverVsLocal: st.local ? (st.server / st.local).toFixed(2) : '-',
        dmg: st.dmg,
        kills: st.kills,
        avgCorr: (st.errSum / Math.max(1, st.corr)).toFixed(3),
        maxCorr: st.errMax.toFixed(2),
      }),
    );
    process.exit(0);
  }
}, 1000 / 120);
