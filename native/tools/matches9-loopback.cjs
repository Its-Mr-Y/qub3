#!/usr/bin/env node
// Disposable real-auth original server. Only ordinary account sign-in, queue,
// cancel, practice, duel and leave messages; no test hooks, teleports or outcomes.
'use strict';
const { spawn } = require('node:child_process');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const assert = require('node:assert/strict');
const WebSocket = require('ws');
const N = require('../../native-protocol.cjs');
const { isolatedEnvironment } = require('../../test-support/environment.cjs');
const port = Number(process.env.QUB3_MATCH9_TEST_PORT || 19192);
if (!Number.isInteger(port) || port < 1024 || port > 65534) throw Error('Expected disposable loopback port');
const base = 'http://127.0.0.1:' + port;
const temp = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-match9-auth-'));
const env = {
  ...isolatedEnvironment(process.env, temp),
  PORT: String(port),
  ADMIN_PORT: String(port + 1),
  HOST: '127.0.0.1',
  QUB3_DATA: path.join(temp, 'players.json'),
  QUB3_LEDGER: path.join(temp, 'ledger.jsonl'),
  QUB3_ACCOUNTS: 'on',
  QUB3_NATIVE: '1',
  QUB3_TEST: '0',
  QUB3_ALLOW_FRESH: '1',
  QUB3_PLAY_PASS: 'match9-disposable-only',
  STEAM_KEY: '',
  REQUIRE_STEAM: '',
  QUB3_MONITOR_USERS: '',
  QUB3_SMTP_HOST: '',
};
const server = spawn(process.execPath, ['server.js'], { cwd: path.resolve(__dirname, '../..'), env });
let log = '';
for (const stream of [server.stdout, server.stderr])
  stream.on('data', data => {
    log += data;
  });
