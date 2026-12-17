// QUB3 player accounts: a username + password that owns one pilot, so skills, credits and the vault follow the
// person to any browser or computer. Tester accounts are opened with a tester password (the invite), and each
// account remembers which tester password opened it, so playtime rolls up per tester.
//
//  - passwords: scrypt (N=2^15, r=8, p=1, 64-byte key, 16-byte salt), compared in constant time
//  - sessions: a random 32-byte id in an HttpOnly, SameSite=Lax cookie; only its SHA-256 is stored; 30 days, sliding
//  - rate limits: failed sign-ins per IP and per username, account creation per IP
//  - Steam later: an account can carry a steam id; a Steam sign-in finds the account through DB.steam -> pilot -> acct
'use strict';
const crypto = require('crypto'),
  fs = require('fs'),
  path = require('path');

const SCRYPT = { N: 1 << 15, r: 8, p: 1, maxmem: 64 * 1024 * 1024 },
  KEYLEN = 64;
const SESSION_DAYS = 30,
  COOKIE = 'qub3_sess';
const USER_RE = /^[a-z0-9_.\-]{3,20}$/; // usernames: lowercase letters, digits, _ . -  (stored and compared lowercased)
const PASS_MIN = 8,
  PASS_MAX = 200;

let DB,
  save,
  log,
  pilots,
  tester,
  secureCookies = true,
  PUB,
  onEnd = () => {};
// pilots: {exists(tok), create(name)->tok, nameTaken(name,tok), cleanName(s), setName(tok,name), pidOf(tok), claimable(tok)}
// tester: site.js's adapter over the per-tester gate: {fromPassword(pw)->Promise<{id,label}|null>, fromReq(req)->{id,label}|null,
//         active(id)->bool (a removed tester's accounts stop working), startSession(req,id,user) (playtime log),
//         pilotsOf(id)->[pid] (pilots that tester password has flown, from tester-sessions.jsonl; [] for the shared password)}
const discordBridge = require('./discord-login.cjs');
const discordCodes = discordBridge.createCodes();
const discordOAuth = discordBridge.createOAuth();
let discordSocket;
function init(o) {
  DB = o.DB;
  save = o.save;
  log = o.log || console.log;
  pilots = o.pilots;
  tester = o.tester || { fromPassword: () => null, fromReq: () => null };
  PUB = o.publicDir;
  if (o.onSignOut) onEnd = o.onSignOut;
  if (o.secureCookies !== undefined) secureCookies = !!o.secureCookies;
  if (!DB.accounts || typeof DB.accounts !== 'object') DB.accounts = {}; // id -> account
  if (!DB.users || typeof DB.users !== 'object') DB.users = {}; // lowercased username -> id
  if (!DB.sessions || typeof DB.sessions !== 'object') DB.sessions = {}; // sha256(session id) -> {a: account id, exp, ip, ua, at}
  if (process.env.QUB3_DISCORD_SOCKET && !discordSocket)
    discordSocket = discordBridge.listen(process.env.QUB3_DISCORD_SOCKET, discordCodes);
  prune();
  setInterval(prune, 3600e3).unref();
}

// ---------- passwords
const scrypt = (pw, salt) =>
  new Promise((ok, no) => crypto.scrypt(pw, salt, KEYLEN, SCRYPT, (e, k) => (e ? no(e) : ok(k))));
