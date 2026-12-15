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
const { WalDatabase } = require('./db.js');
const { GuildService } = require('./guilds.js');
const { WorldEventDirector } = require('./world-events.js');
const { createQuestEngine, DAILY_QUEST_POOL, WEEKLY_QUEST_POOL } = require('./quests.js');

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
const PLAY_PASS = 'qub3-mmo-int-pass';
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
  const tmpDir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-mmo-int-'));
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

test("MMO zero-dep integration: WalDatabase + GuildService + Wizard's Vault Quests + WorldEventDirector + server.js wiring", () => {
  const tmpDir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-mmo-unit-int-'));
  const walDir = path.join(tmpDir, 'mmo-wal');
  try {
    // Verify GW2 Wizard's Vault play-your-way quest pools
    const expectedKinds = ['event', 'fish', 'salvage', 'kill', 'race', 'mine'];
    for (const k of expectedKinds) {
      assert.ok(
        DAILY_QUEST_POOL.some(q => q.kind === k),
        `Daily pool should include kind "${k}"`,
      );
      assert.ok(
        WEEKLY_QUEST_POOL.some(q => q.kind === k),
        `Weekly pool should include kind "${k}"`,
      );
    }

    // Verify WalDatabase-backed GuildService + QuestEngine + WorldEventDirector integration
    const wallets = { pilotA: { credits: 2500, vault: { ferrite: 10 } }, pilotB: { credits: 0, vault: {} } };
    const db1 = new WalDatabase(walDir);
    const guilds1 = new GuildService(db1, {
      onSpendCredits: (pid, amt) => {
        if (!wallets[pid] || wallets[pid].credits < amt) return false;
        wallets[pid].credits -= amt;
        return true;
      },
      onGrantCredits: (pid, amt) => {
        wallets[pid].credits += amt;
        return true;
      },
      onTakeItem: (pid, item, qty) => {
        if ((wallets[pid].vault[item.itemId] || 0) < qty) return false;
        wallets[pid].vault[item.itemId] -= qty;
        return true;
      },
      onGiveItem: (pid, item, qty) => {
        wallets[pid].vault[item.itemId] = (wallets[pid].vault[item.itemId] || 0) + qty;
        return true;
      },
    });
    const quests1 = createQuestEngine({ db: db1 });
    const events = new WorldEventDirector({ autoSpawn: false });

    const g = guilds1.create('pilotA', 'AlphaAce', { name: 'Starlight Vanguard', tag: 'NOVA' });
    assert.equal(wallets.pilotA.credits, 1500);
    assert.equal(guilds1.formatCallsign('pilotA', 'AlphaAce'), '[NOVA] AlphaAce');

    guilds1.depositItem('pilotA', { itemId: 'ferrite', name: 'Ferrite', qty: 4 });
    assert.equal(wallets.pilotA.vault.ferrite, 6);

    const now = Date.UTC(2026, 11, 15, 12, 0, 0);
    const snap = quests1.buildClientSnapshot('pilotA', now);
    const firstDaily = snap.daily[0];
    quests1.recordProgress('pilotA', firstDaily.kind, firstDaily.target, now);
    const claimed = quests1.claimQuest('pilotA', firstDaily.id, now);
    assert.equal(claimed.ok, true);
    assert.ok(claimed.novaTokens >= 15);

    const spawned = events.spawnEvent('rich-vein-storm', 'haven', { communityGoal: 50 });
    assert.equal(spawned.ok, true);
    const contrib = events.recordContribution(spawned.event.id, 'pilotA', '[NOVA] AlphaAce', 50, { kind: 'mine' });
    assert.equal(contrib.ok, true);
    assert.equal(contrib.completed, true);
    const reward = events.claimReward(spawned.event.id, 'pilotA');
    assert.equal(reward.ok, true);
    assert.ok(reward.payout.credits > 0 && reward.payout.novaTokens > 0);
    quests1.grantTokens('pilotA', reward.payout.novaTokens);
    db1.close();

    // Reopen WalDatabase and confirm guilds + quests persisted cleanly
    const db2 = new WalDatabase(walDir);
    const guilds2 = new GuildService(db2);
    const quests2 = createQuestEngine({ db: db2 });
    assert.equal(guilds2.getGuild(g.id).tag, 'NOVA');
    assert.equal(quests2.buildClientSnapshot('pilotA', now).novaTokens, claimed.novaTokens + reward.payout.novaTokens);
    db2.close();

    // Verify server.js has all required MMO wiring points
    const serverSrc = fs.readFileSync(path.join(ROOT, 'server.js'), 'utf8');
    for (const marker of [
      "require('./mmo/db.js')",
      "require('./mmo/guilds.js')",
      "require('./mmo/world-events.js')",
      "require('./mmo/quests.js')",
      "m.t === 'guild'",
      "m.t === 'quest'",
      "m.t === 'worldEvent'",
      'mmoWorldEventTick()',
      'mmoRecordActivity(',
      'questEngine.activeModifiers(',
      'mmoDb.close()',
    ]) {
      assert.ok(serverSrc.includes(marker), `server.js should contain ${marker}`);
    }
  } finally {
    fs.rmSync(tmpDir, { recursive: true, force: true });
  }
});