const sockets = [];
const sleep = ms => new Promise(r => setTimeout(r, ms));
async function until(read, ms = 18000) {
  const end = Date.now() + ms;
  while (Date.now() < end) {
    const result = read();
    if (result) return result;
    if (server.exitCode !== null) break;
    await sleep(20);
  }
  throw Error('Timed out in disposable match server: ' + log.slice(-1400));
}
async function signup(user) {
  const response = await fetch(base + '/api/account/signup', {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify({ user, name: user, pass: 'fixture-native-password', invite: env.QUB3_PLAY_PASS }),
  });
  assert.equal(response.status, 200, await response.text());
  return response.headers.get('set-cookie').split(';')[0];
}
async function connect(cookie, minor) {
  const ws = new WebSocket(base.replace('http', 'ws') + '/ws', { headers: { cookie } });
  sockets.push(ws);
  const frames = [];
  ws.on('error', () => {});
  ws.on('message', payload => frames.push(JSON.parse(payload)));
  await until(() => ws.readyState === 1);
  const send = message => ws.send(JSON.stringify(message));
  send({ t: 'hello', protocol: { name: N.NAME, major: 1, minor } });
  const welcome = await until(() => frames.find(f => f.t === 'welcome'));
  assert.equal(welcome.protocol.minor, minor);
  send({ t: 'sector', s: 'hub' });
  const hub = await until(() => frames.find(f => f.t === 'match' && f.mode === 'hub'));
  await until(() => frames.find(f => f.t === 'nw' && f.mid === hub.mid && f.end));
  return {
    send,
    frames,
    welcome,
    hub,
    latest: (t, test = () => true) => [...frames].reverse().find(f => f.t === t && test(f)),
  };
}
async function hubAgain(peer) {
  const prior = peer.frames.filter(f => f.t === 'match' && f.mode === 'hub').length;
  peer.send({ t: 'sector', s: 'hub' });
  return until(
    () =>
      peer.frames.filter(f => f.t === 'match' && f.mode === 'hub').length > prior &&
      peer.latest('match', f => f.mode === 'hub'),
  );
}
(async () => {
  try {
    await until(() => log.includes('QUB3 server on'));
    const old = await connect(await signup('matchold6'), 6);
    const a = await connect(await signup('matchnineA'), 9);
    const b = await connect(await signup('matchnineB'), 9);
    // Exact9 inherits the real social8 host, while all match verbs remain Node-owned.
    for (const peer of [a, b])
      for (const flag of ['fishing-intent', 'mining-intent', 'sector-social', 'competitive-match'])
        assert.ok(peer.welcome.protocol.features.includes(flag), 'real composed9 ' + flag);
    a.send({ t: 'pcreate' });
    const party = await until(() => a.latest('party', f => typeof f.code === 'string' && f.code.length === 5));
    b.send({ t: 'pjoin', code: party.code });
    await until(() => b.latest('party', f => f.code === party.code));
    a.send({ t: 'chat', msg: 'match9 party joined' });
    await until(() => b.latest('chat', f => f.msg === 'match9 party joined'));
    a.send({ t: 'pleave' });
    b.send({ t: 'pleave' });
    await until(() => a.latest('party', f => f.code === null));
    await until(() => b.latest('party', f => f.code === null));
    old.send({ t: 'queue', mode: 'solo' });
    assert.match((await until(() => old.latest('note'))).msg, /preview supports/);
    assert.ok(!old.latest('lobby', f => f.mode === 'solo'));
    const oldNotes = old.frames.filter(f => f.t === 'note').length;
    old.send({ t: 'practice', mode: 'dom' });
    await until(() => old.frames.filter(f => f.t === 'note').length > oldNotes);
    assert.ok(!old.latest('match', f => f.mode === 'dom'));
    a.send({ t: 'tutorial' });
    assert.match((await until(() => a.latest('note'))).msg, /preview supports/);
    assert.ok(!a.latest('match', f => f.mode === 'tut'));
    a.send({ t: 'queue', mode: 'tdm' });
    assert.equal((await until(() => a.latest('lobby', f => f.n > 0 && f.mode === 'tdm'))).n, 1);
    a.send({ t: 'cancel' });
    await until(() => a.latest('lobby', f => f.cancel === true));
    a.send({ t: 'practice', mode: 'tdm' });
    const practice = await until(() => a.latest('match', f => f.mode === 'tdm' && f.practice));
    assert.equal(practice.sector, 'tdm');
    assert.ok(
      practice.ships.some(ship => !ship.human),
      'original practice bots',
    );
    const arenaBegin = await until(() => a.latest('nw', f => f.begin && f.mid === practice.mid));
    assert.equal(arenaBegin.sector, 'tdm');
    assert.deepEqual(arenaBegin.clouds, []);
    await until(() => a.latest('nw', f => f.end && f.mid === practice.mid));
    assert.equal(
      arenaBegin.voxelIntegers,
      a.frames
        .filter(f => f.t === 'nw' && f.mid === practice.mid && f.vox)
        .reduce((count, frame) => count + frame.vox.length, 0),
    );
    a.send({ t: 'leave', mid: practice.mid + 1 });
    await sleep(150);
    assert.equal(a.latest('left'), undefined, 'wrong MID must not abandon');
    a.send({ t: 'leave', mid: practice.mid });
    await until(() => a.latest('left'));
    await hubAgain(a, a.hub.mid);
    const hubPilot = b.latest('match', f => f.mode === 'hub').you;
    a.send({ t: 'duelchallenge', id: hubPilot });
    const offer = await until(() => b.latest('dueloffer', f => f.offer?.incoming));
    assert.match(offer.offer.id, /^[a-f0-9]{24}$/);
    b.send({ t: 'duelaccept', id: offer.offer.id });
    const duelA = await until(() => a.latest('match', f => f.mode === 'duel'));
    const duelB = await until(() => b.latest('match', f => f.mode === 'duel'));
    assert.equal(duelA.mid, duelB.mid);
    assert.equal(duelA.practice, true);
    await until(() => a.latest('nw', f => f.mid === duelA.mid && f.end));
    const duelIndex = a.frames.indexOf(duelA);
    const duelSelf = await until(() => a.frames.slice(duelIndex).find(f => f.t === 'm'));
    a.send({ t: 'leave', mid: duelA.mid }); // Original explicit concede, not injected outcome.
    const endA = await until(() => a.latest('end', f => f.mid === duelA.mid));
    const endB = await until(() => b.latest('end', f => f.mid === duelA.mid));
    assert.equal(endA.mode, 'duel');
    assert.equal(endA.practice, true);
    assert.equal(endA.forfeit, true);
    assert.ok(Array.isArray(endA.rows) && endA.rows.some(row => row.id === duelA.you));
    assert.equal(endB.sc.length, 2);
    const hubA = await hubAgain(a, a.latest('match', f => f.mode === 'hub').mid);
    const hubB = await hubAgain(b, b.hub.mid);
    assert.equal(hubA.mode, hubB.mode);
    a.send({ t: 'queue', mode: 'solo' });
    await until(() => a.latest('lobby', f => f.mode === 'solo'));
    b.send({ t: 'queue', mode: 'solo' });
    const soloA = await until(() => a.latest('match', f => f.mode === 'solo'));
    const soloB = await until(() => b.latest('match', f => f.mode === 'solo'));
    assert.equal(soloA.mid, soloB.mid);
    assert.equal(soloA.ships.filter(ship => ship.human).length, 2);
    assert.equal(
      soloA.ships.some(ship => !ship.human),
      false,
    );
    const scoped = await until(() => a.latest('s', f => f.mid === soloA.mid));
    assert.deepEqual(scoped.sc.length, 2);
    a.send({ t: 'leave', mid: soloA.mid });
    await until(() => a.latest('end', f => f.mid === soloA.mid));
    await until(() => b.latest('end', f => f.mid === soloA.mid));
    await hubAgain(a);
    await hubAgain(b);
    const c = await connect(await signup('matchnineC'), 9);
    const d = await connect(await signup('matchnineD'), 9);
    for (const peer of [a, b, c, d]) peer.send({ t: 'queue', mode: 'tdm' });
    const ranked = await until(() => a.latest('match', f => f.mode === 'tdm' && !f.practice), 35000);
    assert.equal(ranked.skirmish, false, 'two human pilots per team allows source-ranked match');
    assert.equal(ranked.ships.filter(ship => ship.human).length, 4);
    for (const peer of [b, c, d])
      assert.equal((await until(() => peer.latest('match', f => f.mode === 'tdm' && !f.practice))).mid, ranked.mid);
    assert.equal((await until(() => a.latest('s', f => f.mid === ranked.mid))).sc.length, 2);
    if (process.env.MATCH9_TRACE) {
      const record = {
        syntheticDisposable: true,
        match: {
          mode: duelA.mode,
          mid: duelA.mid,
          you: duelA.you,
          sc: duelA.sc,
          cd: duelA.cd,
          ships: duelA.ships.map(ship => ({ id: ship.id, team: ship.team })),
        },
        result: { ...endA, prof: { rating: endA.prof.rating, solo: endA.prof.solo, credits: endA.prof.credits } },
        snapshot: { mid: soloA.mid, sc: scoped.sc, tm: scoped.tm, cd: scoped.cd },
        welcome: a.welcome,
        world: a.frames.slice(duelIndex).filter(f => f.t === 'nw' && f.mid === duelA.mid),
        self: duelSelf,
        fullMatch: duelA,
        fullEnd: endA,
      };
      fs.writeFileSync(process.env.MATCH9_TRACE, JSON.stringify(record));
    }
    console.log(
      'PASS real-auth QUB3_TEST=0 old6 refusal, exact9 social party/chat, queue/cancel, practice/bots/world/leave, duel concede/end, solo start/scoped score, four-human ranked team start',
    );
    console.log('No ordinary timed match outcome, natural hit, Elo change or Unity player verified.');
  } finally {
    for (const socket of sockets) socket.terminate();
    if (server.exitCode === null) {
      server.kill();
      await new Promise(r => server.once('exit', r));
    }
    fs.rmSync(temp, { recursive: true, force: true });
  }
})().catch(e => {
  console.error(e);
  process.exitCode = 1;
});
