// Account checks against a running test server (port 8099, admin 8199) that uses the local site.js stub
// (tester passwords alpha -> A.A, bravo -> B.B; B.B's play history holds the pilot 'ef'x24).
// Seed: node account-test.js --seed <file>
//   node account-test.js
if (process.argv[2] === '--seed') {
  const b = {
    rating: 1100,
    w: 0,
    l: 0,
    d: 0,
    kills: 0,
    deaths: 0,
    matches: 0,
    picked: true,
    owned: { hull: ['fighter'] },
    lo: { hull: 'fighter' },
    created: Date.now(),
  };
  require('fs').writeFileSync(
    process.argv[3],
    JSON.stringify({
      players: {
        ['ab'.repeat(24)]: Object.assign({}, b, {
          callsign: 'OldPilot',
          rating: 1300,
          credits: 4321,
          skills: { mining: 900 },
          playSec: 1800,
        }),
        ['cd'.repeat(24)]: Object.assign({}, b, { callsign: 'OtherBrowser', credits: 777 }),
        ['ef'.repeat(24)]: Object.assign({}, b, { callsign: 'HistoryPilot', credits: 555 }),
      },
    }),
  );
  process.exit(0);
}
const WebSocket = require('ws'),
  H = 'http://localhost:8099',
  ADM = 'http://127.0.0.1:8199';
const results = [];
const ok = (n, p, i) => {
  results.push(!!p);
  console.log((p ? 'PASS ' : 'FAIL ') + n + (i !== undefined ? '  (' + i + ')' : ''));
};
const post = async (op, body, cookie, extra) => {
  const r = await fetch(H + '/api/account/' + op, {
    method: 'POST',
    headers: Object.assign({ 'content-type': 'application/json' }, cookie ? { cookie } : {}, extra || {}),
    body: JSON.stringify(body),
  });
  const sc = r.headers.get('set-cookie');
  return { code: r.status, j: await r.json().catch(() => ({})), cookie: sc ? sc.split(';')[0] : null, raw: sc };
};
const adm = async (p, body) => {
  const r = await fetch(
    ADM + p,
    body ? { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify(body) } : {},
  );
  return r.json();
};
function sock(cookie, hello) {
  return new Promise(res => {
    const ws = new WebSocket('ws://localhost:8099/ws', { headers: cookie ? { cookie } : {} }),
      P = { ws, msgs: [], send: o => ws.send(JSON.stringify(o)) };
    ws.on('message', d => {
      const m = JSON.parse(d);
      P.msgs.push(m);
      if (m.t === 'welcome' || m.t === 'refused') res(P);
    });
    ws.on('close', () => {
      P.closed = true;
      res(P);
    });
    ws.on('open', () => P.send(Object.assign({ t: 'hello' }, hello || {})));
  });
}
const wait = ms => new Promise(r => setTimeout(r, ms));
const until = async (P, fn, ms = 3000) => {
  const t = Date.now();
  while (Date.now() - t < ms) {
    const m = P.msgs.find(fn);
    if (m) return m;
    await wait(30);
  }
  return null;
};
const OLD = 'ab'.repeat(24),
  OTHER = 'cd'.repeat(24);
