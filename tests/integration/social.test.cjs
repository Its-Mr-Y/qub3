// Real server/WebSocket integration. Synthetic saves, no production data or mail.
const fs = require('fs'),
  path = require('path'),
  assert = require('node:assert/strict'),
  { spawn } = require('child_process'),
  WS = require('ws'),
  S = require('./shared.js')(require('three'));
const out = path.join(__dirname, 'test-results', 'social'),
  db = path.join(out, 'players.json');
fs.mkdirSync(out, { recursive: true });
const token = i => i.toString(16).padStart(2, '0').repeat(24),
  players = {};
for (let i = 1; i <= 16; i++)
  players[token(i)] = {
    callsign: 'Social' + i,
    named: true,
    tutDone: true,
    rating: 1100,
    w: 0,
    l: 0,
    d: 0,
    kills: 0,
    deaths: 0,
    matches: 0,
    credits: 0,
    owned: { hull: ['fighter'], wep: ['laser'], shd: ['adaptive'] },
    lo: { hull: 'fighter' },
    vault: { ferrite: 10 },
    cargo: i === 9 ? { fish_pebble: 3 } : {},
    skills: {},
  };
const fish = S.FISH_KEYS.find(k => S.FISH[k].r !== 'junk');
players[token(9)].cargo = { [fish]: 3 };
players[token(10)].project = { count: { arena: 2 } };
fs.writeFileSync(db, JSON.stringify({ players }));
let server,
  log = '',
  clients = [];
