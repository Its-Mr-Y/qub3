// v23 module tiers against a running test server (start it with QUB3_DATA pointing at a file seeded by --seed).
// usage: node tier-test.js --seed <file>      then      node tier-test.js
const fs = require('fs'),
  S = require('./shared.js')(require('three'));
const A = 'c3'.repeat(24),
  B = 'd4'.repeat(24),
  XP = n => S.XP_AT[n];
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
          callsign: 'TierA',
          vault: {
            plate: 2000,
            lens: 500,
            scrap: 800,
            circuitry: 400,
            core: 40,
            qubite: 300,
            charge: 200,
            prism: 4,
            hcore: 3,
          },
          skills: { mining: XP(60), engineering: XP(60), salvage: XP(60) },
        }),
        [B]: Object.assign({}, base, {
          callsign: 'TierB',
          vault: { plate: 2000, lens: 500, scrap: 800, circuitry: 400, core: 40, qubite: 300 },
          skills: { engineering: XP(20) },
        }),
      },
    }),
  );
  process.exit(0);
}
const WebSocket = require('ws'),
  URL = 'ws://localhost:8099/ws';
const results = [];
const ok = (name, pass, info) => {
  results.push(pass);
  console.log((pass ? 'PASS ' : 'FAIL ') + name + (info ? '  (' + info + ')' : ''));
};
function pilot(tok, name) {
  return new Promise(res => {
    const ws = new WebSocket(URL),
      P = { ws, msgs: [], last: {}, send: o => ws.send(JSON.stringify(o)) };
    ws.on('message', d => {
      const m = JSON.parse(d);
      P.msgs.push(m);
      P.last[m.t] = m;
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
    await wait(50);
  }
  return null;
};
const lastCg = P => P.msgs.filter(m => m.t === 'cg').pop();
(async () => {
  const a = await pilot(A, 'TierA');
  a.send({ t: 'sector', s: 'hub' });
  await until(a, m => m.t === 'match');
  await wait(400);
  a.msgs = [];
  a.send({ t: 'craft', item: 'lattice' });
  for (let i = 0; i < 4; i++) a.send({ t: 'craft', item: 'lattice' });
  await wait(600);
  let cg = lastCg(a);
  ok(
    'Qubite lattice crafts at the Hub (5 made)',
    cg && cg.vault.lattice === 5 && cg.vault.qubite === 275,
    cg && `lattice=${cg.vault.lattice} qubite=${cg.vault.qubite}`,
  );
  a.msgs = [];
  a.send({ t: 'craft', item: 'cargo5' });
  await wait(500);
  cg = lastCg(a);
  ok(
    'Cargo Pod V crafts and uses the legendary materials',
    cg && cg.vault.cargo5 === 1 && cg.vault.prism === 3 && cg.vault.hcore === 1 && cg.vault.lattice === 0,
    cg && JSON.stringify({ c: cg.vault.cargo5, p: cg.vault.prism, h: cg.vault.hcore }),
  );
  a.msgs = [];
  a.send({ t: 'craft', item: 'mlaser6' });
  await wait(400);
  let n = a.msgs.find(m => m.t === 'note');
  ok(
    'Mk VI refuses without enough materials',
    n && /needs/.test(n.msg) && !(lastCg(a) && lastCg(a).vault.mlaser6),
    n && n.msg,
  );
  a.msgs = [];
  a.send({ t: 'craft', item: 'mlaser4' });
  await wait(300);
  a.send({ t: 'fit', slot: 'tool', item: 'mlaser4' });
  a.send({ t: 'fit', slot: 'util', item: 'cargo5' });
  await wait(500);
  cg = lastCg(a);
  ok(
    'fit Mk IV laser + Cargo Pod V; hold grows to 180',
    cg && cg.fit.tool === 'mlaser4' && cg.fit.util === 'cargo5' && cg.cap === 180,
    cg && `cap=${cg.cap}`,
  );
  a.msgs = [];
  a.send({ t: 'fit', slot: 'tool', item: 'lattice' });
  a.send({ t: 'fit', slot: 'mod', item: 'cargo5' });
  await wait(400);
  cg = lastCg(a);
  ok('a component or wrong-slot module cannot be fitted', !cg || (cg.fit.tool === 'mlaser4' && !cg.fit.mod));
  a.msgs = [];
  a.send({ t: 'craft', item: 'rpod1' });
  await wait(300);
  a.send({ t: 'fit', slot: 'gun2', item: 'rpod1' });
  a.send({ t: 'fit', slot: 'mod', item: 'plaser1' });
  await wait(500);
  cg = lastCg(a);
  ok(
    'crafted Rocket Pods Mk I fit the secondary gun slot, not the mod slot',
    cg && cg.fit.gun2 === 'rpod1' && !cg.fit.mod && cg.vault.rpod1 === 0,
    cg && JSON.stringify(cg.fit),
  );
  const evLo = a.msgs
    .filter(m => m.t === 'e')
    .map(m => m.e.find(e => e[0] === 'lo'))
    .filter(Boolean)
    .pop();
  ok(
    'the sector ship now carries rockets as its secondary gun',
    evLo && evLo[2].wep2 === 'rocket',
    evLo && JSON.stringify(evLo[2]),
  );
  a.msgs = [];
  a.send({ t: 'craft', item: 'acan5' });
  await wait(300);
  n = a.msgs.find(m => m.t === 'note');
  ok('Autocannon Mk V refuses without its legendary materials', n && /needs/.test(n.msg), n && n.msg.slice(0, 60));
  const b = await pilot(B, 'TierB');
  b.send({ t: 'sector', s: 'hub' });
  await until(b, m => m.t === 'match');
  await wait(300);
  b.msgs = [];
  b.send({ t: 'craft', item: 'armor3' });
  await wait(300);
  n = b.msgs.find(m => m.t === 'note');
  ok('Engineering 20 pilot cannot craft a Tier III (needs 30)', n && /Engineering 30/.test(n.msg), n && n.msg);
  b.msgs = [];
  b.send({ t: 'craft', item: 'cargo2' });
  await wait(300);
  b.send({ t: 'fit', slot: 'util', item: 'cargo2' });
  await wait(300);
  cg = lastCg(b);
  ok('Tier II craft + fit at Engineering 20', cg && cg.fit.util === 'cargo2' && cg.cap === 140, cg && `cap=${cg.cap}`);
  console.log(results.every(Boolean) ? 'ALL PASS' : 'SOME FAILED');
  process.exit(0);
})();
