'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const http = require('node:http');
const net = require('node:net');
const crypto = require('node:crypto');
const { spawn } = require('node:child_process');

const { createContractBoard, HOUR_MS } = require('./contracts.js');
const galaxy = require('./galaxy.js');
const roles = require('./roles.js');
const socialHub = require('./social-hub.js');
const { WorldEventDirector } = require('./world-events.js');

let WebSocket = null;
let hasServerDeps = false;
try {
  WebSocket = require('ws');
  require.resolve('three');
  hasServerDeps = true;
} catch {
  hasServerDeps = false;
}

const ROOT = path.resolve(__dirname, '..');
const PLAY_PASS = 'qub3-mmo-wave2-pass';
const PLAY_COOKIE =
  'q3play=' + crypto.createHmac('sha256', PLAY_PASS).update('qub3-play-v1').digest('hex').slice(0, 40);

function getFreePort() {
  return new Promise((resolve, reject) => {
    const srv = net.createServer();
    srv.unref();
    srv.on('error', reject);
    srv.listen(0, '127.0.0.1', () => {
      const { port } = srv.address();
      srv.close(() => resolve(port));
    });
  });
}

function adminPost(adminPort, pathname, body) {
  return new Promise((resolve, reject) => {
    const data = JSON.stringify(body);
    const req = http.request(
      {
        hostname: '127.0.0.1',
        port: adminPort,
        path: pathname,
        method: 'POST',
        headers: { 'Content-Type': 'application/json', 'Content-Length': Buffer.byteLength(data) },
      },
      res => {
        let chunks = '';
        res.on('data', d => (chunks += d));
        res.on('end', () => {
          try {
            resolve({ status: res.statusCode, body: JSON.parse(chunks) });
          } catch {
            resolve({ status: res.statusCode, body: chunks });
          }
        });
      },
    );
    req.on('error', reject);
    req.write(data);
    req.end();
  });
}

function connectClient(port) {
  return new Promise((resolve, reject) => {
    const ws = new WebSocket(`ws://127.0.0.1:${port}/ws`, {
      headers: { Cookie: PLAY_COOKIE },
    });
    const queue = [];
    const waiters = [];

    ws.on('message', raw => {
      let msg;
      try {
        msg = JSON.parse(raw.toString('utf8'));
      } catch {
        return;
      }
      for (let i = 0; i < waiters.length; i++) {
        const w = waiters[i];
        if (w.pred(msg)) {
          waiters.splice(i, 1);
          clearTimeout(w.timer);
          w.resolve(msg);
          return;
        }
      }
      queue.push(msg);
    });

    const client = {
      ws,
      send(obj) {
        ws.send(JSON.stringify(obj));
      },
      waitFor(pred, timeoutMs = 5000, label = 'message') {
        const idx = queue.findIndex(pred);
        if (idx >= 0) {
          const [hit] = queue.splice(idx, 1);
          return Promise.resolve(hit);
        }
        return new Promise((res, rej) => {
          const timer = setTimeout(() => {
            const i = waiters.findIndex(w => w.resolve === res);
            if (i >= 0) waiters.splice(i, 1);
            rej(new Error(`Timed out waiting for ${label}`));
          }, timeoutMs);
          waiters.push({ pred, resolve: res, reject: rej, timer });
        });
      },
      close() {
        try {
          ws.close();
        } catch {}
      },
    };

    ws.once('open', () => resolve(client));
    ws.once('error', reject);
  });
}

