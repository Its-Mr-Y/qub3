'use strict';

// Run with node --test tests/discord-login.test.cjs, or from the runner's flat staging directory.
const test = require('node:test');
const assert = require('node:assert/strict');
const { randomBytes } = require('node:crypto');
const { Readable } = require('node:stream');
const { basename } = require('node:path');
const root = basename(__dirname) === 'tests' ? '../' : './';
const bridge = require(root + 'discord-login.cjs');

const first = '100000000000000001', second = '100000000000000002';

test('Dockbot proofs expire at three minutes, replace prior codes and can be used only once', () => {
  let time = 0;
  const codes = bridge.createCodes(() => time);
  assert.throws(() => codes.issue('bad-id', 'pilot'));
  assert.throws(() => codes.issue(first, 'not a handle'));
  const old = codes.issue(first, 'pilot');
  const other = codes.issue(second, 'pilot');
  const fresh = codes.issue(first, 'Pilot');
  assert.equal(codes.consume(old), null);
  time = 179999;
  const proof = codes.consume('  ' + fresh.toLowerCase() + ' ');
  assert.equal(proof.name, 'pilot');
  assert.notEqual(proof.key, codes.consume(other).key);
  assert.equal(codes.consume(fresh), null);
  const expires = codes.issue(first, 'Pilot');
  time += 180000;
  assert.equal(codes.consume(expires), null);
  assert.equal(codes.consume(null), null);
});

// Exercise the real HTTP handler, scrypt and session store without a listener or real accounts.
async function fixture(t) {
  let time = Date.now();
  const codes = bridge.createCodes(() => time);
  t.mock.method(bridge, 'createCodes', () => codes);
  t.mock.method(bridge, 'listen', () => null);
  const path = require.resolve(root + 'accounts.js');
  const previous = require.cache[path];
  delete require.cache[path];
  const accounts = require(path);
  t.after(() => {
    if (previous) require.cache[path] = previous;
    else delete require.cache[path];
  });
  const pass = randomBytes(20).toString('hex');
  const hash = await accounts._test.hashPass(pass);
  const pilot = { id: 'a', user: 'aster', pilot: 'pilot-a', hash, tester: 'open', steam: 'fixture' };
  const other = { id: 'b', user: 'boreal', pilot: 'pilot-b', hash, tester: 'approved' };
  const DB = {
    accounts: { a: pilot, b: other },
    users: { aster: 'a', boreal: 'b' },
    players: { 'pilot-a': { cargo: { ferrite: 7 }, credits: 42 }, 'pilot-b': { credits: 90 } },
  };
  const before = structuredClone(DB);
  let saved;
  accounts.init({
    DB, tester: { active: id => id === 'open' || id === 'approved' },
    save() { saved = structuredClone(DB); },
    log() {},
  });
  function post(body, op = 'discord', origin = 'https://game.invalid') {
    const req = Readable.from([JSON.stringify(body)]);
    req.method = 'POST';
    req.socket = { encrypted: true, remoteAddress: '127.0.0.1' };
    req.headers = { host: 'game.invalid', origin, 'content-type': 'application/json' };
    return new Promise((resolve, reject) => {
      let status, cookie;
      const res = {
        writeHead(code, headers) { status = code; cookie = headers['set-cookie']; },
        end(text) {
          if (status >= 400 && cookie) return reject(Error('Unexpected session on refusal'));
          resolve({ status, cookie, body: JSON.parse(text) });
        },
      };
      assert.ok(accounts.route(req, res, { pathname: '/api/account/' + op }));
    });
  }
  const current = result => accounts.account({ headers: { cookie: result.cookie.split(';')[0] } });
  const link = (overrides = {}) => ({
    action: 'link', user: pilot.user, pass, handle: '@Orb.It', code: overrides.code ?? codes.issue(first, 'orb.it'), ...overrides,
  });
  const login = code => post({ action: 'login', code });
  return { accounts, DB, saved: () => saved, before, pilot, other, pass, codes, link, post, login, current,
    expire: () => { time += 180000; } };
}

