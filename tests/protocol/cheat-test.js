// A hostile client: tries teleporting, a 3x speed hack and an out-of-range turn rate against the server.
const WebSocket = require('ws');
const T = require('three');
const S = require('./shared.js')(T);
const ws = new WebSocket('ws://localhost:8099/ws');
const mySk = {};
let you = 0,
  sp = 0,
  seq = 0,
  last = null,
  cd = 99,
  dmg = 0,
  myShots = 0,
  lastShotV = null;
const snapIds = new Set();
const hist = [];
const send = o => ws.send(JSON.stringify(o));
ws.on('open', () => {
  send({ t: 'hello', callsign: 'Cheater' });
  setTimeout(() => {
    send({ t: 'starter', hull: 'fighter' });
    send({ t: 'tutorial' });
  }, 200);
});
ws.on('message', d => {
  const m = JSON.parse(d);
  if (m.t === 'match') {
    you = m.you;
    sp = m.ships.find(s => s.id === you).sp;
  }
  if (m.t === 'e')
    for (const e of m.e) {
      if (e[0] === 'sp' && e[1] === you) sp = e[9];
      if (e[0] === 'dm' && e[1] === you) dmg += e[3];
      if (e[0] === 'sk' && e[1] === you) mySk[e[2]] = (mySk[e[2]] || 0) + 1;
      if (e[0] === 'f' && e[1] === you) {
        myShots++;
        lastShotV = new T.Vector3(...e[3][0]);
      }
      if (e[0] === 'bz' && e[1] === you) {
        myShots++;
        lastShotV = new T.Vector3(e[3], e[4], e[5]);
      }
    }
  if (m.t === 's') {
    cd = m.cd;
    for (const x of m.s) if (x[0] % 1 === 0) snapIds.add(x[0]);
    const a = m.s.find(x => x[0] === you);
    if (a)
      last = {
        t: Date.now(),
        p: new T.Vector3(a[1], a[2], a[3]),
        q: new T.Quaternion(a[4], a[5], a[6], a[7]),
        alive: a[13] & 1,
      };
  }
});
const wait = ms => new Promise(r => setTimeout(r, ms));
(async () => {
  while (cd > 0 || !last) await wait(100);
  await wait(300);
  // 1. teleport: old-style position report
  const p0 = last.p.clone();
  send({ t: 'st', sp, p: [0, 500, 0], q: [0, 0, 0, 1], v: [0, 0, 0] });
  await wait(600);
  console.log(
    'teleport  : moved',
    last.p.distanceTo(p0).toFixed(1),
    'm in 0.6 s (target was',
    new T.Vector3(0, 500, 0).distanceTo(p0).toFixed(0),
    'm away)',
  );
  // 2. speed hack: full throttle + boost, sending 3 inputs per 1/60 s for 4 s
  const a = last.p.clone(),
    t0 = Date.now();
  const iv = setInterval(() => {
    const c = [];
    for (let i = 0; i < 3; i++) c.push([++seq, 0, 0, 0, 0, 0, 1, true]);
    send({ t: 'in', sp, c });
  }, 1000 / 60);
  await wait(4000);
  clearInterval(iv);
  const dist = last.p.distanceTo(a),
    secs = (Date.now() - t0) / 1000,
    max =
      (S.HULLS.fighter.spd *
        1.65 *
        S.stats({ hull: 'fighter', wep: 'laser', wep2: 'laser', shd: 'adaptive' }, {}).spd) /
      S.HULLS.fighter.spd;
  console.log(
    'speed hack: server moved',
    dist.toFixed(0),
    'm in',
    secs.toFixed(1),
    's =',
    (dist / secs).toFixed(0),
    'm/s (legal top boost speed',
    (S.HULLS.fighter.spd * 1.65).toFixed(0),
    'm/s; 3x would be ~',
    (S.HULLS.fighter.spd * 1.65 * 3).toFixed(0),
    ')',
  );
  // 3. turn hack: yaw input of 50 (legal range is -1..1) for 1 s at the normal rate
  await wait(2000);
  const q0 = last.q.clone();
  const iv2 = setInterval(() => send({ t: 'in', sp, c: [[++seq, 50, 0, 0, 0, 0, 0.5, false]] }), 1000 / 60);
  await wait(1000);
  clearInterval(iv2);
  await wait(400);
  console.log(
    'turn hack : turned',
    ((q0.angleTo(last.q) * 180) / Math.PI).toFixed(0),
    'deg in ~1 s (legal max',
    ((S.HULLS.fighter.turn * 180) / Math.PI).toFixed(0),
    'deg/s)',
  );
  // 5. fake hits: the old 'hit' report claiming 3 bolts on every enemy, 30 times a second for 2 s
  const dmBefore = dmg;
  const enemies = [...snapIds].filter(id => id !== you);
  const ivh = setInterval(() => send({ t: 'hit', h: enemies.map(id => [id, 3, 0]) }), 33);
  await wait(2000);
  clearInterval(ivh);
  console.log('fake hits : damage credited', dmg - dmBefore, '(should be 0)');
  // 6. rapid fire: fire held on every input, sent 3x too fast, for 3 s; count shots the server actually fired
  const fBefore = myShots,
    t1 = Date.now();
  const fwd = new T.Vector3(0, 0, -1).applyQuaternion(last.q);
  const ivf = setInterval(() => {
    const c = [];
    for (let i = 0; i < 3; i++)
      c.push([++seq, 0, 0, 0, 0, 0, 0.3, false, 1, Date.now() - 150, fwd.x, fwd.y, fwd.z, fwd.x, fwd.y, fwd.z]);
    send({ t: 'in', sp, c });
  }, 1000 / 60);
  await wait(3000);
  clearInterval(ivf);
  await wait(1500);
  const shots = myShots - fBefore,
    s2 = (Date.now() - t1) / 1000;
  console.log(
    'rapid fire: alive',
    !!last.alive,
    '- server fired',
    shots,
    'shots in',
    s2.toFixed(1),
    's =',
    (shots / s2).toFixed(1),
    '/s (laser max',
    (1 / S.WEAPONS.laser.rof).toFixed(1),
    '/s, and heat cuts that further)',
  );
  // 7. aimbot outside the gun cone: aim 90 degrees off the nose; the server must fire along the nose instead
  await wait(3500);
  const side = new T.Vector3(1, 0, 0).applyQuaternion(last.q);
  lastShotV = null;
  const iva = setInterval(
    () =>
      send({
        t: 'in',
        sp,
        c: [[++seq, 0, 0, 0, 0, 0, 0.3, false, 1, Date.now() - 150, side.x, side.y, side.z, side.x, side.y, side.z]],
      }),
    1000 / 60,
  );
  await wait(600);
  clearInterval(iva);
  await wait(200);
  if (lastShotV) {
    const nose = new T.Vector3(0, 0, -1).applyQuaternion(last.q);
    console.log(
      'cone hack : shot left at',
      ((lastShotV.clone().normalize().angleTo(nose) * 180) / Math.PI).toFixed(1),
      'deg from the nose (asked for 90)',
    );
  } else console.log('cone hack : no shot fired');
  // 8. skill spam: all three skill buttons on every input, 3x too fast, for 3 s: cooldowns allow one use of each
  const iv8 = setInterval(() => {
    const c = [];
    for (let i = 0; i < 3; i++) c.push([++seq, 0, 0, 0, 0, 0, 0.3, false, 28, Date.now() - 150, 0, 0, -1, 0, 0, -1]);
    send({ t: 'in', sp, c });
  }, 1000 / 60);
  await wait(3000);
  clearInterval(iv8);
  await wait(1600);
  console.log('skill spam:', JSON.stringify(mySk), '(one of each expected)');
  // 4. crash damage spoofing is gone: 'crash' messages no longer exist; and old 'st' is ignored (test 1)
  process.exit(0);
})();
