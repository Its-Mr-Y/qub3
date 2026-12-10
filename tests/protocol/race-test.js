// Time trial test: three headless pilots, one per course (Haven, the Drift, Black Rim), each flown by a simple autopilot.
// Checks per course: 'go' when crossing the start ring, every gate in order, 'end' with a time, a medal paid once,
// the board lists the pilot, and a second run pays nothing more. Also checks a death abandons the run (Black Rim pilot
// is hurt to death on a third run). Pirates and hunters stay on: racing gives no protection.
// usage: node race-test.js --seed /tmp/race.json
//        QUB3_TEST=1 PIRATES=0 RIM_HUNTERS=0 QUB3_DATA=/tmp/race.json PORT=8099 node server.js   then   node race-test.js
// With pirates and hunters on (drop PIRATES and RIM_HUNTERS), expect the Drift and Black Rim runs to be shot down and abandoned.
const WebSocket = require('ws'),
  T = require('three'),
  S = require('./shared.js')(T),
  RC = require('./racing.js'),
  fs = require('fs');
const URL = process.env.URL || 'ws://localhost:8099/ws';
const PIL = [
  ['haven', 'interceptor', 'a'],
  ['drift', 'fighter', 'b'],
  ['rim', 'fighter', 'c'],
].filter(p => !process.env.ONLY || p[0] === process.env.ONLY);
const tokOf = k => k.repeat(47) + '9';
if (process.argv[2] === '--seed') {
  const base = o =>
    Object.assign(
      {
        callsign: 'x',
        rating: 1000,
        w: 0,
        l: 0,
        d: 0,
        matches: 0,
        credits: 0,
        picked: true,
        owned: { hull: ['fighter', 'interceptor'] },
        lo: { hull: 'fighter', wep: 'laser', wep2: 'laser', shd: 'refractor' },
        los: {},
        up: {},
        cargo: {},
        vault: {},
        fit: {},
        skills: {},
        fitMoved: 1,
      },
      o,
    );
  const players = {};
  for (const [sec, hull, k] of PIL) {
    const g = S.SECTORS[sec].gates[0].p;
    players[tokOf(k)] = base({
      callsign: 'Racer' + sec,
      lo: { hull, wep: 'laser', wep2: 'laser', shd: 'refractor' },
      loc: { s: sec, p: [g[0] * 0.95, g[1], g[2] * 0.95] },
    });
  }
  fs.writeFileSync(process.argv[3], JSON.stringify({ players, bots: null, steam: {}, bans: {} }));
  console.log('seeded', process.argv[3]);
  process.exit(0);
}
const T0 = Date.now(),
  log = (...a) => console.log(((Date.now() - T0) / 1000).toFixed(1).padStart(5), ...a);
