// Ship-to-ship collisions and the v18 arena, against a test server started with QUB3_TEST=1 (practice vs bots).
// usage: node ram-test.js --seed <file>    then start the server with QUB3_DATA=<file> QUB3_TEST=1 LOADOUT_TIME=2    then node ram-test.js
const fs = require('fs'),
  T = require('three'),
  S = require('./shared.js')(T);
const TOK = 'r4'.repeat(24);
if (process.argv[2] === '--seed') {
  fs.writeFileSync(
    process.argv[3],
    JSON.stringify({
      players: {
        [TOK]: {
          callsign: 'Rammer',
          rating: 1100,
          w: 0,
          l: 0,
          d: 0,
          kills: 0,
          deaths: 0,
          matches: 3,
          credits: 0,
          picked: true,
          owned: { hull: ['fighter', 'frigate'] },
          lo: { hull: process.env.HULL || 'fighter', wep: 'laser', wep2: 'laser', shd: 'adaptive', paint: 1 },
          created: Date.now(),
        },
      },
    }),
  );
  process.exit(0);
}
const WebSocket = require('ws');
const ws = new WebSocket('ws://localhost:8099/ws'),
  send = o => ws.send(JSON.stringify(o)),
  msgs = [];
const results = [],
  ok = (n, p, i) => {
    results.push(!!p);
    console.log((p ? 'PASS ' : 'FAIL ') + n + (i ? '  (' + i + ')' : ''));
  };
const wait = ms => new Promise(r => setTimeout(r, ms)),
  until = async (fn, ms = 4000) => {
    const t = Date.now();
    while (Date.now() - t < ms) {
      const m = msgs.find(fn);
      if (m) return m;
      await wait(20);
    }
    return null;
  };
let you = 0,
  team = 0,
  sp = 0,
  seq = 0,
  snap = null,
  mt = null;