test(
  'MMO server.js live WebSocket integration: welcome snapshots, Guilds, Quests, World Events, and WAL isolation',
  { skip: !hasServerDeps },
  async () => {
    const srv = await startServer();
    let cA = null;
    let cB = null;
    try {
      // 1. WAL directory is isolated inside QUB3_DATA_DIR
      assert.equal(fs.existsSync(path.join(srv.tmpDir, 'mmo-wal')), true, 'mmo-wal should exist in isolated data dir');

      // 2. Connect Pilot A and verify welcome pushes guild, quests, and worldEvent snapshots
      cA = await connectClient(srv.port);
      cA.send({ t: 'hello', token: 'tok_alpha_integration_1' });
      const wA = await cA.waitFor(m => m.t === 'welcome', 5000, 'welcome A');
      const gSnapA = await cA.waitFor(m => m.t === 'guild', 5000, 'initial guild A');
      const qSnapA = await cA.waitFor(m => m.t === 'quests', 5000, 'initial quests A');
      const eSnapA = await cA.waitFor(m => m.t === 'worldEvent', 5000, 'initial worldEvent A');

      assert.equal(gSnapA.guild, null);
      assert.equal(qSnapA.daily.length, 3);
      assert.equal(qSnapA.weekly.length, 2);
      const validKinds = new Set(['event', 'fish', 'salvage', 'kill', 'race', 'mine']);
      for (const q of [...qSnapA.daily, ...qSnapA.weekly]) {
        assert.ok(validKinds.has(q.kind), `Unexpected quest kind: ${q.kind}`);
      }
      assert.ok(eSnapA.sector, 'worldEvent snapshot should include sector');

      // Name Pilot A and Pilot B
      cA.send({ t: 'pname', callsign: 'AlphaAce' });
      await cA.waitFor(m => m.t === 'pname' && m.ok, 5000, 'pname A');

      cB = await connectClient(srv.port);
      cB.send({ t: 'hello', token: 'tok_bravo_integration_2' });
      const wB = await cB.waitFor(m => m.t === 'welcome', 5000, 'welcome B');
      await cB.waitFor(m => m.t === 'guild', 5000, 'initial guild B');
      await cB.waitFor(m => m.t === 'quests', 5000, 'initial quests B');
      await cB.waitFor(m => m.t === 'worldEvent', 5000, 'initial worldEvent B');

      cB.send({ t: 'pname', callsign: 'BravoWing' });
      await cB.waitFor(m => m.t === 'pname' && m.ok, 5000, 'pname B');

      // 3. Grant Pilot A 2500 credits via Admin API and found a Guild
      const crRes = await adminPost(srv.adminPort, '/credits', { who: wA.pid, add: 2500 });
      assert.equal(crRes.status, 200);
      assert.equal(crRes.body.credits, 2500);
      await cA.waitFor(m => m.t === 'prof' && m.prof.credits === 2500, 5000, 'prof 2500');

      cA.send({ t: 'guild', op: 'create', name: 'Starlight Vanguard', tag: 'NOVA', crestColor: '#ff00cc' });
      const gCreated = await cA.waitFor(m => m.t === 'guild' && m.op === 'create', 5000, 'guild create');
      assert.equal(gCreated.ok, true);
      assert.equal(gCreated.guild.tag, 'NOVA');
      assert.equal(gCreated.guild.name, 'Starlight Vanguard');
      const profAfterCreate = await cA.waitFor(m => m.t === 'prof' && m.prof.credits === 1500, 5000, 'prof 1500');
      assert.equal(profAfterCreate.prof.credits, 1500);

      // 4. Invite Pilot B, Pilot B accepts, promote Pilot B, deposit & withdraw guild vault credits
      cA.send({ t: 'guild', op: 'invite', targetPilotId: wB.pid });
      const invAck = await cA.waitFor(m => m.t === 'guild' && m.op === 'invite' && m.ok, 5000, 'guild invite');
      assert.equal(invAck.invite.guildTag, 'NOVA');

      const bInvSnap = await cB.waitFor(
        m => m.t === 'guild' && Array.isArray(m.invites) && m.invites.length === 1,
        5000,
        'B invite push',
      );
      assert.equal(bInvSnap.invites[0].guildId, gCreated.guild.id);

      cB.send({ t: 'guild', op: 'accept', guildId: gCreated.guild.id });
      const bJoined = await cB.waitFor(
        m => m.t === 'guild' && m.guild && m.guild.id === gCreated.guild.id,
        5000,
        'B joined',
      );
      assert.equal(bJoined.guild.roster.length, 2);

      cA.send({ t: 'guild', op: 'promote', targetPilotId: wB.pid });
      const bPromoted = await cB.waitFor(m => m.t === 'guild' && m.selfRank === 'officer', 5000, 'B promoted');
      assert.equal(bPromoted.selfRank, 'officer');

      cA.send({ t: 'guild', op: 'depositCredits', amount: 400 });
      await cA.waitFor(m => m.t === 'prof' && m.prof.credits === 1100, 5000, 'A prof 1100');
      const aVaultDep = await cA.waitFor(
        m => m.t === 'guild' && m.guild && m.guild.vault.credits === 400,
        5000,
        'guild vault 400',
      );
      assert.equal(aVaultDep.guild.vault.credits, 400);

      cB.send({ t: 'guild', op: 'withdrawCredits', amount: 150 });
      const bProfAfterW = await cB.waitFor(m => m.t === 'prof' && m.prof.credits === 150, 5000, 'B prof 150');
      assert.equal(bProfAfterW.prof.credits, 150);

      // 5. Guild Chat broadcasts to all online guild members
      cA.send({ t: 'guild', op: 'chat', text: 'Rally at Haven!' });
      const chatA = await cA.waitFor(m => m.t === 'guildChat' && m.msg.text === 'Rally at Haven!', 5000, 'guildChat A');
      const chatB = await cB.waitFor(m => m.t === 'guildChat' && m.msg.text === 'Rally at Haven!', 5000, 'guildChat B');
      assert.equal(chatA.tag, 'NOVA');
      assert.equal(chatB.msg.callsign, 'AlphaAce');

      // 6. Sector chat & ship info prefix callsign with [TAG]
      cA.send({ t: 'sector', name: 'hub' });
      const matchA = await cA.waitFor(m => m.t === 'match' && m.mode === 'hub', 5000, 'A hub match');
      const selfShipA = matchA.ships.find(s => s.id === matchA.you);
      assert.equal(selfShipA.name, '[NOVA] AlphaAce');

      cB.send({ t: 'sector', name: 'hub' });
      await cB.waitFor(m => m.t === 'match' && m.mode === 'hub', 5000, 'B hub match');

      cA.send({ t: 'chat', msg: 'Hello Hub!' });
      const hubChatB = await cB.waitFor(m => m.t === 'chat' && m.msg === 'Hello Hub!', 5000, 'hub chat B');
      assert.equal(hubChatB.from, '[NOVA] AlphaAce');

      // 7. Quest & malformed input resilience
      cA.send({ t: 'quest', op: 'claim', id: qSnapA.daily[0].id });
      const earlyClaim = await cA.waitFor(m => m.t === 'quests' && m.op === 'claim', 5000, 'early claim');
      assert.equal(earlyClaim.ok, false);
      assert.equal(earlyClaim.result.reason, 'not_completed');

      cA.send({ t: 'guild', op: 'depositCredits', amount: -50 });
      const badGuild = await cA.waitFor(
        m => m.t === 'guild' && m.op === 'depositCredits' && m.ok === false,
        5000,
        'bad guild op',
      );
      assert.equal(badGuild.error, 'INVALID_AMOUNT');

      // 8. Jumping through the Hub -> Haven gate triggers 1s WorldEventDirector tick to spawn a dynamic World Event
      cA.send({ t: 'tp', p: [0, 160, -2450] });
      await cA.waitFor(m => m.t === 'match' && m.mode === 'haven', 5000, 'A haven match');

      const spawnedEvt = await cA.waitFor(
        m => m.t === 'worldEvent' && m.event && m.event.sector === 'haven' && m.event.status === 'active',
        4000,
        'auto-spawned haven worldEvent',
      );
      assert.ok(['rich-vein-storm', 'cloud-migration'].includes(spawnedEvt.event.archetype));

      cA.send({ t: 'worldEvent', op: 'snapshot', sector: 'haven' });
      const evtSnap = await cA.waitFor(m => m.t === 'worldEvent' && m.op === 'snapshot', 5000, 'worldEvent snapshot');
      assert.equal(evtSnap.ok, true);
      assert.equal(evtSnap.activeCount, 1);
      assert.equal(evtSnap.event.id, spawnedEvt.event.id);
    } finally {
      if (cA) cA.close();
      if (cB) cB.close();
      await srv.stop();
    }
  },
);