(async () => {
  // gate
  let r = await fetch(H + '/play/', { redirect: 'manual' });
  ok('/play without an account redirects to /login', r.status === 302 && r.headers.get('location') === '/login');
  r = await fetch(H + '/login');
  ok('/login serves the sign-in page', r.status === 200 && (await r.text()).includes('Create account'));
  let w = await sock(null, { token: OLD });
  ok(
    'game socket without account or tester cookie is refused',
    w.msgs.some(m => m.t === 'refused'),
  );
  w = await sock('q3play=t1', { token: OLD });
  ok(
    'tester cookie but no account: told to sign in',
    w.msgs.some(m => m.t === 'refused' && m.kind === 'signin'),
  );
  w.ws.close();
  // signup validation
  r = await post('signup', { user: 'yo', pass: 'longenough', name: 'X', invite: 'alpha' });
  ok('short username refused', r.code === 400 && r.j.field === 'user');
  r = await post('signup', { user: 'kestrel', pass: 'short', name: 'X', invite: 'alpha' });
  ok('short password refused', r.code === 400 && r.j.field === 'pass');
  r = await post('signup', { user: 'kestrel', pass: 'longenough', name: 'Kes', invite: 'nope' });
  ok('wrong tester password refused', r.code === 403 && r.j.field === 'invite');
  r = await post('signup', { user: 'kestrel', pass: 'longenough', name: 'Kes' });
  ok('no tester password and no gate cookie refused', r.code === 403);
  r = await post('signup', { user: 'kestrel', pass: 'longenough', name: 'Kes', invite: 'alpha' }, null, {
    'content-type': 'text/plain',
  });
  ok('non-JSON (form-style cross-site) post refused', r.code === 403);
  r = await post('signup', { user: 'kestrel', pass: 'longenough', name: 'Kes', invite: 'alpha' }, null, {
    origin: 'https://evil.example',
  });
  ok('foreign Origin refused', r.code === 403);
  r = await post('signup', { user: 'kestrel', pass: 'longenough', name: 'OtherBrowser', invite: 'alpha' });
  ok('taken pilot name refused', r.code === 409 && r.j.field === 'name');
  // signup carrying over this browser's pilot
  r = await post('signup', { user: 'Kestrel', pass: 'longenough', name: 'Kestrel', invite: 'alpha', tok: OLD });
  const K = r.cookie;
  ok(
    'signup with tester password works and sets a session cookie',
    r.code === 200 && K && /HttpOnly/.test(r.raw) && /SameSite=Lax/.test(r.raw),
    r.code + ' ' + JSON.stringify(r.j),
  );
  ok("the browser's old pilot is carried over", r.j.carried === true);
  ok('session cookie is not Secure over plain http (it is behind https)', !/Secure/.test(r.raw));
  r = await post('signup', { user: 'kestrel', pass: 'longenough', name: 'Kes2', invite: 'alpha' });
  ok('username taken (case-insensitive)', r.code === 409 && r.j.field === 'user');
  r = await post('signup', { user: 'thief', pass: 'longenough', name: 'Thief', invite: 'alpha', tok: OLD });
  ok("a pilot already in an account can't be carried into another", r.code === 200 && r.j.carried === false);
  const THIEF = r.cookie;
  r = await fetch(H + '/play/', { headers: { cookie: K }, redirect: 'manual' });
  ok('/play loads when signed in', r.status === 200);
  // game socket with the account
  w = await sock(K, { token: OTHER, callsign: 'Hijack' });
  const wel = w.msgs.find(m => m.t === 'welcome');
  ok(
    'account flies its own pilot (ignores the token it sends)',
    wel && wel.prof.credits === 4321 && wel.prof.skills.mining === 900,
    wel && wel.prof.credits,
  );
  ok(
    'pilot name is the one chosen at signup, not the hello callsign',
    wel && wel.prof.callsign === 'Kestrel',
    wel && wel.prof.callsign,
  );
  ok(
    'welcome carries the account, and no reusable token',
    wel && wel.acct && wel.acct.user === 'kestrel' && wel.acct.named && wel.token === null,
  );
  ok(
    'playtime session logged under the tester with the account',
    require('fs')
      .readFileSync(process.env.TEST_SERVER_LOG || '/tmp/srv.log', 'utf8')
      .includes('STUB session t1 kestrel'),
  );
  // second browser: sign in, same pilot
  r = await post('login', { user: 'KESTREL', pass: 'longenough' });
  const K2 = r.cookie;
  ok('sign in from another browser', r.code === 200 && K2 && K2 !== K);
  const w2 = await sock(K2, {});
  const wel2 = w2.msgs.find(m => m.t === 'welcome');
  ok('same pilot on the second browser', wel2 && wel2.pid === wel.pid && wel2.prof.credits === 4321);
  ok('first window is closed (one window per pilot)', !!(await until(w, m => m.t === 'refused', 1500)));
  // wrong password + rate limit
  r = await post('login', { user: 'kestrel', pass: 'wrongwrong' });
  ok('wrong password refused', r.code === 401);
  r = await post('login', { user: 'nobody', pass: 'wrongwrong' });
  ok('unknown user gives the same answer', r.code === 401 && r.j.error === 'Wrong username or password.');
  let last;
  for (let i = 0; i < 8; i++) last = await post('login', { user: 'kestrel', pass: 'wrong' + i + 'xxxx' });
  ok('too many wrong passwords for one account locks it for a while', last.code === 429, last.code);
  r = await post('login', { user: 'kestrel', pass: 'longenough' });
  ok('...even with the right password', r.code === 429);
  // password change, sign-out elsewhere (the lock is per username; change password through the existing session is checked separately)
  r = await post('password', { old: 'longenough', pass: 'newpassword1' }, K2);
  ok('password change while locked out is refused too', r.code === 429);
  // pilot-name prompt for an account linked by admin to another pilot
  let a = await adm('/accounts/link', { user: 'thief', pilot: 'OtherBrowser' });
  ok('admin link attaches an existing pilot', a.ok, JSON.stringify(a));
  w = await sock(THIEF, {});
  const wt = w.msgs.find(m => m.t === 'welcome');
  ok('linked account must choose its pilot name', wt && wt.acct.named === false && wt.prof.callsign === 'OtherBrowser');
  w.send({ t: 'pname', callsign: 'Kestrel' });
  let pn = await until(w, m => m.t === 'pname');
  ok('taken pilot name refused in the prompt', pn && !pn.ok && /taken/.test(pn.err));
  w.msgs.length = 0;
  w.send({ t: 'pname', callsign: 'Magpie' });
  pn = await until(w, m => m.t === 'pname');
  ok('pilot name set', pn && pn.ok && pn.acct.named);
  const pr = await until(w, m => m.t === 'prof' && m.prof.callsign === 'Magpie');
  ok('profile shows the new name', !!pr);
  a = await adm('/accounts/link', { user: 'thief', pilot: 'Kestrel' });
  ok("admin can't give one account's pilot to another", !!a.error, a.error);
  // logout closes the game window of that browser only
  r = await post('logout', {}, THIEF);
  ok('sign out clears the cookie', r.code === 200 && /Max-Age=0/.test(r.raw));
  ok(
    "sign out closes that browser's game window",
    !!(await until(w, m => m.t === 'refused' && m.kind === 'signin', 1500)),
  );
  r = await fetch(H + '/api/account/me', { headers: { cookie: THIEF } });
  ok('old session no longer works', (await r.json()).account === null);
  // admin
  a = await adm('/accounts');
  ok(
    'admin lists accounts with tester and playtime',
    a.accounts.length === 2 &&
      a.accounts.find(x => x.user === 'kestrel').tester === 'A.A' &&
      a.accounts.find(x => x.user === 'kestrel').playMin === 30,
    JSON.stringify(a.accounts.map(x => [x.user, x.tester, x.playMin])),
  );
  ok(
    'playtime rolls up per tester password',
    a.testers.length === 1 && a.testers[0].accounts === 2 && a.testers[0].playMin === 30,
  );
  a = await adm('/accounts/reset', { user: 'thief' });
  ok('admin reset gives a temporary password', a.ok && a.password.length >= 8);
  r = await post('login', { user: 'thief', pass: a.password });
  ok('temporary password works', r.code === 200);
  // gate cookie lets a tester skip the tester password
  r = await post('signup', { user: 'heron', pass: 'longenough', name: 'Heron' }, 'q3play=t2');
  ok('gate cookie stands in for the tester password', r.code === 200 && r.j.account.tester === 'B.B');
  ok("no browser token: the one pilot in the tester's play history is carried over", r.j.carried === true);
  {
    const w3 = await sock(r.cookie, {});
    const m3 = w3.msgs.find(m => m.t === 'welcome');
    ok('...with its credits, under the new pilot name', m3 && m3.prof.credits === 555 && m3.prof.callsign === 'Heron');
    w3.ws.close();
  }
  const HE = r.cookie;
  r = await post('password', { old: 'longenough', pass: 'heron' }, HE);
  ok('password equal to the username refused', r.code === 400);
  r = await post('password', { old: 'longenough', pass: 'heronheron2' }, HE);
  ok('password change works', r.code === 200);
  r = await post('login', { user: 'heron', pass: 'heronheron2' });
  ok('new password signs in', r.code === 200);
  await wait(2000);
  const db = JSON.parse(require('fs').readFileSync(process.env.QUB3_DATA || '/tmp/acc.json', 'utf8'));
  const acc = Object.values(db.accounts || {});
  ok(
    'passwords stored only as scrypt hashes',
    acc.length === 3 &&
      acc.every(x => /^scrypt\$32768\$8\$1\$/.test(x.hash)) &&
      !JSON.stringify(db).includes('longenough'),
  );
  ok(
    'sessions stored only as hashes',
    K &&
      Object.keys(db.sessions || {}).every(k => /^[0-9a-f]{64}$/.test(k)) &&
      !JSON.stringify(db.sessions).includes(K.split('=')[1]),
  );
  const n = results.filter(Boolean).length;
  console.log(`\n${n}/${results.length} passed`);
  process.exit(n === results.length ? 0 : 1);
})();