async function startServer() {
  const tmpDir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-mmo-w2-'));
  const port = await getFreePort();
  const adminPort = await getFreePort();
  const dataFile = path.join(tmpDir, 'qub3.json');

  const child = spawn(process.execPath, [path.join(ROOT, 'server.js')], {
    cwd: ROOT,
    env: {
      ...process.env,
      PORT: String(port),
      HOST: '127.0.0.1',
      ADMIN_PORT: String(adminPort),
      QUB3_DATA: dataFile,
      QUB3_DATA_DIR: tmpDir,
      QUB3_ALLOW_FRESH: '1',
      QUB3_ACCOUNTS: 'off',
      QUB3_PLAY_PASS: PLAY_PASS,
      QUB3_TEST: '1',
      QUB3_EVENT_COOLDOWN_MS: '1000',
    },
    stdio: ['ignore', 'pipe', 'pipe'],
  });

  let logs = '';
  child.stdout.on('data', d => (logs += d.toString()));
  child.stderr.on('data', d => (logs += d.toString()));

  await new Promise((resolve, reject) => {
    const deadline = setTimeout(() => reject(new Error(`Server failed to start:\n${logs}`)), 15000);
    const check = d => {
      const s = d.toString();
      if (s.includes(`QUB3 server on 127.0.0.1:${port}`)) {
        clearTimeout(deadline);
        resolve();
      }
    };
    child.stdout.on('data', check);
    child.once('exit', code => {
      clearTimeout(deadline);
      reject(new Error(`Server exited early with code ${code}:\n${logs}`));
    });
  });

  return {
    port,
    adminPort,
    tmpDir,
    child,
    async stop() {
      if (!child.killed) {
        child.kill('SIGTERM');
        await new Promise(r => {
          const t = setTimeout(() => {
            try {
              child.kill('SIGKILL');
            } catch {}
            r();
          }, 2500);
          child.once('exit', () => {
            clearTimeout(t);
            r();
          });
        });
      }
      fs.rmSync(tmpDir, { recursive: true, force: true });
    },
  };
}

test('Wave 2.1 Contracts & Bounties: wallet escrow, NPC progress, hauling, bounty kill settlement, and expiry tick', () => {
  let now = Date.UTC(2026, 11, 15, 12, 0, 0);
  const players = {
    pilotA: { credits: 5000, vault: { ferrite: 50 } },
    pilotB: { credits: 1000, vault: { ferrite: 20 } },
    pilotC: { credits: 500, vault: {} },
  };
  let saveCalls = 0;
  const rewarded = [];

  const wallet = {
    debit(pid, amount) {
      const p = players[pid];
      if (!p || p.credits < amount) return { ok: false, error: 'Insufficient credits' };
      p.credits -= amount;
      saveCalls++;
      return { ok: true, balance: p.credits };
    },
    credit(pid, amount) {
      const p = players[pid];
      if (!p) return { ok: false, error: 'Pilot not found' };
      p.credits += amount;
      saveCalls++;
      return { ok: true, balance: p.credits };
    },
  };

  const board = createContractBoard({
    now: () => now,
    wallet,
    onRewardAwarded: (pid, payout) => rewarded.push({ pid, payout }),
  });

  // 1. Snapshot & NPC accept -> progress -> complete
  const snap = board.snapshotBoard('pilotA', now);
  assert.equal(snap.npcContracts.length, 6);
  const npc = snap.npcContracts[0];
  const acc = board.acceptNpcContract('pilotA', npc.id);
  assert.equal(acc.ok, true);

  const updates = board.recordPilotActivity('pilotA', {
    category: npc.category,
    target: npc.target,
    sector: npc.sector,
    amount: npc.qty,
  });
  assert.equal(updates.length, 1);
  assert.equal(updates[0].readyToComplete, true);

  const comp = board.completeNpcContract('pilotA', npc.id);
  assert.equal(comp.ok, true);
  assert.equal(players.pilotA.credits, 5000 + npc.rewards.credits);
  assert.equal(rewarded.length, 1);

  // Abandon another NPC contract
  const npc2 = snap.npcContracts[1];
  assert.equal(board.acceptNpcContract('pilotA', npc2.id).ok, true);
  assert.equal(board.abandonNpcContract('pilotA', npc2.id).ok, true);

  // 2. Hauling escrow -> accept -> complete & cancel
  const balBeforeHaul = players.pilotA.credits;
  const haul = board.postHaulingContract({
    posterId: 'pilotA',
    posterName: 'Alpha',
    item: 'ferrite',
    qty: 10,
    rewardCredits: 600,
    deadlineMs: HOUR_MS,
  });
  assert.equal(haul.ok, true);
  assert.equal(players.pilotA.credits, balBeforeHaul - 600);
  assert.equal(board.acceptHaulingContract('pilotA', haul.contract.id).ok, false); // anti-self-claim
  assert.equal(board.acceptHaulingContract('pilotB', haul.contract.id, 'Bravo').ok, true);
  const haulDone = board.completeHaulingContract('pilotB', haul.contract.id, { item: 'ferrite', qty: 10 });
  assert.equal(haulDone.ok, true);
  assert.equal(players.pilotB.credits, 1600);

  // 3. Player Bounty -> kill settlement & expiry refund
  const bty = board.postBounty({
    posterId: 'pilotA',
    posterName: 'Alpha',
    targetPilotId: 'pilotB',
    targetName: 'Bravo',
    rewardCredits: 1000,
    reason: 'Piracy',
    deadlineMs: HOUR_MS,
  });
  assert.equal(bty.ok, true);

  // Self-posted killer cannot claim their own bounty
  const selfKill = board.claimBountiesForKill('pilotA', 'Alpha', 'pilotB');
  assert.equal(selfKill.claimed.length, 0);
  assert.equal(selfKill.skipped.length, 1);

  // Third-party hunter claims the bounty on kill
  const huntKill = board.claimBountiesForKill('pilotC', 'Charlie', 'pilotB');
  assert.equal(huntKill.claimed.length, 1);
  assert.equal(huntKill.totalCredits, 1000);
  assert.equal(players.pilotC.credits, 1500);

  // Expired bounty refunds poster on tick()
  const balBeforeExp = players.pilotA.credits;
  const expBty = board.postBounty({
    posterId: 'pilotA',
    posterName: 'Alpha',
    targetPilotId: 'pilotB',
    targetName: 'Bravo',
    rewardCredits: 400,
    deadlineMs: 10 * 60 * 1000,
  });
  assert.equal(expBty.ok, true);
  assert.equal(players.pilotA.credits, balBeforeExp - 400);

  now += 2 * HOUR_MS;
  const tickRes = board.tick(now);
  assert.equal(tickRes.npcRotated, true);
  assert.ok(tickRes.expiredBounties.includes(expBty.bounty.id));
  assert.equal(players.pilotA.credits, balBeforeExp);
  assert.ok(saveCalls > 0);
});