async function hashPass(pw) {
  const salt = crypto.randomBytes(16),
    k = await scrypt(pw, salt);
  return `scrypt$${SCRYPT.N}$${SCRYPT.r}$${SCRYPT.p}$${salt.toString('base64')}$${k.toString('base64')}`;
}
async function checkPass(pw, stored) {
  const f = String(stored || '').split('$');
  if (f[0] !== 'scrypt' || f.length !== 6) return false;
  const k = await new Promise((ok, no) =>
    crypto.scrypt(
      pw,
      Buffer.from(f[4], 'base64'),
      KEYLEN,
      { N: +f[1], r: +f[2], p: +f[3], maxmem: SCRYPT.maxmem },
      (e, x) => (e ? no(e) : ok(x)),
    ),
  );
  const want = Buffer.from(f[5], 'base64');
  return want.length === k.length && crypto.timingSafeEqual(want, k);
}
let DUMMY = null; // checked against when the username doesn't exist, so a wrong username takes as long as a wrong password
const dummy = async () => DUMMY || (DUMMY = await hashPass(crypto.randomBytes(12).toString('hex')));
function passProblem(pw, user) {
  if (typeof pw !== 'string' || pw.length < PASS_MIN) return `Passwords need at least ${PASS_MIN} characters.`;
  if (pw.length > PASS_MAX) return 'That password is too long.';
  if (user && pw.toLowerCase() === user) return "Your password can't be your username.";
  return null;
}

// ---------- rate limits (in memory; a restart clears them)
const buckets = new Map();
function hit(key, max, windowMs) {
  const now = Date.now();
  let b = buckets.get(key);
  if (!b || b.reset < now) {
    b = { n: 0, reset: now + windowMs };
    buckets.set(key, b);
  }
  b.n++;
  return b.n <= max;
}
function blocked(key, max) {
  const b = buckets.get(key);
  return !!b && b.reset > Date.now() && b.n >= max;
}
const waitMin = key => {
  const b = buckets.get(key);
  return b ? Math.max(1, Math.ceil((b.reset - Date.now()) / 60000)) : 1;
};
setInterval(() => {
  const now = Date.now();
  for (const [k, b] of buckets) if (b.reset < now) buckets.delete(k);
}, 600e3).unref();
// per-IP limits are loose on purpose: behind a proxy that doesn't pass X-Forwarded-For, every visitor shares one address.
// The per-username lock is the main guard against password guessing.
const envN = (k, d) => (Number.isFinite(+process.env[k]) && +process.env[k] > 0 ? +process.env[k] : d);
const LIM = {
  ipFail: [envN('QUB3_ACC_IPFAIL', 50), 15 * 60e3],
  userFail: [envN('QUB3_ACC_USERFAIL', 8), 15 * 60e3],
  signup: [envN('QUB3_ACC_SIGNUPS', 20), 60 * 60e3],
  invite: [envN('QUB3_ACC_INVITEFAIL', 10), 15 * 60e3],
};

// ---------- sessions
const sha = s => crypto.createHash('sha256').update(s).digest('hex');
// a value that will not URI-decode (any cookie on the domain, e.g. "x=%") is kept as sent; it must not throw out of a request
const decode = s => {
  try {
    return decodeURIComponent(s);
  } catch (e) {
    return s;
  }
};
function cookies(req) {
  const o = {};
  for (const part of String(req.headers.cookie || '').split(';')) {
    const i = part.indexOf('=');
    if (i > 0) o[part.slice(0, i).trim()] = decode(part.slice(i + 1).trim());
  }
  return o;
}
function ipOf(req) {
  const f = String(req.headers['x-forwarded-for'] || '')
    .split(',')[0]
    .trim();
  return f || req.socket.remoteAddress || '?';
}
function newSession(id, req) {
  const sid = crypto.randomBytes(32).toString('base64url');
  DB.sessions[sha(sid)] = {
    a: id,
    exp: Date.now() + SESSION_DAYS * 864e5,
    at: Date.now(),
    ip: ipOf(req),
    ua: String(req.headers['user-agent'] || '').slice(0, 120),
  };
  save();
  return sid;
}
// Secure when the visitor came over https (directly or through the proxy in front of the server)
const isHttps = req =>
  !!req.socket.encrypted ||
  String(req.headers['x-forwarded-proto'] || '')
    .split(',')[0]
    .trim() === 'https';
