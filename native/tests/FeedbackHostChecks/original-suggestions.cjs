#!/usr/bin/env node
'use strict';
// Execute the unchanged original monitor.js suggestion handler in a VM with a
// memory-only filesystem/clock. No server, SMTP, account cookie or disk writes.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const source = fs.readFileSync(path.join(__dirname, '../../../monitor.js'), 'utf8');
const files = new Map();
const memoryFs = {
  mkdirSync() {},
  existsSync(name) {
    return files.has(name);
  },
  readFileSync(name) {
    return files.get(name);
  },
  writeFileSync(name, data) {
    files.set(name, data);
  },
  renameSync(from, to) {
    files.set(to, files.get(from));
    files.delete(from);
  },
  readdirSync(dir) {
    return [...files.keys()].filter(name => path.dirname(name) === dir).map(name => path.basename(name));
  },
};
const sandboxModule = { exports: {} };
vm.runInNewContext(
  source,
  {
    module: sandboxModule,
    require(name) {
      if (name === 'fs') return memoryFs;
      if (name === 'path') return path;
      if (name === 'crypto') return require('node:crypto');
      if (name === 'readline') return require('node:readline');
      throw Error('Unexpected module ' + name);
    },
    process: { env: {} },
    setInterval() {
      return { unref() {} };
    },
    clearInterval() {},
    URL,
    Date,
    console,
    Buffer,
  },
  { filename: 'original-monitor.js' },
);
const monitor = sandboxModule.exports.create({
  DB: { players: { syntheticPilot: { callsign: 'Synthetic' } } },
  ACC: { account: req => req.account },
  S: {},
  dataDir: '/virtual/data',
  publicDir: '/virtual/public',
  connections: [],
  pidOf: () => 'synthetic-id',
  log() {},
});
const account = { id: 'synthetic-account', user: 'synthetic', pilot: 'syntheticPilot' };
async function post(body, a = account, headers = {}) {
  let done;
  const finished = new Promise(resolve => {
    done = resolve;
  });
  const request = {
    method: 'POST',
    account: a,
    headers: { host: '127.0.0.1:12345', 'content-type': 'application/json; charset=utf-8', ...headers },
    async *[Symbol.asyncIterator]() {
      yield Buffer.from(JSON.stringify(body));
    },
  };
  const response = {
    headersSent: false,
    writeHead(status) {
      this.status = status;
      this.headersSent = true;
    },
    end(data) {
      this.body = JSON.parse(data);
      done();
    },
  };
  assert.equal(monitor.route(request, response, { pathname: '/api/suggestions' }), true);
  await finished;
  return response;
}
(async () => {
  try {
    const id = '0123456789abcdef0123456789abcdef';
    const body = { id, text: '  <bug>&\nhello  ', category: 'Bug report' };
    assert.equal((await post(body, null)).status, 401);
    assert.equal((await post(body, account, { origin: 'https://other.example' })).status, 403);
    assert.equal((await post(body, account, { 'sec-fetch-site': 'cross-site' })).status, 403);
    assert.equal((await post({ ...body, category: 'Invented' })).status, 400);
    const queued = await post(body);
    assert.equal(queued.status, 202);
    assert.deepEqual(JSON.parse(JSON.stringify(queued.body)), { ok: true, id, status: 'queued' });
    const retry = await post(body);
    assert.equal(retry.status, 200);
    assert.deepEqual(JSON.parse(JSON.stringify(retry.body)), { ok: true, id, status: 'queued' });
    assert.equal((await post({ ...body, text: 'changed text' })).status, 409);
    assert.equal((await post(body, { ...account, id: 'other-synthetic' })).status, 409);
    assert.equal((await post({ ...body, id: 'aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa' })).status, 429);
    assert.equal(files.size, 1);
    const receipt = JSON.parse([...files.values()][0]);
    assert.equal(receipt.text, '<bug>&\nhello');
    assert.equal(receipt.pilot, 'Synthetic');
    console.log('Original monitor.js in-memory suggestion handler: auth/origin/idempotency/queued PASS');
  } finally {
    monitor.close();
  }
})().catch(e => {
  console.error(e);
  process.exitCode = 1;
});
