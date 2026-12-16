// qub3.dev site extras: tester passwords on /play (one per tester, with playtime logging), "register interest" signups, and public media.
// Settings come from the environment (/etc/qub3/site.env on the server):
//   QUB3_PLAY_PASS   shared tester password for /play and the game connection (the "env" tester in testers.json)
// Testers: <data dir>/testers.json (managed with node /opt/qub3/testers.js). Each tester has their own password;
// the /play cookie names the tester (HMAC-signed), and every game connection is logged to <data dir>/tester-sessions.jsonl.
//   QUB3_SMTP_USER / QUB3_SMTP_PASS   mailbox that sends signup emails (unset = signups are only stored)
//   QUB3_SMTP_HOST (mail.spacemail.com), QUB3_SMTP_PORT (465), QUB3_INTEREST_TO (dev@qub3.dev)
const fs = require('fs'),
  path = require('path'),
  crypto = require('crypto'),
  APPROVALS = require('./approvals.js');
const PASS = process.env.QUB3_PLAY_PASS || '';
const COOKIE = 'q3play',
  COOKIE_DAYS = 90;
const TOKEN = PASS ? crypto.createHmac('sha256', PASS).update('qub3-play-v1').digest('hex').slice(0, 40) : '';
const MAIL = {
  host: process.env.QUB3_SMTP_HOST || 'mail.spacemail.com',
  port: +process.env.QUB3_SMTP_PORT || 465,
  user: process.env.QUB3_SMTP_USER || '',
  pass: process.env.QUB3_SMTP_PASS || '',
  to: process.env.QUB3_INTEREST_TO || 'dev@qub3.dev',
};
let log = console.log,
  LIST = '',
  seen = new Set(),
  mailer = null;

function init(o) {
  log = o.log || log;
  LIST = path.join(o.dataDir, 'interest.jsonl');
  TFILE = path.join(o.dataDir, 'testers.json');
  SFILE = path.join(o.dataDir, 'tester-sessions.jsonl');
  LFILE = path.join(o.dataDir, 'tester-live.json');
  recoverLive();
  writeLive();
  loadTesters();
  setInterval(writeLive, 60e3).unref();
  process.on('exit', flushSessions);
  try {
    for (const l of fs.readFileSync(LIST, 'utf8').split('\n'))
      if (l.trim())
        try {
          seen.add(JSON.parse(l).email);
        } catch (e) {}
  } catch (e) {}
  if (!PASS) log('WARNING: QUB3_PLAY_PASS is not set, so nobody can get past the /play password page');
  if (MAIL.user && MAIL.pass) {
    try {
      mailer = require('nodemailer').createTransport({
        host: MAIL.host,
        port: MAIL.port,
        secure: MAIL.port === 465,
        auth: { user: MAIL.user, pass: MAIL.pass },
      });
    } catch (e) {
      log('signup email off: ' + e.message);
    }
  }
  log(
    `site: play password ${PASS ? 'set' : 'NOT set'}, ${REG.testers.length} testers, ${seen.size} signups on file, signup email ${mailer ? 'to ' + MAIL.to : 'off (stored only)'}`,
  );
  APPROVALS.init({
    dataDir: o.dataDir,
    log,
    getMailer: () => mailer,
    getMailConfig: () => MAIL,
    ensureTesterForEmail,
    loadInterestList: signups,
  });
}

