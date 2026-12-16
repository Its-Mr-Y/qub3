// QUB3 zero-code tester approval, batch approval queue, and one-time magic signup links.
//
// Flow:
//   1. Player submits email on qub3.dev (/api/interest) -> saved as "pending" in <dataDir>/approvals.json.
//   2. Yanni receives an HTML email at dev@qub3.dev with a one-click "Approve" button (/admin/approve?token=...)
//      and a link to the Batch Approval Queue (/admin/signups?k=<adminSecret>).
//   3. GET /admin/approve renders a confirmation button (POST) so email link-scanners never auto-approve.
//   4. Approving (single or batch) automatically registers a tester entry in testers.json (no code required),
//      generates a one-time 7-day join token, and emails the player a magic signup link (/join/<token>).
//   5. Player opens /join/<token>, picks a username, pilot name, and password (no tester code), and gets
//      immediate Windows/macOS Launcher download links.
'use strict';

const crypto = require('crypto');
const fs = require('fs');
const path = require('path');

const JOIN_TTL_MS = 7 * 24 * 60 * 60 * 1000; // 7 days
const ADMIN_COOKIE = 'qub3_admin_k';
const EMAIL_RE =
  /^[^\s@<>"',;]{1,64}@[a-z0-9](?:[a-z0-9-]{0,62}[a-z0-9])?(?:\.[a-z0-9](?:[a-z0-9-]{0,62}[a-z0-9])?)+$/i;

let DATA_DIR = '';
let AFILE = '';
let LOG = console.log;
let BASE_URL = 'https://qub3.dev';
let getMailer = () => null;
let getMailConfig = () => ({ user: '', to: 'dev@qub3.dev' });
let ensureTesterForEmail = null;
let createApprovedAccount = null;
let loadInterestList = () => [];
let STATE = { adminSecret: '', items: {} };

const esc = s =>
  String(s == null ? '' : s).replace(
    /[&<>"']/g,
    c =>
      ({
        '&': '&amp;',
        '<': '&lt;',
        '>': '&gt;',
        '"': '&quot;',
        "'": '&#39;',
      })[c],
  );

function sameSecret(a, b) {
  const x = Buffer.from(String(a || ''));
  const y = Buffer.from(String(b || ''));
  return x.length > 0 && x.length === y.length && crypto.timingSafeEqual(x, y);
}

function parseCookies(req) {
  const out = {};
  const raw = req.headers && req.headers.cookie;
  if (!raw) return out;
  for (const part of String(raw).split(';')) {
    const i = part.indexOf('=');
    if (i <= 0) continue;
    const k = part.slice(0, i).trim();
    const v = part.slice(i + 1).trim();
    try {
      out[k] = decodeURIComponent(v);
    } catch (e) {
      out[k] = v;
    }
  }
  return out;
}

function readRawBody(req, max, cb) {
  let b = '';
  let over = false;
  req.on('data', d => {
    b += d;
    if (b.length > max) {
      over = true;
      req.destroy();
    }
  });
  req.on('end', () => cb(over ? null : b));
  req.on('error', () => cb(null));
}

function parseFormOrJson(req, raw) {
  const ct = String((req.headers && req.headers['content-type']) || '').toLowerCase();
  if (ct.includes('application/json')) {
    try {
      const o = JSON.parse(raw || '{}');
      return o && typeof o === 'object' ? o : {};
    } catch (e) {
      return {};
    }
  }
  const params = new URLSearchParams(raw || '');
  const out = {};
  for (const [k, v] of params.entries()) {
    if (Object.prototype.hasOwnProperty.call(out, k)) {
      if (!Array.isArray(out[k])) out[k] = [out[k]];
      out[k].push(v);
    } else {
      out[k] = v;
    }
  }
  return out;
}

function saveState() {
  if (!AFILE) return;
  const tmp = AFILE + '.tmp.' + process.pid + '.' + Date.now();
  fs.writeFileSync(tmp, JSON.stringify(STATE, null, 2) + '\n', { mode: 0o600 });
  fs.renameSync(tmp, AFILE);
}

function loadState() {
  let loaded = null;
  try {
    loaded = JSON.parse(fs.readFileSync(AFILE, 'utf8'));
  } catch (e) {
    if (e.code !== 'ENOENT') LOG('approvals: failed to read ' + AFILE + ': ' + e.message);
  }
  STATE = {
    adminSecret:
      loaded && typeof loaded.adminSecret === 'string' && loaded.adminSecret.length >= 32
        ? loaded.adminSecret
        : crypto.randomBytes(32).toString('hex'),
    items: loaded && loaded.items && typeof loaded.items === 'object' ? loaded.items : {},
  };
  let changed = !loaded || !loaded.adminSecret;
  // Backfill any pre-existing interest.jsonl signups as pending so they show up in the batch queue.
  for (const rec of loadInterestList()) {
    const email = String((rec && rec.email) || '')
      .trim()
      .toLowerCase();
    if (!email || !EMAIL_RE.test(email) || STATE.items[email]) continue;
    STATE.items[email] = {
      email,
      status: 'pending',
      at: rec.at || new Date().toISOString(),
      ip: rec.ip || '',
      ua: rec.ua || '',
      approveToken: crypto.randomBytes(24).toString('hex'),
    };
    changed = true;
  }
  if (changed) saveState();
}

function init(o) {
  DATA_DIR = o.dataDir;
  AFILE = path.join(DATA_DIR, 'approvals.json');
  LOG = o.log || console.log;
  BASE_URL = String(o.baseUrl || process.env.QUB3_PUBLIC_URL || 'https://qub3.dev').replace(/\/+$/, '');
  getMailer = o.getMailer || (() => null);
  getMailConfig = o.getMailConfig || (() => ({ user: '', to: 'dev@qub3.dev' }));
  ensureTesterForEmail = o.ensureTesterForEmail || null;
  if (o.createApprovedAccount) createApprovedAccount = o.createApprovedAccount;
  loadInterestList = o.loadInterestList || (() => []);
  loadState();
}

function setAccountCreator(fn) {
  createApprovedAccount = fn;
}

function getAdminSecret() {
  return STATE.adminSecret;
}

function getQueueUrl(base) {
  const b = (base || BASE_URL).replace(/\/+$/, '');
  return `${b}/admin/signups?k=${encodeURIComponent(STATE.adminSecret)}`;
}

function getSummary() {
  const items = Object.values(STATE.items || {}).filter(Boolean);
  let pending = 0,
    approved = 0,
    joined = 0,
    declined = 0;
  for (const it of items) {
    if (it.status === 'pending') pending++;
    else if (it.status === 'approved') approved++;
    else if (it.status === 'joined') joined++;
    else if (it.status === 'declined') declined++;
  }
  return {
    pending,
    approved,
    joined,
    declined,
    total: items.length,
    queueUrl: getQueueUrl(),
    ntfyConfigured: !!String(process.env.QUB3_NTFY_URL || '').trim(),
  };
}

async function sendNtfySignupNotification(item, totalCount, opts = {}) {
  const ntfyUrl = String(opts.url || process.env.QUB3_NTFY_URL || '').trim();
  if (!ntfyUrl || !item || !item.email) {
    return { sent: false, reason: !ntfyUrl ? 'unconfigured' : 'invalid_item' };
  }
  const token = String(opts.token || process.env.QUB3_NTFY_TOKEN || '').trim();
  const base = String(opts.baseUrl || BASE_URL).replace(/\/+$/, '');
  const approveUrl = `${base}/admin/approve?token=${encodeURIComponent(item.approveToken || '')}`;
  const queueUrl = getQueueUrl(base);
  const summary = getSummary();
  const autoApproved = !!opts.autoApproved;
  const headers = {
    'Content-Type': 'text/plain; charset=utf-8',
    Title: autoApproved ? 'QUB3 New Pilot Auto-Approved' : 'QUB3 New Playtest Signup',
    Priority: autoApproved ? 'default' : 'high',
    Tags: autoApproved ? 'rocket,white_check_mark' : 'rocket,envelope',
    Click: autoApproved ? `${base}/monitor` : approveUrl,
    Actions: autoApproved
      ? `view, Open Monitor, ${base}/monitor; view, Signups (${summary.total}), ${queueUrl}`
      : `view, Approve Now, ${approveUrl}; view, Queue (${summary.pending}), ${queueUrl}`,
  };
  if (token) headers.Authorization = `Bearer ${token}`;
  const body = autoApproved
    ? `${item.email} registered on qub3.dev and was automatically approved + emailed their magic signup link!\n` +
      `Total signups: ${totalCount || summary.total} | Joined: ${summary.joined}`
    : `${item.email} registered interest in QUB3.\n` +
      `Pending queue: ${summary.pending} | Total signups: ${totalCount || summary.total}\n` +
      `Tap notification to approve or open the batch queue.`;
  const fetchImpl = opts.fetchImpl || globalThis.fetch;
  if (typeof fetchImpl !== 'function') {
    LOG('ntfy: global fetch unavailable in this Node runtime');
    return { sent: false, reason: 'no_fetch' };
  }
  try {
    const res = await fetchImpl(ntfyUrl, {
      method: 'POST',
      headers,
      body,
      signal: typeof AbortSignal !== 'undefined' && AbortSignal.timeout ? AbortSignal.timeout(8000) : undefined,
    });
    if (!res.ok) {
      LOG(`ntfy: signup alert HTTP ${res.status} for ${item.email}`);
      return { sent: false, status: res.status };
    }
    LOG(`ntfy: signup alert sent for ${item.email}`);
    return { sent: true, status: res.status };
  } catch (e) {
    LOG(`ntfy: signup alert failed for ${item.email}: ${e.message}`);
    return { sent: false, error: e.message };
  }
}

function registerInterest(rec) {
  const email = String((rec && rec.email) || '')
    .trim()
    .toLowerCase();
  if (!email || !EMAIL_RE.test(email)) return null;
  let item = STATE.items[email];
  if (!item) {
    item = {
      email,
      status: 'pending',
      at: rec.at || new Date().toISOString(),
      ip: rec.ip || '',
      ua: rec.ua || '',
      approveToken: crypto.randomBytes(24).toString('hex'),
    };
    STATE.items[email] = item;
    saveState();
  }
  return item;
}

function buildAdminSignupEmail(item, totalSignups) {
  const approveUrl = `${BASE_URL}/admin/approve?token=${encodeURIComponent(item.approveToken)}`;
  const queueUrl = getQueueUrl(BASE_URL);
  const subject = `QUB3 tester signup: ${item.email}`;
  const text = [
    `${item.email} registered interest in testing QUB3.`,
    '',
    `When: ${item.at}`,
    `Signups so far: ${totalSignups}`,
    '',
    `Approve this tester (1 click, no code needed):`,
    approveUrl,
    '',
    `Open Batch Approval Queue:`,
    queueUrl,
    '',
    `Reply to this email to write to them directly.`,
  ].join('\n');
  const html = `<!doctype html>
<html>
<body style="margin:0;padding:24px;background:#090612;color:#f3ecff;font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,sans-serif;">
  <div style="max-width:560px;margin:0 auto;background:#120b22;border:1px solid #4b3173;border-radius:12px;padding:28px;">
    <div style="font-size:12px;letter-spacing:2px;text-transform:uppercase;color:#c98fff;margin-bottom:8px;">QUB3 PLAYTEST INTEREST</div>
    <h2 style="margin:0 0 12px;font-size:22px;color:#ffffff;">${esc(item.email)}</h2>
    <p style="margin:0 0 20px;color:#c7bddb;font-size:14px;line-height:1.5;">
      Registered at <strong>${esc(item.at)}</strong> &middot; Total signups: <strong>${totalSignups}</strong>
    </p>
    <div style="margin:24px 0;">
      <a href="${esc(approveUrl)}" style="display:inline-block;background:#3cf0ff;color:#090612;text-decoration:none;font-weight:700;padding:13px 22px;border-radius:8px;font-size:15px;">
        &#10003; Approve ${esc(item.email)} for QUB3
      </a>
    </div>
    <p style="margin:18px 0 0;font-size:13px;color:#a596c4;">
      Approving automatically emails them a one-time signup link (no tester code needed) and launcher downloads.
    </p>
    <hr style="border:none;border-top:1px solid #2d1c4a;margin:22px 0;">
    <p style="margin:0;font-size:13px;">
      <a href="${esc(queueUrl)}" style="color:#ff80cf;text-decoration:none;font-weight:600;">Open Batch Approval Queue &rarr;</a>
    </p>
  </div>
</body>
</html>`;
  return { subject, text, html };
}

function buildPlayerInviteEmail(item) {
  const joinUrl = `${BASE_URL}/join/${encodeURIComponent(item.joinToken)}`;
  const winUrl = `${BASE_URL}/download/QUB3-Launcher.exe`;
  const macUrl = `${BASE_URL}/download/QUB3-Launcher-macOS.zip`;
  const subject = `You're in! Welcome to the QUB3 Playtest`;
  const text = [
    `You've been approved for the QUB3 Playtest!`,
    '',
    `Step 1 — Create your account (no tester code needed, link valid for 7 days):`,
    joinUrl,
    '',
    `Step 2 — Download the QUB3 Launcher and sign in with your new username & password:`,
    `Windows: ${winUrl}`,
    `macOS:   ${macUrl}`,
    '',
    `See you in The Hub!`,
  ].join('\n');
  const html = `<!doctype html>
<html>
<body style="margin:0;padding:24px;background:#090612;color:#f3ecff;font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,sans-serif;">
  <div style="max-width:560px;margin:0 auto;background:#120b22;border:1px solid #4b3173;border-radius:12px;padding:28px;">
    <div style="font-size:12px;letter-spacing:2px;text-transform:uppercase;color:#3cf0ff;margin-bottom:8px;">QUB3 PLAYTEST INVITE</div>
    <h1 style="margin:0 0 12px;font-size:26px;color:#ffffff;">You're in!</h1>
    <p style="margin:0 0 22px;color:#d6cce8;font-size:15px;line-height:1.55;">
      You've been approved to join the QUB3 playtest. Click the button below to pick your username, pilot callsign, and password &mdash; no invite code needed.
    </p>
    <div style="margin:24px 0;">
      <a href="${esc(joinUrl)}" style="display:inline-block;background:#ff4db8;color:#ffffff;text-decoration:none;font-weight:700;padding:14px 26px;border-radius:8px;font-size:16px;">
        Create Your QUB3 Account &rarr;
      </a>
    </div>
    <p style="margin:0 0 20px;font-size:13px;color:#a596c4;">
      This one-time link expires in 7 days. Once your account is created, open the QUB3 Launcher and sign in.
    </p>
    <hr style="border:none;border-top:1px solid #2d1c4a;margin:22px 0;">
    <div style="font-size:13px;color:#c7bddb;margin-bottom:10px;">Download the QUB3 Launcher:</div>
    <div>
      <a href="${esc(winUrl)}" style="display:inline-block;background:#1d1236;border:1px solid #4b3173;color:#3cf0ff;text-decoration:none;font-weight:600;padding:9px 15px;border-radius:6px;font-size:13px;margin-right:8px;">Windows Launcher</a>
      <a href="${esc(macUrl)}" style="display:inline-block;background:#1d1236;border:1px solid #4b3173;color:#c98fff;text-decoration:none;font-weight:600;padding:9px 15px;border-radius:6px;font-size:13px;">macOS Launcher</a>
    </div>
  </div>
</body>
</html>`;
  return { subject, text, html };
}

async function approveEmail(emailRaw, opts) {
  const email = String(emailRaw || '')
    .trim()
    .toLowerCase();
  if (!EMAIL_RE.test(email)) return { ok: false, error: 'Invalid email address.' };
  let item = STATE.items[email];
  if (!item) {
    item = {
      email,
      status: 'pending',
      at: new Date().toISOString(),
      ip: 'direct-invite',
      ua: '',
      approveToken: crypto.randomBytes(24).toString('hex'),
    };
    STATE.items[email] = item;
  }
  if (item.status === 'joined') {
    return { ok: false, error: `${email} has already created an account (${item.user || 'active'}).`, item };
  }
  if (!ensureTesterForEmail) return { ok: false, error: 'Tester registry not configured.' };
  const tester = ensureTesterForEmail(email, item.testerId);
  item.testerId = tester.id;
  item.status = 'approved';
  item.approvedAt = new Date().toISOString();
  item.joinToken = crypto.randomBytes(24).toString('hex');
  item.joinExpiresAt = Date.now() + JOIN_TTL_MS;
  saveState();

  let mailSent = false;
  let mailError = null;
  const mailer = getMailer();
  const mailCfg = getMailConfig();
  if (mailer && !(opts && opts.skipEmail)) {
    const msg = buildPlayerInviteEmail(item);
    try {
      await mailer.sendMail({
        from: `"QUB3" <${mailCfg.user}>`,
        to: email,
        replyTo: mailCfg.to || mailCfg.user,
        subject: msg.subject,
        text: msg.text,
        html: msg.html,
      });
      mailSent = true;
    } catch (e) {
      mailError = e.message;
      LOG(`invite email failed for ${email}: ${e.message}`);
    }
  }
  LOG(`approvals: approved ${email} (tester ${tester.id}, mail=${mailSent ? 'sent' : mailError || 'off'})`);
  return {
    ok: true,
    item,
    joinUrl: `${BASE_URL}/join/${encodeURIComponent(item.joinToken)}`,
    mailSent,
    mailError,
  };
}

function declineEmail(emailRaw) {
  const email = String(emailRaw || '')
    .trim()
    .toLowerCase();
  const item = STATE.items[email];
  if (!item) return { ok: false, error: 'Signup not found.' };
  if (item.status === 'joined') return { ok: false, error: 'Account already joined.' };
  item.status = 'declined';
  item.declinedAt = new Date().toISOString();
  delete item.joinToken;
  delete item.joinExpiresAt;
  saveState();
  LOG(`approvals: declined ${email}`);
  return { ok: true, item };
}

function findByApproveToken(token) {
  const t = String(token || '').trim();
  if (!t) return null;
  for (const item of Object.values(STATE.items)) {
    if (item && item.approveToken && sameSecret(item.approveToken, t)) return item;
  }
  return null;
}

function findByJoinToken(token) {
  const t = String(token || '').trim();
  if (!t) return null;
  for (const item of Object.values(STATE.items)) {
    if (item && item.joinToken && sameSecret(item.joinToken, t)) return item;
  }
  return null;
}

function isAdminAuthed(req, u) {
  const qk = u && u.searchParams ? u.searchParams.get('k') : '';
  if (qk && sameSecret(qk, STATE.adminSecret)) return 'query';
  const ck = parseCookies(req)[ADMIN_COOKIE];
  if (ck && sameSecret(ck, STATE.adminSecret)) return 'cookie';
  return false;
}

function adminCookieHeader(req) {
  const secure =
    String((req.headers && req.headers['x-forwarded-proto']) || '') === 'https' ||
    !!(req.socket && req.socket.encrypted);
  return `${ADMIN_COOKIE}=${encodeURIComponent(STATE.adminSecret)}; Path=/admin; HttpOnly; SameSite=Lax; Max-Age=2592000${secure ? '; Secure' : ''}`;
}

function htmlShell(title, bodyHtml) {
  return `<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>${esc(title)}</title>
<link rel="icon" href="/favicon.svg" type="image/svg+xml">
<style>
  *{box-sizing:border-box}
  body{margin:0;min-height:100vh;background:radial-gradient(circle at 20% 0%,#1d1038 0%,#090612 65%);color:#f3ecff;font:15px/1.5 -apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,sans-serif;padding:28px 16px;}
  .wrap{max-width:540px;margin:32px auto;background:#120b22;border:1px solid #4b3173;border-radius:14px;padding:28px;box-shadow:0 24px 60px rgba(0,0,0,.55);}
  .wrap.wide{max-width:960px;}
  .eyebrow{font-size:11px;letter-spacing:2px;text-transform:uppercase;color:#c98fff;margin-bottom:6px;font-weight:700;}
  h1{margin:0 0 10px;font-size:24px;color:#fff;}
  h2{margin:24px 0 10px;font-size:16px;color:#c98fff;letter-spacing:.5px;text-transform:uppercase;}
  p{margin:0 0 14px;color:#c7bddb;}
  .btn{display:inline-block;border:none;border-radius:8px;padding:11px 18px;font:600 14px/1.2 inherit;cursor:pointer;text-decoration:none;transition:opacity .15s;}
  .btn:hover{opacity:.9}
  .btn-primary{background:#ff4db8;color:#fff;}
  .btn-cyan{background:#3cf0ff;color:#090612;}
  .btn-ghost{background:#1d1236;border:1px solid #4b3173;color:#f3ecff;}
  .btn-danger{background:#2d1220;border:1px solid #ff4567;color:#ff8fa3;}
  .btn-sm{padding:6px 11px;font-size:12px;border-radius:6px;}
  .row{display:flex;gap:10px;flex-wrap:wrap;align-items:center;}
  label{display:block;font-size:12px;color:#c98fff;margin:14px 0 5px;font-weight:600;text-transform:uppercase;letter-spacing:.7px;}
  input[type=text],input[type=password],input[type=email]{width:100%;padding:11px 12px;border-radius:8px;border:1px solid #4b3173;background:#0a0616;color:#fff;font:15px inherit;outline:none;}
  input:focus{border-color:#3cf0ff;}
  .msg{padding:12px 14px;border-radius:8px;margin:14px 0;font-size:14px;}
  .msg-ok{background:rgba(60,240,255,.12);border:1px solid #3cf0ff;color:#bff9ff;}
  .msg-err{background:rgba(255,69,103,.14);border:1px solid #ff4567;color:#ffb4c1;}
  .pill{display:inline-block;padding:2px 8px;border-radius:999px;font-size:11px;font-weight:700;text-transform:uppercase;letter-spacing:.5px;}
  .p-pending{background:rgba(255,184,92,.18);color:#ffb85c;border:1px solid rgba(255,184,92,.45);}
  .p-approved{background:rgba(60,240,255,.16);color:#3cf0ff;border:1px solid rgba(60,240,255,.45);}
  .p-joined{background:rgba(92,255,168,.16);color:#6effb2;border:1px solid rgba(92,255,168,.45);}
  .p-declined{background:rgba(255,69,103,.15);color:#ff7e96;border:1px solid rgba(255,69,103,.4);}
  table{width:100%;border-collapse:collapse;margin-top:8px;font-size:13px;}
  th,td{text-align:left;padding:10px 8px;border-bottom:1px solid #2a1a46;vertical-align:middle;}
  th{color:#a596c4;font-size:11px;text-transform:uppercase;letter-spacing:.8px;}
  .codebox{background:#090612;border:1px solid #3c2661;border-radius:8px;padding:10px 12px;font:12px/1.4 ui-monospace,Consolas,monospace;color:#3cf0ff;word-break:break-all;margin:10px 0;}
</style></head><body>${bodyHtml}</body></html>`;
}

function sendHtml(res, code, title, bodyHtml, extraHeaders) {
  res.writeHead(
    code,
    Object.assign({ 'content-type': 'text/html; charset=utf-8', 'cache-control': 'no-store' }, extraHeaders || {}),
  );
  res.end(htmlShell(title, bodyHtml));
}

function sendJson(res, code, obj, extraHeaders) {
  res.writeHead(
    code,
    Object.assign({ 'content-type': 'application/json', 'cache-control': 'no-store' }, extraHeaders || {}),
  );
  res.end(JSON.stringify(obj));
}

function renderApprovePage(res, item, flash) {
  const queueUrl = getQueueUrl(BASE_URL);
  if (!item) {
    return sendHtml(
      res,
      404,
      'QUB3 · Approval link not found',
      `<div class="wrap"><div class="eyebrow">QUB3 ADMIN</div><h1>Link not found</h1><p>This approval link is invalid or expired.</p></div>`,
    );
  }
  const flashHtml = flash ? `<div class="msg ${flash.ok ? 'msg-ok' : 'msg-err'}">${esc(flash.text)}</div>` : '';
  const joinBox =
    item.status === 'approved' && item.joinToken
      ? `<p style="margin-top:12px;">Direct magic signup link (also emailed to them):</p><div class="codebox">${esc(`${BASE_URL}/join/${item.joinToken}`)}</div>`
      : '';
  const actions =
    item.status === 'joined'
      ? `<p>This pilot already created their account (<strong>${esc(item.user || 'active')}</strong>).</p>`
      : `<form method="post" action="/admin/approve" class="row" style="margin-top:18px;">
          <input type="hidden" name="token" value="${esc(item.approveToken)}">
          <button type="submit" name="action" value="approve" class="btn btn-cyan">${item.status === 'approved' ? '&#8635; Resend Fresh Invite Link' : '&#10003; Confirm Approval &amp; Email Invite'}</button>
          <button type="submit" name="action" value="decline" class="btn btn-danger">&#10005; Decline</button>
        </form>`;
  sendHtml(
    res,
    200,
    `QUB3 · Approve ${item.email}`,
    `<div class="wrap">
      <div class="eyebrow">QUB3 PLAYTEST APPROVAL</div>
      <h1>${esc(item.email)}</h1>
      <p>Status: <span class="pill p-${esc(item.status)}">${esc(item.status)}</span> &middot; Signed up ${esc(item.at || '')}</p>
      ${flashHtml}
      ${actions}
      ${joinBox}
      <p style="margin-top:22px;"><a class="btn btn-ghost btn-sm" href="${esc(queueUrl)}">Open Batch Approval Queue &rarr;</a></p>
    </div>`,
  );
}

function renderBatchQueue(res, req, flash) {
  const all = Object.values(STATE.items).sort((a, b) => String(b.at || '').localeCompare(String(a.at || '')));
  const pending = all.filter(x => x.status === 'pending');
  const approved = all.filter(x => x.status === 'approved');
  const joined = all.filter(x => x.status === 'joined');
  const declined = all.filter(x => x.status === 'declined');

  const flashHtml = flash ? `<div class="msg ${flash.ok ? 'msg-ok' : 'msg-err'}">${esc(flash.text)}</div>` : '';

  const pendingRows = pending.length
    ? pending
        .map(
          it => `<tr>
        <td style="width:32px;"><input type="checkbox" name="emails" value="${esc(it.email)}" class="pend-cb"></td>
        <td><strong>${esc(it.email)}</strong></td>
        <td style="color:#a596c4;">${esc((it.at || '').slice(0, 19).replace('T', ' '))}</td>
        <td class="row">
          <button type="submit" name="singleApprove" value="${esc(it.email)}" class="btn btn-cyan btn-sm">Approve</button>
          <button type="submit" name="singleDecline" value="${esc(it.email)}" class="btn btn-danger btn-sm">Decline</button>
        </td>
      </tr>`,
        )
        .join('')
    : `<tr><td colspan="4" style="color:#a596c4;">No pending signups right now.</td></tr>`;

  const otherRows = [...approved, ...joined, ...declined].length
    ? [...approved, ...joined, ...declined]
        .map(it => {
          const link = it.status === 'approved' && it.joinToken ? `${BASE_URL}/join/${it.joinToken}` : '';
          const info =
            it.status === 'joined'
              ? `Account: <strong>${esc(it.user || '')}</strong>`
              : it.status === 'approved'
                ? `<span style="color:#3cf0ff;">Invite sent</span>`
                : `<span style="color:#a596c4;">Declined</span>`;
          const act =
            it.status === 'approved'
              ? `<button type="submit" name="singleApprove" value="${esc(it.email)}" class="btn btn-ghost btn-sm">Resend Invite</button>
                 <button type="button" class="btn btn-ghost btn-sm" onclick="navigator.clipboard&&navigator.clipboard.writeText('${esc(link)}');this.textContent='Copied!'">Copy Link</button>`
              : it.status === 'declined'
                ? `<button type="submit" name="singleApprove" value="${esc(it.email)}" class="btn btn-ghost btn-sm">Approve Anyway</button>`
                : '';
          return `<tr>
            <td><strong>${esc(it.email)}</strong></td>
            <td><span class="pill p-${esc(it.status)}">${esc(it.status)}</span></td>
            <td>${info}</td>
            <td class="row">${act}</td>
          </tr>`;
        })
        .join('')
    : `<tr><td colspan="4" style="color:#a596c4;">None yet.</td></tr>`;

  const body = `<div class="wrap wide">
    <div class="eyebrow">QUB3 PLAYTEST ADMIN</div>
    <h1>Tester Approval Queue</h1>
    <p>Pending: <strong>${pending.length}</strong> &middot; Approved (awaiting signup): <strong>${approved.length}</strong> &middot; Joined: <strong>${joined.length}</strong> &middot; Declined: <strong>${declined.length}</strong></p>
    ${flashHtml}

    <form method="post" action="/admin/signups" style="background:#190f2e;border:1px solid #3c2661;border-radius:10px;padding:14px 16px;margin:18px 0;">
      <div class="row">
        <input type="email" name="directEmail" placeholder="Invite someone directly by email (e.g. friend@example.com)" style="flex:1;min-width:240px;">
        <button type="submit" name="action" value="directInvite" class="btn btn-primary">Send Direct Invite</button>
      </div>
    </form>

    <form method="post" action="/admin/signups">
      <div class="row" style="justify-content:space-between;margin-top:20px;">
        <h2 style="margin:0;">Pending Signups (${pending.length})</h2>
        <div class="row">
          <button type="button" class="btn btn-ghost btn-sm" onclick="document.querySelectorAll('.pend-cb').forEach(c=>c.checked=!c.checked)">Toggle Select All</button>
          <button type="submit" name="action" value="batchApprove" class="btn btn-cyan btn-sm">&#10003; Approve Selected</button>
          <button type="submit" name="action" value="batchDecline" class="btn btn-danger btn-sm">&#10005; Decline Selected</button>
        </div>
      </div>
      <table>
        <thead><tr><th></th><th>Email</th><th>Signed Up (UTC)</th><th>Actions</th></tr></thead>
        <tbody>${pendingRows}</tbody>
      </table>

      <h2>History (${approved.length + joined.length + declined.length})</h2>
      <table>
        <thead><tr><th>Email</th><th>Status</th><th>Details</th><th>Actions</th></tr></thead>
        <tbody>${otherRows}</tbody>
      </table>
    </form>
  </div>`;

  sendHtml(res, 200, 'QUB3 · Tester Approval Queue', body, { 'set-cookie': adminCookieHeader(req) });
}

function renderJoinPage(res, token) {
  const item = findByJoinToken(token);
  if (!item || item.status !== 'approved') {
    return sendHtml(
      res,
      404,
      'QUB3 · Invite Link Invalid',
      `<div class="wrap"><div class="eyebrow">QUB3 PLAYTEST</div><h1>Invite link expired or already used</h1><p>If you already have an account, <a href="/download" style="color:#3cf0ff;">download the launcher</a> and sign in. You can also <a href="/login#signup" style="color:#3cf0ff;">create an account</a> without an invite.</p></div>`,
    );
  }
  if (item.joinExpiresAt && Date.now() > item.joinExpiresAt) {
    return sendHtml(
      res,
      410,
      'QUB3 · Invite Link Expired',
      `<div class="wrap"><div class="eyebrow">QUB3 PLAYTEST</div><h1>This invite link has expired</h1><p>You can <a href="/login#signup" style="color:#3cf0ff;">create an account</a> without an invite or <a href="/download" style="color:#3cf0ff;">download the launcher</a> if you already have one.</p></div>`,
    );
  }
  const body = `<div class="wrap">
    <div class="eyebrow">QUB3 PLAYTEST &middot; ZERO-CODE SIGNUP</div>
    <h1>Create Your Pilot Account</h1>
    <p>Invited email: <strong style="color:#3cf0ff;">${esc(item.email)}</strong></p>
    <div id="msg"></div>
    <form id="joinForm">
      <input type="hidden" id="tok" value="${esc(token)}">
      <label for="user">Username (used to sign in)</label>
      <input id="user" type="text" required minlength="3" maxlength="20" autocomplete="username" placeholder="3-20 chars: letters, numbers, _ . -">
      <label for="pname">Pilot Name (shown in space &amp; chat)</label>
      <input id="pname" type="text" required maxlength="24" placeholder="Your in-game callsign">
      <label for="pass">Password</label>
      <input id="pass" type="password" required minlength="8" autocomplete="new-password" placeholder="At least 8 characters">
      <div style="margin-top:20px;">
        <button id="go" type="submit" class="btn btn-primary" style="width:100%;">Create Account &amp; Get Launcher</button>
      </div>
    </form>
    <div id="done" style="display:none;">
      <div class="msg msg-ok" id="doneText"></div>
      <p>Download the QUB3 Launcher below, then open it and sign in with the username and password you just created:</p>
      <div class="row" style="margin-top:14px;">
        <a href="/download/QUB3-Launcher.exe" class="btn btn-cyan">Download Launcher (Windows)</a>
        <a href="/download/QUB3-Launcher-macOS.zip" class="btn btn-ghost">Download Launcher (macOS)</a>
      </div>
    </div>
  </div>
  <script>
    const f = document.getElementById('joinForm');
    const msg = document.getElementById('msg');
    const go = document.getElementById('go');
    f.addEventListener('submit', async (e) => {
      e.preventDefault();
      msg.innerHTML = '';
      go.disabled = true;
      go.textContent = 'Creating account...';
      try {
        const r = await fetch('/api/join', {
          method: 'POST',
          headers: { 'content-type': 'application/json' },
          body: JSON.stringify({
            token: document.getElementById('tok').value,
            user: document.getElementById('user').value.trim(),
            name: document.getElementById('pname').value.trim(),
            pass: document.getElementById('pass').value
          })
        });
        const j = await r.json();
        if (!r.ok) {
          msg.innerHTML = '<div class="msg msg-err">' + (j.error || 'Could not create account.') + '</div>';
          go.disabled = false;
          go.textContent = 'Create Account & Get Launcher';
          return;
        }
        f.style.display = 'none';
        document.getElementById('done').style.display = 'block';
        document.getElementById('doneText').textContent = 'Account "' + j.account.user + '" created! You are ready to fly.';
      } catch (err) {
        msg.innerHTML = '<div class="msg msg-err">Network error. Please try again.</div>';
        go.disabled = false;
        go.textContent = 'Create Account & Get Launcher';
      }
    });
  </script>`;
  sendHtml(res, 200, 'QUB3 · Create Your Account', body);
}

function route(req, res, u) {
  // 1. Single-tester approval confirmation page (from Spacemail button)
  if (u.pathname === '/admin/approve') {
    if (req.method === 'GET') {
      const item = findByApproveToken(u.searchParams.get('token'));
      renderApprovePage(res, item, null);
      return true;
    }
    if (req.method === 'POST') {
      readRawBody(req, 8192, async raw => {
        if (raw === null) return sendHtml(res, 413, 'Too large', '<div class="wrap">Request too large.</div>');
        const body = parseFormOrJson(req, raw);
        const item = findByApproveToken(body.token);
        if (!item) return renderApprovePage(res, null, null);
        if (body.action === 'decline') {
          const r = declineEmail(item.email);
          return renderApprovePage(res, item, { ok: r.ok, text: r.ok ? `Declined ${item.email}.` : r.error });
        }
        const r = await approveEmail(item.email);
        const note = r.ok
          ? `Approved ${item.email}! ${r.mailSent ? 'Magic invite email sent.' : r.mailError ? 'Email failed: ' + r.mailError + ' (copy link below).' : 'SMTP off (copy link below).'}`
          : r.error;
        renderApprovePage(res, r.item || item, { ok: r.ok, text: note });
      });
      return true;
    }
  }

  // 2. Batch approval queue dashboard
  if (u.pathname === '/admin/signups') {
    if (!isAdminAuthed(req, u)) {
      sendHtml(
        res,
        403,
        'QUB3 · Admin Access Required',
        '<div class="wrap"><div class="eyebrow">QUB3 ADMIN</div><h1>Access denied</h1><p>Open this page using the private Batch Approval Queue link from your QUB3 Spacemail.</p></div>',
      );
      return true;
    }
    if (req.method === 'GET') {
      renderBatchQueue(res, req, null);
      return true;
    }
    if (req.method === 'POST') {
      readRawBody(req, 65536, async raw => {
        if (raw === null) return sendHtml(res, 413, 'Too large', '<div class="wrap">Request too large.</div>');
        const body = parseFormOrJson(req, raw);
        if (body.singleApprove) {
          const r = await approveEmail(body.singleApprove);
          return renderBatchQueue(res, req, {
            ok: r.ok,
            text: r.ok
              ? `Approved ${body.singleApprove} (${r.mailSent ? 'invite email sent' : 'invite ready — copy link'}).`
              : r.error,
          });
        }
        if (body.singleDecline) {
          const r = declineEmail(body.singleDecline);
          return renderBatchQueue(res, req, { ok: r.ok, text: r.ok ? `Declined ${body.singleDecline}.` : r.error });
        }
        if (body.action === 'directInvite') {
          const r = await approveEmail(body.directEmail);
          return renderBatchQueue(res, req, {
            ok: r.ok,
            text: r.ok
              ? `Invited ${String(body.directEmail || '')
                  .trim()
                  .toLowerCase()} (${r.mailSent ? 'email sent' : 'link created'}).`
              : r.error,
          });
        }
        const list = Array.isArray(body.emails) ? body.emails : body.emails ? [body.emails] : [];
        if (!list.length) {
          return renderBatchQueue(res, req, { ok: false, text: 'Select at least one pending signup first.' });
        }
        if (body.action === 'batchDecline') {
          let n = 0;
          for (const em of list) if (declineEmail(em).ok) n++;
          return renderBatchQueue(res, req, { ok: true, text: `Declined ${n} signup(s).` });
        }
        if (body.action === 'batchApprove') {
          let okCount = 0;
          let sentCount = 0;
          for (const em of list) {
            const r = await approveEmail(em);
            if (r.ok) {
              okCount++;
              if (r.mailSent) sentCount++;
            }
          }
          return renderBatchQueue(res, req, {
            ok: okCount > 0,
            text: `Batch approved ${okCount} tester(s) (${sentCount} invite email(s) sent).`,
          });
        }
        renderBatchQueue(res, req, { ok: false, text: 'Unknown action.' });
      });
      return true;
    }
  }

  // 3. Player magic signup page: /join/<token>
  const jm = /^\/join\/([a-f0-9]{32,96})\/?$/i.exec(u.pathname);
  if (jm && req.method === 'GET') {
    renderJoinPage(res, jm[1]);
    return true;
  }

  // 4. Player magic signup submit API: POST /api/join
  if (u.pathname === '/api/join' && req.method === 'POST') {
    readRawBody(req, 8192, async raw => {
      if (raw === null) return sendJson(res, 413, { error: 'Request too large.' });
      const body = parseFormOrJson(req, raw);
      const item = findByJoinToken(body.token);
      if (!item || item.status !== 'approved') {
        return sendJson(res, 403, { error: 'This invite link is invalid or has already been used.' });
      }
      if (item.joinExpiresAt && Date.now() > item.joinExpiresAt) {
        return sendJson(res, 410, { error: 'This invite link has expired. Ask Yanni for a fresh invite.' });
      }
      if (!createApprovedAccount) {
        return sendJson(res, 503, { error: 'Account creation is temporarily unavailable.' });
      }
      const resAcc = await createApprovedAccount(req, {
        user: body.user,
        pass: body.pass,
        name: body.name,
        testerId: item.testerId,
        testerLabel: item.email,
        email: item.email,
      });
      if (!resAcc.ok) {
        return sendJson(res, resAcc.status || 400, { error: resAcc.error, field: resAcc.field });
      }
      item.status = 'joined';
      item.joinedAt = new Date().toISOString();
      item.user = resAcc.account.user;
      delete item.joinToken;
      delete item.joinExpiresAt;
      saveState();
      LOG(`approvals: ${item.email} completed zero-code signup as ${item.user}`);
      sendJson(
        res,
        200,
        {
          ok: true,
          account: resAcc.account,
          downloads: {
            windows: `${BASE_URL}/download/QUB3-Launcher.exe`,
            macos: `${BASE_URL}/download/QUB3-Launcher-macOS.zip`,
          },
        },
        resAcc.cookieHeader ? { 'set-cookie': resAcc.cookieHeader } : {},
      );
    });
    return true;
  }

  return false;
}

module.exports = {
  init,
  setAccountCreator,
  getAdminSecret,
  getQueueUrl,
  getSummary,
  sendNtfySignupNotification,
  registerInterest,
  buildAdminSignupEmail,
  buildPlayerInviteEmail,
  approveEmail,
  declineEmail,
  route,
  _state: () => STATE,
};
