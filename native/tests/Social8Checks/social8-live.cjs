'use strict';
// Disposable real-auth local server via repository helper; never a live URL, token or save.
const { spawn } = require('node:child_process');
const assert = require('node:assert/strict');
const path = require('node:path');
const WebSocket = require('ws');
const N = require('../../../native-protocol.cjs');
const port = Number(process.env.QUB3_SOCIAL8_TEST_PORT || 19194);
if (!Number.isInteger(port) || port < 1024 || port > 65534) throw Error('Expected disposable loopback port');
const base = 'http://127.0.0.1:' + port;
const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));
let log = '',
  server;
async function until(f, ms = 15000) {
  const end = Date.now() + ms;
  while (Date.now() < end) {
    const found = f();
    if (found) return found;
    await sleep(25);
  }
  throw Error('Timed out: ' + log.slice(-1400));
}
async function auth(user, name) {
  const body = { user, name, pass: 'fixture-native-password', invite: 'native-disposable-only' };
  const signup = await fetch(base + '/api/account/signup', {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify(body),
  });
  assert.equal(signup.status, 200, await signup.text());
  const login = await fetch(base + '/api/account/login', {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify({ user, pass: body.pass }),
  });
  assert.equal(login.status, 200, await login.text());
  return login.headers.get('set-cookie').split(';')[0];
}
async function connect(cookie, minor) {
  const ws = new WebSocket(base.replace('http', 'ws') + '/ws', { headers: { cookie } });
  const messages = [];
  ws.on('message', data => messages.push(JSON.parse(data)));
  ws.on('error', () => {});
  await until(() => ws.readyState === 1);
  const peer = {
    ws,
    messages,
    send: data => ws.send(JSON.stringify(data)),
    received: (t, fn = () => true) => messages.find(m => m.t === t && fn(m)),
  };
  peer.send(minor == null ? { t: 'hello' } : { t: 'hello', protocol: { name: 'qub3-native', major: 1, minor } });
  await until(() => peer.received('welcome'));
  return peer;
}
(async () => {
  assert.equal(N.negotiate({ name: N.NAME, major: 1, minor: 7 }, true).protocol.minor, 7);
  assert.equal(N.negotiate({ name: N.NAME, major: 1, minor: 8 }, true).protocol.minor, 8);
  assert(!N.allows(N.negotiate({ name: N.NAME, major: 1, minor: 6 }, true).protocol, 'chat'));
  assert(!N.allows({ minor: 8, features: [] }, 'pjoin'));
  assert(!N.allows({ minor: 8, features: null }, 'chat'));
  assert(!N.allows({ minor: 8, features: ['sector-social'] }, 'chat'));
  const full = N.negotiate({ name: N.NAME, major: 1, minor: 8 }, true).protocol;
  for (const missing of ['mining-intent', 'fishing-intent', 'combat-fire', 'skill-requests', 'sector-travel'])
    assert(!N.allows({ ...full, features: full.features.filter(feature => feature !== missing) }, 'chat'));
  assert(!N.allows({ minor: 8, features: ['sector-social'] }, 'queue'));
  server = spawn(process.execPath, ['native/tools/local-server.cjs', String(port)], {
    cwd: path.join(__dirname, '../../..'),
    env: process.env,
  });
  server.stdout.on('data', x => (log += x));
  server.stderr.on('data', x => (log += x));
  const sockets = [];
  try {
    await until(() => log.includes('DISPOSABLE NATIVE PREVIEW'), 25000);
    const alphaCookie = await auth('socialalpha', 'Social Alpha');
    const betaCookie = await auth('socialbeta', 'Social Beta');
    const browserCookie = await auth('socialbrowser', 'Social Browser');
    const v12 = await connect(alphaCookie, 2);
    sockets.push(v12.ws);
    assert.equal(v12.received('welcome').protocol.minor, 2);
    v12.send({ t: 'pcreate' });
    await until(() => v12.received('note', m => m.msg.includes('Hub flight only')));
    v12.ws.close();
    await until(() => v12.ws.readyState === 3);
    const v7 = await connect(alphaCookie, 7);
    sockets.push(v7.ws);
    assert.equal(v7.received('welcome').protocol.minor, 7);
    assert(v7.received('welcome').protocol.features.includes('mining-intent'));
    assert(!v7.received('welcome').protocol.features.includes('sector-social'));
    v7.send({ t: 'pcreate' });
    await until(() => v7.received('note', m => m.msg.includes('Hub flight only')));
    v7.ws.close();
    await until(() => v7.ws.readyState === 3);
    const a = await connect(alphaCookie, 8),
      b = await connect(betaCookie, 8);
    const browser = await connect(browserCookie, null);
    sockets.push(a.ws, b.ws, browser.ws);
    assert.equal(browser.received('welcome').protocol, undefined, 'legacy browser has no synthetic native features');
    browser.send({ t: 'sector', s: 'hub' });
    for (const p of [a, b]) {
      assert.equal(p.received('welcome').protocol.minor, 8);
      assert(p.received('welcome').protocol.features.includes('sector-social'));
      assert(p.received('welcome').protocol.features.includes('mining-intent'));
      p.send({ t: 'sector', s: 'hub' });
    }
    await until(() => a.received('m') && b.received('m') && browser.received('m'));
    a.send({ t: 'pcreate' });
    const created = await until(() => a.received('party', m => !!m.code));
    assert.equal(created.members.length, 1);
    const code = created.code;
    const hub = await until(() => a.received('hubpilots', m => m.pilots.some(p => p.id === b.received('match').you)));
    assert(hub.pilots.some(p => p.id === b.received('match').you && p.available));
    a.send({ t: 'pinvite', id: b.received('match').you });
    const invited = await until(() => b.received('pinv'));
    assert.equal(invited.code, code);
    b.send({ t: 'pjoin', code: invited.code });
    const joined = await until(() => b.received('party', m => m.members?.length === 2));
    assert.equal(joined.lead, false);
    assert.equal((await until(() => a.received('party', m => m.members?.length === 2))).lead, true);
    a.send({ t: 'chat', msg: '  <pilot>&   hello\u200b\n there  ' });
    const text = await until(() => b.received('chat', m => m.from === 'Social Alpha'));
    assert.equal(text.msg, '<pilot>& hello there');
    assert.equal((await until(() => browser.received('chat', m => m.msg === text.msg))).msg, text.msg);
    browser.send({ t: 'chat', msg: '  browser  beside native ' });
    assert.equal(
      (await until(() => a.received('chat', m => m.from === 'Social Browser'))).msg,
      'browser beside native',
    );
    assert.equal((await until(() => a.received('chat', m => m.msg === text.msg))).msg, text.msg);
    a.send({ t: 'chat', msg: 'too fast' });
    await until(() => a.received('note', m => m.msg.includes('Slow down')));
    assert(!b.received('chat', m => m.msg === 'too fast'));
    b.send({ t: 'chat', msg: 'x'.repeat(200) });
    assert.equal((await until(() => a.received('chat', m => m.from === 'Social Beta'))).msg.length, 140);
    b.send({ t: 'pleave' });
    await until(() => b.received('party', m => m.code === null));
    await until(() => a.received('party', m => m.members?.length === 1));
    // Party code joins are server-authored without invented client acceptance.
    b.send({ t: 'pjoin', code });
    await until(() => b.messages.filter(m => m.t === 'party' && m.members?.length === 2).length >= 2);
    // Ordinary sector leave removes the pilot from the Hub broadcast, but not the party.
    b.send({ t: 'leave' });
    // Hub's human-only leave sends no `left` frame; observe the isolated server log.
    await until(() => log.includes('hub: Social Beta left (forfeit)'));
    await sleep(1300); // original chatAt rate limit belongs to Alpha, not the leaving pilot
    a.send({ t: 'chat', msg: 'hub-only-after-leave' });
    await until(() => a.received('chat', m => m.msg === 'hub-only-after-leave'));
    await sleep(180);
    assert(!b.received('chat', m => m.msg === 'hub-only-after-leave'));
    a.send({ t: 'ready' });
    a.send({ t: 'queue' });
    await until(() => a.messages.filter(m => m.t === 'note' && m.msg.includes('Hub flight only')).length >= 2);
    console.log(
      'real authenticated disposable server social8: 2 native pilots + legacy browser, post-leave sector scope, invite, code join, leave, caps, moderation rate, 1.2/7 social negatives passed',
    );
  } finally {
    for (const ws of sockets) ws.terminate();
    server.kill('SIGTERM');
    await Promise.race([new Promise(resolve => server.once('exit', resolve)), sleep(5000)]);
  }
})().catch(e => {
  console.error(e);
  process.exitCode = 1;
});
