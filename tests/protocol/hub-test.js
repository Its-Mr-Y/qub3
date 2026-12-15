// Hub restructure checks against a running test server (QUB3_TEST=1, QUB3_DATA seeded with --seed).
// usage: node hub-test.js --seed <file>      then      node hub-test.js
const fs = require('fs'),
  T = require('three'),
  S = require('./shared.js')(T);
const A = 'c1'.repeat(24),
  B = 'd2'.repeat(24);
if (process.argv[2] === '--seed') {
  const base = {
    rating: 1100,
    w: 0,
    l: 0,
    d: 0,
    kills: 0,
    deaths: 0,
    matches: 3,
    credits: 500,
    picked: true,
    owned: { hull: ['fighter'] },
    lo: { hull: 'fighter' },
    created: Date.now(),
  };
  fs.writeFileSync(
    process.argv[3],
    JSON.stringify({
      players: {
        [A]: Object.assign({}, base, {
          callsign: 'HubA',
          vault: { ferrite: 20 },
          cargo: { ferrite: 12, scrap: 4 },
          skills: { mining: 50, engineering: 10 },
        }),
        [B]: Object.assign({}, base, { callsign: 'HubB' }),
      },
    }),
  );
  process.exit(0);
}
const WebSocket = require('ws'),
  URL = 'ws://localhost:8099/ws';
