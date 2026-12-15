const fs = require('fs'),
  path = require('path'),
  assert = require('node:assert/strict'),
  { fork } = require('child_process'),
  WS = require('ws');
const out = path.join(__dirname, 'test-results', 'social-edge'),
  db = path.join(out, 'players.json');
fs.mkdirSync(out, { recursive: true });
fs.writeFileSync(db, JSON.stringify({ players: {} }));
let server,
  logs = '',
  clients = [],
  seq = 0;
const sleep = ms => new Promise(r => setTimeout(r, ms));
async function until(f, name) {
  for (let i = 0; i < 400; i++) {
    if (f()) return;
    await sleep(25);
  }
  throw Error('Timeout ' + name);
}
function start() {
  server = fork(path.join(__dirname, 'social-fixture.cjs'), [], {
    cwd: __dirname,
    silent: true,
    windowsHide: true,
    env: {
      ...process.env,
      HOST: '127.0.0.1',
      PORT: '8184',
      ADMIN_PORT: '8185',
      QUB3_DATA: db,
      QUB3_LEDGER: path.join(out, 'ledger.jsonl'),
      QUB3_ACCOUNTS: 'off',
      STUB_OPEN: '1',
      QUB3_TEST: '1',
      LOADOUT_TIME: '1',
      QUB3_SMTP_USER: '',
      QUB3_SMTP_PASS: '',
    },
  });
  server.stdout.on('data', d => (logs += d));
  server.stderr.on('data', d => (logs += d));
}
async function rpc(p, kind, extra = {}) {
  const id = ++seq;
  return new Promise((resolve, reject) => {
    const tm = setTimeout(() => reject(Error('IPC timeout')), 5000),
      cb = m => {
        if (m.id !== id) return;
        clearTimeout(tm);
        server.off('message', cb);
        m.error ? reject(Error(m.error)) : resolve();
      };
    server.on('message', cb);
    server.send({ id, name: p.name, kind, ...extra });
  });
}
async function pilot(name, token) {
  const p = { name, last: {}, ws: new WS('ws://127.0.0.1:8184/ws') };
  clients.push(p);
  p.send = m => p.ws.send(JSON.stringify(m));
  p.ws.on('message', d => {
    const m = JSON.parse(d);
    p.last[m.t] = m;
  });
  await new Promise(r => p.ws.once('open', r));
  p.send({ t: 'hello', token });
  await until(() => p.last.welcome, 'welcome');
  p.token = p.last.welcome.token;
  p.send({ t: 'pname', callsign: name });
  await until(() => p.last.pname?.ok, 'name');
  return p;
}
async function match(p, msg) {
  delete p.last.match;
  delete p.last.end;
  p.send(msg);
  await until(() => p.last.match, 'match');
}
async function finish(p, active) {
  delete p.last.end;
  await rpc(p, 'finish', { active });
  await until(() => p.last.end, 'finish');
  return p.last.end;
}
const pass = console.log;
(async () => {
  start();
  await until(() => logs.includes('QUB3 server on'), 'server');
  const a = await pilot('EdgeA'),
    b = await pilot('EdgeB');
  await match(a, { t: 'trial', hull: 'interceptor' });
  const trial = await finish(a, true);
  assert.equal(trial.cr, 0);
  assert.equal(trial.prof.project.count.arena, 0);
  assert.equal(trial.prof.matches, 0);
  assert.equal(trial.prof.solo.matches, 0);
  assert.deepEqual(trial.prof.owned.hull, ['fighter']);
  assert.ok(Object.values(trial.prof.skills).every(x => x === 0));
  pass('PASS completed trial grants no rewards, progression or ownership');
  await match(a, { t: 'practice' });
  assert.equal((await finish(a, false)).prof.project.count.arena, 0);
  for (let i = 1; i <= 2; i++) {
    await match(a, { t: 'practice' });
    assert.equal((await finish(a, true)).prof.project.count.arena, i);
  }
  a.send({ t: 'license', hull: 'frigate' });
  await until(() => a.last.prof?.prof.project.claim === 'frigate', 'arena license');
  pass('PASS inactive matches excluded; two qualified completions unlock exactly one license');
  delete a.last.match;
  delete b.last.match;
  a.send({ t: 'queue', mode: 'solo' });
  b.send({ t: 'queue', mode: 'solo' });
  await until(() => a.last.match?.mode === 'solo', 'solo');
  await rpc(a, 'botGuard');
  const draw = await finish(a, false);
  await until(() => b.last.end, 'draw other');
  assert.equal(draw.res, 0.5);
  assert.equal(draw.d, 0);
  assert.equal(draw.prof.solo.d, 1);
  assert.equal(draw.prof.solo.rating, 1000);
  assert.equal(draw.prof.matches, 0);
  pass('PASS ranked timeout draw updates only solo stats; bot insertion is explicitly rejected');
  await match(a, { t: 'sector' });
  await match(b, { t: 'sector' });
  a.send({ t: 'duelchallenge', id: b.last.match.you });
  await until(() => b.last.dueloffer?.offer, 'offer');
  const id = b.last.dueloffer.offer.id;
  await rpc(a, 'expire');
  await until(() => b.last.dueloffer.offer === null, 'expiry');
  b.send({ t: 'duelaccept', id });
  await sleep(100);
  assert.equal(b.last.match.mode, 'hub');
  pass('PASS expired challenge cannot be accepted');
  a.send({ t: 'queue', mode: 'solo' });
  await until(() => a.last.lobby?.mode === 'solo', 'search');
  a.send({ t: 'pcreate' });
  await until(() => a.last.party?.code, 'party');
  b.send({ t: 'pjoin', code: a.last.party.code });
  await until(() => a.last.lobby?.cancel, 'party cancels solo');
  b.send({ t: 'queue', mode: 'solo' });
  await until(() => b.last.note?.msg.includes('Leave your party'), 'party reject');
  pass('PASS party changes cancel solo search and party members cannot enter together');
  for (const p of clients) p.ws.close();
  await sleep(1700);
  const old = server;
  await new Promise(r => {
    old.once('exit', r);
    old.kill();
  });
  logs = '';
  start();
  await until(() => logs.includes('QUB3 server on'), 'restart');
  const aa = await pilot('EdgeA', a.token);
  assert.equal(aa.last.welcome.prof.project.claim, 'frigate');
  assert.ok(aa.last.welcome.prof.owned.hull.includes('frigate'));
  assert.equal(aa.last.welcome.prof.solo.d, 1);
  assert.doesNotMatch(logs, /handler error|match step error/);
  pass('PASS license, project and independent solo record survive process restart');
})()
  .catch(e => {
    console.error(e);
    process.exitCode = 1;
  })
  .finally(async () => {
    for (const p of clients) if (p.ws.readyState === 1) p.ws.close();
    if (server) server.kill();
    fs.writeFileSync(path.join(out, 'server.log'), logs);
  });