function cookieHdr(req, sid, maxAge) {
  return `${COOKIE}=${sid}; Path=/; HttpOnly; SameSite=Lax; Max-Age=${maxAge}${isHttps(req) && secureCookies ? '; Secure' : ''}`;
}
// the account behind a request (http or the websocket upgrade), or null. Sliding expiry: use extends it.
function account(req) {
  const sid = cookies(req)[COOKIE];
  if (!sid || sid.length > 100) return null;
  const h = sha(sid),
    s = DB.sessions[h];
  if (!s) return null;
  if (s.exp < Date.now()) {
    delete DB.sessions[h];
    save();
    return null;
  }
  const a = DB.accounts[s.a];
  if (!a || a.disabled) {
    delete DB.sessions[h];
    save();
    return null;
  }
  if (tester.chatAllowed && !tester.chatAllowed(a.tester) && !a.chatDisabled) {
    a.chatDisabled = true;
    save();
  }
  if (a.tester && a.tester !== 'open' && a.tester !== 'approved' && tester.active && !tester.active(a.tester))
    return null;
  if (s.exp - Date.now() < (SESSION_DAYS - 1) * 864e5) {
    s.exp = Date.now() + SESSION_DAYS * 864e5;
    save();
  }
  return a;
}
// sign an account out everywhere (except keepHash, the browser that asked); open game windows of the account close (keepHash: they stay)
// the stored key of the session a request carries (game sockets remember it, so signing out closes the right windows)
function sessionKey(req) {
  const sid = cookies(req)[COOKIE];
  return sid && sid.length <= 100 ? sha(sid) : null;
}
function endSessions(id, keepHash) {
  for (const h in DB.sessions) if (DB.sessions[h].a === id && h !== keepHash) delete DB.sessions[h];
  save();
  onEnd({ acct: id, except: keepHash || null });
}
function prune() {
  const now = Date.now();
  let n = 0;
  for (const h in DB.sessions)
    if (DB.sessions[h].exp < now) {
      delete DB.sessions[h];
      n++;
    }
  if (n) save();
}

// ---------- accounts
const findUser = u => {
  const id = DB.users[String(u || '').toLowerCase()];
  return id ? DB.accounts[id] : null;
};
// which account owns a pilot (one account per pilot)
function ownerOf(tok) {
  for (const id in DB.accounts) if (DB.accounts[id].pilot === tok) return DB.accounts[id];
  return null;
}
const TESTER_LIVERIES = [
  { id: 'flight-recorder', name: 'Flight Recorder', hours: 10, receipts: 1 },
  { id: 'sounding-line', name: 'Sounding Line', hours: 20, receipts: 2 },
  { id: 'redshift', name: 'Redshift', hours: 30, receipts: 3 },
  { id: 'night-survey', name: 'Night Survey', hours: 40, receipts: 4 },
  { id: 'event-horizon', name: 'Event Horizon', hours: 100, receipts: 10, rarity: 'Legendary' },
];
const SKILL_LIVERIES = [
  ['mining', 'Fault Line'],
  ['fishing', 'Cloud Skimmer'],
  ['salvage', 'Deadlift'],
  ['engineering', 'Press Fit'],
  ['hacking', 'Live Trace'],
  ['hauling', 'Waybill'],
  ['piloting', 'Lead Pursuit'],
].map(([skill, name]) => ({ id: 'skill-' + skill, skill, name }));

function grantTesterLiveries(a, playSec, receipts) {
  const added = TESTER_LIVERIES.filter(
    t => playSec >= t.hours * 3600 && receipts >= t.receipts && !a.testerLiveries?.includes(t.id),
  );
  if (added.length) a.testerLiveries = [...(a.testerLiveries || []), ...added.map(t => t.id)];
  return added;
}
function ownsLivery(a, id) {
  return TESTER_LIVERIES.some(item => item.id === id) && !!a?.testerLiveries?.includes(id);
}
function equippedLivery(a) {
  return ownsLivery(a, a?.equippedLivery) ? a.equippedLivery : '';
}
function pub(a) {
  return {
    chatDisabled: !!a.chatDisabled,
    user: a.user,
    named: !!a.named,
    tester: a.testerLabel || null,
    steam: !!a.steam,
    discord: !!a.discordKey,
    equippedLivery: equippedLivery(a),
    testerLiveries: TESTER_LIVERIES.filter(t => a.testerLiveries?.includes(t.id)).map(({ id, name }) => ({ id, name })),
  };
}
// called when an account's pilot connects without one (shouldn't happen) or the account is brand new
function ensurePilot(a, name) {
  if (a.pilot && pilots.exists(a.pilot)) return a.pilot;
  a.pilot = pilots.create(name || a.user);
  save();
  return a.pilot;
}

