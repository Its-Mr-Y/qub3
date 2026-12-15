// Headless miner: boot into the Hub, take the gate to Haven (test servers: QUB3_TEST=1 teleports to the gate), mine the nearest
// asteroid until cargo is full or time runs out. Haven has no station any more: unloading is checked by hub-test.js.
const WebSocket = require('ws'),
  T = require('three'),
  S = require('./shared.js')(T);
const URL = process.env.URL || 'ws://localhost:8099/ws',
  SECS = +(process.argv[2] || 40),
  NAME = process.argv[3] || 'Miner';
const ws = new WebSocket(URL),
  send = o => ws.send(JSON.stringify(o));
let lastLog = 0,
  you = 0,
  sp = 0,
  seq = 0,
  field = null,
  me = null,
  cg = null,
  vx = 0,
  notes = [],
  phase = 'fly',
  tgt = null,
  others = 0;
ws.on('open', () => send({ t: 'hello', callsign: NAME }));
ws.on('message', d => {
  const m = JSON.parse(d);
  if (m.t === 'welcome') {
    send({ t: 'starter', hull: 'frigate' });
    setTimeout(() => send({ t: 'sector', s: 'haven' }), 200);
  }
  if (m.t === 'match' && m.mode === 'hub') {
    setTimeout(() => send({ t: 'tp', p: S.SECTORS.hub.gates.find(g => g.to === 'haven').p }), 300);
    return;
  }
  if (m.t === 'match') {
    you = m.you;
    field = S.genField(S.SECTORS.haven.seed, S.SECTORS.haven);
    me = { pos: new T.Vector3(), q: new T.Quaternion() };
    const i = m.ships.find(s => s.id === you);
    sp = i.sp;
    me.pos.set(...i.p);
    me.q.set(...i.q);
    others = m.ships.length - 1;
    for (const [aid, vis] of m.mined || []) {
    }
  }
  if (m.t === 'e')
    for (const e of m.e) {
      if (e[0] === 'sp' && e[1] === you) sp = e[9];
      if (e[0] === 'vx' && e[3] === you) vx++;
    }
  if (m.t === 'm' && me) {
    me.pos.set(...m.p);
    me.q.set(...m.q);
  }
  if (m.t === 'cg') cg = m;
  if (m.t === 'note') notes.push(m.msg);
});
const t0 = Date.now();
const _d = new T.Vector3(),
  _iq = new T.Quaternion(),
  _f = new T.Vector3();
const iv = setInterval(() => {
  if (!me || !field) return;
  const el = (Date.now() - t0) / 1000;
  if (!tgt) {
    let bd = 1e9;
    for (const a of field) {
      const dd = a.c.distanceTo(me.pos);
      if (dd < bd) {
        bd = dd;
        tgt = a;
      }
    }
  }
  const full = cg && S.ORES.reduce((n, k) => n + cg.cargo[k], 0) >= cg.cap;
  if (phase === 'fly' && tgt.c.distanceTo(me.pos) < tgt.r + 70) phase = 'mine';
  if (phase === 'mine' && (full || el > SECS * 0.7)) phase = 'home';
  if (phase === 'fly' && me.pos.length() < 130 && !me.out) {
    var goal = new T.Vector3(0, 40, 0).add(tgt.c.clone().setY(0).normalize().multiplyScalar(140));
  } else {
    me.out = true;
    var goal =
      phase === 'home'
        ? Math.hypot(me.pos.x, me.pos.z) > 100
          ? new T.Vector3(0, 40, 0).add(me.pos.clone().setY(0).normalize().multiplyScalar(100))
          : new T.Vector3(0, 20, 0)
        : tgt.c;
  }
  if (Date.now() - lastLog > 4000) {
    lastLog = Date.now();
    console.error(
      '  t',
      el.toFixed(0),
      phase,
      'pos',
      me.pos.toArray().map(Math.round).join(','),
      'to',
      goal.toArray().map(Math.round).join(','),
      'cubes',
      vx,
      'aimdot',
      S.fwdOf(me, new T.Vector3()).dot(new T.Vector3().subVectors(goal, me.pos).normalize()).toFixed(3),
    );
  }
  _d.subVectors(goal, me.pos).normalize();
  _iq.copy(me.q).invert();
  const loc = _d.clone().applyQuaternion(_iq);
  const c = [
    ++seq,
    S.clamp(-loc.x * 4, -1, 1),
    S.clamp(loc.y * 4, -1, 1),
    0,
    0,
    0,
    phase === 'mine' ? 0 : phase === 'home' ? 0.9 : 0.8,
    false,
  ];
  S.fwdOf(me, _f);
  if (phase === 'mine' && _f.dot(_d) > Math.cos(0.08))
    c.push(1 | 32, Date.now() - 130, _d.x, _d.y, _d.z, _d.x, _d.y, _d.z);
  send({ t: 'in', sp, c: [c] });
  if (phase === 'home' || el > SECS) {
    clearInterval(iv);
    console.log(
      JSON.stringify({
        asteroid: tgt.id,
        dist: Math.round(tgt.c.length()),
        cubesMined: vx,
        cargo: cg && cg.cargo,
        cap: cg && cg.cap,
        vault: cg && cg.vault,
        skills: cg && { mining: cg.skills.mining, hauling: cg.skills.hauling, miningLvl: S.levelOf(cg.skills.mining) },
        othersHere: others,
        notes: [...new Set(notes)],
      }),
    );
    process.exit(0);
  }
}, 1000 / 60);