const sleep = ms => new Promise(r => setTimeout(r, ms));
function start() {
  server = spawn(process.execPath, ['server.js'], {
    cwd: __dirname,
    windowsHide: true,
    env: {
      ...process.env,
      HOST: '127.0.0.1',
      PORT: '8180',
      ADMIN_PORT: '8181',
      QUB3_DATA: db,
      QUB3_LEDGER: path.join(out, 'ledger.jsonl'),
      QUB3_ACCOUNTS: 'off',
      STUB_OPEN: '1',
      QUB3_TEST: '1',
      LOBBY_MS: '600',
      LOADOUT_TIME: '1',
      PIRATES: '0',
      RIM_HUNTERS: '0',
      QUB3_SMTP_USER: '',
      QUB3_SMTP_PASS: '',
    },
  });
  server.stdout.on('data', d => (log += d));
  server.stderr.on('data', d => (log += d));
}
async function until(f, name, ms = 10000) {
  const end = Date.now() + ms;
  while (Date.now() < end) {
    if (f()) return;
    await sleep(25);
  }
  throw Error('Timeout ' + name);
}
async function pilot(i) {
  const p = { ws: new WS('ws://127.0.0.1:8180/ws'), last: {}, msgs: [] };
  clients.push(p);
  p.send = o => p.ws.send(JSON.stringify(o));
  p.ws.on('message', d => {
    const m = JSON.parse(d);
    p.last[m.t] = m;
    p.msgs.push(m);
  });
  await new Promise(r => p.ws.once('open', r));
  p.send({ t: 'hello', token: token(i) });
  await until(() => p.last.welcome, 'welcome');
  return p;
}
async function hub(p) {
  delete p.last.match;
  p.send({ t: 'sector' });
  await until(() => p.last.match?.mode === 'hub', 'hub');
}
async function leave(p) {
  delete p.last.left;
  p.send({ t: 'leave' });
  await until(() => p.last.left, 'leave');
}
const pass = s => console.log('PASS ' + s);
(async () => {
  start();
  await until(() => log.includes('QUB3 server on'), 'startup');
  const a = await pilot(1),
    b = await pilot(2),
    c = await pilot(3);
  a.send({ t: 'queue', mode: 'solo' });
  await until(() => a.last.lobby?.mode === 'solo', 'solo wait');
  await sleep(1800);
  assert.equal(a.last.match, undefined);
  assert.equal(a.last.lobby.in, null);
  a.send({ t: 'cancel' });
  await until(() => a.last.lobby.cancel, 'cancel');
  b.send({ t: 'queue', mode: 'solo' });
  await sleep(1200);
  assert.equal(b.last.match, undefined);
  a.send({ t: 'queue', mode: 'solo' });
  await until(() => a.last.match?.mode === 'solo' && b.last.match?.mode === 'solo', 'two human match');
  assert.equal(a.last.match.ships.length, 2);
  assert.ok(a.last.match.ships.every(s => s.human));
  assert.equal(a.last.match.practice, false);
  assert.equal(a.last.match.goal, 5);
  assert.equal(a.last.match.time, 300);
  assert.deepEqual(
    a.last.match.ships.map(s => s.team),
    [0, 1],
  );
  c.send({ t: 'queue', mode: 'solo' });
  await sleep(1200);
  assert.equal(c.last.match, undefined);
  a.ws.close();
  await until(() => b.last.end, 'disconnect forfeit');
  assert.equal(b.last.end.res, 1);
  assert.equal(b.last.end.forfeit, true);
  assert.equal(b.last.end.cr, 0);
  assert.equal(b.last.end.prof.solo.matches, 1);
  assert.equal(b.last.end.prof.solo.w, 1);
  assert.equal(b.last.end.prof.solo.rating, 1016);
  assert.equal(b.last.end.prof.matches, 0);
  assert.equal(b.last.end.prof.rating, 1100);
  assert.ok(!b.msgs.some(m => m.t === 'e' && m.e.some(e => e[0] === 'bot')));
  assert.ok(b.last.end.rows.every(s => s.human));
  b.send({ t: 'leave' });
  await sleep(100);
  assert.equal(b.msgs.filter(m => m.t === 'end').length, 1);
  c.send({ t: 'cancel' });
  pass(
    'solo waits without bots, cancels, starts exactly two humans, refuses fill, disconnect settles once on separate rating',
  );
  await hub(b);
  await hub(c);
  b.send({ t: 'duelchallenge', id: c.last.match.you });
  await until(() => c.last.dueloffer?.offer, 'consent prompt');
  const offer = c.last.dueloffer.offer;
  assert.equal(c.last.match.mode, 'hub');
  b.send({ t: 'duelaccept', id: offer.id });
  c.send({ t: 'duelaccept', id: 'forged' });
  await sleep(100);
  assert.equal(c.last.match.mode, 'hub');
  c.send({ t: 'duelaccept', id: offer.id });
  await until(() => c.last.match.mode === 'duel', 'duel');
  assert.equal(c.last.match.ships.length, 2);
  assert.ok(c.last.match.ships.every(s => s.human));
  assert.equal(c.last.match.practice, true);
  assert.equal(c.last.match.goal, 3);
  b.send({ t: 'leave' });
  await until(() => c.last.end?.mode === 'duel', 'duel end');
  assert.equal(c.last.end.cr, 0);
  assert.equal(c.last.end.d, 0);
  assert.equal(c.last.end.prof.solo.matches, 0);
  assert.equal(c.last.end.prof.credits, 0);
  assert.equal(c.last.end.prof.project.count.arena, 0);
  await hub(c);
  pass(
    'Hub challenges require recipient consent; forged accepts fail; private human-only duel has no rating, credits or project rewards; return to Hub',
  );
  const d = await pilot(4),
    e = await pilot(5);
  await hub(d);
  await hub(e);
  d.send({ t: 'duelchallenge', id: e.last.match.you });
  await until(() => e.last.dueloffer?.offer, 'offer2');
  e.send({ t: 'duelcancel', id: e.last.dueloffer.offer.id });
  await until(() => d.last.dueloffer.offer === null, 'decline');
  assert.equal(d.last.match.mode, 'hub');
  const f = await pilot(6),
    g = await pilot(7);
  await hub(f);
  await hub(g);
  f.send({ t: 'duelchallenge', id: g.last.match.you });
  await until(() => g.last.dueloffer?.offer, 'offer3');
  const expiredId = g.last.dueloffer.offer.id;
  await leave(f);
  await until(() => g.last.dueloffer.offer === null, 'departure cancellation');
  g.send({ t: 'duelaccept', id: expiredId });
  await sleep(100);
  assert.equal(g.last.match.mode, 'hub');
  pass('decline, Hub departure and stale invitations cannot start duels');
  const trial = await pilot(8);
  trial.send({ t: 'trial', hull: 'frigate' });
  await until(() => trial.last.match?.trial === 'frigate', 'trial');
  assert.equal(trial.last.match.ships.find(s => s.id === trial.last.match.you).lo.hull, 'frigate');
  trial.send({ t: 'lo', lo: { hull: 'oracle', wep: 'mag' } });
  await until(() => trial.last.note?.msg.includes('Dock'), 'trial loadout locked');
  await leave(trial);
  assert.deepEqual(trial.last.left.prof.owned.hull, ['fighter']);
  assert.equal(trial.last.left.prof.lo.hull, 'fighter');
  assert.equal(trial.last.left.prof.lo.wep, 'laser');
  assert.equal(trial.last.left.prof.credits, 0);
  assert.equal(trial.last.left.prof.project.count.arena, 0);
  await hub(trial);
  assert.equal(trial.last.match.ships.find(s => s.id === trial.last.match.you).lo.hull, 'fighter');
  pass('trial loadout never enters ownership, saved loadout or Hub; forged gear rejected');
  const craft = await pilot(9);
  await hub(craft);
  craft.send({ t: 'tp', p: [S.HUB_PADS[0].x, S.HUB_PADS[0].y + 24, S.HUB_PADS[0].z] });
  await until(() => craft.last.m && Math.abs(craft.last.m.p[2] - 540) < 1, 'over a berth');
  craft.send({ t: 'in', sp: craft.last.m.sp, c: [[craft.last.m.ack + 1, 0, 0, 0, 0, 0, 0, false, 384]] });
  await until(() => craft.last.cg?.project.count.fish === 3, 'fish banking');
  craft.send({ t: 'refine', r: 'plate', n: 2 });
  await until(() => craft.last.cg.vault.plate === 2, 'plates');
  craft.send({ t: 'craft', item: 'rig1' });
  await until(() => craft.last.cg.project.count.crafted === 1, 'craft event');
  craft.send({ t: 'fit', slot: 'tool', item: 'rig1' });
  await until(() => craft.last.cg.project.count.fitted === 1, 'fit event');
  assert.ok(craft.last.cg.project.complete.includes('collector'));
  craft.send({ t: 'license', hull: 'interceptor' });
  await until(() => craft.last.prof?.prof.project.claim === 'interceptor', 'claim');
  craft.send({ t: 'license', hull: 'frigate' });
  await sleep(100);
  assert.deepEqual(craft.last.prof.prof.owned.hull, ['fighter', 'interceptor']);
  const disk = JSON.parse(fs.readFileSync(db));
  assert.equal(disk.players[token(9)].project.claim, 'interceptor');
  assert.deepEqual(disk.players[token(9)].owned.hull, ['fighter', 'interceptor']);
  pass('actual unload/refine/craft/fit events complete a project; license durable before ack and not repeatable');
  d.send({ t: 'project', key: 'collector', count: { fish: 3, crafted: 1, fitted: 1 } });
  d.send({ t: 'license', hull: 'frigate' });
  await sleep(150);
  assert.deepEqual(d.last.prof.prof.owned.hull, ['fighter']);
  pass('client-reported milestone counts cannot claim a reward');
  const h = await pilot(11),
    j = await pilot(12);
  h.send({ t: 'queue', mode: 'solo' });
  j.send({ t: 'queue', mode: 'solo' });
  await until(() => h.last.match?.mode === 'solo', 'score match');
  for (let i = 0; i < 5; i++) {
    await until(
      () =>
        h.last.s && h.last.s.cd <= 0 && h.last.s.s.some(s => s[0] === h.last.match.you && s[11] > 0 && !(s[13] & 4)),
      'respawn',
      15000,
    );
    await sleep(1600);
    h.send({ t: 'tp', hurt: 100000 });
    await until(() => h.last.s?.sc.reduce((a, b) => a + b, 0) >= i + 1 || h.last.end, 'score ' + i, 5000);
  }
  await until(() => j.last.end, 'natural score end');
  assert.equal(j.last.end.res, 1);
  assert.equal(j.last.end.prof.solo.matches, 1);
  assert.equal(j.last.end.forfeit, false);
  assert.ok(j.last.end.cr > 0);
  assert.equal(j.last.end.prof.matches, 0);
  const ladder = await fetch('http://127.0.0.1:8180/api/ladder').then(r => r.json());
  assert.ok(ladder.solo.some(p => p.name === 'Social12'));
  assert.ok(!ladder.players.some(p => p.name === 'Social12'));
  pass('five kills ends ranked 1v1 normally and populates only the human 1v1 ladder');
  assert.doesNotMatch(log, /handler error|match step error|save failed/);
  console.log('ALL SOCIAL INTEGRATION CHECKS PASSED');
})()
  .catch(e => {
    console.error(e);
    process.exitCode = 1;
  })
  .finally(async () => {
    for (const p of clients) if (p.ws.readyState === 1) p.ws.close();
    await sleep(100);
    if (server) server.kill();
    fs.writeFileSync(path.join(out, 'server.log'), log);
  });