const bumps = [];
ws.on('message', d => {
  const m = JSON.parse(d);
  if (m.t === 's') snap = m;
  else if (m.t === 'm') sp = m.sp;
  else if (m.t === 'e') {
    for (const e of m.e) if (e[0] === 'bm') bumps.push(e);
  } else msgs.push(m);
});
ws.on('open', () => {
  send({ t: 'hello', token: TOK });
  setTimeout(() => send({ t: 'practice', mode: 'tdm' }), 300);
});
const lookQ = (from, to) => {
  const m = new T.Matrix4().lookAt(from, to, new T.Vector3(0, 1, 0));
  return new T.Quaternion().setFromRotationMatrix(m);
};
const row = id => snap && snap.s.find(a => a[0] === id);
let flyT = null;
const fly = on => {
  clearInterval(flyT);
  if (on)
    flyT = setInterval(() => {
      const c = [];
      for (let i = 0; i < 3; i++) c.push([++seq, 0, 0, 0, 0, 0, 1, true]);
      send({ t: 'in', sp, c });
    }, 50);
};
// put my ship 30 m ahead of another ship, nose to nose, and fly at it
async function ramInto(o) {
  const r = row(o.id);
  if (!r || !(r[13] & 1)) return null;
  const p = new T.Vector3(r[1], r[2], r[3]),
    v = new T.Vector3(r[8], r[9], r[10]),
    dir = v.lengthSq() > 1 ? v.clone().normalize() : new T.Vector3(0, 0, 1);
  const at = p.clone().addScaledVector(dir, 30),
    q = lookQ(at, p);
  bumps.length = 0;
  send({ t: 'tp', p: [at.x, at.y, at.z], q: [q.x, q.y, q.z, q.w] });
  await wait(60);
  const me0 = row(you),
    ot0 = row(o.id);
  fly(true);
  const t = Date.now();
  while (Date.now() - t < 1500 && !bumps.some(e => (e[5] === you || e[6] === you) && (e[5] === o.id || e[6] === o.id)))
    await wait(20);
  fly(false);
  await wait(250);
  const b = bumps.find(e => (e[5] === you || e[6] === you) && (e[5] === o.id || e[6] === o.id));
  return b && { cl: b[4], me0, me1: row(you), ot0, ot1: row(o.id) };
}
(async () => {
  mt = await until(m => m.t === 'match', 6000);
  you = mt.you;
  const mine = mt.ships.find(s => s.id === you);
  team = mine.team;
  sp = mine.sp;
  // the arena: static voxel cover rocks in 180-degree pairs and the derelict under the ring
  const A = S.genArena(mt.seed),
    hk = A.find(a => a.hulk);
  ok(
    'the arena has 32 voxel rocks and a derelict capital ship',
    A.filter(a => a.idx && !a.hulk).length === 32 && !!hk,
    `${A.reduce((n, a) => n + a.n, 0)} cubes, hulk ${hk && hk.n}`,
  );
  let pairs = true;
  for (let i = 0; i < 32; i += 2)
    pairs =
      pairs &&
      Math.abs(A[i].c.x + A[i + 1].c.x) < 1e-6 &&
      Math.abs(A[i].c.z + A[i + 1].c.z) < 1e-6 &&
      A[i].n === A[i + 1].n;
  ok('rocks come in mirrored pairs (same map for both teams)', pairs);
  const shapes = new Set(A.filter(a => !a.hulk).map(a => a.shape));
  ok('rock shapes vary (tunnels, hollows, craters)', shapes.size >= 3, [...shapes].join(', '));
  while (!snap || snap.cd > 0) await wait(100);
  while (row(you)[13] & 4) await wait(100); // spawn protection
  await wait(500);
  // 1. ram an enemy bot: both hulls take damage, shields untouched
  let hitE = null;
  for (let k = 0; k < 12 && !hitE; k++) {
    const foes = mt.ships.filter(s => s.team !== team);
    const o = foes[k % foes.length];
    const r = await ramInto(o);
    if (r && r.cl >= S.RAM_MIN) hitE = { o, ...r };
    await wait(300);
  }
  if (hitE) {
    const dh = hitE.me0[11] - hitE.me1[11],
      ds = hitE.me0[12] - hitE.me1[12],
      oh = hitE.ot0[11] - hitE.ot1[11];
    ok('ramming an enemy damages my hull', dh > 0, `closing ${hitE.cl} m/s, my hull -${dh}`);
    ok('ramming skips shields', ds <= 0, `my shield ${hitE.me0[12]}→${hitE.me1[12]}`);
    ok('the enemy hull takes damage too', oh > 0 || !(hitE.ot1[13] & 1), `enemy hull -${oh}`);
  } else ok('ramming an enemy causes a collision', false, 'no bump in 12 tries');
  // 2. bump a teammate: a bounce, no damage
  const allies = mt.ships.filter(s => s.team === team && s.id !== you);
  let hitA = null;
  for (let k = 0; k < 12 && !hitA; k++) {
    const r = await ramInto(allies[k % allies.length]);
    if (r && r.cl >= S.RAM_MIN) hitA = r;
    await wait(300);
  }
  if (hitA) {
    ok('teammates bounce off each other', true, `closing ${hitA.cl} m/s`);
    ok(
      'teammates take no ram damage',
      hitA.me1[11] >= hitA.me0[11] && hitA.ot1[11] >= hitA.ot0[11] - 1,
      `me ${hitA.me0[11]}→${hitA.me1[11]}, ally ${hitA.ot0[11]}→${hitA.ot1[11]}`,
    );
  } else ok('bumping a teammate causes a collision', false, 'no bump in 12 tries');
  // 3. ships never end up inside each other
  let worst = 0;
  for (let i = 0; i < 40; i++) {
    await wait(100);
    const s = snap.s.filter(a => a[13] & 1);
    for (let a = 0; a < s.length; a++)
      for (let b = a + 1; b < s.length; b++) {
        const ra = S.HULLS[mt.ships.find(x => x.id === s[a][0]).lo.hull].r,
          rb = S.HULLS[mt.ships.find(x => x.id === s[b][0]).lo.hull].r,
          d = Math.hypot(s[a][1] - s[b][1], s[a][2] - s[b][2], s[a][3] - s[b][3]);
        worst = Math.max(worst, ra + rb - d);
      }
  }
  ok('no two ships overlap in snapshots', worst < 1.5, `deepest overlap ${worst.toFixed(2)} m`);
  console.log(results.every(x => x) ? 'ALL PASS' : 'SOME FAILED');
  process.exit(0);
})();