function ensureTesterForEmail(email, existingId) {
  loadTesters();
  const clean = String(email || '')
    .trim()
    .toLowerCase();
  let found =
    (existingId && REG.testers.find(t => t.id === existingId)) ||
    REG.testers.find(t => !t.env && String(t.label || '').toLowerCase() === clean);
  if (found) return found;
  let disk = { secret: REG.secret || crypto.randomBytes(32).toString('hex'), testers: [...REG.testers] };
  try {
    const raw = JSON.parse(fs.readFileSync(TFILE, 'utf8'));
    if (raw && Array.isArray(raw.testers)) {
      disk = {
        secret: typeof raw.secret === 'string' && raw.secret ? raw.secret : disk.secret,
        testers: raw.testers,
      };
    }
  } catch (e) {}
  found = {
    id: crypto.randomBytes(8).toString('hex'),
    label: clean,
    created: new Date().toISOString(),
    via: 'email-approval',
  };
  disk.testers.push(found);
  const tmp = TFILE + '.tmp.' + process.pid + '.' + Date.now();
  fs.writeFileSync(tmp, JSON.stringify(disk, null, 2) + '\n', { mode: 0o600 });
  fs.renameSync(tmp, TFILE);
  REG = { secret: disk.secret, testers: disk.testers.filter(t => t && t.id && t.label) };
  try {
    TM = fs.statSync(TFILE).mtimeMs;
  } catch (e) {}
  return found;
}

// ---------- tester password
// a value that will not URI-decode is kept as sent, so a stray malformed cookie cannot throw out of a request
const decode = s => {
  try {
    return decodeURIComponent(s);
  } catch (e) {
    return s;
  }
};
const cookies = req => {
  const o = {};
  for (const p of String(req.headers.cookie || '').split(';')) {
    const i = p.indexOf('=');
    if (i > 0) o[p.slice(0, i).trim()] = decode(p.slice(i + 1).trim());
  }
  return o;
};
const same = (a, b) => {
  const x = Buffer.from(String(a)),
    y = Buffer.from(String(b));
  return x.length === y.length && crypto.timingSafeEqual(x, y);
};
// ---------- tester registry: {secret, testers:[{id,label,env?|salt+hash,created}]}. Re-read when the file changes,
// so testers.js add/remove/rename take effect without a restart.
let TFILE = '',
  SFILE = '',
  LFILE = '',
  REG = { secret: '', testers: [] },
  regM = 0,
  regChk = 0;
function loadTesters() {
  try {
    const st = fs.statSync(TFILE),
      key = st.mtimeMs + ':' + st.size + ':' + st.ino;
    if (key === regM) return;
    regM = key;
    const j = JSON.parse(fs.readFileSync(TFILE, 'utf8'));
    REG = {
      secret: String(j.secret || ''),
      testers: Array.isArray(j.testers) ? j.testers.filter(t => t && t.id && t.label) : [],
    };
    log(`site: ${REG.testers.length} testers loaded`);
  } catch (e) {
    if (e.code !== 'ENOENT') log('site: testers.json not read: ' + e.message);
    else if (regM !== -1) {
      regM = -1;
      REG = { secret: '', testers: [] };
    }
  }
}
function reg() {
  const now = Date.now();
  if (now - regChk > 2000) {
    regChk = now;
    loadTesters();
  }
  return REG;
}
const ENVT = { id: 'shared', label: 'shared-password', chatDisabled: PASS === 'starship' }; // QUB3_PLAY_PASS when testers.json has no env tester
const envTester = () => {
  const t = reg().testers.find(t => t.env) || ENVT;
  if (PASS === 'starship') t.chatDisabled = true;
  return t;
};
// the cookie's signature covers the tester id and its generation (testers.js reset bumps it, so the old cookie stops working)
const mac = t =>
  crypto
    .createHmac('sha256', REG.secret)
    .update('qub3-tester-v1|' + t.id + '|' + (t.gen | 0))
    .digest('hex')
    .slice(0, 40);
const tokenFor = t => (REG.secret && t !== ENVT ? `t1.${t.id}.${mac(t)}` : TOKEN);
// which tester a request's cookie belongs to (null = none). The old shared-password cookie maps to the env tester.
function testerOf(req) {
  const v = cookies(req)[COOKIE] || '';
  if (!v) return null;
  const r = reg();
  if (TOKEN && same(v, TOKEN)) return envTester();
  const m = /^t1\.([a-f0-9]{8,32})\.([a-f0-9]{40})$/.exec(v);
  if (!m || !r.secret) return null;
  const t = r.testers.find(x => x.id === m[1]);
  return t && same(m[2], mac(t)) && (!t.env || PASS) ? t : null;
}
const scryptP = (pw, salt) =>
  new Promise((ok, no) =>
    crypto.scrypt(pw, Buffer.from(salt, 'hex'), 32, { N: 16384, r: 8, p: 1 }, (e, k) =>
      e ? no(e) : ok(k.toString('hex')),
    ),
  );
