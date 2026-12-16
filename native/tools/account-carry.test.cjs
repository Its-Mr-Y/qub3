// Offline synthetic HTTP adapter exercising actual accounts.js, never a save/fixture credential.
'use strict';
const assert = require('node:assert/strict');
const http = require('node:http');
const path = require('node:path');
const root = path.resolve(__dirname, '../..');
const accounts = require(root + '/accounts.js');
const token = n => n.toString(16).padStart(48, '0');
const history = { one: ['pilot-one'], many: ['pilot-two', 'pilot-three'], owned: ['pilot-four'], none: [] };
const tokenFor = { 'pilot-one': token(1), 'pilot-two': token(2), 'pilot-three': token(3), 'pilot-four': token(4) };
const profiles = new Map(
  Object.values(tokenFor).map(t => [t, { name: 'Original Pilot', credits: 99, skills: { pilot: 7 } }]),
);
const original = profiles.get(token(1));
const DB = {
  accounts: { existing: { id: 'existing', user: 'already', pilot: token(4), tester: 'owned' } },
  users: { already: 'existing' },
  sessions: {},
};
let created = 0;
accounts.init({
  DB,
  save() {},
  log() {},
  publicDir: root + '/public',
  secureCookies: false,
  pilots: {
    exists: t => profiles.has(t),
    create(name) {
      const t = token(100 + ++created);
      profiles.set(t, { name, credits: 0, skills: {} });
      return t;
    },
    nameTaken: () => false,
    cleanName: s => (typeof s === 'string' && s.trim().length >= 1 && s.trim().length <= 16 ? s.trim() : null),
    setName(t, name) {
      profiles.get(t).name = name;
    },
    pidOf: t => Object.keys(tokenFor).find(pid => tokenFor[pid] === t) || 'new-' + t.slice(-3),
    byPid: p => tokenFor[p],
    claimable: t => profiles.has(t),
  },
  tester: {
    fromPassword: async p => (history[p] ? { id: p, label: 'Synthetic ' + p } : null),
    fromReq: () => null,
    active: () => true,
    pilotsOf: async id => history[id] || [],
  },
});
const server = http.createServer((req, res) => {
  if (!accounts.route(req, res, new URL(req.url, 'http://localhost'))) {
    res.writeHead(404);
    res.end();
  }
});
(async () => {
  await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
  try {
    const base = 'http://127.0.0.1:' + server.address().port;
    const request = async (op, body, extra = {}) => {
      const r = await fetch(base + '/api/account/' + op, {
        method: 'POST',
        headers: { 'content-type': 'application/json', ...extra },
        body: JSON.stringify(body),
      });
      return { status: r.status, cookie: r.headers.get('set-cookie'), json: await r.json() };
    };
    for (const [invite, carried] of [
      ['one', true],
      ['many', false],
      ['owned', false],
      ['none', false],
    ]) {
      const username = 'pilot_' + invite;
      const r = await request('signup', { user: username, pass: 'synthetic-password-123', name: 'New Name', invite });
      assert.equal(r.status, 200, invite);
      assert.equal(r.json.carried, carried, invite);
      const a = DB.accounts[DB.users[username]];
      assert.equal(a.pilot, carried ? token(1) : token(100 + created), invite);
      assert.equal(r.json.account.user, username);
      const me = await fetch(base + '/api/account/me', { headers: { cookie: r.cookie.split(';')[0] } });
      assert.equal((await me.json()).account.user, username, 'signup session cookie accepted');
    }
    assert.equal(profiles.get(token(1)), original, 'carry retains the existing profile object');
    assert.equal(original.credits, 99, 'carry retains progression');
    assert.equal(profiles.get(token(4)).credits, 99, 'owned pilot unchanged');
    // Registration is open in accounts.js: an invite is optional, not an access gate.
    // Neither a missing nor an unrecognised invite may claim an existing tester's pilot.
    for (const invite of ['', 'invalid']) {
      const user = invite ? 'invalid_gate' : 'missing_gate';
      const before = created;
      const r = await request('signup', { user, pass: 'synthetic-password-123', name: 'New Name', invite });
      assert.equal(r.status, 200, 'open registration: ' + user);
      assert.equal(r.json.carried, false, 'open registration cannot inherit tester history');
      assert.equal(created, before + 1, 'open registration creates one new pilot');
      const a = DB.accounts[DB.users[user]];
      assert.equal(a.tester, 'open', 'unrecognised invite does not grant tester identity');
      assert.equal(a.pilot, token(100 + created));
    }
    const beforeDuplicate = created;
    assert.equal(
      (await request('signup', { user: 'missing_gate', pass: 'synthetic-password-123', name: 'New Name' })).status,
      409,
      'duplicate username still rejected without an invite',
    );
    assert.equal(created, beforeDuplicate, 'duplicate registration creates no pilot');
    assert.equal((await request('forgot', {})).status, 404, 'no public forgot endpoint');
    assert.equal(
      (
        await request(
          'signup',
          { user: 'cross_site', pass: 'synthetic-password-123', name: 'New Name', invite: 'one' },
          { origin: 'http://attacker.invalid' },
        )
      ).status,
      403,
    );
    console.log(
      'PASS actual accounts.js synthetic single-pilot carry; ambiguous/owned/empty no carry; cookie, open registration, duplicate, forgot, Origin guards',
    );
  } finally {
    await new Promise(resolve => server.close(resolve));
  }
})().catch(e => {
  console.error(e);
  process.exitCode = 1;
  server.close();
});