test('link and sign in by stable Discord ID without changing pilot, Steam or password data', async t => {
  const f = await fixture(t);
  const proof = f.link();
  const result = await f.post(proof);
  assert.equal(result.status, 200);
  assert.match(result.cookie, /^qub3_sess=.*; HttpOnly; SameSite=Lax;.*; Secure$/);
  assert.equal(f.current(result), f.pilot);
  assert.match(f.saved().accounts.a.discordKey, /^[a-f0-9]{64}$/);
  assert.equal((await f.login(proof.code)).status, 410);
  assert.equal((await f.login(f.codes.issue(second, 'orb.it'))).status, 428);
  const code = f.codes.issue(first, 'renamed');
  const logged = await f.login(code);
  assert.equal(logged.status, 200);
  assert.equal(f.current(logged), f.pilot);
  assert.equal((await f.login(code)).status, 410);
  assert.equal(logged.body.account.user, 'aster');
  for (const value of [f.pilot.hash, f.pilot.discordKey, first, proof.code, code])
    assert.equal(JSON.stringify(logged.body).includes(value), false);
  assert.equal(JSON.stringify(f.saved()).includes(first), false);
  assert.equal(JSON.stringify(f.saved()).includes(proof.code), false);
  const { discordKey, lastLogin, ...original } = f.pilot;
  assert.deepEqual(original, f.before.accounts.a);
  assert.deepEqual(f.other, f.before.accounts.b);
  assert.deepEqual(f.DB.players, f.before.players);
  assert.deepEqual(f.DB.users, f.before.users);
});

test('wrong credentials, handle, expired proof and cross-site requests cannot create a link or session', async t => {
  const f = await fixture(t);
  const bad = f.link({ pass: 'incorrect' });
  assert.equal((await f.post(bad)).status, 401);
  assert.equal((await f.post({ ...bad, pass: f.pass })).status, 410);
  assert.equal((await f.post(f.link({ user: 'absent' }))).status, 401);
  assert.equal((await f.post(f.link({ handle: 'another' }))).status, 422);
  assert.equal((await f.post(f.link(), 'discord', 'https://elsewhere.invalid')).status, 403);
  assert.equal((await f.post({ action: 'issue' })).status, 400);
  const expired = f.link();
  f.expire();
  assert.equal((await f.post(expired)).status, 410);
  assert.deepEqual(f.DB.sessions, {});
  assert.deepEqual(f.DB.accounts, f.before.accounts);
});

test('concurrent links allow one owner and cannot replace a linked identity in either direction', async t => {
  const f = await fixture(t);
  const firstLink = f.link();
  const attempts = await Promise.all([f.post(firstLink), f.post(f.link({ code: f.codes.issue(second, 'orb.it') }))]);
  assert.deepEqual(attempts.map(r => r.status).sort(), [200, 409]);
  const winner = attempts[0].status === 200 ? first : second;
  const otherUser = f.link({ user: f.other.user, code: f.codes.issue(winner, 'orb.it') });
  assert.equal((await f.post(otherUser)).status, 409);
  assert.equal(f.other.discordKey, undefined);
  assert.equal(f.current(await f.login(f.codes.issue(winner, 'orb.it'))), f.pilot);
});

test('unlink needs password, revokes old sessions and preserves ordinary sign-in and unrelated sessions', async t => {
  const f = await fixture(t);
  const linked = await f.post(f.link());
  const logged = await f.login(f.codes.issue(first, 'orb.it'));
  const separate = await f.post({ user: f.other.user, pass: f.pass }, 'login');
  const unlink = { action: 'unlink', user: f.pilot.user, pass: f.pass };
  assert.equal((await f.post({ ...unlink, pass: 'incorrect' })).status, 401);
  assert.equal(f.current(logged), f.pilot);
  const done = await f.post(unlink);
  assert.equal(done.status, 200);
  assert.equal(f.current(linked), null);
  assert.equal(f.current(logged), null);
  assert.equal(f.current(done), f.pilot);
  assert.equal(f.current(separate), f.other);
  assert.equal(f.saved().accounts.a.discordKey, undefined);
  assert.equal((await f.login(f.codes.issue(first, 'orb.it'))).status, 428);
  assert.equal(f.current(await f.post({ user: f.pilot.user, pass: f.pass }, 'login')), f.pilot);
});

test('disabled or expired accounts cannot use Discord and an administrative reset revokes the link', async t => {
  const f = await fixture(t);
  const linked = await f.post(f.link());
  f.accounts.admin.disable('aster', true);
  assert.equal(f.current(linked), null);
  assert.equal((await f.login(f.codes.issue(first, 'orb.it'))).status, 403);
  assert.equal((await f.post(f.link())).status, 403);
  f.accounts.admin.disable('aster', false);
  f.pilot.tester = 'expired';
  assert.equal((await f.login(f.codes.issue(first, 'orb.it'))).status, 403);
  f.pilot.tester = 'open';
  assert.equal((await f.accounts.admin.reset('aster')).ok, true);
  assert.equal(f.saved().accounts.a.discordKey, undefined);
  assert.equal((await f.login(f.codes.issue(first, 'orb.it'))).status, 428);
  assert.deepEqual(f.DB.sessions, {});
});
