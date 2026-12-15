'use strict';

const { describe, it, beforeEach, afterEach } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('fs');
const os = require('os');
const path = require('path');

const { WalDatabase, DEFAULT_TABLES } = require('./db.js');
const { GuildService, GuildError, RANKS, MAX_LEDGER_ENTRIES, MAX_CHAT_MESSAGES } = require('./guilds.js');

function makeTempDir(prefix) {
  return fs.mkdtempSync(path.join(os.tmpdir(), prefix));
}

describe('WalDatabase (mmo/db.js)', () => {
  let tmpDir;
  let db;

  beforeEach(() => {
    tmpDir = makeTempDir('qub3-wal-');
    db = new WalDatabase(tmpDir, { autoCompactEvery: 0 });
  });

  afterEach(() => {
    if (db) {
      db.close();
      db = null;
    }
    fs.rmSync(tmpDir, { recursive: true, force: true });
  });

  it('initializes all default named tables and supports CRUD with clone isolation', () => {
    for (const name of DEFAULT_TABLES) {
      assert.deepEqual(db.all(name), {});
    }

    const row = { title: 'Deep Core Mining', reward: 500, nested: { tier: 2 } };
    db.set('quests', 'q1', row);

    // Mutating original object or returned copy must not corrupt stored state.
    row.nested.tier = 99;
    const fetched = db.get('quests', 'q1');
    assert.equal(fetched.nested.tier, 2);
    fetched.nested.tier = 123;
    assert.equal(db.get('quests', 'q1').nested.tier, 2);

    assert.equal(db.has('quests', 'q1'), true);
    assert.equal(db.del('quests', 'q1'), true);
    assert.equal(db.has('quests', 'q1'), false);
    assert.equal(db.get('quests', 'q1'), null);
  });

  it('commits atomic multi-table transactions and rolls back completely on throw', () => {
    db.set('meta', 'version', { v: 1 });
    const walBefore = fs.readFileSync(path.join(tmpDir, 'db.wal'), 'utf8');

    assert.throws(() => {
      db.transaction(tx => {
        tx.set('meta', 'version', { v: 2 });
        tx.set('contracts', 'c1', { reward: 1000 });
        tx.appendLedger('pilot_1', 'contract_create', { id: 'c1' });
        throw new Error('simulated failure mid-tx');
      });
    }, /simulated failure mid-tx/);

    // In-memory state reverted.
    assert.deepEqual(db.get('meta', 'version'), { v: 1 });
    assert.equal(db.get('contracts', 'c1'), null);
    assert.equal(db.count('ledgers'), 0);

    // Nothing written to WAL.
    const walAfter = fs.readFileSync(path.join(tmpDir, 'db.wal'), 'utf8');
    assert.equal(walAfter, walBefore);

    // Committed transaction persists all writes together.
    db.transaction(tx => {
      tx.set('meta', 'version', { v: 3 });
      tx.set('events', 'e1', { active: true });
      tx.appendLedger('pilot_1', 'event_start', { id: 'e1' });
    });

    assert.deepEqual(db.get('meta', 'version'), { v: 3 });
    assert.deepEqual(db.get('events', 'e1'), { active: true });
    assert.equal(db.count('ledgers'), 1);
  });

  it('recovers committed state from WAL after crash and discards corrupted trailing line', () => {
    db.set('guilds', 'g1', { id: 'g1', name: 'Starlight' });
    db.set('contracts', 'c1', { id: 'c1', status: 'open' });
    db.appendLedger('pilot_a', 'test_event', { amount: 42 });
    db.close();
    db = null;

    // Simulate power loss mid-write at the end of db.wal.
    const walPath = path.join(tmpDir, 'db.wal');
    fs.appendFileSync(walPath, '{"seq":999,"ts":123,"ops":[{"op":"set","table":"guilds","key":"bad"', 'utf8');

    db = new WalDatabase(tmpDir, { autoCompactEvery: 0 });
    assert.equal(db.recoveryStats.replayedEntries, 3);
    assert.equal(db.recoveryStats.corruptedLines, 1);
    assert.ok(db.recoveryStats.truncatedBytes > 0);
    assert.deepEqual(db.get('guilds', 'g1'), { id: 'g1', name: 'Starlight' });
    assert.deepEqual(db.get('contracts', 'c1'), { id: 'c1', status: 'open' });
    assert.equal(db.get('guilds', 'bad'), null);
    assert.equal(db.queryLedgers({ pilotId: 'pilot_a' }).length, 1);

    // Subsequent writes after recovery must persist cleanly across another restart.
    db.set('guilds', 'g2', { id: 'g2', name: 'Nova' });
    db.close();
    db = new WalDatabase(tmpDir, { autoCompactEvery: 0 });
    assert.equal(db.recoveryStats.corruptedLines, 0);
    assert.deepEqual(db.get('guilds', 'g2'), { id: 'g2', name: 'Nova' });
  });

  it('checkpoints atomically with compact() and replays subsequent WAL entries on restart', () => {
    db.set('quests', 'q1', { progress: 1 });
    db.set('quests', 'q2', { progress: 2 });
    db.del('quests', 'q1');

    const cp = db.compact();
    assert.equal(cp.seq, 3);
    assert.equal(fs.existsSync(path.join(tmpDir, 'snapshot.json')), true);
    assert.equal(fs.statSync(path.join(tmpDir, 'db.wal')).size, 0);

    // Add more WAL writes after compaction.
    db.set('quests', 'q3', { progress: 3 });
    db.close();

    db = new WalDatabase(tmpDir, { autoCompactEvery: 0 });
    assert.equal(db.recoveryStats.loadedSnapshot, true);
    assert.equal(db.recoveryStats.snapshotSeq, 3);
    assert.equal(db.recoveryStats.replayedEntries, 1);
    assert.equal(db.get('quests', 'q1'), null);
    assert.deepEqual(db.get('quests', 'q2'), { progress: 2 });
    assert.deepEqual(db.get('quests', 'q3'), { progress: 3 });
  });

  it('appendLedger and queryLedgers filter by pilotId, kind, and limit', () => {
    db.appendLedger('p1', 'deposit', { credits: 100 });
    db.appendLedger('p2', 'withdraw', { credits: 50 });
    db.appendLedger('p1', 'withdraw', { credits: 25 });

    const p1All = db.queryLedgers({ pilotId: 'p1' });
    assert.equal(p1All.length, 2);
    const p1Withdraw = db.queryLedgers({ pilotId: 'p1', kind: 'withdraw' });
    assert.equal(p1Withdraw.length, 1);
    assert.deepEqual(p1Withdraw[0].detail, { credits: 25 });
    assert.equal(db.queryLedgers({ limit: 2 }).length, 2);
  });
});

