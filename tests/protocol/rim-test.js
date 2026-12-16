// Current Black Rim PvE regression with two disposable pilots.
// Verify unrestricted gate travel, friendly-fire protection with real weapon inputs,
// environmental-death cargo/fit retention, same-ship reconnect and persisted state.
// Run only through test-support/run.cjs --suite=rim-cargo.
const WebSocket = require('ws'),
  T = require('three'),
  S = require('./shared.js')(T),
  fs = require('fs');
const URL = process.env.URL || 'ws://localhost:8099/ws',
  TA = 'a'.repeat(47) + '1',
  TB = 'b'.repeat(47) + '2';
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
        owned: { hull: ['fighter'] },
        lo: { hull: 'fighter', wep: 'laser', wep2: 'laser', shd: 'refractor' },
        los: {},
        up: {},
        cargo: {},
        vault: {},
        fit: {},
        skills: {},
        fitMoved: 1,
        named: true,
        tutDone: true,
      },
      o,
    );
  const g = S.SECTORS.hub.gates.find(x => x.to === 'rim').p,
    r = S.SECTORS.rim.gates[0].p;
  fs.writeFileSync(
    process.argv[3],
    JSON.stringify({
      players: {
        [TA]: base({
          callsign: 'RimA',
          cargo: { ferrite: 20, pyrene: 5, rim_hushkite: 1, armor1: 1, prismBait: 2 },
          vault: { haven_crumbpod: 2 },
          flog: { haven_crumbpod: 7 },
          fit: { util: 'armor1', tool: 'rig1' },
          bait: { item: 'prismBait', n: 3 },
          loc: { s: 'hub', p: [g[0] * 0.99, g[1], g[2] * 0.99] },
        }),
        [TB]: base({
          callsign: 'RimB',
          lo: { hull: 'fighter', wep: 'laser', wep2: 'laser', shd: 'refractor' },
          loc: { s: 'rim', p: [r[0], r[1], r[2] + 80] },
        }),
      },
      bots: null,
      steam: {},
      bans: {},
    }),
  );
  console.log('seeded', process.argv[3]);
  process.exit(0);
}
const log = (...a) => console.log(((Date.now() - T0) / 1000).toFixed(1).padStart(5), ...a),
  T0 = Date.now(),
  R = {};
