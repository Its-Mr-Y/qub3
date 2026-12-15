'use strict';
const fs = require('fs'),
  assert = require('assert/strict'),
  WS = require('ws'),
  T = require('three'),
  S = require('./shared')(T);
const A = 'a7'.repeat(24),
  H = 'b7'.repeat(24),
  D = 'c7'.repeat(24),
  R = 'd7'.repeat(24),
  O = 'e7'.repeat(24);
const spot = require('./fish-test-spots.cjs');
const spots = { haven: spot('haven'), drift: spot('drift'), rim: spot('rim') };
if (process.argv[2] === '--seed') {
  const base = (name, sec, extra = {}) =>
    Object.assign(
      {
        callsign: name,
        named: true,
        tutDone: true,
        fitMoved: 1,
        credits: 10,
        rating: 1100,
        matches: 1,
        lo: { hull: 'fighter' },
        owned: { hull: ['fighter'] },
        fit: { tool: 'rig1' },
        skills: { fishing: S.XP_AT[60] },
        loc: { s: sec, p: spots[sec] || [0, 33, 34] },
      },
      extra,
    );
  fs.writeFileSync(
    process.argv[3],
    JSON.stringify({
      players: {
        [A]: base('FishSafetyHub', 'hub', {
          skills: { engineering: S.XP_AT[60] },
          vault: {
            plate: 1000,
            lens: 1000,
            scrap: 1000,
            circuitry: 1000,
            core: 100,
            qubite: 1000,
            lattice: 100,
            prism: 100,
            hcore: 100,
            haven_crumbpod: 5,
          },
        }),
        [H]: base('FishSafetyFull', 'haven', { cargo: { ferrite: 100 }, vault: { haven_crumbpod: 1 } }),
        [D]: base('FishSafetyDrift', 'drift'),
        [R]: base('FishSafetyRim', 'rim', {
          cargo: { rim_hushkite: 3 },
          vault: { haven_crumbpod: 2 },
          flog: { haven_crumbpod: 7 },
        }),
        [O]: base('FishSafetyObserver', 'drift'),
      },
    }),
  );
  process.exit(0);
}
const delay = ms => new Promise(r => setTimeout(r, ms)),
  pilots = [];
