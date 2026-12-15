#!/usr/bin/env node
'use strict';
// Real account cookie + native11 contract, own disposable loopback 19194/19195.
// No teleport, debug hooks, forced race crossing, server-time control, or stored pilot data.
const { spawn } = require('node:child_process');
const { mkdtempSync, rmSync } = require('node:fs');
const os = require('node:os'),
  path = require('node:path'),
  assert = require('node:assert/strict');
const WebSocket = require('ws');
const { isolatedEnvironment } = require('../../test-support/environment.cjs');
const temp = mkdtempSync(path.join(os.tmpdir(), 'qub3-native-race-'));
const env = {
  ...isolatedEnvironment(process.env, temp),
  HOST: '127.0.0.1',
  PORT: '19194',
  ADMIN_PORT: '19195',
  QUB3_ACCOUNTS: 'on',
  QUB3_NATIVE: '1',
  QUB3_TEST: '0',
  QUB3_ALLOW_FRESH: '1',
  QUB3_PLAY_PASS: 'race-disposable-only',
  QUB3_DATA: path.join(temp, 'db.json'),
  QUB3_LEDGER: path.join(temp, 'ledger.jsonl'),
  STEAM_KEY: '',
  REQUIRE_STEAM: '',
  QUB3_MONITOR_USERS: '',
  QUB3_SMTP_HOST: '',
};
let server,
  socket,
  log = '';
const wait = async (fn, timeout = 10000) => {
  const deadline = Date.now() + timeout;
  while (Date.now() < deadline) {
    const v = fn();
    if (v) return v;
    await new Promise(r => setTimeout(r, 15));
  }
  throw Error('Timed out: ' + log.slice(-500));
};
async function api(op, body, cookie) {
  const response = await fetch('http://127.0.0.1:19194/api/account/' + op, {
    method: 'POST',
    headers: { 'content-type': 'application/json', ...(cookie ? { cookie } : {}) },
    body: JSON.stringify(body),
  });
  return {
    status: response.status,
    body: await response.json(),
    cookie: response.headers.get('set-cookie')?.split(';')[0],
  };
}
(async () => {
  try {
    server = spawn(process.execPath, ['server.js'], {
      cwd: path.join(__dirname, '../..'),
      env,
      stdio: ['ignore', 'pipe', 'pipe'],
    });
    server.stdout.on('data', d => (log += d));
    server.stderr.on('data', d => (log += d));
    await wait(() => log.includes('QUB3 server on'));
    const registration = await api('signup', {
      user: 'racetest',
      name: 'Race Test',
      pass: 'race-test-password',
      invite: env.QUB3_PLAY_PASS,
    });
    assert.equal(registration.status, 200, JSON.stringify(registration.body));
    const login = await api('login', { user: 'racetest', pass: 'race-test-password' });
    assert.equal(login.status, 200);
    assert.ok(login.cookie);
    socket = new WebSocket('ws://127.0.0.1:19194/ws', { headers: { cookie: login.cookie } });
    const frames = [];
    socket.on('message', buf => frames.push(JSON.parse(buf)));
    socket.on('error', () => {});
    await wait(() => socket.readyState === WebSocket.OPEN);
    socket.send(JSON.stringify({ t: 'hello', protocol: { name: 'qub3-native', major: 1, minor: 11 } }));
    const welcome = await wait(() => frames.find(m => m.t === 'welcome'));
    assert.equal(welcome.protocol.minor, 11);
    assert.ok(welcome.protocol.features.includes('race-intent'));
    socket.send(JSON.stringify({ t: 'sector', s: 'hub' }));
    const match = await wait(() => frames.find(m => m.t === 'match'));
    assert.equal(match.mode, 'hub');
    const begin = await wait(() => frames.find(m => m.t === 'nw' && m.begin));
    assert.equal(begin.raceCourse, undefined, 'Hub has no trial');
    await wait(() => frames.find(m => m.t === 'nw' && m.end));
    socket.send(JSON.stringify({ t: 'race', k: 'end', time: 1, pb: true, medal: 0, cr: 999999, rank: 1 }));
    socket.send(JSON.stringify({ t: 'rboard', pb: 1, top: [] }));
    await new Promise(r => setTimeout(r, 300));
    assert.ok(!frames.some(m => m.t === 'race' || m.t === 'rboard'), 'client-forged result never echoed/published');
    console.log(
      'PASS real-auth native1.11 Hub/no course, unchanged original server refuses client outcomes; QUB3_TEST=0',
    );
  } catch (e) {
    console.error(e);
    process.exitCode = 1;
  } finally {
    socket?.terminate();
    if (server && server.exitCode === null) {
      server.kill();
      await new Promise(r => server.once('exit', r));
    }
    rmSync(temp, { recursive: true, force: true });
  }
})();