let fails = 0;
const ok = (c, msg) => {
  console.log(c ? '  PASS' : '  FAIL', msg);
  if (!c) fails++;
};
function pilot(name, tok) {
  const P = {
    name,
    tok,
    seq: 0,
    ship: null,
    others: new Map(),
    events: [],
    notes: [],
    mode: null,
    team: null,
    id: 0,
    sp: 0,
    cg: null,
    warn: null,
    wrecks: new Map(),
    cmd: null,
  };
  P.connect = () =>
    new Promise(res => {
      const ws = new WebSocket(URL);
      P.ws = ws;
      ws.on('open', () => {
        ws.send(JSON.stringify({ t: 'hello', token: tok }));
        setTimeout(() => {
          ws.send(JSON.stringify({ t: 'sector' }));
          res();
        }, 300);
      });
      ws.on('message', d => {
        const m = JSON.parse(d);
        if (m.t === 'welcome') P.welcome = m;
        if (m.loss) P.loss = m.loss;
        if (m.t === 'match') {
          P.mode = m.mode;
          P.id = m.you;
          const me = m.ships.find(s => s.id === m.you);
          P.team = me.team;
          P.sp = me.sp;
          P.pos = new T.Vector3(...me.p);
          P.q = new T.Quaternion(...me.q);
          P.others.clear();
          for (const s of m.ships)
            if (s.id !== m.you)
              P.others.set(s.id, {
                id: s.id,
                team: s.team,
                name: s.name,
                human: s.human,
                pos: new T.Vector3(...s.p),
                alive: s.alive,
              });
          P.wrecks = new Map((m.wrecks || []).map(w => [w[0], new T.Vector3(w[1], w[2], w[3])]));
          log(
            name,
            'in',
            m.mode,
            'ship',
            m.you,
            'team',
            m.team === undefined ? me.team : m.team,
            'ships',
            m.ships.length,
          );
        }
        if (m.t === 'm') {
          P.pos = new T.Vector3(...m.p);
          P.q = new T.Quaternion(...m.q);
          P.sp = m.sp;
        }
        if (m.t === 's')
          for (const a of m.s) {
            const o = P.others.get(a[0]);
            if (o) {
              o.pos.set(a[1], a[2], a[3]);
              o.alive = !!(a[13] & 1);
              o.prot = !!(a[13] & 4);
            }
          }
        if (m.t === 'e')
          for (const e of m.e) {
            P.events.push(e);
            if (e[0] === 'sp' && e[1] === P.id) {
              P.sp = e[9];
              P.pos = new T.Vector3(e[2], e[3], e[4]);
              P.q = new T.Quaternion(e[5], e[6], e[7], e[8]);
            }
            if (e[0] === 'add' && e[1].id !== P.id)
              P.others.set(e[1].id, {
                id: e[1].id,
                team: e[1].team,
                name: e[1].name,
                human: e[1].human,
                pos: new T.Vector3(...e[1].p),
                alive: e[1].alive,
              });
            if (e[0] === 'rem') P.others.delete(e[1]);
            if (e[0] === 'wk') {
              P.wrecks.set(e[1], new T.Vector3(e[2], e[3], e[4]));
              P.wN = P.wN || {};
              P.wN[e[1]] = e[5];
            }
            if (e[0] === 'wr') P.wrecks.delete(e[1]);
          }
        if (m.t === 'cg') P.cg = m;
        if (m.t === 'rimwarn') {
          P.warn = m;
          P.warns = (P.warns || 0) + 1;
        }
        if (m.t === 'note') {
          P.notes.push(m.msg);
        }
        if (m.t === 'left') P.mode = null;
      });
    });
  // fly: steer toward a point (or hold), optionally firing straight at it
  P.tick = () => {
    if (!P.ws || P.ws.readyState !== 1 || !P.mode || !P.pos) return;
    const c = [++P.seq, 0, 0, 0, 0, 0, S.THR_MIN, false];
    const k = P.cmd;
    if (k && k.to) {
      const d = k.to.clone().sub(P.pos),
        dist = d.length();
      d.normalize();
      const loc = d.clone().applyQuaternion(P.q.clone().invert());
      c[1] = S.clamp(-loc.x * 4, -1, 1);
      c[2] = S.clamp(loc.y * 4, -1, 1);
      c[6] = k.stand
        ? dist < k.stand
          ? S.THR_MIN
          : dist < k.stand + 60
            ? 0
            : 0.5
        : k.hold
          ? dist > 10
            ? 0.3
            : 0
          : k.thr !== undefined
            ? k.thr
            : dist < 40
              ? S.THR_MIN
              : 0.8;
      if (k.fire && loc.z < -0.97) c.push(1, Date.now(), d.x, d.y, d.z, d.x, d.y, d.z);
    }
    P.ws.send(JSON.stringify({ t: 'in', sp: P.sp, c: [c] }));
  };
  return P;
}
const sleep = ms => new Promise(r => setTimeout(r, ms)),
  until = async (f, ms, step = 100) => {
    const t = Date.now();
    while (Date.now() - t < ms) {
      if (f()) return true;
      await sleep(step);
    }
    return false;
  };