async function testerByPassword(pw) {
  if (!pw) return null;
  regChk = Date.now();
  loadTesters(); // a tester added a moment ago can sign in straight away
  if (PASS && same(pw, PASS)) return envTester();
  const ts = reg().testers.filter(t => !t.env && t.salt && t.hash);
  const hs = await Promise.all(ts.map(t => scryptP(pw, t.salt).catch(() => '')));
  const i = ts.findIndex((t, n) => same(hs[n], t.hash));
  return i >= 0 ? ts[i] : null;
}

// ---------- playtime: one line per game connection in tester-sessions.jsonl; open ones are snapshotted to tester-live.json
const live = new Map(); // socket -> session
function startSession(req, t, acct) {
  const so = req.socket;
  if (!so || live.has(so)) return;
  const s = { id: t.id, label: t.label, acct: acct || null, start: Date.now(), ip: ipOf(req), pilot: null, pid: null };
  live.set(so, s);
  // the ws library keeps the WebSocket on its socket: watch for the server's welcome to learn which pilot this is
  const k = Object.getOwnPropertySymbols(so).find(x => x.description === 'websocket'),
    ws = k && so[k];
  if (ws && typeof ws.send === 'function') {
    const send = ws.send;
    ws.send = function (d, ...a) {
      if (!s.pilot && typeof d === 'string' && d.startsWith('{"t":"welcome"')) {
        try {
          const w = JSON.parse(d);
          s.pid = w.pid || null;
          s.pilot = (w.prof && w.prof.callsign) || null;
          writeLive();
        } catch (e) {}
      }
      return send.call(this, d, ...a);
    };
  }
  so.once('close', () => endSession(so));
  writeLive();
}
const rec = (s, end, why) => ({
  id: s.id,
  label: s.label,
  acct: s.acct || undefined,
  pilot: s.pilot,
  pid: s.pid,
  start: new Date(s.start).toISOString(),
  end: new Date(end).toISOString(),
  secs: Math.max(0, Math.round((end - s.start) / 1000)),
  ip: s.ip,
  ...(why ? { end_by: why } : {}),
});
function endSession(so) {
  const s = live.get(so);
  if (!s) return;
  live.delete(so);
  try {
    fs.appendFileSync(SFILE, JSON.stringify(rec(s, Date.now())) + '\n');
  } catch (e) {
    log('tester session not logged: ' + e.message);
  }
  writeLive();
}
function writeLive() {
  if (!LFILE) return;
  try {
    fs.writeFileSync(
      LFILE,
      JSON.stringify({
        at: new Date().toISOString(),
        open: [...live.values()].map(s => ({
          id: s.id,
          label: s.label,
          acct: s.acct || undefined,
          pilot: s.pilot,
          pid: s.pid,
          start: new Date(s.start).toISOString(),
          ip: s.ip,
        })),
      }),
    );
  } catch (e) {}
}
// server stopping: close every open session now
function flushSessions() {
  if (!live.size) return writeLive();
  const now = Date.now();
  try {
    fs.appendFileSync(SFILE, [...live.values()].map(s => JSON.stringify(rec(s, now, 'shutdown')) + '\n').join(''));
  } catch (e) {}
  live.clear();
  writeLive();
}
// server crashed last time: sessions still open in the snapshot end at the snapshot's time (up to a minute short)
function recoverLive() {
  try {
    const j = JSON.parse(fs.readFileSync(LFILE, 'utf8'));
    if (!j.open || !j.open.length) return;
    const end = Date.parse(j.at) || Date.now();
    fs.appendFileSync(
      SFILE,
      j.open.map(s => JSON.stringify(rec({ ...s, start: Date.parse(s.start) }, end, 'recovered')) + '\n').join(''),
    );
    log(`site: ${j.open.length} tester sessions recovered from an unclean stop`);
  } catch (e) {}
}