let fails = 0;
const ok = (c, msg) => {
  console.log(c ? '  PASS' : '  FAIL', msg);
  if (!c) fails++;
};
function run(sec, hull, k) {
  return new Promise(done => {
    const P = {
      sec,
      seq: 0,
      sp: 0,
      pos: null,
      q: null,
      race: [],
      boards: [],
      profs: [],
      notes: [],
      runs: 0,
      phase: 'wait',
    };
    const ws = new WebSocket(URL),
      send = o => ws.send(JSON.stringify(o));
    let track = null;
    ws.on('open', () => {
      send({ t: 'hello', token: tokOf(k) });
      setTimeout(() => send({ t: 'sector' }), 300);
    });
    const setup = () => {
      const g = track[0],
        n = new T.Vector3(...g.n),
        p = new T.Vector3(...g.c).addScaledVector(n, -160),
        q = new T.Quaternion().setFromUnitVectors(new T.Vector3(0, 0, -1), n);
      send({ t: 'tp', p: p.toArray(), q: q.toArray() });
      P.phase = 'fly';
      P.next = 0;
    };
    ws.on('message', d => {
      const m = JSON.parse(d);
      if (m.t === 'match') {
        P.mode = m.mode;
        P.id = m.you;
        if (m.mode !== sec) {
          log(sec, 'landed in', m.mode);
          return;
        }
        const me = m.ships.find(s => s.id === m.you);
        P.sp = me.sp;
        P.pos = new T.Vector3(...me.p);
        P.q = new T.Quaternion(...me.q);
        const cfg = S.SECTORS[sec],
          f = S.genField(cfg.seed, cfg);
        track = S.raceGates(sec, f, S.genHulks(cfg.seed, cfg, f));
        setTimeout(setup, 600);
      }
      if (m.t === 'e') for (const e of m.e) if (e[0] === 'sp' && e[1] === P.id) P.sp = e[9];
      if (m.t === 'm' && P.pos) {
        P.pos.set(...m.p);
        P.q.set(...m.q);
        P.sp = m.sp;
        P.ack = m.ack || 0;
      }
      if (m.t === 'race') {
        P.race.push(m);
        log(sec, 'race', JSON.stringify(m));
        if (m.k === 'go') P.next = 1;
        if (m.k === 'gate') P.next = m.next;
        if (m.k === 'end' || m.k === 'off') {
          P.runs++;
          P.phase = 'wait';
          if (P.runs < 2) setTimeout(setup, 800);
          else if (sec === 'rim' && P.runs === 2) {
            setTimeout(() => {
              setup();
              P.killAt = Date.now() + 4000;
            }, 800);
          } else finish();
        }
      }
      if (m.t === 'rboard') P.boards.push(m);
      if (m.t === 'prof') P.profs.push(m.prof.credits);
      if (m.t === 'note') P.notes.push(m.msg);
    });
    const _d = new T.Vector3(),
      _f = new T.Vector3(),
      iq = new T.Quaternion();
    const iv = setInterval(() => {
      if (process.env.DBG && P.pos && Date.now() - (P.dbgT || 0) > 3000) {
        P.dbgT = Date.now();
        log(
          sec,
          P.phase,
          'pos',
          P.pos.toArray().map(Math.round) + '',
          'next',
          P.next,
          track && track[P.next || 0].c + '',
        );
      }
      if (P.phase !== 'fly' || !track) return;
      if (P.seq - (P.ack || 0) > 3) return; // keep the server's input queue short, or the autopilot steers late and circles
      if (P.killAt && Date.now() > P.killAt) {
        P.killAt = 0;
        send({ t: 'tp', hurt: 99999 });
      }
      const G = track[P.next],
        gc = new T.Vector3(...G.c),
        gn = new T.Vector3(...G.n),
        dist = gc.distanceTo(P.pos),
        aim = gc.clone().addScaledVector(gn, -Math.min(60, dist * 0.35));
      _d.subVectors(aim, P.pos).normalize();
      iq.copy(P.q).invert();
      const loc = _d.clone().applyQuaternion(iq);
      S.fwdOf({ q: P.q }, _f);
      const al = _f.dot(_d);
      send({
        t: 'in',
        sp: P.sp,
        c: [
          [
            ++P.seq,
            S.clamp(-loc.x * 5, -1, 1),
            S.clamp(loc.y * 5, -1, 1),
            0,
            0,
            0,
            al > 0.8 ? 1 : al > 0.3 ? 0.6 : 0.25,
            al > 0.97,
            0,
            Date.now(),
          ],
        ],
      });
    }, 1000 / 60);
    const finish = () => {
      clearInterval(iv);
      ws.close();
      done(P);
    };
    setTimeout(
      () => {
        log(sec, 'timeout');
        finish();
      },
      (S.RACES[sec].par[2] * 5 + 40) * 1000,
    );
  });
}
(async () => {
  const res = await Promise.all(PIL.map(([s, h, k]) => run(s, h, k)));
  for (const P of res) {
    const R = S.RACES[P.sec],
      ends = P.race.filter(m => m.k === 'end'),
      gates = P.race.filter(m => m.k === 'gate');
    console.log(`\n${R.name} (${P.sec})`);
    ok(P.race.filter(m => m.k === 'go').length >= 2, 'started twice by crossing the start ring');
    ok(
      ends.length >= 1,
      `finished: ${ends.map(e => RC.formatRaceTime(e.time) + ' medal ' + e.medal + ' +' + e.cr + ' cr rank ' + e.rank).join(' | ')}`,
    );
    const nG = S.raceGates.length;
    ok(
      gates.slice(0, R.pts.length - 1).every((g, i) => g.next === i + 2 || (i === R.pts.length - 2 && g.next === 0)),
      'gates reported in order, last one points at the finish',
    );
    ok(ends.length < 2 || ends[1].cr === 0, 'a second run pays no more credits for the same medal');
    ok(
      ends.length && ends[0].medal >= 0 ? ends[0].cr === R.pay.slice(ends[0].medal).reduce((a, b) => a + b, 0) : true,
      'first medal pays its tier and every lower tier',
    );
    const lb = P.boards[P.boards.length - 1];
    ok(lb && lb.top.some(e => e[0] === 'Racer' + P.sec), 'board lists the pilot');
    if (P.sec === 'rim')
      ok(
        P.race.some(m => m.k === 'off' && /destroyed/.test(m.why)),
        'a death abandons the run (Black Rim keeps its rules)',
      );
    console.log('  notes:', [...new Set(P.notes)].slice(0, 6).join(' | '));
  }
  console.log(fails ? `\n${fails} FAILED` : '\nALL PASS');
  process.exit(fails ? 1 : 0);
})();