test('Wave 2.2 Galaxy & Star Map: live pilot counts + WorldEventDirector global events snapshot', () => {
  const director = new WorldEventDirector({ autoSpawn: false });
  const spawned = director.spawnEvent('rich-vein-storm', 'haven', { communityGoal: 100 });
  assert.equal(spawned.ok, true);

  const globalSnap = director.snapshotGlobal();
  const mappedEvents = globalSnap.activeEvents.map(ev => ({
    id: ev.id,
    sector: ev.sector,
    type: ev.archetype,
    title: ev.name,
    endsAt: ev.endsAt,
  }));

  const snap = galaxy.starMapSnapshot({ hub: 4, haven: 3, drift: 2, foundry: 1 }, mappedEvents);
  assert.equal(snap.nodes.length, 7);
  assert.equal(snap.totals.totalPilots, 10);
  assert.equal(snap.totals.activeEventCount, 1);

  const havenNode = snap.nodes.find(n => n.id === 'haven');
  assert.equal(havenNode.pilots, 3);
  assert.equal(havenNode.events.length, 1);
  assert.equal(havenNode.events[0].type, 'rich-vein-storm');

  const safeRoute = galaxy.findRoute('hub', 'foundry', { avoidPvp: true });
  assert.equal(safeRoute.ok, true);
  assert.equal(safeRoute.crossesPvp, false);
});