// ---------- http API: /api/account/*  (JSON in, JSON out). Returns true when it handled the request.
const json = (res, code, o, extra) => {
  res.writeHead(code, Object.assign({ 'content-type': 'application/json', 'cache-control': 'no-store' }, extra || {}));
  res.end(JSON.stringify(o));
};
function readBody(req, cb) {
  let b = '',
    big = false;
  req.on('data', d => {
    b += d;
    if (b.length > 4096) {
      big = true;
      req.destroy();
    }
  });
  req.on('end', () => {
    if (big) return;
    let o = null;
    try {
      o = JSON.parse(b || '{}');
    } catch (e) {}
    cb(o && typeof o === 'object' ? o : null);
  });
}
// cross-site protection on top of SameSite=Lax: a JSON content type (forms can't send it cross-site without a preflight) and, when the browser sends one, a matching Origin
function sameSite(req) {
  if (!/^application\/json\b/i.test(String(req.headers['content-type'] || ''))) return false;
  const o = req.headers.origin;
  if (!o) return true;
  try {
    return new URL(o).host === String(req.headers['x-forwarded-host'] || req.headers.host || '');
  } catch (e) {
    return false;
  }
}

function route(req, res, u) {
  if (u.pathname === '/login' || u.pathname === '/login/') {
    return page(res);
  }
  if (!u.pathname.startsWith('/api/account/')) return false;
  const op = u.pathname.slice(13);
  if (op === 'me' && req.method === 'GET') {
    const a = account(req),
      t = tester.fromReq(req);
    return (json(res, 200, { account: a ? pub(a) : null, tester: t ? { label: t.label } : null }), true);
  }
  if (req.method !== 'POST') return (json(res, 405, { error: 'POST only' }), true);
  if (!sameSite(req)) return (json(res, 403, { error: 'Refused (cross-site request).' }), true);
  readBody(req, b => {
    if (!b) return json(res, 400, { error: 'Bad request.' });
    const h = Object.hasOwn(API, op) && API[op];
    if (!h) return json(res, 404, { error: 'Unknown.' });
    h(req, res, b).catch(e => {
      log('account error', op, e.stack);
      json(res, 500, { error: 'Something went wrong. Try again.' });
    });
  });
  return true;
}