async function until(fn, label, ms = 5000) {
  const t = Date.now();
  while (Date.now() - t < ms) {
    if (fn()) return;
    await delay(25);
  }
  throw Error('Timeout: ' + label);
}
async function pilot(tok) {
  const p = { msgs: [], seq: 0, fire: false, tool: true, thr: 0 },
    ws = new WS(process.env.URL || 'ws://localhost:8099/ws');
  p.ws = ws;
  p.send = o => ws.send(JSON.stringify(o));
  pilots.push(p);
  ws.on('message', d => {
    const m = JSON.parse(d);
    p.msgs.push(m);
    if (m.t === 'welcome') p.welcome = m;
    if (m.t === 'cg') p.cg = m;
    if (m.t === 'fs') p.fs = m.ph ? m : null;
    if (m.t === 'match') {
      p.mode = m.mode;
      p.ship = m.ships.find(s => s.id === m.you);
      p.sp = p.ship.sp;
      p.match = m;
    }
    if (m.t === 'm') {
      p.sp = m.sp;
      p.pos = m.p;
    }
    if (m.t === 'fcatch') p.catch = m;
  });
  await new Promise(r => ws.once('open', r));
  p.send({ t: 'hello', token: tok });
  await until(() => p.welcome, 'welcome');
  p.send({ t: 'sector' });
  await until(() => p.ship && p.cg, 'sector');
  p.iv = setInterval(() => {
    if (ws.readyState === 1 && p.sp)
      p.send({
        t: 'in',
        sp: p.sp,
        c: [
          [++p.seq, 0, 0, 0, 0, 0, p.thr, false, (p.tool ? 32 : 0) | (p.fire ? 1 : 0), Date.now(), 0, 0, -1, 0, 0, -1],
        ],
      });
  }, 1000 / 60);
  return p;
}
async function tap(p) {
  p.fire = true;
  await delay(120);
  p.fire = false;
  await delay(120);
}
async function cast(p) {
  await tap(p);
  await until(() => p.fs?.ph === 'wait', 'cast');
}
const pass = s => console.log('PASS ' + s);
(async () => {
  const a = await pilot(A);
  await tap(a);
  assert.ok(!a.fs);
  pass('Hub refuses casting with a fitted rig');
  for (const n of [-4, 0, 1.5, 1e20, null]) a.send({ t: 'sell', k: 'haven_crumbpod', n });
  for (const k of ['__proto__', 'constructor', 'plate']) a.send({ t: 'sell', k, n: 1 });
  await delay(300);
  assert.equal(a.cg.vault.haven_crumbpod, 5);
  assert.equal(a.cg.credits, 10);
  pass('invalid quantities and non-fish sales preserve the vault and credits');
  a.send({ t: 'sell', k: 'haven_crumbpod', n: 10000 });
  a.send({ t: 'sell', k: 'all' });
  await until(() => a.cg.vault.haven_crumbpod === 0, 'sell');
  assert.equal(a.cg.credits, 30);
  pass('oversized and repeated sales pay only for fish actually owned');
  for (let t = 1; t <= 5; t++) {
    a.send({ t: 'craft', item: 'rig' + t });
    await until(() => a.cg.vault['rig' + t] >= 1, 'craft rig ' + t);
    a.send({ t: 'fit', slot: 'tool', item: 'rig' + t });
    await until(() => a.cg.fit.tool === 'rig' + t, 'fit rig ' + t);
  }
  a.send({ t: 'fit', slot: 'util', item: 'rig5' });
  await delay(100);
  assert.equal(a.cg.fit.tool, 'rig5');
  assert.equal(a.cg.fit.util, null);
  pass('all five rigs craft and fit only in the tool slot');
  const h = await pilot(H);
  h.send({ t: 'tp', p: spots.haven, q: [0, 0, 0, 1] });
  await delay(150);
  await cast(h);
  h.send({ t: 'fishx' });
  await until(() => !h.fs, 'full hold cancel');
  h.send({ t: 'sell', k: 'all' });
  await delay(150);
  assert.equal(h.cg.vault.haven_crumbpod, 1);
  pass('full holds can cast, and fish cannot be sold outside the Hub');
  const d = await pilot(D);
  d.send({ t: 'tp', p: spots.drift, q: [0, 0, 0, 1] });
  await delay(300);
  await cast(d);
  const o = await pilot(O);
  assert.ok(o.match.lines.some(l => l[0] === d.ship.id));
  pass('pilots joining a sector receive existing fishing lines');
  d.send({ t: 'fishx' });
  await until(() => !d.fs, 'cancel');
  await cast(d);
  d.tool = false;
  d.fire = true;
  await until(() => !d.fs, 'combat cancels');
  d.fire = false;
  d.tool = true;
  await delay(150);
  pass('tool cancellation and opening fire end a cast');
  await cast(d);
  await delay(3000);
  d.send({ t: 'tp', hurt: 2 });
  await until(() => !d.fs, 'damage cancels');
  assert.ok(d.msgs.some(m => m.t === 'fs' && m.why === 'hit'));
  pass('taking damage cuts the line');
  d.send({ t: 'tp', p: spots.drift, q: [0, 0, 0, 1] });
  await delay(150);
  d.thr = -0.08;
  await cast(d);
  await until(() => d.fs?.ph === 'bite', 'bite', 25000);
  d.fire = true;
  await until(() => d.fs?.ph === 'reel', 'hook');
  d.fire = false;
  d.thr = 0;
  await delay(300);
  const rt = d.fs.pg;
  clearInterval(d.iv);
  await delay(1400);
  assert.ok(d.fs && d.fs.pg < rt);
  pass('reeling continues on server time when input stops; frozen input cannot freeze the fight');
  d.send({ t: 'leave' });
  await until(() => d.msgs.some(m => m.t === 'left'), 'leave');
  assert.ok(!d.fs);
  pass('leaving ends the fishing attempt');
  const r = await pilot(R);
  r.send({ t: 'tp', p: spots.rim, q: [0, 0, 0, 1] });
  await delay(10300);
  assert.equal(r.cg.cargo.rim_hushkite, 3);
  await cast(r);
  r.send({ t: 'tp', hurt: 1e9 });
  await until(() => r.mode === 'hub', 'Rim death', 8000);
  assert.equal(r.cg.fit.tool, 'rig1');
  assert.equal(
    S.FISH_KEYS.reduce((n, k) => n + r.cg.cargo[k], 0),
    0,
  );
  assert.equal(r.cg.vault.haven_crumbpod, 2);
  assert.equal(r.cg.flog.haven_crumbpod, 7);
  assert.ok(!r.fs);
  pass('Black Rim death drops fish and preserves the fitted rig, vault and collection log');
  assert.ok(!pilots.some(p => p.msgs.some(m => m.t === 'left' && m.error)));
  console.log('ALL PASS');
})()
  .catch(e => {
    console.error(e);
    process.exitCode = 1;
  })
  .finally(() => {
    for (const p of pilots) {
      clearInterval(p.iv);
      p.ws.close();
    }
  });
