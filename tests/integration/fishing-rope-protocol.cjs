// Run only through test-support/run.cjs: synthetic data, loopback ports and fixtures.
const fs = require('fs'),
  path = require('path'),
  assert = require('node:assert/strict'),
  { spawn, spawnSync } = require('child_process'),
  WS = require('ws'),
  T = require('three'),
  S = require('./shared')(T);
const out = path.resolve(__dirname, '../test-results');
fs.mkdirSync(out, { recursive: true });
const db = path.join(out, 'rope-protocol.json'),
  TA = 'f'.repeat(47) + '1',
  TB = 'e'.repeat(47) + '2',
  field = S.genField(S.SECTORS.haven.seed, S.SECTORS.haven);
const rock = field.find(a => {
  if (a.r < 6 || a.r > 14) return false;
  const p = a.c.clone().add(new T.Vector3(0, 0, a.r + 12)),
    q = p.clone().add(new T.Vector3(0, 0, 84));
  return (
    !S.fishLineBlocked(p, q, field, null, [], null, 7) &&
    !S.fishLineBlocked(
      a.c.clone().add(new T.Vector3(0, 0, -a.r - 12)),
      a.c.clone().add(new T.Vector3(0, 0, -a.r - 12)),
      field,
      null,
      [],
      null,
      7,
    )
  );
});
assert.ok(rock, 'isolated real asteroid fixture');
const front = rock.c.clone().add(new T.Vector3(0, 0, rock.r + 12)),
  back = rock.c.clone().add(new T.Vector3(0, 0, -rock.r - 12));
assert.equal(spawnSync(process.execPath, ['fish-test.js', '--seed', db], { cwd: __dirname }).status, 0);
const data = JSON.parse(fs.readFileSync(db));
for (const [tok, p] of [
  [TA, front],
  [TB, front.clone().add(new T.Vector3(50, 20, 0))],
]) {
  data.players[tok].loc = { s: 'haven', p: p.toArray() };
  data.players[tok].fit = { tool: 'rig1' };
  data.players[tok].skills = { fishing: S.XP_AT[26] };
}
fs.writeFileSync(db, JSON.stringify(data));
let log = '',
  timer;
const peers = [],
  server = spawn(process.execPath, ['server.js'], {
    cwd: __dirname,
    windowsHide: true,
    env: {
      ...process.env,
      HOST: '127.0.0.1',
      PORT: '8274',
      ADMIN_PORT: '8275',
      QUB3_DATA: db,
      QUB3_LEDGER: path.join(out, 'rope-ledger.jsonl'),
      QUB3_TEST: '1',
      QUB3_ACCOUNTS: 'off',
      STUB_OPEN: '1',
      PIRATES: '0',
      RIM_HUNTERS: '0',
    },
  });