const API = {
  // create an account: username, password, pilot name, and the tester password (not needed when this browser already passed the tester gate)
  async signup(req, res, b) {
    const ip = ipOf(req);
    if (blocked('signup:' + ip, LIM.signup[0]))
      return json(res, 429, { error: `Too many new accounts from here. Try again in ${waitMin('signup:' + ip)} min.` });
    const user = String(b.user || '')
      .trim()
      .toLowerCase();
    if (!USER_RE.test(user))
      return json(res, 400, { error: 'Usernames are 3 to 20 characters: letters, numbers, _ . or -', field: 'user' });
    const pp = passProblem(b.pass, user);
    if (pp) return json(res, 400, { error: pp, field: 'pass' });
    // Open account registration: no tester password required.
    let t = tester.fromReq(req);
    if (!t && b.invite && tester.fromPassword) {
      try {
        const ti = await tester.fromPassword(String(b.invite).trim());
        if (ti) t = ti;
      } catch (_) {}
    }
    if (!t) t = { id: 'open', label: 'Open Registration' };
    const name = pilots.cleanName(b.name);
    if (!name)
      return json(res, 400, { error: 'Choose a pilot name (letters, numbers, spaces, . or -).', field: 'name' });
    if (findUser(user)) return json(res, 409, { error: 'That username is taken.', field: 'user' });
    // carry over the pilot this browser has been flying, if nobody has claimed it yet (the old login token in localStorage)
    const old =
      typeof b.tok === 'string' && /^[a-f0-9]{48}$/.test(b.tok) && pilots.claimable(b.tok) && !ownerOf(b.tok)
        ? b.tok
        : null;
    // otherwise: the one pilot this tester password has flown so far, if there is exactly one and nobody has claimed it (signing up from another browser)
    let hist = null;
    if (!old && tester.pilotsOf) {
      const c = [...new Set((await tester.pilotsOf(t.id)) || [])]
        .map(pilots.byPid)
        .filter(x => x && pilots.claimable(x) && !ownerOf(x));
      if (c.length === 1) hist = c[0];
    }
    const carry = old || hist;
    if (pilots.nameTaken(name, carry))
      return json(res, 409, { error: `The pilot name ${name} is taken.`, field: 'name' });
    const hash = await hashPass(b.pass);
    if (findUser(user)) return json(res, 409, { error: 'That username is taken.', field: 'user' }); // re-check after the await
    const id = crypto.randomBytes(9).toString('hex'),
      a = {
        id,
        user,
        hash,
        created: Date.now(),
        tester: t.id,
        testerLabel: t.label,
        chatDisabled: !!t.chatDisabled || !!(tester.chatAllowed && !tester.chatAllowed(t.id)),
        pilot: null,
        named: true,
        lastLogin: Date.now(),
      };
    DB.accounts[id] = a;
    DB.users[user] = id;
    if (carry) {
      a.pilot = carry;
      pilots.setName(carry, name);
      a.carried = old ? 'browser' : 'tester';
    } else a.pilot = pilots.create(name);
    hit('signup:' + ip, ...LIM.signup);
    const sid = newSession(id, req);
    save();
    log(
      `account ${user} created (tester ${t.label}, pilot ${pilots.pidOf(a.pilot)}${old ? ', carried over from this browser' : hist ? ", carried over from the tester's play history" : ''})`,
    );
    json(
      res,
      200,
      { ok: true, account: pub(a), carried: !!carry },
      { 'set-cookie': cookieHdr(req, sid, SESSION_DAYS * 86400) },
    );
  },
  async 'discord/start'(req, res) {
    if (!hit('discord-start:' + ipOf(req), 25, 5 * 60e3)) return json(res, 429, { error: 'Try again later.' });
    const flow = discordOAuth.start();
    return flow ? json(res, 200, flow) : json(res, 503, { error: 'Try again later.' });
  },
  async 'discord/finish'(req, res, b) {
    if (!hit('discord-finish:' + ipOf(req), 25, 5 * 60e3)) return json(res, 429, { error: 'Try again later.' });
    try {
      const proof = await discordOAuth.finish(b, key => Object.values(DB.accounts).some(a => a.discordKey === key));
      return proof ? json(res, 200, proof) : json(res, 410, { error: 'Restart Discord sign-in.' });
    } catch {
      return json(res, 503, { error: 'Discord sign-in is unavailable. Try again later.' });
    }
  },
  // Linking requires independent proof of the existing QUB3 account and Discord identity.
  async discord(req, res, b) {
    const ip = ipOf(req);
    if (!hit('discord:' + ip, 25, 5 * 60e3)) return json(res, 429, { error: 'Try again later.' });
    const link = b.action === 'link',
      unlink = b.action === 'unlink';
    if (!link && !unlink && b.action !== 'login') return json(res, 400, { error: 'Choose an action.' });
    const direct = Object.hasOwn(b, 'proof');
    const proof = unlink ? null : direct ? discordOAuth.consume(b.proof) : discordCodes.consume(b.code);
    if (!unlink && (!proof || (direct && (proof.action !== b.action || Object.hasOwn(b, 'code')))))
      return json(res, 410, { error: 'Restart Discord sign-in.' });
    const owner = () => Object.values(DB.accounts).find(a => a.discordKey === proof.key);
    let a;
    if (link || unlink) {
      const authed = account(req);
      if (authed && !b.user && !b.pass) {
        a = authed;
      } else {
        const user = typeof b.user === 'string' ? b.user.trim().toLowerCase() : '';
        if (!USER_RE.test(user) || typeof b.pass !== 'string' || b.pass.length > PASS_MAX)
          return json(res, 400, { error: 'Enter your QUB3 username and password.' });
        if (blocked('ip:' + ip, LIM.ipFail[0]) || blocked('user:' + user, LIM.userFail[0]))
          return json(res, 429, { error: 'Too many failed sign-ins.' });
        a = findUser(user);
        const original = a ? a.hash : await dummy();
        const ok = await checkPass(b.pass, original);
        if (!ok || !a || a.hash !== original || a !== findUser(user)) {
          hit('ip:' + ip, ...LIM.ipFail);
          hit('user:' + user, ...LIM.userFail);
          return json(res, 401, { error: 'Wrong username or password.' });
        }
      }
      if (
        link &&
        (Date.now() >= proof.until ||
          (!direct && (typeof b.handle !== 'string' || b.handle.trim().toLowerCase().replace(/^@/, '') !== proof.name)))
      )
        return json(res, 422, { error: 'Check your Discord username and get a fresh code.' });
    } else {
      a = owner();
      if (!a) return json(res, 428, { error: 'Link an existing QUB3 account first.' });
    }
    if (a.disabled || (tester.active && !tester.active(a.tester)))
      return json(res, 403, { error: 'Sign-in is unavailable for this account.' });
    // Synchronous uniqueness check after scrypt. Never transfer an existing link.
    if (link) {
      const other = owner();
      if ((other && other !== a) || (a.discordKey && a.discordKey !== proof.key))
        return json(res, 409, { error: 'An account is already linked.' });
      a.discordKey = proof.key;
    }
    if (unlink && a.discordKey) {
      delete a.discordKey;
      endSessions(a.id);
    }
    a.lastLogin = Date.now();
    const sid = newSession(a.id, req);
    json(res, 200, { ok: true, account: pub(a) }, { 'set-cookie': cookieHdr(req, sid, SESSION_DAYS * 86400) });
  },
  async login(req, res, b) {
    const ip = ipOf(req),
      user = String(b.user || '')
        .trim()
        .toLowerCase();
    if (blocked('ip:' + ip, LIM.ipFail[0]))
      return json(res, 429, { error: `Too many failed sign-ins from here. Try again in ${waitMin('ip:' + ip)} min.` });
    if (blocked('user:' + user, LIM.userFail[0]))
      return json(res, 429, {
        error: `Too many failed sign-ins for this account. Try again in ${waitMin('user:' + user)} min.`,
      });
    const a = findUser(user),
      pw = typeof b.pass === 'string' ? b.pass.slice(0, PASS_MAX) : '';
    const ok = a ? await checkPass(pw, a.hash) : (await checkPass(pw, await dummy()), false);
    if (ok && tester.active && !tester.active(a.tester)) {
      hit('ip:' + ip, ...LIM.ipFail);
      return json(res, 403, { error: 'Testing access for this account has ended. Ask Yanni.' });
    }
    if (!ok || a.disabled) {
      hit('ip:' + ip, ...LIM.ipFail);
      hit('user:' + user, ...LIM.userFail);
      return json(res, 401, {
        error: a && a.disabled ? 'This account is switched off. Ask Yanni.' : 'Wrong username or password.',
      });
    }
    buckets.delete('user:' + user);
    a.lastLogin = Date.now();
    const sid = newSession(a.id, req);
    json(res, 200, { ok: true, account: pub(a) }, { 'set-cookie': cookieHdr(req, sid, SESSION_DAYS * 86400) });
  },
  async logout(req, res) {
    const sid = cookies(req)[COOKIE],
      s = sid && DB.sessions[sha(sid)];
    if (s) {
      delete DB.sessions[sha(sid)];
      save();
      onEnd({ session: sha(sid) });
    }
    json(res, 200, { ok: true }, { 'set-cookie': cookieHdr(req, '', 0) });
  },
  // change password: needs the current one; signs out every other browser
  async password(req, res, b) {
    const a = account(req);
    if (!a) return json(res, 401, { error: 'Sign in first.' });
    const ip = ipOf(req);
    if (blocked('user:' + a.user, LIM.userFail[0]))
      return json(res, 429, { error: `Too many wrong passwords. Try again in ${waitMin('user:' + a.user)} min.` });
    if (!(await checkPass(String(b.old || '').slice(0, PASS_MAX), a.hash))) {
      hit('user:' + a.user, ...LIM.userFail);
      hit('ip:' + ip, ...LIM.ipFail);
      return json(res, 401, { error: "Your current password isn't right.", field: 'old' });
    }
    const pp = passProblem(b.pass, a.user);
    if (pp) return json(res, 400, { error: pp, field: 'pass' });
    a.hash = await hashPass(b.pass);
    endSessions(a.id, sha(cookies(req)[COOKIE]));
    log(`account ${a.user} changed password`);
    json(res, 200, { ok: true });
  },
};