(async () => {
  const A = pilot('A', TA),
    B = pilot('B', TB);
  setInterval(() => {
    A.tick();
    B.tick();
  }, 1000 / 60);
  const AG = new T.Vector3(...S.SECTORS.hub.gates.find(x => x.to === 'rim').p);
  A.cmd = { to: AG, hold: true };
  await A.connect();
  ok(await until(() => A.mode === 'rim', 8000), 'A travels from the Hub into current PvE Black Rim');
  ok(!A.warn, 'PvE travel does not show a retired full-loot PvP warning');
  A.cmd = { to: A.pos.clone(), hold: true };
  await B.connect();
  ok(await until(() => B.mode === 'rim', 3000), 'B resumes in Black Rim');
  ok(await until(() => B.others.has(A.id) && A.others.has(B.id), 3000), 'pilots receive each other');
  ok(A.team === B.team, 'PvE pilots share a friendly team');
  // B hunts A; A sits still
  B.cmd = {
    get to() {
      const a = B.others.get(A.id);
      return a ? a.pos.clone() : null;
    },
    fire: true,
    stand: 140,
  };
  const aimT = setInterval(() => {
    const a = B.others.get(A.id);
    if (!a || !B.pos) return;
    const q = new T.Quaternion().setFromUnitVectors(new T.Vector3(0, 0, -1), a.pos.clone().sub(B.pos).normalize());
    B.ws.send(JSON.stringify({ t: 'tp', q: [q.x, q.y, q.z, q.w] }));
  }, 250); // test servers only: keep B's nose on A
  ok(
    await until(
      () => B.others.has(A.id) && !B.others.get(A.id).prot && B.others.get(A.id).pos.distanceTo(B.pos) < 180,
      15000,
    ),
    'target is in weapon range after arrival protection ends',
  );
  const beforeShots = B.events.filter(e => (e[0] === 'f' || e[0] === 'bz') && e[1] === B.id).length;
  await sleep(3500);
  clearInterval(aimT);
  B.cmd = { to: B.pos.clone(), hold: true };
  ok(
    B.events.filter(e => (e[0] === 'f' || e[0] === 'bz') && e[1] === B.id).length > beforeShots,
    'real weapon inputs produced authoritative shots',
  );
  ok(
    !B.events.some(e => e[0] === 'dm' && e[1] === B.id && e[2] === A.id) &&
      !A.events.some(e => e[0] === 'k' && e[2] === A.id),
    'friendly shots cannot damage or kill a PvE pilot',
  );
  const carried = { ferrite: 20, pyrene: 5, rim_hushkite: 1, armor1: 1, prismBait: 2 };
  const retained = () => Object.entries(carried).every(([k, n]) => A.cg?.cargo[k] === n);
  ok(retained(), 'friendly fire leaves the entire hold intact');
  const beforeWrecks = new Set(B.wrecks.keys());
  A.ws.send(JSON.stringify({ t: 'tp', hurt: 100000 })); // Local testhook: positive control for real server death.
  ok(
    await until(() => A.events.some(e => e[0] === 'k' && e[2] === A.id), 3000),
    'environmental damage kills the pilot',
  );
  ok(await until(() => A.mode === 'hub', 9000), 'PvE death returns the pilot to the Hub');
  ok(retained(), 'all cargo survives a Black Rim PvE death');
  ok(![...B.wrecks.keys()].some(id => !beforeWrecks.has(id)), 'PvE pilot death creates no loot wreck');
  ok(!A.loss && !B.loss, 'no retired full-loot loss receipt is sent');
  ok(
    A.cg.fit.util === 'armor1' && A.cg.fit.tool === 'rig1' && A.cg.bait?.item === 'prismBait' && A.cg.bait.n === 3,
    'fitted modules and loaded bait survive',
  );
  ok(A.cg.vault.haven_crumbpod === 2 && A.cg.flog.haven_crumbpod === 7, 'vault and catch log survive');
  // PvE reconnect restores the same pilot, not the retired PvP logout ship
  const bid = B.id;
  B.cmd = null;
  B.ws.close();
  await sleep(1500);
  const B2 = pilot('B2', TB);
  setInterval(() => B2.tick(), 1000 / 60);
  await B2.connect();
  await until(() => B2.mode, 3000);
  ok(
    B2.mode === 'rim' && B2.welcome?.pid && B2.welcome.pid === B.welcome?.pid,
    'B reconnects to the same pilot in Black Rim',
  );
  ok(
    B2.welcome.prof.credits === B.welcome.prof.credits && !B2.others.has(bid),
    'reconnect preserves credits without leaving a duplicate pilot ship',
  );
  // B heads for the gate and spools back to the Hub.
  B2.cmd = { to: new T.Vector3(...S.SECTORS.rim.gates[0].p), hold: true };
  const sp0 = await until(
    () => B2.notes.some(n => n.startsWith('Jump drive spooling to ' + S.SECTORS.hub.name + ':')),
    40000,
  );
  ok(sp0, 'B starts spooling at the Black Rim gate');
  const ts = Date.now();
  ok(
    await until(() => B2.mode === 'hub', 9000),
    `B jumps to the Hub (${((Date.now() - ts) / 1000).toFixed(1)} s after the spool started)`,
  );
  const stored = JSON.parse(fs.readFileSync(process.env.QUB3_DATA, 'utf8')).players[TA];
  ok(
    stored.fit.util === 'armor1' &&
      stored.fit.tool === 'rig1' &&
      Object.entries(carried).every(([k, n]) => stored.cargo[k] === n),
    'saved pilot retains both fittings and the entire hold',
  );
  ok(!stored.lastRimLoss, 'PvE death does not persist a full-loot receipt');
  const drops = fs
    .readFileSync(process.env.QUB3_LEDGER, 'utf8')
    .trim()
    .split('\n')
    .filter(Boolean)
    .map(line => JSON.parse(line))
    .filter(e => e.k === 'drop' && e.name === 'RimA');
  ok(drops.length === 0, 'PvE death records no cargo debit in the ledger');
  console.log(fails ? `${fails} FAILED` : 'ALL PASSED');
  process.exit(fails ? 1 : 0);
})();