test('Wave 2.3 Co-op Ship Roles & Fleet Auras: T2 hulls, support modules, and fleet_mining_link aura bonus', () => {
  assert.ok(roles.T2_HULLS.valkyrie_logi);
  assert.ok(roles.T2_HULLS.spectre_recon);
  assert.ok(roles.T2_HULLS.titan_barge);
  assert.ok(roles.SUPPORT_MODULES.fleet_mining_link);

  const ships = [
    {
      id: 1,
      alive: true,
      hp: 1450,
      pos: { x: 0, y: 0, z: 0 },
      hull: 'titan_barge',
      fleetId: 'party_1',
      team: 0,
      modules: ['fleet_mining_link'],
    },
    {
      id: 2,
      alive: true,
      hp: 500,
      pos: { x: 350, y: 0, z: 0 }, // Within Titan Barge's 300 + 80 = 380m radius
      hull: 'fighter',
      fleetId: 'party_1',
      team: 0,
      modules: [],
    },
    {
      id: 3,
      alive: true,
      hp: 500,
      pos: { x: 50, y: 0, z: 0 }, // Different fleet/team -> no aura
      hull: 'fighter',
      fleetId: 'party_2',
      team: 1,
      modules: [],
    },
  ];

  const auras = roles.computeFleetAuras(ships, { includeSelf: false });
  assert.equal(auras[1].miningMult, 1);
  assert.equal(auras[2].miningMult, 1.2);
  assert.equal(auras[2].fishingMult, 1.2);
  assert.equal(auras[3].miningMult, 1);
});

test('Wave 2.4 Living Social Hub 2.0: direct trade atomic swap, inspect card, and multi-channel chat router', () => {
  const tm = socialHub.createTradeManager();
  const pRes = tm.proposeTrade('pilotA', 'pilotB');
  assert.equal(pRes.ok, true);
  const tid = pRes.trade.id;

  assert.equal(tm.setOffer(tid, 'pilotA', { credits: 500, items: { ferrite: 5 } }).ok, true);
  assert.equal(tm.setOffer(tid, 'pilotB', { credits: 0, items: { qubite: 2 } }).ok, true);
  assert.equal(tm.toggleLock(tid, 'pilotA').locked, true);
  assert.equal(tm.toggleLock(tid, 'pilotB').locked, true);

  // Anti-scam: editing offer unlocks both pilots
  const editRes = tm.setOffer(tid, 'pilotA', { credits: 450, items: { ferrite: 5 } });
  assert.equal(editRes.ok, true);
  assert.equal(editRes.trade.sides.pilotA.locked, false);
  assert.equal(editRes.trade.sides.pilotB.locked, false);

  // Re-lock and confirm atomically
  tm.toggleLock(tid, 'pilotA');
  tm.toggleLock(tid, 'pilotB');
  const accounts = {
    pilotA: { credits: 1000, inventory: { ferrite: 10, qubite: 0 } },
    pilotB: { credits: 200, inventory: { ferrite: 0, qubite: 3 } },
  };
  const c1 = tm.confirmTrade(tid, 'pilotA', accounts);
  assert.equal(c1.ok, true);
  assert.equal(c1.executed, false);
  const c2 = tm.confirmTrade(tid, 'pilotB', accounts);
  assert.equal(c2.ok, true);
  assert.equal(c2.executed, true);
  assert.equal(accounts.pilotA.credits, 550);
  assert.equal(accounts.pilotB.credits, 650);
  assert.equal(accounts.pilotA.inventory.ferrite, 5);
  assert.equal(accounts.pilotA.inventory.qubite, 2);
  assert.equal(accounts.pilotB.inventory.ferrite, 5);
  assert.equal(accounts.pilotB.inventory.qubite, 1);

  // Inspect card strips sensitive fields
  const card = socialHub.buildInspectCard(
    {
      id: 'pilotA',
      callsign: 'AlphaAce',
      passwordHash: 'SECRET_HASH',
      email: 'secret@example.com',
      hull: 'titan_barge',
      role: 'industrial',
      hullTier: 2,
      skills: { mining: 25, salvage: 10, combat: 12, engineering: 8, fishing: 15, hauling: 20 },
      stats: { kills: 6, deaths: 2, minedCubes: 1200, fishCaught: 42, playHours: 14.5 },
    },
    'nova',
    [{ id: 'boon_1', name: 'Ore Rush', effect: '+10% mining', expiresAt: Date.now() + 60000 }],
  );
  assert.equal(card.displayName, '[NOVA] AlphaAce');
  assert.equal('passwordHash' in card, false);
  assert.equal('email' in card, false);
  assert.equal(card.stats.kdr, 3);
  assert.equal(card.skills.totalLevel, 90);

  // Multi-channel chat router
  const router = socialHub.createChatRouter();
  const t0 = 100000;
  const gMsg = router.sendMessage({
    channel: 'global',
    senderId: 'pilotA',
    senderName: 'Alpha',
    guildTag: 'NOVA',
    text: 'Hello galaxy!',
    now: t0,
  });
  assert.equal(gMsg.ok, true);
  assert.equal(gMsg.message.guildTag, 'NOVA');

  const sMsg = router.sendMessage({
    channel: 'sector',
    senderId: 'pilotA',
    senderName: 'Alpha',
    text: 'Ore up north',
    scopeId: 'haven',
    now: t0,
  });
  assert.equal(sMsg.ok, true);
  assert.equal(sMsg.message.scopeId, 'haven');

  const noScope = router.sendMessage({
    channel: 'guild',
    senderId: 'pilotA',
    senderName: 'Alpha',
    text: 'Test',
    now: t0,
  });
  assert.equal(noScope.ok, false);
  assert.equal(noScope.error, 'scope_required');

  const gChat = router.sendMessage({
    channel: 'guild',
    senderId: 'pilotA',
    senderName: 'Alpha',
    text: 'Guild rally',
    scopeId: 'g1',
    now: t0,
  });
  assert.equal(gChat.ok, true);

  const trChat = router.sendMessage({
    channel: 'trade',
    senderId: 'pilotA',
    senderName: 'Alpha',
    text: 'WTS Qubite',
    now: t0,
  });
  assert.equal(trChat.ok, true);
  const trSpam = router.sendMessage({
    channel: 'trade',
    senderId: 'pilotA',
    senderName: 'Alpha',
    text: 'Spam',
    now: t0 + 1000,
  });
  assert.equal(trSpam.ok, false);
  assert.equal(trSpam.error, 'rate_limited');
});