// ---------- the sign-in page (public/login.html), served at /login and in place of the game when signed out
function page(res) {
  fs.readFile(path.join(PUB, 'login.html'), (e, buf) => {
    res.writeHead(e ? 500 : 200, { 'content-type': 'text/html; charset=utf-8', 'cache-control': 'no-store' });
    res.end(e ? 'login page missing' : buf);
  });
  return true;
}

// ---------- the game socket: set the pilot name on first sign-in (accounts carried over from the old token start unnamed)
function setName(a, raw) {
  const n = pilots.cleanName(raw);
  if (!n) return 'Choose a pilot name (letters, numbers, spaces, . or -).';
  if (pilots.nameTaken(n, a.pilot)) return `The pilot name ${n} is taken.`;
  pilots.setName(a.pilot, n);
  a.named = true;
  save();
  return null;
}

// ---------- admin (used by the localhost admin API)
const row = a => ({
  user: a.user,
  tester: a.testerLabel || '',
  pilot: a.pilot ? pilots.pidOf(a.pilot) : '',
  name: a.pilot && pilots.exists(a.pilot) ? pilots.nameOf(a.pilot) : '',
  playMin: Math.round(((a.pilot && pilots.playSec(a.pilot)) || 0) / 60),
  created: new Date(a.created).toISOString().slice(0, 16).replace('T', ' '),
  lastLogin: a.lastLogin ? new Date(a.lastLogin).toISOString().slice(0, 16).replace('T', ' ') : '',
  sessions: Object.values(DB.sessions).filter(s => s.a === a.id && s.exp > Date.now()).length,
  disabled: !!a.disabled,
});
const admin = {
  list: () => Object.values(DB.accounts).map(row),
  // playtime per tester password: sum of its accounts' pilots
  byTester() {
    const r = {};
    for (const a of Object.values(DB.accounts)) {
      const k = a.tester || '?',
        e = r[k] || (r[k] = { tester: a.testerLabel || k, accounts: 0, playMin: 0, users: [] });
      e.accounts++;
      e.playMin += Math.round((pilots.playSec(a.pilot) || 0) / 60);
      e.users.push(a.user);
    }
    return Object.values(r);
  },
  // attach an existing pilot (by pid) to an account, e.g. a tester whose pilot lives in another browser. The account's current pilot is kept but unlinked.
  link(user, tok) {
    const a = findUser(user);
    if (!a) return { error: 'no such account' };
    if (!pilots.exists(tok)) return { error: 'no such pilot' };
    const o = ownerOf(tok);
    if (o && o !== a) return { error: `that pilot belongs to ${o.user}` };
    const was = a.pilot;
    a.pilot = tok;
    a.named = false;
    save();
    log(`account ${a.user} now flies pilot ${pilots.pidOf(tok)} (was ${was ? pilots.pidOf(was) : 'none'})`);
    return { ok: true, was: was ? pilots.pidOf(was) : null };
  },
  // new temporary password for someone who forgot theirs; signs them out everywhere
  async reset(user) {
    const a = findUser(user);
    if (!a) return { error: 'no such account' };
    const pw = crypto.randomBytes(6).toString('base64url');
    a.hash = await hashPass(pw);
    delete a.discordKey;
    endSessions(a.id);
    log(`account ${a.user} password reset by admin`);
    return { ok: true, password: pw };
  },
  disable(user, off) {
    const a = findUser(user);
    if (!a) return { error: 'no such account' };
    a.disabled = !!off;
    if (off) endSessions(a.id);
    save();
    return { ok: true };
  },
  rename(user, to) {
    const a = findUser(user);
    to = String(to || '')
      .trim()
      .toLowerCase();
    if (!a) return { error: 'no such account' };
    if (!USER_RE.test(to)) return { error: 'bad username' };
    if (findUser(to)) return { error: 'taken' };
    delete DB.users[a.user];
    a.user = to;
    DB.users[to] = a.id;
    save();
    return { ok: true };
  },
};