const results = [];
let DBG = null;
const ok = (name, pass, info) => {
  results.push(pass);
  console.log((pass ? 'PASS ' : 'FAIL ') + name + (info ? '  (' + info + ')' : ''));
  if (!pass && DBG)
    console.log(
      '   notes:',
      DBG.msgs
        .filter(m => m.t === 'note' || m.t === 'match')
        .map(m => (m.t === 'match' ? '[match ' + m.mode + ']' : m.msg))
        .join(' | '),
    );
};
function pilot(tok, name) {
  return new Promise(res => {
    const ws = new WebSocket(URL),
      P = { ws, msgs: [], last: {}, send: o => ws.send(JSON.stringify(o)) };
    ws.on('message', d => {
      const m = JSON.parse(d);
      P.msgs.push(m);
      P.last[m.t] = m;
      if (m.t === 'match') P.mt = m;
      if (m.t === 'welcome') res(P);
    });
    ws.on('open', () => P.send({ t: 'hello', token: tok, callsign: name }));
  });
}
const wait = ms => new Promise(r => setTimeout(r, ms));
const until = async (P, fn, ms = 3000) => {
  const t = Date.now();
  while (Date.now() - t < ms) {
    const m = P.msgs.find(fn);
    if (m) return m;
    await wait(40);
  }
  return null;
};
const enter = async (P, mode, ms = 4000) => {
  const m = await until(P, x => x.t === 'match' && x.mode === mode, ms);
  return m;
};
// keep a pilot's input stream alive (the server only moves ships that send inputs)
function idle(P) {
  let seq = 0;
  P.iv = setInterval(() => {
    if (!P.mt) return;
    const me = P.mt.ships.find(s => s.id === P.mt.you);
    P.send({ t: 'in', sp: P.sp || me.sp, c: [[++seq, 0, 0, 0, 0, 0, 0, false, 0, Date.now()]] });
  }, 50);
  P.ws.on('message', d => {
    const m = JSON.parse(d);
    if (m.t === 'e') for (const e of m.e) if (e[0] === 'sp' && P.mt && e[1] === P.mt.you) P.sp = e[9];
    if (m.t === 'match') {
      P.sp = m.ships.find(s => s.id === m.you).sp;
    }
  });
}
const tp = (P, p) => P.send({ t: 'tp', p });
const notes = P => P.msgs.filter(m => m.t === 'note').map(m => m.msg);
(async () => {
  let a = await pilot(A, 'HubA');
  DBG = a;
  idle(a);
  a.send({ t: 'sector', s: 'haven' });
  let mt = await enter(a, 'hub');
  ok('booting puts you in the Hub (whatever the client asks for)', !!mt, mt && mt.mode);
  const me = mt && mt.ships.find(s => s.id === mt.you);
  const boot = await until(a, m => m.t === 'note' && m.msg.startsWith('Unloaded'), 2500);
  ok('cargo carried at boot unloads at the Hub station', !!boot, boot && boot.msg);
  ok('you spawn at the Hub station', me && Math.hypot(...me.p) < 90, me && me.p.map(Math.round).join(','));
  ok(
    'the Hub has three gates: Haven, the Drift and Black Rim',
    S.SECTORS.hub.gates
      .map(g => g.to)
      .sort()
      .join() === 'drift,haven,rim',
  );
  ok('the Hub has no asteroids', S.genField(S.SECTORS.hub.seed, S.SECTORS.hub).length === 0);
  ok(
    'every other sector has exactly one gate, back to the Hub',
    ['haven', 'drift', 'rim'].every(k => S.SECTORS[k].gates.length === 1 && S.SECTORS[k].gates[0].to === 'hub'),
  );
  // fly to Haven: unloading and the station must not work there
  a.msgs = [];
  tp(a, S.SECTORS.hub.gates.find(g => g.to === 'haven').p);
  mt = await enter(a, 'haven');
  ok('Hub gate takes you to Haven', !!mt);
  const hm = mt && mt.ships.find(s => s.id === mt.you),
    hg = S.SECTORS.haven.gates[0].p;
  ok("you arrive beside Haven's gate home", hm && Math.hypot(hm.p[0] - hg[0], hm.p[2] - hg[2]) < 130);
  await wait(300);
  a.msgs = [];
  tp(a, [0, 20, 0]);
  await wait(1200);
  a.send({ t: 'refine', r: 'plate', n: 1 });
  await wait(500);
  ok('no unloading in Haven (old station spot)', !notes(a).some(n => n.startsWith('Unloaded')), notes(a).join(' | '));
  ok(
    'no refining in Haven',
    notes(a).some(n => /station is at the Hub/.test(n)),
    notes(a).join(' | '),
  );
  // back to the Hub: unload, then refine
  a.msgs = [];
  tp(a, hg);
  mt = await enter(a, 'hub');
  const back = mt && mt.ships.find(s => s.id === mt.you),
    bg = S.SECTORS.hub.gates.find(g => g.to === 'haven').p;
  ok(
    'Haven gate takes you back to the Hub, beside the Haven gate',
    back && Math.hypot(back.p[0] - bg[0], back.p[2] - bg[2]) < 130,
    back && back.p.map(Math.round).join(','),
  );
  await wait(300);
  a.msgs = [];
  tp(a, [0, 20, 0]);
  a.msgs = [];
  a.send({ t: 'refine', r: 'plate', n: 2 });
  const rf = await until(a, m => m.t === 'note' && /Refined/.test(m.msg));
  ok('refining works at the Hub', !!rf, rf && rf.msg);
  // the Drift: die, and wake up at the Hub
  a.msgs = [];
  tp(a, S.SECTORS.hub.gates.find(g => g.to === 'drift').p);
  mt = await enter(a, 'drift');
  ok('Hub gate takes you to the Drift (Drift gates still spool, Hub gates are instant)', !!mt);
  await wait(10500); // spawn protection in the Drift is 10 s
  a.msgs = [];
  a.send({ t: 'tp', hurt: 99999 });
  mt = await enter(a, 'hub', 12000);
  ok('dying in the Drift respawns you at the Hub', !!mt);
  const dn = notes(a).find(n => /destroyed in The Drift/.test(n));
  ok('the death note says where you are', !!dn, dn);
  ok('you respawn at the station, not a gate', mt && Math.hypot(...mt.ships.find(s => s.id === mt.you).p) < 90);
  // Haven deaths too
  a.msgs = [];
  tp(a, S.SECTORS.hub.gates.find(g => g.to === 'haven').p);
  await enter(a, 'haven');
  await wait(400);
  a.msgs = [];
  a.send({ t: 'tp', hurt: 99999 });
  await wait(800);
  ok('Haven stays safe: no damage there', !a.msgs.some(m => m.t === 'match'));
  a.msgs = [];
  tp(a, S.SECTORS.haven.gates[0].p);
  mt = await enter(a, 'hub');
  // Black Rim gate warns before the jump
  await wait(300);
  a.msgs = [];
  tp(a, S.SECTORS.hub.gates.find(g => g.to === 'rim').p);
  const rw = await until(a, m => m.t === 'rimwarn', 3000);
  ok(
    "the Hub's Black Rim gate warns and waits for a confirm",
    !!rw && !a.msgs.some(m => m.t === 'match' && m.mode === 'rim'),
  );
  tp(a, [0, 20, 60]);
  // chat and invites
  let b = await pilot(B, 'HubB');
  idle(b);
  b.send({ t: 'sector', s: 'hub' });
  const bm = await enter(b, 'hub');
  ok('a second pilot joins the same Hub', !!bm);
  await wait(500);
  a.msgs = [];
  b.msgs = [];
  a.send({ t: 'chat', msg: '  hello‮   pilots  ' });
  const ch = await until(b, m => m.t === 'chat');
  ok(
    'chat reaches everyone in the sector, cleaned up',
    ch && ch.msg === 'hello pilots' && ch.from === 'HubA',
    ch && JSON.stringify(ch.msg),
  );
  a.send({ t: 'chat', msg: 'spam' });
  await wait(400);
  ok(
    'chat is rate-limited',
    !b.msgs.some(m => m.t === 'chat' && m.msg === 'spam') && notes(a).some(n => /Slow down/.test(n)),
  );
  a.send({ t: 'chat', msg: 'x'.repeat(500) });
  await wait(1500);
  a.send({ t: 'chat', msg: 'y'.repeat(500) });
  const lg = await until(b, m => m.t === 'chat' && m.msg[0] === 'y');
  ok('chat is capped at 140 characters', lg && lg.msg.length === 140);
  const bid = bm.you;
  a.msgs = [];
  b.msgs = [];
  a.send({ t: 'pinvite', id: bid });
  const inv = await until(b, m => m.t === 'pinv');
  ok('aiming and inviting sends the other pilot an invite', inv && inv.from === 'HubA', inv && inv.code);
  if (inv) {
    b.send({ t: 'pjoin', code: inv.code });
    const pa = await until(a, m => m.t === 'party' && m.members && m.members.length === 2);
    ok('accepting the invite puts both pilots in one party', !!pa);
  }
  a.send({ t: 'pinvite', id: 9999 });
  await wait(200);
  console.log(`${results.filter(x => x).length}/${results.length} passed`);
  process.exit(results.every(x => x) ? 0 : 1);
})();
