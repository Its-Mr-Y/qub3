'use strict';

// Run with node --test tests/discord-login.test.cjs, or from the runner's flat staging directory.
const test = require('node:test');
const assert = require('node:assert/strict');
const { randomBytes } = require('node:crypto');
const { Readable } = require('node:stream');
const { basename } = require('node:path');
const root = basename(__dirname) === 'tests' ? '../' : './';
const bridge = require(root + 'discord-login.cjs');

const first = '100000000000000001',
  second = '100000000000000002';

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
async function fixture(t, request) {
  let time = Date.now();
  const codes = bridge.createCodes(() => time);
  const oauth = bridge.createOAuth(() => time, request);
  t.mock.method(bridge, 'createOAuth', () => oauth);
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
    DB,
    tester: { active: id => id === 'open' || id === 'approved' },
    save() {
      saved = structuredClone(DB);
    },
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
        writeHead(code, headers) {
          status = code;
          cookie = headers['set-cookie'];
        },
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
    action: 'link',
    user: pilot.user,
    pass,
    handle: '@Orb.It',
    code: overrides.code ?? codes.issue(first, 'orb.it'),
    ...overrides,
  });
  const login = code => post({ action: 'login', code });
  return {
    accounts,
    DB,
    saved: () => saved,
    before,
    pilot,
    other,
    pass,
    codes,
    link,
    post,
    login,
    current,
    expire: () => {
      time += 180000;
    },
  };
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

function mockDiscord() {
  const calls = [];
  let fail = false;
  return {
    calls,
    offline() {
      fail = true;
    },
    async request(url, init) {
      if (fail) throw Error('Provider details must stay private');
      calls.push({ url, init });
      if (url.endsWith('/oauth2/token')) {
        if (init.body.get('code') !== 'authorized') return Response.json({}, { status: 400 });
        return Response.json({ token_type: 'Bearer', access_token: 'OnlyOnServer', scope: 'identify' });
      }
      if (url.endsWith('/users/@me') && init.headers.Authorization === 'Bearer OnlyOnServer')
        return Response.json({ id: first, username: 'orb.it' });
      return Response.json({}, { status: 401 });
    },
  };
}

async function begin(f) {
  const start = await f.post({}, 'discord/start');
  assert.equal(start.status, 200);
  assert.deepEqual(Object.keys(start.body).sort(), ['challenge', 'state', 'ticket']);
  for (const key of Object.keys(start.body)) assert.match(start.body[key], /^[\w-]{43}$/);
  return start.body;
}

async function approve(f) {
  const { ticket, state } = await begin(f);
  const result = await f.post({ ticket, state, code: 'authorized' }, 'discord/finish');
  assert.equal(result.status, 200);
  return result.body;
}

test('PKCE Discord approval links an existing pilot once, reuses the stable ID and never exposes tokens', async t => {
  const mock = mockDiscord();
  const f = await fixture(t, mock.request);
  const { ticket, state, challenge } = await begin(f);
  const callback = { ticket, state, code: 'authorized', id: second, handle: 'injected' };
  const result = await f.post(callback, 'discord/finish');
  assert.equal(result.status, 200);
  assert.equal(result.cookie, undefined);
  assert.equal(result.body.linked, false);
  assert.equal(result.body.handle, 'orb.it');
  assert.deepEqual(Object.keys(result.body).sort(), ['handle', 'linked', 'proof']);
  const { proof } = result.body;
  assert.match(proof, /^[\w-]{43}$/);
  assert.equal(f.pilot.discordKey, undefined);
  assert.equal((await f.post(callback, 'discord/finish')).status, 410);
  assert.equal(mock.calls.length, 2);
  const [{ url, init }, profile] = mock.calls;
  assert.equal(url, 'https://discord.com/api/v10/oauth2/token');
  assert.equal(init.redirect, 'error');
  assert.equal(init.method, 'POST');
  assert.equal(init.body.get('grant_type'), 'authorization_code');
  assert.equal(init.body.get('client_id'), '1582573579428434043');
  assert.equal(init.body.get('redirect_uri'), 'http://127.0.0.1:43821/discord/callback');
  assert.equal(init.body.has('client_secret'), false);
  const verifier = init.body.get('code_verifier');
  assert.equal(require('node:crypto').createHash('sha256').update(verifier).digest('base64url'), challenge);
  assert.equal(profile.url, 'https://discord.com/api/v10/users/@me');
  assert.equal(profile.init.redirect, 'error');
  const link = { action: 'link', user: 'aster', pass: f.pass, proof };
  const signed = await f.post(link);
  assert.equal(f.current(signed), f.pilot);
  assert.equal((await f.post(link)).status, 410);
  assert.equal((await f.login(f.codes.issue(first, 'changed'))).status, 200);
  const again = await approve(f);
  assert.ok(again.linked);
  const next = await f.post({ action: 'login', proof: again.proof });
  assert.equal(f.current(next), f.pilot);
  for (const secret of ['OnlyOnServer', verifier, ticket, proof, first, state])
    assert.ok(!JSON.stringify([f.DB, signed, next]).includes(secret));
  const other = await approve(f);
  assert.equal((await f.post({ action: 'unlink', user: 'aster', pass: f.pass })).status, 200);
  assert.equal((await f.post({ action: 'login', proof: other.proof })).status, 428);
  assert.equal(f.current(next), null);
});

test('OAuth rejects bad state, expired or replayed tickets, cross-site requests and provider failures', async t => {
  const mock = mockDiscord();
  const f = await fixture(t, mock.request);
  const flow = await begin(f);
  const callback = { ticket: flow.ticket, state: flow.state, code: 'authorized' };
  assert.equal((await f.post({}, 'discord/start', 'https://other.invalid')).status, 403);
  assert.equal((await f.post({ ...callback, state: 'wrong' }, 'discord/finish')).status, 410);
  assert.equal((await f.post(callback, 'discord/finish')).status, 410);
  const old = await begin(f);
  f.expire();
  assert.equal((await f.post({ ...old, code: 'authorized' }, 'discord/finish')).status, 410);
  assert.deepEqual(mock.calls, []);
  assert.equal((await f.post({ ...(await begin(f)), code: 'refused' }, 'discord/finish')).status, 410);
  mock.offline();
  const denied = await f.post({ ...(await begin(f)), code: 'authorized' }, 'discord/finish');
  assert.equal(denied.status, 503);
  assert.ok(!JSON.stringify(denied).includes('Provider details'));
  assert.deepEqual(f.DB.sessions, {});
});

test('Discord OAuth requires matching intent and fresh QUB3 credentials for initial linking', async t => {
  const f = await fixture(t, mockDiscord().request);
  const link = { action: 'link', user: 'aster', pass: f.pass };
  const wrong = await approve(f);
  assert.equal((await f.post({ ...link, proof: wrong.proof, pass: 'wrong' })).status, 401);
  assert.equal((await f.post({ ...link, proof: wrong.proof })).status, 410);
  assert.equal((await f.post({ action: 'login', proof: (await approve(f)).proof })).status, 410);
  assert.equal(
    (await f.post({ ...link, code: f.codes.issue(second, 'other'), proof: (await approve(f)).proof })).status,
    410,
  );
  const expired = await approve(f);
  f.expire();
  assert.equal((await f.post({ ...link, proof: expired.proof })).status, 410);
  assert.equal(f.pilot.discordKey, undefined);
  assert.deepEqual(f.DB.sessions, {});
});