server.stdout.on('data', d => (log += d));
server.stderr.on('data', d => (log += d));
const sleep = ms => new Promise(r => setTimeout(r, ms));
async function until(fn, label, ms = 6000) {
  const t = Date.now();
  while (Date.now() - t < ms) {
    if (fn()) return;
    await sleep(25);
  }
  throw Error('Timed out: ' + label);
}
async function peer(tok) {
  const p = { seq: 0, events: [], history: [], fire: false },
    ws = (p.ws = new WS('ws://127.0.0.1:8274/ws'));
  peers.push(p);
  ws.on('message', d => {
    const m = JSON.parse(d);
    if (m.t === 'match') {
      p.match = m;
      p.id = m.you;
      p.sp = m.ships.find(s => s.id === m.you).sp;
    }
    if (m.t === 'm') p.sp = m.sp;
    if (m.t === 'fs') {
      p.fish = m.ph ? m : null;
      p.history.push(m);
    }
    if (m.t === 'e') p.events.push(...m.e);
  });
  await new Promise((resolve, reject) => {
    ws.once('open', resolve);
    ws.once('error', reject);
  });
  ws.send(JSON.stringify({ t: 'hello', token: tok }));
  await sleep(250);
  ws.send(JSON.stringify({ t: 'sector' }));
  await until(() => p.match, 'peer joined');
  return p;
}
const send = (p, m) => p.ws.send(JSON.stringify(m));
(async () => {
  await until(() => log.includes('QUB3 server on'), 'server startup');
  timer = setInterval(() => {
    for (const p of peers)
      if (p.match && p.ws.readyState === 1)
        send(p, {
          t: 'in',
          sp: p.sp,
          c: [[++p.seq, 0, 0, 0, 0, 0, 0, false, 128 | 32 | (p.fire ? 1 : 0), Date.now(), 0, 0, 1, 0, 0, 1]],
        });
  }, 1000 / 30);
  const a = await peer(TA);
  send(a, { t: 'tp', p: front.toArray(), q: [0, 1, 0, 0] });
  await sleep(200);
  a.fire = true;
  await until(() => a.fish?.ph === 'wait', 'cast');
  a.fire = false;
  await sleep(1500);
  send(a, { t: 'tp', p: back.toArray(), q: [0, 1, 0, 0] });
  await until(() => a.fish?.line?.length > 2, 'server wrapped line');
  const b = await peer(TB),
    snapshot = b.match.lines.find(line => line[0] === a.id);
  assert.ok(snapshot?.[4]?.length > 2, 'joining observer receives all bends');
  await until(
    () => b.events.some(e => e[0] === 'fl' && e[1] === a.id && e[5]?.length > 2),
    'observer receives routed updates',
  );
  const packet = b.events.findLast(e => e[0] === 'fl' && e[1] === a.id && e[5]?.length > 2),
    points = packet[5].map(p => new T.Vector3(...p));
  for (let i = 1; i < points.length; i++)
    assert.equal(S.fishLineBlocked(points[i - 1], points[i], field), false, 'network route clears the asteroid');
  assert.ok(
    a.history.some(m => JSON.stringify(m.line) === JSON.stringify(packet[5])),
    'owner and observer receive the same route',
  );
  console.log('PASS owner, observer and joining snapshot share a collision-free wrapped chain');
  // Move the observer into a long clear span; both endpoints remain elsewhere.
  let index = 1;
  for (let i = 2; i < points.length; i++)
    if (points[i].distanceTo(points[i - 1]) > points[index].distanceTo(points[index - 1])) index = i;
  const shipPos = points[index - 1].clone().lerp(points[index], 0.5),
    prior = JSON.stringify(a.fish.line);
  send(b, { t: 'tp', p: shipPos.toArray(), q: [0, 0, 0, 1] });
  await until(
    () => a.fish?.line?.length > 2 && JSON.stringify(a.fish.line) !== prior,
    'chain moves around another ship',
  );
  await sleep(300);
  assert.ok(a.fish, 'ship contact retains the line');
  const around = a.fish.line.map(p => new T.Vector3(...p)),
    ship = { pos: shipPos, r: S.HULLS.fighter.r, alive: true };
  for (let i = 1; i < around.length; i++)
    assert.equal(
      S.fishLineBlocked(around[i - 1], around[i], field, null, [ship]),
      false,
      'network line clears ship midspan',
    );
  console.log('PASS real server reroutes the middle of a chain around another pilot');
  send(a, { t: 'fishx' });
  await until(() => !a.fish && b.events.some(e => e[0] === 'fl' && e[1] === a.id && e.length === 2), 'line cleanup');
  assert.ok(!/match step error|handler error/.test(log));
  fs.writeFileSync(
    path.join(out, 'rope-protocol-result.json'),
    JSON.stringify(
      {
        passed: true,
        asteroid: rock.id,
        initialBends: snapshot[4].length - 2,
        shipBends: around.length - 2,
        observerSnapshot: true,
        matchingUpdates: true,
        cleanup: true,
      },
      null,
      2,
    ),
  );
  console.log('PASS cancellation removes the line for every peer');
})()
  .catch(e => {
    console.error(e);
    process.exitCode = 1;
  })
  .finally(async () => {
    clearInterval(timer);
    for (const p of peers) p.ws.close();
    server.kill();
    await new Promise(r => (server.exitCode !== null ? r() : server.once('exit', r)));
    fs.writeFileSync(path.join(out, 'rope-protocol-server.log'), log);
  });
