'use strict';
// Read-only tester dashboard and durable suggestion email outbox. No credentials in responses.
const fs = require('fs'),
  path = require('path'),
  crypto = require('crypto'),
  readline = require('readline');
const n = x => (Number.isFinite(x) ? Math.max(0, x) : 0);
const categories = ['Suggestion', 'Bug report', 'Balance'];
function create(o) {
  const { DB, ACC, S, publicDir, dataDir, connections, pidOf, downloadsDir, releaseFile, getPilotMmo, getMmoWorld } = o,
    log = o.log || console.log;
  function readOtaVersion(filename) {
    if (!downloadsDir) return null;
    try {
      const raw = fs.readFileSync(path.join(downloadsDir, filename), 'utf8');
      const m = /^version:\s*([^\r\n]+)/m.exec(raw);
      return m ? m[1].trim().replace(/^['"]|['"]$/g, '') : null;
    } catch {
      return null;
    }
  }
  function readReleaseInfo() {
    if (!releaseFile) return { commit: null, build: null, builtAt: null };
    try {
      const r = JSON.parse(fs.readFileSync(releaseFile, 'utf8'));
      return {
        commit: r.commit ? String(r.commit).slice(0, 8) : null,
        build: r.build || null,
        builtAt: r.builtAt || r.deployedAt || null,
      };
    } catch {
      return { commit: null, build: null, builtAt: null };
    }
  }
  const admins = new Set(
    (o.adminUsers ?? process.env.QUB3_MONITOR_USERS ?? '')
      .split(',')
      .map(x => x.trim().toLowerCase())
      .filter(Boolean),
  );
  const outdir = path.join(dataDir, 'suggestions');
  fs.mkdirSync(outdir, { recursive: true });
  let transport = o.transport || null;
  if (!transport && process.env.QUB3_SMTP_USER && process.env.QUB3_SMTP_PASS) {
    transport = require('nodemailer').createTransport({
      host: process.env.QUB3_SMTP_HOST || 'mail.spacemail.com',
      port: +process.env.QUB3_SMTP_PORT || 465,
      secure: (+process.env.QUB3_SMTP_PORT || 465) === 465,
      auth: { user: process.env.QUB3_SMTP_USER, pass: process.env.QUB3_SMTP_PASS },
      connectionTimeout: 10000,
      greetingTimeout: 10000,
      socketTimeout: 20000,
    });
  }
  const json = (res, code, obj) => {
    res.writeHead(code, {
      'content-type': 'application/json; charset=utf-8',
      'cache-control': 'no-store',
      'x-content-type-options': 'nosniff',
    });
    res.end(JSON.stringify(obj));
  };
  const safeAccount = req => {
    try {
      return ACC.account(req);
    } catch {
      return null;
    }
  };
  const allowed = a => !!a && !a.disabled && admins.has(a.user.toLowerCase());
  const file = id => path.join(outdir, id + '.json');
  function write(record) {
    const f = file(record.id),
      tmp = f + '.tmp';
    fs.writeFileSync(tmp, JSON.stringify(record), { mode: 0o600 });
    fs.renameSync(tmp, f);
  }
  function records() {
    return fs
      .readdirSync(outdir)
      .filter(f => /^[a-f0-9]{32}\.json$/.test(f))
      .map(f => {
        try {
          const record = JSON.parse(fs.readFileSync(path.join(outdir, f), 'utf8'));
          return record && record.id + '.json' === f ? record : null;
        } catch {
          return null;
        }
      })
      .filter(Boolean);
  }
  let delivering = false;
  // Build once from durable receipts so reconnects and flight ticks never rescan the outbox.
  let receiptCounts;
  function countSuggestions(accountId) {
    if (!receiptCounts) {
      const counts = new Map();
      for (const r of records()) {
        if (r.account && categories.includes(r.category)) counts.set(r.account, (counts.get(r.account) || 0) + 1);
      }
      receiptCounts = counts;
    }
    return receiptCounts.get(accountId) || 0;
  }
  async function deliver() {
    if (delivering || !transport) return;
    delivering = true;
    try {
      for (const r of records()
        .filter(r => r.status === 'queued' && n(r.nextAttempt) <= Date.now())
        .slice(0, 10)) {
        try {
          const result = await transport.sendMail({
            from: { name: 'QUB3 suggestions', address: process.env.QUB3_SMTP_USER || 'dev@qub3.dev' },
            to: 'dev@qub3.dev',
            messageId: `<suggestion-${r.id}@qub3.dev>`,
            subject: `QUB3 ${r.category}: ${r.pilot || r.user}`.replace(/[\r\n]/g, ' '),
            text: `QUB3 tester suggestion\n\nAccount: ${r.user}\nTester: ${r.tester}\nPilot: ${r.pilot}\nCategory: ${r.category}\nSubmitted: ${r.at}\nReference: ${r.id}\n\n${r.text}\n`,
          });
          if (!result.accepted || !result.accepted.some(x => String(x).toLowerCase() === 'dev@qub3.dev'))
            throw Error('Recipient not accepted');
          r.status = 'sent';
          r.sentAt = new Date().toISOString();
          delete r.nextAttempt;
          r.attempts = (r.attempts || 0) + 1;
          write(r);
        } catch (e) {
          r.attempts = (r.attempts || 0) + 1;
          r.nextAttempt = Date.now() + Math.min(3600e3, 30000 * 2 ** Math.min(r.attempts, 7));
          write(r);
          log('suggestion email pending', r.id, 'attempt', r.attempts);
        }
      }
    } catch (e) {
      log('suggestion outbox error', e.message);
    } finally {
      delivering = false;
    }
  }
  const timer = setInterval(() => {
    void deliver();
  }, 30000);
  timer.unref();
  void deliver();
  async function body(req) {
    let bytes = 0,
      text = '';
    for await (const chunk of req) {
      bytes += chunk.length;
      if (bytes > 18000) {
        const e = Error('Suggestion is too large.');
        e.status = 413;
        throw e;
      }
      text += chunk;
    }
    try {
      return JSON.parse(text);
    } catch {
      const e = Error('Invalid JSON.');
      e.status = 400;
      throw e;
    }
  }
  function sameOrigin(req) {
    if (!/^application\/json\b/i.test(req.headers['content-type'] || '')) return false;
    if (req.headers['sec-fetch-site'] === 'cross-site') return false;
    if (!req.headers.origin) return true;
    try {
      return new URL(req.headers.origin).host === String(req.headers.host || '');
    } catch {
      return false;
    }
  }
  async function suggest(req, res, a) {
    if (req.method !== 'POST') return json(res, 405, { error: 'POST required.' });
    if (!a) return json(res, 401, { error: 'Sign in before sending a suggestion.' });
    if (!sameOrigin(req)) return json(res, 403, { error: 'Send suggestions from the game.' });
    const b = await body(req);
    if (
      !b ||
      typeof b.text !== 'string' ||
      !categories.includes(b.category) ||
      typeof b.id !== 'string' ||
      !/^[a-f0-9]{32}$/.test(b.id)
    )
      return json(res, 400, { error: 'Invalid suggestion.' });
    const text = b.text.replace(/[\u0000-\u0008\u000b\u000c\u000e-\u001f\u007f]/g, '').trim();
    if (text.length < 5 || text.length > 4000)
      return json(res, 400, { error: 'Write between 5 and 4,000 characters.' });
    // Idempotency survives restarts and a lost HTTP response; another account cannot reuse the ID.
    if (fs.existsSync(file(b.id))) {
      const old = JSON.parse(fs.readFileSync(file(b.id), 'utf8'));
      if (old.account !== a.id || old.text !== text || old.category !== b.category)
        return json(res, 409, { error: 'This reference was already used.' });
      return json(res, 200, { ok: true, id: old.id, status: old.status });
    }
    const mine = records().filter(r => r.account === a.id && Date.parse(r.at) > Date.now() - 3600e3);
    if (mine.length >= 5 || mine.some(r => Date.parse(r.at) > Date.now() - 60000))
      return json(res, 429, { error: 'Please wait a minute between suggestions. Limit: five per hour.' });
    const p = DB.players[a.pilot] || {},
      r = {
        id: b.id,
        account: a.id,
        user: a.user,
        tester: a.testerLabel || a.tester || '',
        pilot: p.callsign || '',
        pid: a.pilot ? pidOf(a.pilot) : null,
        category: b.category,
        text,
        at: new Date().toISOString(),
        status: 'queued',
        attempts: 0,
      };
    write(r);
    if (receiptCounts) receiptCounts.set(a.id, (receiptCounts.get(a.id) || 0) + 1);
    o.onSuggestionSaved?.(a);
    json(res, 202, { ok: true, id: r.id, status: 'queued' });
    void deliver();
  }
  // Stream and cache historical sessions; avoid blocking the game loop on a growing log.
  let historyKey = '',
    history = [],
    historyLoad = null;
  async function readHistory() {
    const f = path.join(dataDir, 'tester-sessions.jsonl');
    let st;
    try {
      st = await fs.promises.stat(f);
    } catch (e) {
      if (e.code === 'ENOENT') return [];
      throw e;
    }
    const key = st.size + ':' + st.mtimeMs;
    if (key === historyKey) return history;
    if (historyLoad) return historyLoad;
    historyLoad = (async () => {
      const rows = [],
        input = fs.createReadStream(f);
      const lines = readline.createInterface({ input, crlfDelay: Infinity });
      try {
        for await (const line of lines) {
          try {
            const s = JSON.parse(line);
            if (s.id && Number.isFinite(Date.parse(s.start)) && Number.isFinite(Date.parse(s.end)))
              rows.push({
                id: s.id,
                label: s.label,
                acct: s.acct,
                pid: s.pid,
                pilot: s.pilot,
                start: s.start,
                end: s.end,
                secs: n(s.secs),
              });
          } catch {}
        }
      } finally {
        lines.close();
        input.destroy();
      }
      history = rows;
      historyKey = key;
      return rows;
    })();
    try {
      return await historyLoad;
    } finally {
      historyLoad = null;
    }
  }
  async function snapshot() {
    const now = Date.now(),
      rows = await readHistory();
    let registry = [];
    try {
      registry = JSON.parse(await fs.promises.readFile(path.join(dataDir, 'testers.json'), 'utf8')).testers || [];
    } catch (e) {
      if (e.code !== 'ENOENT') throw e;
    }
    const live = connections().filter(c => c.prof && c.tok && c.ws.readyState === 1),
      testers = new Map();
    const ensure = (id, label, registered = false) => {
      if (!testers.has(id))
        testers.set(id, {
          id,
          label: label || id,
          registered,
          online: 0,
          sessions: 0,
          connectedSec: 0,
          weekSec: 0,
          lastSeen: null,
          pilots: [],
          accounts: [],
        });
      return testers.get(id);
    };
    for (const t of registry) ensure(t.id, t.label, true);
    for (const a of Object.values(DB.accounts || {})) {
      const t = ensure(a.tester || 'unassigned', a.testerLabel);
      t.accounts.push({
        user: a.user,
        disabled: !!a.disabled,
        lastLogin: a.lastLogin || null,
        created: a.created || null,
      });
    }
    const sessions = rows.concat(
      live.map(c => ({
        id: c.acct?.tester || 'unassigned',
        label: c.acct?.testerLabel || 'Unassigned',
        acct: c.acct?.user,
        pid: pidOf(c.tok),
        pilot: c.prof.callsign,
        start: new Date(c.monitorStart || now).toISOString(),
        end: new Date(now).toISOString(),
        secs: Math.max(0, Math.floor((now - (c.monitorStart || now)) / 1000)),
        live: true,
      })),
    );
    const byPid = new Map(Object.entries(DB.players).map(([token, p]) => [pidOf(token), { token, p }]));
    const owners = new Map(
      Object.values(DB.accounts || {})
        .filter(a => a.pilot)
        .map(a => [pidOf(a.pilot), a]),
    );
    const pilotIds = new Map();
    for (const s of sessions) {
      const t = ensure(s.id, s.label);
      t.sessions++;
      t.connectedSec += s.secs;
      t.weekSec += Math.max(
        0,
        (Math.min(now, Date.parse(s.end)) - Math.max(now - 7 * 864e5, Date.parse(s.start))) / 1000,
      );
      if (!t.lastSeen || s.end > t.lastSeen) t.lastSeen = s.end;
      if (s.live) t.online++;
      if (s.pid && !owners.has(s.pid)) pilotIds.set(s.pid, s.id);
    }
    for (const [id, a] of owners) pilotIds.set(id, a.tester || 'unassigned');
    // Old unlinked pilots are explicitly grouped; never silently drop their saved stats.
    for (const [id, { token, p }] of byPid) {
      const a = owners.get(id),
        tid = pilotIds.get(id) || 'unassigned',
        t = ensure(tid, tid === 'unassigned' ? 'Unassigned pilots' : tid),
        c = live.find(c => c.tok === token);
      let mmo = null;
      if (typeof getPilotMmo === 'function') {
        try {
          mmo = getPilotMmo(id, p);
        } catch {}
      }
      t.pilots.push({
        pid: id,
        name: p.callsign || 'Unnamed pilot',
        user: a?.user || null,
        online: !!c,
        clientEngine: c ? (c.native ? 'Unity Native' : 'Unity / WS') : 'Unity Native',
        activity: c
          ? c.match
            ? c.match.cfg?.name || (c.match.tut ? 'Tutorial' : c.match.practice ? 'Practice' : 'Ranked match')
            : c.monitorQueued
              ? 'Ranked queue'
              : 'Main menu'
          : 'Offline',
        playSec: n(p.playSec),
        rating: n(p.rating),
        matches: n(p.matches),
        wins: n(p.w),
        losses: n(p.l),
        draws: n(p.d),
        kills: n(p.kills),
        deaths: n(p.deaths),
        credits: n(p.credits),
        tutorial: !!p.tutDone,
        hull: S.HULLS[p.lo?.hull]?.name || p.lo?.hull || '',
        mmo,
        skills: Object.entries(p.skills || {}).map(([key, xp]) => ({ name: key, xp: n(xp), level: S.levelOf(n(xp)) })),
        catches: Object.entries(p.flog || {}).map(([key, count]) => ({ name: S.FISH[key]?.n || key, count: n(count) })),
        lastMatch: p.last || null,
      });
    }
    const list = [...testers.values()].map(t => ({
      ...t,
      playSec: t.pilots.reduce((s, p) => s + p.playSec, 0),
      matches: t.pilots.reduce((s, p) => s + p.matches, 0),
    }));
    const suggestions = records()
      .sort((a, b) => b.at.localeCompare(a.at))
      .slice(0, 100)
      .map(({ id, user, tester, pilot, category, text, at, status, sentAt, attempts }) => ({
        id,
        user,
        tester,
        pilot,
        category,
        text,
        at,
        status,
        sentAt,
        attempts,
      }));
    let world = null;
    if (typeof getMmoWorld === 'function') {
      try {
        world = getMmoWorld();
      } catch {}
    }
    const rel = readReleaseInfo();
    const engine = {
      name: 'Unity Native',
      winVersion: readOtaVersion('native-latest.yml'),
      macVersion: readOtaVersion('mac-latest.yml'),
      serverCommit: rel.commit,
      serverBuild: rel.build,
      ntfyConfigured: !!String(process.env.QUB3_NTFY_URL || '').trim(),
    };
    return {
      at: new Date(now).toISOString(),
      mailConfigured: !!transport,
      engine,
      world,
      testers: list,
      sessions: sessions.sort((a, b) => b.start.localeCompare(a.start)).slice(0, 100),
      suggestions,
      summary: {
        testers: list.filter(t => t.registered).length,
        online: new Set(live.map(c => c.tok)).size,
        accounts: Object.keys(DB.accounts || {}).length,
        playSec: list.reduce((s, t) => s + t.playSec, 0),
        matches: list.reduce((s, t) => s + t.matches, 0),
        pendingSuggestions: records().filter(r => r.status === 'queued').length,
        pendingSignups: world?.approvals?.pending ?? 0,
        guilds: world?.guilds?.length ?? 0,
        activeWorldBosses: world?.activeWorldBosses ?? 0,
        marketListings: world?.marketListings ?? 0,
      },
    };
  }
  async function handle(req, res, u) {
    const a = safeAccount(req);
    if (u.pathname === '/api/suggestions') return suggest(req, res, a);
    if (!a) {
      if (u.pathname === '/monitor' || u.pathname === '/monitor/') {
        res.writeHead(302, { location: '/login', 'cache-control': 'no-store' });
        return res.end();
      }
      return json(res, 401, { error: 'Sign in to view the dashboard.' });
    }
    if (!allowed(a)) return json(res, 403, { error: 'This dashboard is restricted to approved admin accounts.' });
    if (req.method !== 'GET') return json(res, 405, { error: 'GET required.' });
    if (u.pathname === '/api/monitor') return json(res, 200, await snapshot());
    const names = {
        '/monitor': 'monitor.html',
        '/monitor/': 'monitor.html',
        '/monitor/app.js': 'monitor-app.js',
        '/monitor/style.css': 'monitor.css',
      },
      f = names[u.pathname];
    const content = await fs.promises.readFile(path.join(publicDir, f));
    res.writeHead(200, {
      'content-type': f.endsWith('.js')
        ? 'text/javascript; charset=utf-8'
        : f.endsWith('.css')
          ? 'text/css; charset=utf-8'
          : 'text/html; charset=utf-8',
      'cache-control': 'no-store',
      'x-content-type-options': 'nosniff',
      'referrer-policy': 'same-origin',
      'content-security-policy':
        "default-src 'self'; script-src 'self'; style-src 'self'; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'",
    });
    res.end(content);
  }
  return {
    route(req, res, u) {
      if (
        ![
          '/monitor',
          '/monitor/',
          '/monitor/app.js',
          '/monitor/style.css',
          '/api/monitor',
          '/api/suggestions',
        ].includes(u.pathname)
      )
        return false;
      void handle(req, res, u).catch(e => {
        log('monitor request failed', e.message);
        if (!res.headersSent)
          json(res, e.status || 500, {
            error: e.status ? e.message : 'Unable to complete this request. Please try again.',
          });
        else res.end();
      });
      return true;
    },
    snapshot,
    countSuggestions,
    deliver,
    close() {
      clearInterval(timer);
    },
  };
}
module.exports = { create };
