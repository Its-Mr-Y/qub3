'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const root = fs.existsSync(path.join(__dirname, '../server.js')) ? path.resolve(__dirname, '..') : __dirname;
const N = require(path.join(root, 'native-protocol.cjs'));
const ORBIT = require(path.join(root, 'greenhouse-orbit.cjs'));

// Exercise the actual admission prefix, without production sockets or accounts.
const server = fs.readFileSync(path.join(root, 'server.js'), 'utf8');
const start = server.indexOf('function nativeFeeds() {');
const end = server.indexOf('  let sid = null,', start);
assert(start >= 0 && end > start);
const admit = new Function(
  'NATIVE',
  'ORBIT',
  'orbitRollout',
  'path',
  'DLDIR',
  'fs',
  'process',
  'refuse',
  server.slice(start, end) + '\nreturn "accepted";\n}\nreturn hello;',
);
async function hello(
  version,
  { windows = 'v32.5', mac = 'v32.4', override = '', auth = true, major = 1, caps = [], commit = '' } = {},
) {
  const reads = [];
  const fakeFs = {
    readFileSync(file) {
      reads.push(file);
      const value = file.endsWith('/mac-latest.yml') ? mac : windows;
      if (value === null) throw Error('feed absent');
      return `version: ${value}\ncommit: ${commit}\n`;
    },
  };
  const call = admit(
    N,
    ORBIT,
    { blocksLegacy: paired => paired },
    path.posix,
    '/fixture/downloads',
    fakeFs,
    { env: { QUB3_NATIVE: '1', QUB3_MIN_CLIENT_VERSION: override } },
    (_c, _msg, _ban, kind) => kind,
  );
  const result = await call(
    { acct: auth },
    { protocol: { name: N.NAME, major, minor: 13, capabilities: caps }, clientVersion: version },
  );
  return { result, reads };
}

test('Windows v32.5 and published retained Mac v32.4 pass the real hello version gate', async () => {
  assert.equal((await hello('v32.5')).result, 'accepted');
  assert.equal((await hello('v32.4')).result, 'accepted');
  for (const bad of ['', undefined, 324, 'v32.3', 'v32.40', 'v32.6', 'v32.4-dev'])
    assert.equal((await hello(bad)).result, 'update');
});
test('Windows v33.3 admits only the exact published retained v33.0 client', async () => {
  assert.equal((await hello('v33.3', { windows: 'v33.3', mac: 'v33.0' })).result, 'accepted');
  assert.equal((await hello('v33.0', { windows: 'v33.3', mac: 'v33.0' })).result, 'accepted');
  for (const bad of ['', 'v33.1', 'v33.2', 'v33.4', 'v32.4', 'v33.0-dev'])
    assert.equal((await hello(bad, { windows: 'v33.3', mac: 'v33.0' })).result, 'update');
  for (const mac of [null, '', 'v32.4', 'v33.0-dev'])
    assert.equal((await hello('v33.0', { windows: 'v33.3', mac })).result, 'update');
  assert.equal((await hello('v33.0', { windows: 'v33.3', mac: 'v33.0', override: 'v33.3' })).result, 'update');
});
test('v33.4 feed cutover admits the retained v33.3 Mac client until its feed switches', async () => {
  assert.equal((await hello('v33.3', { windows: 'v33.3', mac: 'v33.3' })).result, 'accepted');
  assert.equal((await hello('v33.4', { windows: 'v33.3', mac: 'v33.3' })).result, 'update');
  assert.equal((await hello('v33.4', { windows: 'v33.4', mac: 'v33.3' })).result, 'accepted');
  assert.equal((await hello('v33.3', { windows: 'v33.4', mac: 'v33.3' })).result, 'accepted');
  for (const bad of ['', 'v33.2', 'v33.5', 'v33.3-dev', 'v32.4'])
    assert.equal((await hello(bad, { windows: 'v33.4', mac: 'v33.3' })).result, 'update');
  for (const mac of [null, '', 'v33.2', 'v33.3-dev'])
    assert.equal((await hello('v33.3', { windows: 'v33.4', mac })).result, 'update');
  assert.equal((await hello('v33.3', { windows: 'v33.4', mac: 'v33.3', override: 'v33.4' })).result, 'update');
  assert.equal((await hello('v33.4', { windows: 'v33.4', mac: 'v33.4' })).result, 'accepted');
  assert.equal((await hello('v33.3', { windows: 'v33.4', mac: 'v33.4' })).result, 'update');
});
test('retained admission is exact, feed-bound and does not carry into an unreviewed release', async () => {
  for (const mac of [null, '', 'v32.3', 'v32.5', 'v32.4-dev'])
    assert.equal((await hello('v32.4', { mac })).result, 'update');
  assert.equal((await hello('v32.4', { windows: 'v32.6' })).result, 'update');
  assert.equal((await hello('v32.6', { windows: 'v32.6' })).result, 'accepted');
  assert.equal((await hello('v32.4', { windows: 'v32.4' })).result, 'accepted');
});
test('operator override, authentication and protocol refusals still win', async () => {
  const forced = await hello('v32.4', { override: 'v32.5' });
  assert.equal(forced.result, 'update');
  assert.deepEqual(forced.reads, ['/fixture/downloads/native-latest.yml', '/fixture/downloads/mac-latest.yml']);
  assert.equal((await hello('v32.5', { override: 'v32.5' })).result, 'accepted');
  assert.equal((await hello('v32.4', { auth: false })).result, 'signin');
  assert.equal((await hello('v32.4', { major: 2 })).result, 'protocol');
});
test('feed-free disposable servers retain their existing no-version behavior', async () => {
  assert.equal((await hello('', { windows: null, mac: null })).result, 'accepted');
});

test('the real hello gate requires negotiated orbit support as soon as the paired build is published', async () => {
  const feeds = { windows: 'v33.4', mac: 'v33.4', commit: '9876543210' };
  assert.equal((await hello('v33.4', feeds)).result, 'update');
  assert.equal((await hello('v33.4', { ...feeds, caps: ['greenhouse-orbit'] })).result, 'update');
  assert.equal((await hello('v33.4', { ...feeds, caps: ['greenhouse', 'greenhouse-orbit'] })).result, 'accepted');
});