test('Wave 2 server.js static wiring verification', () => {
  const serverSrc = fs.readFileSync(path.join(ROOT, 'server.js'), 'utf8');
  for (const marker of [
    "require('./mmo/contracts.js')",
    "require('./mmo/galaxy.js')",
    "require('./mmo/roles.js')",
    "require('./mmo/social-hub.js')",
    'createContractBoard(',
    'socialHub.createTradeManager()',
    'socialHub.createChatRouter()',
    "m.t === 'contract'",
    "m.t === 'starmap'",
    "m.t === 'roles'",
    "m.t === 'directTrade'",
    "m.t === 'inspect'",
    "m.t === 'mmoChat'",
    'contractBoard.recordPilotActivity(',
    'contractBoard.claimBountiesForKill(',
    'contractBoard.tick()',
    'galaxy.starMapSnapshot(',
    'roles.computeFleetAuras(',
    'this.fleetAuraFor(',
    'socialHub.buildInspectCard(',
    'dockedAtHub(',
  ]) {
    assert.ok(serverSrc.includes(marker), `server.js should contain ${marker}`);
  }
});

test(
  'Wave 2 server.js live WebSocket integration: contracts, starmap, roles, directTrade, inspect, mmoChat',
  { skip: !hasServerDeps },
  async () => {
    const srv = await startServer();
    let cA = null;
    let cB = null;
    try {
      cA = await connectClient(srv.port);
      cA.send({ t: 'hello', token: 'tok_w2_alpha' });
      const wA = await cA.waitFor(m => m.t === 'welcome', 5000, 'welcome A');
      cA.send({ t: 'pname', callsign: 'WaveAlpha' });
      await cA.waitFor(m => m.t === 'pname' && m.ok, 5000, 'pname A');

      cB = await connectClient(srv.port);
      cB.send({ t: 'hello', token: 'tok_w2_bravo' });
      const wB = await cB.waitFor(m => m.t === 'welcome', 5000, 'welcome B');
      cB.send({ t: 'pname', callsign: 'WaveBravo' });
      await cB.waitFor(m => m.t === 'pname' && m.ok, 5000, 'pname B');

      await adminPost(srv.adminPort, '/credits', { who: wA.pid, add: 3000 });
      await cA.waitFor(m => m.t === 'prof' && m.prof.credits === 3000, 5000, 'A prof 3000');

      // 1. Contracts: snapshot, accept, abandon, postHaul, postBounty, cancel
      cA.send({ t: 'contract', op: 'snapshot' });
      const cSnap = await cA.waitFor(m => m.t === 'contracts' && m.op === 'snapshot', 5000, 'contracts snapshot');
      assert.equal(cSnap.ok, true);
      assert.equal(cSnap.npcContracts.length, 6);

      const npcId = cSnap.npcContracts[0].id;
      cA.send({ t: 'contract', op: 'accept', id: npcId });
      const cAcc = await cA.waitFor(m => m.t === 'contracts' && m.op === 'accept', 5000, 'contract accept');
      assert.equal(cAcc.ok, true);

      cA.send({ t: 'contract', op: 'abandon', id: npcId });
      const cAb = await cA.waitFor(m => m.t === 'contracts' && m.op === 'abandon', 5000, 'contract abandon');
      assert.equal(cAb.ok, true);

      cA.send({ t: 'contract', op: 'postHaul', item: 'ferrite', qty: 10, rewardCredits: 500 });
      const cHaul = await cA.waitFor(m => m.t === 'contracts' && m.op === 'postHaul', 5000, 'postHaul');
      assert.equal(cHaul.ok, true);
      const haulId = cHaul.result.contract.id;

      cA.send({ t: 'contract', op: 'cancel', id: haulId });
      const cCancelHaul = await cA.waitFor(m => m.t === 'contracts' && m.op === 'cancel', 5000, 'cancel haul');
      assert.equal(cCancelHaul.ok, true);

      cA.send({ t: 'contract', op: 'postBounty', targetPilotId: wB.pid, rewardCredits: 400, reason: 'Test bounty' });
      const cBty = await cA.waitFor(m => m.t === 'contracts' && m.op === 'postBounty', 5000, 'postBounty');
      assert.equal(cBty.ok, true);

      // 2. Starmap
      cA.send({ t: 'starmap' });
      const sm = await cA.waitFor(m => m.t === 'starmap', 5000, 'starmap');
      assert.equal(sm.ok, true);
      assert.equal(sm.nodes.length, 7);

      // 3. Roles
      cA.send({ t: 'roles', op: 'snapshot' });
      const rl = await cA.waitFor(m => m.t === 'roles', 5000, 'roles');
      assert.equal(rl.ok, true);
      assert.ok(rl.hulls.valkyrie_logi);
      assert.ok(rl.modules.fleet_mining_link);

      // 4. Inspect
      cA.send({ t: 'inspect', pid: wB.pid });
      const insp = await cA.waitFor(m => m.t === 'inspect', 5000, 'inspect');
      assert.equal(insp.ok, true);
      assert.equal(insp.card.callsign, 'WaveBravo');

      // 5. Multi-channel chat (global)
      cA.send({ t: 'mmoChat', channel: 'global', text: 'Wave 2 live!' });
      const chatB = await cB.waitFor(m => m.t === 'mmoChat' && m.channel === 'global', 5000, 'mmoChat global');
      assert.equal(chatB.message.text, 'Wave 2 live!');

      // 6. Direct trade requires Hub docking (should refuse when not docked)
      cA.send({ t: 'directTrade', op: 'propose', targetPilotId: wB.pid });
      const notDocked = await cA.waitFor(
        m => m.t === 'directTrade' && m.op === 'propose',
        5000,
        'directTrade not docked',
      );
      assert.equal(notDocked.ok, false);
      assert.equal(notDocked.error, 'NOT_DOCKED_AT_HUB');
    } finally {
      if (cA) cA.close();
      if (cB) cB.close();
      await srv.stop();
    }
  },
);
