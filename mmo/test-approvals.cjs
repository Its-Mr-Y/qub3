'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const http = require('node:http');

const approvals = require('../approvals.js');
const accounts = require('../accounts.js');

function startTestServer(handler) {
  return new Promise(resolve => {
    const srv = http.createServer((req, res) => {
      const u = new URL(req.url, 'http://127.0.0.1');
      if (!handler(req, res, u)) {
        res.writeHead(404);
        res.end('not found');
      }
    });
    srv.listen(0, '127.0.0.1', () => resolve(srv));
  });
}

test('Zero-code Spacemail approval, batch approval queue, and one-time magic join E2E', async () => {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-approvals-'));
  const sentEmails = [];
  const testers = new Map();
  const db = { accounts: {}, users: {}, sessions: {}, players: {} };
  let pilotSeq = 1;

  accounts.init({
    DB: db,
    save: () => {},
    log: () => {},
    secureCookies: false,
    pilots: {
      exists: tok => !!db.players[tok],
      create: name => {
        const tok = String(pilotSeq++).padStart(48, '0');
        db.players[tok] = { callsign: name, pid: 'p' + pilotSeq };
        return tok;
      },
      cleanName: s =>
        String(s || '')
          .trim()
          .slice(0, 24),
      nameTaken: name => Object.values(db.players).some(p => p.callsign.toLowerCase() === name.toLowerCase()),
      setName: (tok, n) => {
        db.players[tok].callsign = n;
      },
      pidOf: tok => db.players[tok]?.pid || 'p0',
      claimable: () => false,
    },
    tester: {
      fromPassword: () => null,
      fromReq: () => null,
      active: id => testers.has(id),
    },
  });

  approvals.init({
    dataDir: dir,
    baseUrl: 'https://qub3.dev',
    log: () => {},
    getMailer: () => ({
      sendMail: async msg => {
        sentEmails.push(msg);
      },
    }),
    getMailConfig: () => ({ user: 'dev@qub3.dev', to: 'dev@qub3.dev' }),
    ensureTesterForEmail: (email, existingId) => {
      if (existingId && testers.has(existingId)) return testers.get(existingId);
      const id = 't_' + (testers.size + 1);
      const rec = { id, label: email };
      testers.set(id, rec);
      return rec;
    },
    createApprovedAccount: accounts.createApproved,
    loadInterestList: () => [{ email: 'legacy@example.com', at: '2026-12-12T10:00:00.000Z' }],
  });

  // Backfill check
  assert.equal(approvals._state().items['legacy@example.com'].status, 'pending');

  // Register 3 new interest signups
  const alice = approvals.registerInterest({ email: 'alice@example.com', at: '2026-12-15T12:00:00.000Z' });
  const bob = approvals.registerInterest({ email: 'bob@example.com', at: '2026-12-15T12:01:00.000Z' });
  const carol = approvals.registerInterest({ email: 'carol@example.com', at: '2026-12-15T12:02:00.000Z' });
  assert.ok(alice.approveToken && bob.approveToken && carol.approveToken);

  // Admin signup email contains 1-click Approve button + Batch Queue link
  const adminMail = approvals.buildAdminSignupEmail(alice, 4);
  assert.match(adminMail.html, /\/admin\/approve\?token=/);
  assert.match(adminMail.html, /\/admin\/signups\?k=/);

  const srv = await startTestServer((req, res, u) => approvals.route(req, res, u) || accounts.route(req, res, u));
  const base = `http://127.0.0.1:${srv.address().port}`;
  try {
    // 1. GET /admin/approve does NOT mutate (anti link-scanner safe)
    const rGetApprove = await fetch(`${base}/admin/approve?token=${alice.approveToken}`);
    assert.equal(rGetApprove.status, 200);
    assert.equal(approvals._state().items['alice@example.com'].status, 'pending');

    // 2. POST /admin/approve approves Alice, creates tester, emails magic /join/<token>
    const rPostApprove = await fetch(`${base}/admin/approve`, {
      method: 'POST',
      headers: { 'content-type': 'application/x-www-form-urlencoded' },
      body: `token=${encodeURIComponent(alice.approveToken)}&action=approve`,
    });
    assert.equal(rPostApprove.status, 200);
    const aliceState = approvals._state().items['alice@example.com'];
    assert.equal(aliceState.status, 'approved');
    assert.ok(aliceState.joinToken);
    assert.ok(testers.has(aliceState.testerId));
    assert.equal(sentEmails.length, 1);
    assert.equal(sentEmails[0].to, 'alice@example.com');
    assert.match(sentEmails[0].html, new RegExp(`/join/${aliceState.joinToken}`));

    // 3. Batch Queue auth check (403 without secret, 200 with secret)
    const rDenied = await fetch(`${base}/admin/signups`);
    assert.equal(rDenied.status, 403);
    const secret = approvals.getAdminSecret();
    const rQueue = await fetch(`${base}/admin/signups?k=${encodeURIComponent(secret)}`);
    assert.equal(rQueue.status, 200);
    const queueHtml = await rQueue.text();
    assert.match(queueHtml, /bob@example\.com/);
    assert.match(queueHtml, /carol@example\.com/);
    const cookie = rQueue.headers.get('set-cookie').split(';')[0];

    // 4. Batch approve Bob & Carol in one POST
    const rBatch = await fetch(`${base}/admin/signups`, {
      method: 'POST',
      headers: { 'content-type': 'application/x-www-form-urlencoded', cookie },
      body: 'action=batchApprove&emails=bob%40example.com&emails=carol%40example.com',
    });
    assert.equal(rBatch.status, 200);
    assert.equal(approvals._state().items['bob@example.com'].status, 'approved');
    assert.equal(approvals._state().items['carol@example.com'].status, 'approved');
    assert.equal(sentEmails.length, 3);

    // 5. Direct invite a brand new email from the dashboard
    const rDirect = await fetch(`${base}/admin/signups`, {
      method: 'POST',
      headers: { 'content-type': 'application/x-www-form-urlencoded', cookie },
      body: 'action=directInvite&directEmail=dave%40example.com',
    });
    assert.equal(rDirect.status, 200);
    assert.equal(approvals._state().items['dave@example.com'].status, 'approved');
    assert.equal(sentEmails.length, 4);

    // 6. Alice opens /join/<token> and creates her account with ZERO tester code
    const joinTok = aliceState.joinToken;
    const rJoinPage = await fetch(`${base}/join/${joinTok}`);
    assert.equal(rJoinPage.status, 200);
    assert.match(await rJoinPage.text(), /alice@example\.com/);

    const rJoinPost = await fetch(`${base}/api/join`, {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify({
        token: joinTok,
        user: 'alice_pilot',
        name: 'Alice Nova',
        pass: 'SuperSecret123!',
      }),
    });
    assert.equal(rJoinPost.status, 200);
    const joinJson = await rJoinPost.json();
    assert.equal(joinJson.ok, true);
    assert.equal(joinJson.account.user, 'alice_pilot');
    assert.equal(approvals._state().items['alice@example.com'].status, 'joined');
    assert.equal(approvals._state().items['alice@example.com'].joinToken, undefined);

    // 7. Replaying the one-time token fails with 403
    const rReplay = await fetch(`${base}/api/join`, {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify({
        token: joinTok,
        user: 'alice_clone',
        name: 'Alice Clone',
        pass: 'SuperSecret123!',
      }),
    });
    assert.equal(rReplay.status, 403);

    // 8. Alice can immediately sign in via normal /api/account/login (Unity client endpoint!)
    const rLogin = await fetch(`${base}/api/account/login`, {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify({ user: 'alice_pilot', pass: 'SuperSecret123!' }),
    });
    assert.equal(rLogin.status, 200);
    const loginJson = await rLogin.json();
    assert.equal(loginJson.ok, true);
    assert.equal(loginJson.account.user, 'alice_pilot');

    // 9. ntfy push notification delivers title, actions, click link, and bearer token
    let ntfyCall = null;
    const ntfyItem = approvals.registerInterest({ email: 'ntfy-test@example.com' });
    const ntfyRes = await approvals.sendNtfySignupNotification(ntfyItem, 42, {
      url: 'https://ntfy.example.com/qub3-signups',
      token: 'tk_secret_123',
      baseUrl: base,
      fetchImpl: async (url, init) => {
        ntfyCall = { url, init };
        return { ok: true, status: 200 };
      },
    });
    assert.equal(ntfyRes.sent, true);
    assert.equal(ntfyCall.url, 'https://ntfy.example.com/qub3-signups');
    assert.equal(ntfyCall.init.method, 'POST');
    assert.equal(ntfyCall.init.headers.Authorization, 'Bearer tk_secret_123');
    assert.match(ntfyCall.init.headers.Click, /\/admin\/approve\?token=/);
    assert.match(ntfyCall.init.headers.Actions, /Approve Now/);
    assert.match(ntfyCall.init.headers.Actions, /\/admin\/signups\?k=/);
    assert.match(ntfyCall.init.body, /ntfy-test@example\.com/);

    // 10. Unity monitor snapshot includes OTA versions, MMO world, and pilot RPG stats
    const dlDir = path.join(dir, 'downloads');
    fs.mkdirSync(dlDir, { recursive: true });
    fs.writeFileSync(path.join(dlDir, 'native-latest.yml'), 'version: 0.1.0-testwin\n');
    fs.writeFileSync(path.join(dlDir, 'mac-latest.yml'), 'version: 0.1.0-testmac\n');
    const relFile = path.join(dir, 'release.json');
    fs.writeFileSync(relFile, JSON.stringify({ commit: 'abcdef1234567890', build: 'b1' }));
    const mon = require('../monitor.js').create({
      DB: {
        accounts: { yanni: { user: 'yanni', tester: 't1', testerLabel: 'Yanni', pilot: 'tok1' } },
        players: { tok1: { callsign: 'Yanni', playSec: 3600, rating: 1200, credits: 5000, lo: { hull: 'viper' } } },
      },
      ACC: { account: () => ({ user: 'yanni' }) },
      S: { HULLS: { viper: { name: 'Viper' } }, FISH: {}, levelOf: () => 1 },
      publicDir: path.join(__dirname, '..', 'public'),
      dataDir: dir,
      downloadsDir: dlDir,
      releaseFile: relFile,
      adminUsers: 'yanni',
      pidOf: t => 'pid_' + t,
      connections: () => [],
      getPilotMmo: () => ({
        level: 42,
        guildTag: 'QUB',
        archetype: 'Speedster',
        stats: { atk: 12, def: 8, dex: 15, agi: 22, mnd: 5 },
        healingLevel: 14,
        gearEquipped: 4,
        gearBag: 9,
        weapons: ['Scatter Flak', 'Nanite Repair Beam'],
      }),
      getMmoWorld: () => ({
        sectors: [{ id: 'hub', name: 'Central Hub', band: 'Safe Station', online: 2, bossActive: false }],
        wvw: { solaris: 120, obsidian: 95, objectives: [] },
        guilds: [{ id: 'g1', name: 'Cube Core', tag: 'QUB', members: 3 }],
        marketListings: 7,
        approvals: approvals.getSummary(),
        activeWorldBosses: 0,
      }),
    });
    try {
      const snap = await mon.snapshot();
      assert.equal(snap.engine.name, 'Unity Native');
      assert.equal(snap.engine.winVersion, '0.1.0-testwin');
      assert.equal(snap.engine.macVersion, '0.1.0-testmac');
      assert.equal(snap.engine.serverCommit, 'abcdef12');
      assert.equal(snap.summary.guilds, 1);
      assert.equal(snap.summary.marketListings, 7);
      assert.ok(snap.summary.pendingSignups >= 1);
      const yanniPilot = snap.testers.flatMap(t => t.pilots).find(p => p.name === 'Yanni');
      assert.ok(yanniPilot);
      assert.equal(yanniPilot.mmo.level, 42);
      assert.equal(yanniPilot.mmo.guildTag, 'QUB');
      assert.equal(yanniPilot.mmo.healingLevel, 14);
    } finally {
      mon.close();
    }
  } finally {
    srv.close();
    fs.rmSync(dir, { recursive: true, force: true });
  }
});
