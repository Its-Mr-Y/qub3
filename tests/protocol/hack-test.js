// Hacking, containers, tool mode, impact damage and the transaction log, against a test server started with QUB3_TEST=1.
// usage: node hack-test.js --seed <file>     then start the server with QUB3_DATA=<file> QUB3_TEST=1     then node hack-test.js
const fs = require('fs'),
  T = require('three'),
  S = require('./shared.js')(T);
const TOK = 'e5'.repeat(24);
if (process.argv[2] === '--seed') {
  fs.writeFileSync(
    process.argv[3],
    JSON.stringify({
      players: {
        [TOK]: {
          callsign: 'Hacker',
          rating: 1100,
          w: 0,
          l: 0,
          d: 0,
          kills: 0,
          deaths: 0,
          matches: 3,
          credits: 0,
          owned: { hull: ['frigate', 'fighter'] },
          lo: { hull: 'frigate' },
          loc: { s: 'drift', p: null },
          skills: { mining: 5000 },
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
let me = null,
  you = 0,
  seq = 0;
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
      await wait(30);
    }
    return null;
  };
ws.on('message', d => {
  const m = JSON.parse(d);
  msgs.push(m);
  if (m.t === 'm') me = m;
});
ws.on('open', () => send({ t: 'hello', token: TOK }));
const lookQ = (from, to) => {
  const m = new T.Matrix4().lookAt(from, to, new T.Vector3(0, 1, 0));
  return new T.Quaternion().setFromRotationMatrix(m);
};
// send a few input steps: fb bits (1/2 fire, 32 tool), aim at a point
function inputs(n, fb, aim) {
  const c = [];
  for (let i = 0; i < n; i++) {
    const cmd = [++seq, 0, 0, 0, 0, 0, 0, false];
    if (fb) {
      cmd.push(fb, Date.now() - 100, aim.x, aim.y, aim.z, aim.x, aim.y, aim.z);
    }
    c.push(cmd);
  }
  send({ t: 'in', sp: spawnN, c });
}
let spawnN = 0;
(async () => {
  const w = await until(m => m.t === 'welcome');
  send({ t: 'sector', s: 'haven' });
  const mt = await until(m => m.t === 'match');
  you = mt.you;
  spawnN = mt.ships.find(s => s.id === you).sp;
  ok('resumes in the Drift (seeded)', mt.mode === 'drift', mt.mode);
  const conts = (mt.wrecks || []).filter(x => x[6] === 1);
  ok('the Drift has loot containers', conts.length >= 5, `${conts.length} containers`);
  const f = S.genField(S.SECTORS.drift.seed, S.SECTORS.drift),
    hk = S.genHulks(S.SECTORS.drift.seed, S.SECTORS.drift, f);
  const inHulk = conts.filter(c => hk.some(h => h.c.distanceTo(new T.Vector3(c[1], c[2], c[3])) < h.r));
  ok('some containers sit inside derelict hulks', inHulk.length > 0, `${inHulk.length} inside`);
  await wait(10500); // arrival protection in the Drift lasts 10 s (no damage until then)
  // 1. hack a container and solve it
  const c0 = conts[0],
    cp = new T.Vector3(c0[1], c0[2], c0[3]);
  send({ t: 'tp', p: [cp.x, cp.y + 12, cp.z] });
  await wait(300);
  msgs.length = 0;
  send({ t: 'hack', id: c0[0] });
  const hkm = await until(m => m.t === 'hk' || m.t === 'note');
  ok(
    'hacking a container in range opens a puzzle',
    hkm && hkm.t === 'hk' && hkm.cont,
    hkm && (hkm.msg || `${hkm.stacks.length} stacks, ${hkm.time}s`),
  );
  const pz = S.hackGen(hkm.seed, hkm.cont, hkm.lvl, hkm.stacks.length),
    sol = pz.rot.map(r => (4 - r) % 4);
  msgs.length = 0;
  send({ t: 'hackdone', clicks: sol });
  let r = await until(m => m.t === 'hkr');
  const total = hkm.stacks.reduce((n, [k, c]) => n + c, 0),
    gotN = r && Object.values(r.got || {}).reduce((a, b) => a + b, 0);
  ok(
    'a solved puzzle extracts every stack into the hold',
    r && r.ok && r.nodes === r.of && gotN === total,
    r && `${gotN}/${total} items, +${r.xp} Hacking XP`,
  );
  const gone = await until(m => m.t === 'e' && m.e.some(e => e[0] === 'wr' && e[1] === c0[0]), 1500);
  ok('an emptied container disappears (it respawns later)', !!gone);
  // 2. a failed hack burns part of the loot
  const c1 = conts[1],
    cp1 = new T.Vector3(c1[1], c1[2], c1[3]);
  send({ t: 'tp', p: [cp1.x, cp1.y + 12, cp1.z] });
  await wait(300);
  msgs.length = 0;
  send({ t: 'hack', id: c1[0] });
  const hk1 = await until(m => m.t === 'hk');
  const tot1 = hk1.stacks.reduce((n, [k, c]) => n + c, 0);
  msgs.length = 0;
  send({ t: 'hackdone', clicks: [] });
  r = await until(m => m.t === 'hkr');
  const lost = r && Object.values(r.lost || {}).reduce((a, b) => a + b, 0);
  ok(
    'a failed hack burns part of the loot (about 40% on a container)',
    r && r.ok === false && lost > 0 && lost < tot1,
    r && `${lost} of ${tot1} burned`,
  );
  // and you can try again on what's left
  msgs.length = 0;
  send({ t: 'hack', id: c1[0] });
  const hk2 = await until(m => m.t === 'hk');
  ok('you can retry a hack as often as you like', !!hk2);
  // 3. a hit interrupts the hack, nothing lost
  msgs.length = 0;
  send({ t: 'tp', hurt: 20 });
  r = await until(m => m.t === 'hkr');
  ok('taking damage interrupts a hack (nothing lost)', r && r.stop === 'hit', r && JSON.stringify(r));
  // 4. impact damage skips shields
  await wait(200);
  const before = me && me.p;
  msgs.length = 0;
  const snap = await until(m => m.t === 's');
  const row = snap.s.find(a => a[0] === you),
    hp0 = row[11],
    sh0 = row[12];
  // ram the nearest asteroid at speed
  const a = f
    .slice()
    .sort((x, y) => x.c.distanceTo(new T.Vector3(...me.p)) - y.c.distanceTo(new T.Vector3(...me.p)))[0];
  const start = a.c.clone().add(new T.Vector3(a.r + 40, 0, 0));
  send({ t: 'tp', p: start.toArray(), q: lookQ(start, a.c).toArray() });
  await wait(200);
  for (let i = 0; i < 20; i++) {
    send({ t: 'in', sp: spawnN, c: Array.from({ length: 6 }, () => [++seq, 0, 0, 0, 0, 0, 1, true]) });
    await wait(100);
  }
  await wait(300);
  msgs.length = 0;
  const s2 = await until(m => m.t === 's');
  const row2 = s2.s.find(x => x[0] === you);
  ok(
    'ramming an asteroid hurts the hull and leaves shields alone',
    row2[11] < hp0 && row2[12] >= sh0 - 1,
    `hull ${hp0}→${row2[11]}, shield ${sh0}→${row2[12]}`,
  );
  // 5. tool mode: buttons mine; combat mode: buttons fire guns
  const near = a.c.clone().add(new T.Vector3(0, a.r + 25, 0));
  send({ t: 'tp', p: near.toArray(), q: lookQ(near, a.c).toArray() });
  await wait(300);
  const dir = a.c.clone().sub(near).normalize();
  msgs.length = 0;
  for (let i = 0; i < 8; i++) {
    inputs(6, 2, dir);
    await wait(100);
  }
  const fired = msgs.some(m => m.t === 'e' && m.e.some(e => (e[0] === 'f' || e[0] === 'bz') && e[1] === you)),
    minedC = msgs.some(m => m.t === 'e' && m.e.some(e => e[0] === 'vx' && e[3] === you));
  ok(
    'combat mode: the right mouse button fires the secondary gun, no mining',
    fired && !minedC,
    `fired ${fired}, mined ${minedC}`,
  );
  msgs.length = 0;
  for (let i = 0; i < 8; i++) {
    inputs(6, 2 | 32, dir);
    await wait(100);
  }
  const fired2 = msgs.some(m => m.t === 'e' && m.e.some(e => (e[0] === 'f' || e[0] === 'bz') && e[1] === you)),
    mined2 = msgs.some(m => m.t === 'e' && m.e.some(e => e[0] === 'vx' && e[3] === you));
  ok('tool mode: the same button mines, guns stay quiet', mined2 && !fired2, `fired ${fired2}, mined ${mined2}`);
  // 6. transaction log
  send({ t: 'leave' });
  await wait(1600);
  const L = fs
    .readFileSync(process.env.QUB3_LEDGER, 'utf8')
    .trim()
    .split('\n')
    .map(l => JSON.parse(l))
    .filter(e => e.name === 'Hacker');
  const kinds = [...new Set(L.map(e => e.k))];
  ok(
    'the transaction log recorded the hack, the failed hack and the mining',
    ['hack', 'hackfail', 'mine'].every(k => kinds.includes(k)),
    kinds.join(', '),
  );
  console.log(results.every(Boolean) ? 'ALL PASS' : 'SOME FAILED');
  process.exit(0);
})();