describe('GuildService (mmo/guilds.js)', () => {
  let tmpDir;
  let db;
  let wallets;
  let guilds;

  beforeEach(() => {
    tmpDir = makeTempDir('qub3-guilds-');
    db = new WalDatabase(tmpDir, { autoCompactEvery: 0 });
    wallets = {
      p_leader: 5000,
      p_officer: 2000,
      p_member: 1500,
      p_broke: 100,
    };
    guilds = new GuildService(db, {
      foundingCost: 1000,
      onSpendCredits(pilotId, amount) {
        const bal = wallets[pilotId] || 0;
        if (bal < amount) return false;
        wallets[pilotId] = bal - amount;
        return true;
      },
      onGrantCredits(pilotId, amount) {
        wallets[pilotId] = (wallets[pilotId] || 0) + amount;
      },
    });
  });

  afterEach(() => {
    if (db) {
      db.close();
      db = null;
    }
    fs.rmSync(tmpDir, { recursive: true, force: true });
  });

  it('validates guild creation parameters, founding cost, and uniqueness', () => {
    // Invalid name (too short / too long)
    assert.throws(
      () => guilds.create('p_leader', 'Ace', { name: 'AB', tag: 'ACE' }),
      e => e instanceof GuildError && e.code === 'INVALID_NAME',
    );
    assert.throws(
      () => guilds.create('p_leader', 'Ace', { name: 'A'.repeat(25), tag: 'ACE' }),
      e => e instanceof GuildError && e.code === 'INVALID_NAME',
    );

    // Invalid tag
    assert.throws(
      () => guilds.create('p_leader', 'Ace', { name: 'Star Guild', tag: 'A' }),
      e => e instanceof GuildError && e.code === 'INVALID_TAG',
    );
    assert.throws(
      () => guilds.create('p_leader', 'Ace', { name: 'Star Guild', tag: 'TOOLONG' }),
      e => e instanceof GuildError && e.code === 'INVALID_TAG',
    );
    assert.throws(
      () => guilds.create('p_leader', 'Ace', { name: 'Star Guild', tag: 'A-B' }),
      e => e instanceof GuildError && e.code === 'INVALID_TAG',
    );

    // Invalid crest hex color
    assert.throws(
      () => guilds.create('p_leader', 'Ace', { name: 'Star Guild', tag: 'STAR', crestColor: 'red' }),
      e => e instanceof GuildError && e.code === 'INVALID_CREST',
    );

    // Insufficient credits
    assert.throws(
      () => guilds.create('p_broke', 'Broke', { name: 'Broke Guild', tag: 'BRK' }),
      e => e instanceof GuildError && e.code === 'INSUFFICIENT_FUNDS',
    );

    // Valid creation deducts foundingCost
    const g = guilds.create('p_leader', 'Ace', {
      name: 'Vanguard Guild',
      tag: 'vgd',
      crestColor: '#FFAA00',
    });
    assert.equal(g.name, 'Vanguard Guild');
    assert.equal(g.tag, 'VGD');
    assert.equal(g.crestColor, '#ffaa00');
    assert.equal(g.members.p_leader.rank, RANKS.LEADER);
    assert.equal(wallets.p_leader, 4000);

    // Duplicate name or tag rejected
    assert.throws(
      () => guilds.create('p_officer', 'Bravo', { name: 'vanguard guild', tag: 'NEW' }),
      e => e instanceof GuildError && e.code === 'NAME_TAKEN',
    );
    assert.throws(
      () => guilds.create('p_officer', 'Bravo', { name: 'Other Guild', tag: 'VGD' }),
      e => e instanceof GuildError && e.code === 'TAG_TAKEN',
    );
    assert.throws(
      () => guilds.create('p_leader', 'Ace', { name: 'Second Guild', tag: 'SEC' }),
      e => e instanceof GuildError && e.code === 'ALREADY_IN_GUILD',
    );
  });

  it('handles full lifecycle: invite, decline, accept, promote, demote, kick, setMotd, leave, disband', () => {
    const g = guilds.create('p_leader', 'Ace', { name: 'Solar Guild', tag: 'SOL' });

    // Invite & decline
    guilds.invite('p_leader', 'p_member', 'Charlie');
    assert.equal(guilds.listInvites('p_member').length, 1);
    guilds.decline('p_member', g.id);
    assert.equal(guilds.listInvites('p_member').length, 0);

    // Re-invite & accept
    guilds.invite('p_leader', 'p_officer', 'Bravo');
    guilds.accept('p_officer', g.id, 'Bravo');
    guilds.invite('p_leader', 'p_member', 'Charlie');
    guilds.accept('p_member', g.id, 'Charlie');

    // Member cannot invite, kick, promote, setMotd, or disband
    assert.throws(
      () => guilds.invite('p_member', 'p_broke', 'Delta'),
      e => e.code === 'FORBIDDEN',
    );
    assert.throws(
      () => guilds.setMotd('p_member', 'nope'),
      e => e.code === 'FORBIDDEN',
    );
    assert.throws(
      () => guilds.kick('p_member', 'p_officer'),
      e => e.code === 'FORBIDDEN',
    );
    assert.throws(
      () => guilds.promote('p_member', 'p_officer'),
      e => e.code === 'FORBIDDEN',
    );
    assert.throws(
      () => guilds.disband('p_member'),
      e => e.code === 'FORBIDDEN',
    );

    // Leader promotes p_officer to officer
    guilds.promote('p_leader', 'p_officer');
    assert.equal(guilds.getGuild(g.id).members.p_officer.rank, RANKS.OFFICER);

    // Officer can setMotd, invite, and kick member, but cannot kick leader or promote/demote/disband
    guilds.setMotd('p_officer', 'Fly safe pilots!');
    assert.equal(guilds.getGuild(g.id).motd, 'Fly safe pilots!');
    assert.throws(
      () => guilds.kick('p_officer', 'p_leader'),
      e => e.code === 'FORBIDDEN',
    );
    assert.throws(
      () => guilds.demote('p_officer', 'p_officer'),
      e => e.code === 'FORBIDDEN',
    );
    guilds.kick('p_officer', 'p_member');
    assert.equal(guilds.getGuildByPilot('p_member'), null);

    // Leader demotes p_officer back to member, then p_officer leaves
    guilds.demote('p_leader', 'p_officer');
    assert.equal(guilds.getGuild(g.id).members.p_officer.rank, RANKS.MEMBER);

    // Leader cannot leave while other members remain
    assert.throws(
      () => guilds.leave('p_leader'),
      e => e.code === 'LEADER_MUST_TRANSFER_OR_DISBAND',
    );

    guilds.leave('p_officer');
    assert.equal(guilds.getGuildByPilot('p_officer'), null);

    // Disband removes guild completely
    const res = guilds.disband('p_leader');
    assert.equal(res.disbanded, true);
    assert.equal(guilds.getGuild(g.id), null);
    assert.equal(guilds.memberTag('p_leader'), '');
  });

  it('enforces shared vault permissions, item stacking, and 50-entry ledger cap', () => {
    const g = guilds.create('p_leader', 'Ace', { name: 'Vault Keepers', tag: 'VLT' });
    guilds.invite('p_leader', 'p_officer', 'Bravo');
    guilds.accept('p_officer', g.id, 'Bravo');
    guilds.promote('p_leader', 'p_officer');
    guilds.invite('p_leader', 'p_member', 'Charlie');
    guilds.accept('p_member', g.id, 'Charlie');

    // Any member can deposit credits and items
    guilds.depositCredits('p_member', 500);
    assert.equal(wallets.p_member, 1000);
    assert.equal(guilds.getGuild(g.id).vault.credits, 500);

    guilds.depositItem('p_member', { itemId: 'ore_titan', name: 'Titanium Ore', kind: 'ore', qty: 10 });
    guilds.depositItem('p_officer', { itemId: 'ore_titan', name: 'Titanium Ore', kind: 'ore', qty: 5 });
    assert.equal(guilds.getGuild(g.id).vault.items.length, 1);
    assert.equal(guilds.getGuild(g.id).vault.items[0].qty, 15);

    // Member cannot withdraw credits or items
    assert.throws(
      () => guilds.withdrawCredits('p_member', 100),
      e => e.code === 'FORBIDDEN',
    );
    assert.throws(
      () => guilds.withdrawItem('p_member', 'ore_titan', 2),
      e => e.code === 'FORBIDDEN',
    );

    // Officer can withdraw credits and items
    guilds.withdrawCredits('p_officer', 200);
    assert.equal(wallets.p_officer, 2200);
    assert.equal(guilds.getGuild(g.id).vault.credits, 300);

    guilds.withdrawItem('p_officer', 'ore_titan', 10);
    assert.equal(guilds.getGuild(g.id).vault.items[0].qty, 5);
    guilds.withdrawItem('p_leader', 'ore_titan', 5);
    assert.equal(guilds.getGuild(g.id).vault.items.length, 0);

    // Over-withdrawal rejected
    assert.throws(
      () => guilds.withdrawCredits('p_leader', 9999),
      e => e.code === 'VAULT_INSUFFICIENT_CREDITS',
    );
    assert.throws(
      () => guilds.withdrawItem('p_leader', 'ore_titan', 1),
      e => e.code === 'VAULT_INSUFFICIENT_ITEMS',
    );

    // Ledger caps at last 50 entries
    for (let i = 0; i < 60; i++) {
      guilds.depositCredits('p_leader', 1);
    }
    const ledger = guilds.getGuild(g.id).vault.ledger;
    assert.equal(ledger.length, MAX_LEDGER_ENTRIES);
  });

  it('buffers last 40 guild chat messages, builds publicSummary/memberTag, and persists across restart', () => {
    const g = guilds.create('p_leader', 'Ace', { name: 'Orbit Guild', tag: 'ORB', crestColor: '#22c55e' });

    for (let i = 1; i <= 50; i++) {
      guilds.postChat('p_leader', `Message #${i}`);
    }
    const chat = guilds.getChat('p_leader');
    assert.equal(chat.length, MAX_CHAT_MESSAGES);
    assert.equal(chat[0].text, 'Message #11');
    assert.equal(chat[chat.length - 1].text, 'Message #50');

    // Non-member cannot post chat
    assert.throws(
      () => guilds.postChat('p_member', 'sneak in'),
      e => e.code === 'NOT_IN_GUILD',
    );

    // publicSummary & memberTag & client snapshot
    const pub = guilds.publicSummary(g.id);
    assert.equal(pub.name, 'Orbit Guild');
    assert.equal(pub.tag, 'ORB');
    assert.equal(pub.memberCount, 1);
    assert.equal(pub.vault, undefined);
    assert.equal(pub.chat, undefined);

    assert.equal(guilds.memberTag('p_leader'), '[ORB]');
    assert.equal(guilds.formatCallsign('p_leader', 'Ace'), '[ORB] Ace');
    assert.equal(guilds.memberTag('p_member'), '');
    assert.equal(guilds.formatCallsign('p_member', 'Charlie'), 'Charlie');

    const snap = guilds.getClientSnapshot('p_leader');
    assert.equal(snap.selfRank, RANKS.LEADER);
    assert.equal(snap.guild.roster.length, 1);
    assert.equal(snap.guild.chat.length, MAX_CHAT_MESSAGES);

    // Restart WAL DB and verify full guild persistence
    db.close();
    db = new WalDatabase(tmpDir, { autoCompactEvery: 0 });
    const guildsReloaded = new GuildService(db);
    assert.equal(guildsReloaded.memberTag('p_leader'), '[ORB]');
    assert.equal(guildsReloaded.getChat('p_leader').length, MAX_CHAT_MESSAGES);
    assert.equal(guildsReloaded.publicSummary(g.id).crestColor, '#22c55e');
  });
});