// the page and game connection check: returns the tester (truthy) or false; a game connection starts a playtime session
function authed(req) {
  const t = testerOf(req);
  if (!t) return false;
  if (String(req.headers.upgrade || '').toLowerCase() === 'websocket') startSession(req, t);
  return t;
}
const ipOf = req =>
  String(req.headers['x-forwarded-for'] || '')
    .split(',')[0]
    .trim() ||
  req.socket.remoteAddress ||
  '?';
// at most N tries per window per address
const buckets = new Map();
function limited(key, n, ms) {
  const now = Date.now();
  let b = buckets.get(key);
  if (!b || b.reset < now) {
    b = { n: 0, reset: now + ms };
    buckets.set(key, b);
  }
  b.n++;
  if (buckets.size > 5000) for (const [k, v] of buckets) if (v.reset < now) buckets.delete(k);
  return b.n > n;
}
const esc = s =>
  String(s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c]);

function gatePage(res, err) {
  const body = `<!DOCTYPE html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><meta name="robots" content="noindex">
<title>QUB3 · Tester access</title><link rel="icon" href="/favicon.svg" type="image/svg+xml">
<link href="https://fonts.googleapis.com/css2?family=Chakra+Petch:wght@400;600&family=Oxanium:wght@800&display=swap" rel="stylesheet">
<style>
:root{color-scheme:dark;--bg:#070a12;--ink:#e9eff1;--dim:#93a1ad;--line:#2b3540;--ally:#3ee8d2;--enemy:#ff5a4c}
*{box-sizing:border-box}html,body{margin:0;min-height:100%;background:var(--bg);color:var(--ink);font:17px/1.5 "Chakra Petch",system-ui,sans-serif}
body{display:grid;place-items:center;min-height:100vh;padding:24px;background:radial-gradient(ellipse at 70% 10%,rgba(255,140,80,.09),transparent 60%),var(--bg)}
form{width:min(400px,100%);border:1px solid var(--line);background:rgba(10,14,22,.85);padding:32px 28px}
h1{font:800 44px/1 Oxanium,sans-serif;margin:0 0 6px}h1 span{color:var(--ally)}
p{color:var(--dim);margin:0 0 22px}label{display:block;font-weight:600;margin-bottom:8px}
input{width:100%;font:inherit;color:var(--ink);background:#0b1019;border:1px solid var(--line);padding:12px 14px;outline:none}
input:focus{border-color:var(--ally)}
button{margin-top:14px;width:100%;font:600 17px "Chakra Petch",sans-serif;color:#041311;background:var(--ally);border:0;padding:12px;cursor:pointer}
button:hover{filter:brightness(1.1)}.err{color:var(--enemy);margin:12px 0 0;font-weight:600}a{color:var(--ally)}.back{margin:18px 0 0;font-size:15px}
</style></head><body>
<form method="post" action="/play/login">
 <h1>QUB<span>3</span></h1>
 <p>The test build is for invited testers. Enter the tester password to fly.</p>
 <label for="pw">Tester password</label>
 <input id="pw" name="password" type="password" autocomplete="current-password" required autofocus>
 <button type="submit">Enter</button>
 ${err ? `<p class="err" role="alert">${esc(err)}</p>` : ''}
 <p class="back">Not a tester yet? <a href="/">Register interest on qub3.dev</a></p>
</form></body></html>`;
  res.writeHead(200, { 'content-type': 'text/html; charset=utf-8', 'cache-control': 'no-store' });
  res.end(body);
}

function readBody(req, max, cb) {
  let b = '',
    bad = false;
  req.on('data', d => {
    if (bad) return;
    b += d;
    if (b.length > max) {
      bad = true;
      cb(null);
      req.destroy();
    }
  });
  req.on('end', () => {
    if (!bad) cb(b);
  });
}