async function createApproved(req, b) {
  const ip = ipOf(req);
  if (blocked('signup:' + ip, LIM.signup[0]))
    return {
      ok: false,
      status: 429,
      error: `Too many new accounts from here. Try again in ${waitMin('signup:' + ip)} min.`,
    };
  const user = String((b && b.user) || '')
    .trim()
    .toLowerCase();
  if (!USER_RE.test(user))
    return {
      ok: false,
      status: 400,
      error: 'Usernames are 3 to 20 characters: letters, numbers, _ . or -',
      field: 'user',
    };
  const pp = passProblem(b && b.pass, user);
  if (pp) return { ok: false, status: 400, error: pp, field: 'pass' };
  const name = pilots.cleanName(b && b.name);
  if (!name)
    return {
      ok: false,
      status: 400,
      error: 'Choose a pilot name (letters, numbers, spaces, . or -).',
      field: 'name',
    };
  if (findUser(user)) return { ok: false, status: 409, error: 'That username is taken.', field: 'user' };
  if (pilots.nameTaken(name, null))
    return { ok: false, status: 409, error: `The pilot name ${name} is taken.`, field: 'name' };
  const hash = await hashPass(b.pass);
  if (findUser(user)) return { ok: false, status: 409, error: 'That username is taken.', field: 'user' };
  const id = crypto.randomBytes(9).toString('hex');
  const a = {
    id,
    user,
    hash,
    email: b.email || null,
    created: Date.now(),
    tester: b.testerId,
    testerLabel: b.testerLabel || b.email || 'approved-email',
    chatDisabled: false,
    pilot: null,
    named: true,
    lastLogin: Date.now(),
  };
  DB.accounts[id] = a;
  DB.users[user] = id;
  a.pilot = pilots.create(name);
  hit('signup:' + ip, ...LIM.signup);
  const sid = newSession(id, req);
  save();
  log(`account ${user} created via magic email invite (tester ${a.testerLabel}, pilot ${pilots.pidOf(a.pilot)})`);
  return {
    ok: true,
    account: pub(a),
    cookieHeader: cookieHdr(req, sid, SESSION_DAYS * 86400),
  };
}

module.exports = {
  init,
  route,
  createApproved,
  account,
  sessionKey,
  pub,
  ensurePilot,
  grantTesterLiveries,
  TESTER_LIVERIES,
  SKILL_LIVERIES,
  ownsLivery,
  equippedLivery,
  setName,
  ownerOf,
  admin,
  COOKIE,
  _test: { hashPass, checkPass, USER_RE },
};