function login(req, res) {
  readBody(req, 2048, raw => {
    if (raw === null) return;
    if (limited('pw:' + ipOf(req), 10, 10 * 60e3)) {
      log(`play password: too many tries from ${ipOf(req)}`);
      return gatePage(res, 'Too many tries. Wait a few minutes and try again.');
    }
    const pw = (new URLSearchParams(raw).get('password') || '').trim();
    testerByPassword(pw).then(
      t => {
        const tok = t && tokenFor(t);
        if (!tok) return gatePage(res, 'That password is not right.');
        log(`play password: ${t.label} signed in from ${ipOf(req)}`);
        res.writeHead(303, {
          location: '/play/',
          'cache-control': 'no-store',
          'set-cookie': `${COOKIE}=${tok}; Path=/; Max-Age=${COOKIE_DAYS * 86400}; HttpOnly; Secure; SameSite=Lax`,
        });
        res.end();
      },
      e => {
        log('play password check failed: ' + e.message);
        gatePage(res, 'Something went wrong. Try again in a minute.');
      },
    );
  });
}

// ---------- register interest
const EMAIL = /^[^\s@<>"',;]{1,64}@[a-z0-9](?:[a-z0-9-]{0,62}[a-z0-9])?(?:\.[a-z0-9](?:[a-z0-9-]{0,62}[a-z0-9])?)+$/i;
function interest(req, res) {
  const out = (code, o) => {
    res.writeHead(code, { 'content-type': 'application/json', 'cache-control': 'no-store' });
    res.end(JSON.stringify(o));
  };
  readBody(req, 4096, raw => {
    if (raw === null) return;
    let a = {};
    try {
      a = JSON.parse(raw);
    } catch (e) {
      return out(400, { error: 'bad request' });
    }
    if (a.website) return out(200, { ok: true }); // honeypot field: bots fill it, people never see it
    const email = String(a.email || '')
      .trim()
      .toLowerCase();
    if (email.length > 254 || !EMAIL.test(email)) return out(400, { error: 'That email address does not look right.' });
    if (limited('in:' + ipOf(req), 6, 60 * 60e3))
      return out(429, { error: 'Too many signups from your connection. Try again later.' });
    if (seen.has(email)) return out(200, { ok: true, again: true });
    seen.add(email);
    const rec = {
      email,
      at: new Date().toISOString(),
      ip: ipOf(req),
      ua: String(req.headers['user-agent'] || '').slice(0, 200),
    };
    try {
      fs.appendFileSync(LIST, JSON.stringify(rec) + '\n');
    } catch (e) {
      log('signup not stored: ' + e.message);
      seen.delete(email);
      return out(500, { error: 'Something went wrong. Try again in a minute.' });
    }
    log(`signup ${email} (${seen.size} total)`);
    const item = APPROVALS.registerInterest(rec);
    if (item) {
      // Auto-accept playtest signups: immediately approve, email the player their magic /join/<token> invite,
      // and notify Yanni on ntfy + Spacemail.
      Promise.resolve(APPROVALS.approveEmail(email, 'auto'))
        .then(res => {
          if (res && res.ok) {
            log(`signup auto-approved ${email} (mailSent=${!!res.mailSent})`);
          } else {
            log(`signup auto-approve failed for ${email}: ${(res && res.error) || 'unknown'}`);
          }
          return APPROVALS.sendNtfySignupNotification(item, seen.size, { autoApproved: !!(res && res.ok) });
        })
        .catch(e => log(`signup auto-approve/ntfy error for ${email}: ${e.message}`));
    }
    out(200, { ok: true, autoApproved: true });
  });
}
function signups() {
  try {
    return fs
      .readFileSync(LIST, 'utf8')
      .split('\n')
      .filter(Boolean)
      .map(l => {
        try {
          return JSON.parse(l);
        } catch (e) {
          return null;
        }
      })
      .filter(Boolean);
  } catch (e) {
    return [];
  }
}

// ---------- public media, with byte ranges
const MEDIA = path.join(__dirname, 'public', 'media'),
  MTYPE = { mp4: 'video/mp4', webm: 'video/webm', jpg: 'image/jpeg', png: 'image/png' };
function media(req, res, name, ext) {
  const f = path.join(MEDIA, name);
  fs.stat(f, (err, st) => {
    if (err || !st.isFile()) {
      res.writeHead(404, { 'content-type': 'text/plain' });
      return res.end('not found');
    }
    const h = { 'content-type': MTYPE[ext], 'accept-ranges': 'bytes', 'cache-control': 'public, max-age=86400' },
      rg = /^bytes=(\d*)-(\d*)$/.exec(req.headers.range || '');
    if (rg && (rg[1] || rg[2])) {
      const a = rg[1] ? +rg[1] : Math.max(0, st.size - +rg[2]),
        b = rg[1] && rg[2] ? Math.min(+rg[2], st.size - 1) : st.size - 1;
      if (a > b || a >= st.size) {
        res.writeHead(416, { 'content-range': `bytes */${st.size}` });
        return res.end();
      }
      res.writeHead(
        206,
        Object.assign(h, { 'content-range': `bytes ${a}-${b}/${st.size}`, 'content-length': b - a + 1 }),
      );
      if (req.method === 'HEAD') return res.end();
      return fs.createReadStream(f, { start: a, end: b }).pipe(res);
    }
    res.writeHead(200, Object.assign(h, { 'content-length': st.size }));
    if (req.method === 'HEAD') return res.end();
    fs.createReadStream(f).pipe(res);
  });
}

// routes this module answers; returns true when it handled the request
function route(req, res, u) {
  if (u.pathname === '/play/login' && req.method === 'POST') {
    login(req, res);
    return true;
  }
  if (u.pathname === '/api/interest' && req.method === 'POST') {
    interest(req, res);
    return true;
  }
  if (APPROVALS.route(req, res, u)) return true;
  // Old embeds may still point to the retired browser footage or its poster.
  if (/^\/media\/(?:combat\.mp4|combat-poster\.jpg)$/i.test(u.pathname)) {
    res.writeHead(410, { 'cache-control': 'no-cache' });
    res.end();
    return true;
  }
  const m = /^\/media\/([\w\-]+\.(mp4|webm|jpg|png))$/.exec(u.pathname);
  if (m) {
    media(req, res, m[1], m[2]);
    return true;
  }
  return false;
}

// ---------- player accounts (accounts.js, v28): a tester password opens an account; account play is logged under that tester
// pilots a tester password has flown without an account (tester-sessions.jsonl), so signing up can carry that pilot over. Not for the shared password.
function pilotsOf(id) {
  const t = reg().testers.find(x => x.id === id);
  if (!t || t.env) return [];
  const out = new Set();
  try {
    for (const l of fs.readFileSync(SFILE, 'utf8').split('\n')) {
      if (!l) continue;
      try {
        const s = JSON.parse(l);
        if (s.id === id && s.pid && !s.acct) out.add(s.pid);
      } catch (e) {}
    }
  } catch (e) {}
  for (const s of live.values()) if (s.id === id && s.pid && !s.acct) out.add(s.pid);
  return [...out];
}
const tester = {
  fromPassword: testerByPassword,
  fromReq: testerOf,
  pilotsOf,
  chatAllowed: id => {
    const t = id === ENVT.id ? envTester() : reg().testers.find(t => t.id === id);
    return !(t && (t.chatDisabled || (t.env && PASS === 'starship')));
  },
  // Open-registration and auto-approved accounts stay active; removed legacy testers stay closed.
  active: id => {
    if (!id || id === 'open' || id === 'approved') return true;
    if (id === ENVT.id) return !!PASS;
    const t = reg().testers.find(x => x.id === id);
    return !!t && (!t.env || !!PASS);
  },
  startSession: (req, id, acct) => {
    const t =
      id === 'open' || id === 'approved'
        ? { id, label: id === 'open' ? 'Open' : 'Approved' }
        : reg().testers.find(x => x.id === id) || (id === ENVT.id && PASS ? ENVT : null);
    if (t) startSession(req, t, acct);
  },
};
module.exports = {
  init,
  route,
  authed,
  gatePage,
  signups,
  tester,
  setAccountCreator: APPROVALS.setAccountCreator,
  approvals: APPROVALS,
};
