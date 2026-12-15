'use strict';

const crypto = require('crypto');

const RANKS = Object.freeze({
  LEADER: 'leader',
  OFFICER: 'officer',
  MEMBER: 'member',
});

const RANK_WEIGHT = Object.freeze({
  member: 1,
  officer: 2,
  leader: 3,
});

const NAME_MIN = 3;
const NAME_MAX = 24;
const TAG_REGEX = /^[A-Z0-9]{2,5}$/;
const HEX_COLOR_REGEX = /^#[0-9a-fA-F]{6}$/;
const DEFAULT_CREST_COLOR = '#38bdf8';
const MAX_MOTD_LENGTH = 240;
const MAX_CHAT_LENGTH = 300;
const MAX_LEDGER_ENTRIES = 50;
const MAX_CHAT_MESSAGES = 40;
const DEFAULT_FOUNDING_COST = 1000;
const DEFAULT_MAX_MEMBERS = 50;
const DEFAULT_MAX_VAULT_SLOTS = 60;
const DEFAULT_INVITE_TTL_MS = 7 * 24 * 60 * 60 * 1000;

class GuildError extends Error {
  constructor(code, message) {
    super(message || code);
    this.name = 'GuildError';
    this.code = code;
  }
}

function makeId(prefix) {
  return `${prefix}_${Date.now().toString(36)}_${crypto.randomBytes(4).toString('hex')}`;
}

function sanitizeText(raw, maxLen) {
  if (typeof raw !== 'string') return '';
  return raw
    .replace(/[\x00-\x1f\x7f]/g, ' ')
    .trim()
    .slice(0, maxLen);
}

function validateGuildName(raw) {
  if (typeof raw !== 'string') {
    throw new GuildError('INVALID_NAME', 'Guild name must be a string');
  }
  const name = raw
    .replace(/[\x00-\x1f\x7f]/g, '')
    .replace(/\s+/g, ' ')
    .trim();
  if (name.length < NAME_MIN || name.length > NAME_MAX) {
    throw new GuildError('INVALID_NAME', `Guild name must be ${NAME_MIN} to ${NAME_MAX} characters`);
  }
  return name;
}

function validateGuildTag(raw) {
  if (typeof raw !== 'string') {
    throw new GuildError('INVALID_TAG', 'Guild tag must be a string');
  }
  const tag = raw.trim().toUpperCase();
  if (!TAG_REGEX.test(tag)) {
    throw new GuildError('INVALID_TAG', 'Guild tag must be 2 to 5 uppercase alphanumeric characters');
  }
  return tag;
}

function validateCrestColor(raw) {
  if (raw === undefined || raw === null || raw === '') {
    return DEFAULT_CREST_COLOR;
  }
  if (typeof raw !== 'string' || !HEX_COLOR_REGEX.test(raw.trim())) {
    throw new GuildError('INVALID_CREST', 'Guild crest color must be a #RRGGBB hex string');
  }
  return raw.trim().toLowerCase();
}

function assertPositiveInt(value, code, label) {
  if (typeof value !== 'number' || !Number.isInteger(value) || value <= 0) {
    throw new GuildError(code, `${label} must be a positive integer`);
  }
}

function isOfficerOrLeader(rank) {
  return rank === RANKS.LEADER || rank === RANKS.OFFICER;
}

class GuildService {
  constructor(db, options = {}) {
    if (!db || typeof db.transaction !== 'function') {
      throw new Error('GuildService requires a WalDatabase instance');
    }
    this.db = db;
    this.foundingCost =
      typeof options.foundingCost === 'number' ? Math.max(0, Math.floor(options.foundingCost)) : DEFAULT_FOUNDING_COST;
    this.maxMembers =
      typeof options.maxMembers === 'number' ? Math.max(2, Math.floor(options.maxMembers)) : DEFAULT_MAX_MEMBERS;
    this.maxVaultSlots =
      typeof options.maxVaultSlots === 'number'
        ? Math.max(1, Math.floor(options.maxVaultSlots))
        : DEFAULT_MAX_VAULT_SLOTS;
    this.maxLedgerEntries =
      typeof options.maxLedgerEntries === 'number'
        ? Math.max(1, Math.floor(options.maxLedgerEntries))
        : MAX_LEDGER_ENTRIES;
    this.maxChatMessages =
      typeof options.maxChatMessages === 'number'
        ? Math.max(1, Math.floor(options.maxChatMessages))
        : MAX_CHAT_MESSAGES;
    this.inviteTtlMs =
      typeof options.inviteTtlMs === 'number' ? Math.max(1000, Math.floor(options.inviteTtlMs)) : DEFAULT_INVITE_TTL_MS;

    // Optional economy / inventory integration hooks (pure callbacks; no external coupling).
    this.onSpendCredits = typeof options.onSpendCredits === 'function' ? options.onSpendCredits : null;
    this.onGrantCredits = typeof options.onGrantCredits === 'function' ? options.onGrantCredits : null;
    this.onTakeItem = typeof options.onTakeItem === 'function' ? options.onTakeItem : null;
    this.onGiveItem = typeof options.onGiveItem === 'function' ? options.onGiveItem : null;
  }

  _allGuilds(tx = this.db) {
    return tx.values('guilds');
  }

  _findGuildByPilot(pilotId, tx = this.db) {
    const pid = String(pilotId);
    const guilds = this._allGuilds(tx);
    for (const guild of guilds) {
      if (guild && guild.members && Object.prototype.hasOwnProperty.call(guild.members, pid)) {
        return guild;
      }
    }
    return null;
  }

  _requireGuildAndMember(pilotId, tx = this.db) {
    const pid = String(pilotId);
    const guild = this._findGuildByPilot(pid, tx);
    if (!guild) {
      throw new GuildError('NOT_IN_GUILD', 'Pilot is not a member of any guild');
    }
    const member = guild.members[pid];
    return { guild, member, pid };
  }

  _pushVaultLedger(guild, entry) {
    if (!Array.isArray(guild.vault.ledger)) {
      guild.vault.ledger = [];
    }
    guild.vault.ledger.push(entry);
    if (guild.vault.ledger.length > this.maxLedgerEntries) {
      guild.vault.ledger = guild.vault.ledger.slice(-this.maxLedgerEntries);
    }
  }

  _pruneExpiredInvites(guild, now) {
    if (!guild.invites || typeof guild.invites !== 'object') {
      guild.invites = {};
      return;
    }
    for (const pid of Object.keys(guild.invites)) {
      const inv = guild.invites[pid];
      if (!inv || (typeof inv.expiresAt === 'number' && inv.expiresAt <= now)) {
        delete guild.invites[pid];
      }
    }
  }

  // --- Core Guild Actions ---

  create(pilotId, callsign, params = {}) {
    const pid = String(pilotId || '').trim();
    if (!pid) {
      throw new GuildError('INVALID_PILOT', 'Pilot ID is required');
    }
    const safeCallsign = sanitizeText(callsign || pid, 32) || pid;
    const name = validateGuildName(params.name);
    const tag = validateGuildTag(params.tag);
    const crestColor = validateCrestColor(params.crestColor !== undefined ? params.crestColor : params.crest);
    const motd = sanitizeText(params.motd || '', MAX_MOTD_LENGTH);
    const cost =
      typeof params.foundingCost === 'number' ? Math.max(0, Math.floor(params.foundingCost)) : this.foundingCost;

    return this.db.transaction(tx => {
      if (this._findGuildByPilot(pid, tx)) {
        throw new GuildError('ALREADY_IN_GUILD', 'Pilot is already in a guild');
      }

      const existing = this._allGuilds(tx);
      const lowerName = name.toLowerCase();
      for (const g of existing) {
        if (g.name.toLowerCase() === lowerName) {
          throw new GuildError('NAME_TAKEN', `Guild name "${name}" is already taken`);
        }
        if (g.tag === tag) {
          throw new GuildError('TAG_TAKEN', `Guild tag "[${tag}]" is already taken`);
        }
      }

      if (cost > 0 && this.onSpendCredits) {
        const ok = this.onSpendCredits(pid, cost, 'guild_create');
        if (ok === false) {
          throw new GuildError('INSUFFICIENT_FUNDS', `Creating a guild requires ${cost} credits`);
        }
      }

      const now = Date.now();
      const guildId = makeId('guild');
      const guild = {
        id: guildId,
        name,
        tag,
        crestColor,
        motd,
        createdAt: now,
        leaderId: pid,
        members: {
          [pid]: {
            pilotId: pid,
            callsign: safeCallsign,
            rank: RANKS.LEADER,
            joinedAt: now,
          },
        },
        invites: {},
        vault: {
          credits: 0,
          items: [],
          ledger: [],
        },
        chat: [],
      };

      tx.set('guilds', guildId, guild);
      tx.appendLedger(pid, 'guild_create', { guildId, name, tag, crestColor, foundingCost: cost });
      return guild;
    });
  }

  invite(actorId, targetPilotId, targetCallsign = '') {
    const targetPid = String(targetPilotId || '').trim();
    if (!targetPid) {
      throw new GuildError('INVALID_PILOT', 'Target pilot ID is required');
    }

    return this.db.transaction(tx => {
      const { guild, member, pid } = this._requireGuildAndMember(actorId, tx);
      if (!isOfficerOrLeader(member.rank)) {
        throw new GuildError('FORBIDDEN', 'Only guild leader or officers can invite pilots');
      }
      if (Object.keys(guild.members).length >= this.maxMembers) {
        throw new GuildError('GUILD_FULL', `Guild has reached the maximum of ${this.maxMembers} members`);
      }
      if (guild.members[targetPid]) {
        throw new GuildError('ALREADY_MEMBER', 'Target pilot is already in this guild');
      }
      if (this._findGuildByPilot(targetPid, tx)) {
        throw new GuildError('TARGET_IN_GUILD', 'Target pilot is already in another guild');
      }

      const now = Date.now();
      this._pruneExpiredInvites(guild, now);

      const invite = {
        guildId: guild.id,
        guildName: guild.name,
        guildTag: guild.tag,
        crestColor: guild.crestColor,
        targetPilotId: targetPid,
        targetCallsign: sanitizeText(targetCallsign || targetPid, 32) || targetPid,
        invitedBy: pid,
        invitedByCallsign: member.callsign,
        invitedAt: now,
        expiresAt: now + this.inviteTtlMs,
      };

      guild.invites[targetPid] = invite;
      tx.set('guilds', guild.id, guild);
      tx.appendLedger(pid, 'guild_invite', { guildId: guild.id, targetPilotId: targetPid });
      return invite;
    });
  }

  accept(pilotId, guildId, callsign = '') {
    const pid = String(pilotId || '').trim();
    const gid = String(guildId || '').trim();
    if (!pid || !gid) {
      throw new GuildError('INVALID_ARGUMENT', 'pilotId and guildId are required');
    }

    return this.db.transaction(tx => {
      if (this._findGuildByPilot(pid, tx)) {
        throw new GuildError('ALREADY_IN_GUILD', 'Pilot is already in a guild');
      }
      const guild = tx.get('guilds', gid);
      if (!guild) {
        throw new GuildError('GUILD_NOT_FOUND', 'Guild not found');
      }

      const now = Date.now();
      const invite = guild.invites && guild.invites[pid];
      if (!invite) {
        throw new GuildError('INVITE_NOT_FOUND', 'No pending invite for this guild');
      }
      if (typeof invite.expiresAt === 'number' && invite.expiresAt <= now) {
        delete guild.invites[pid];
        tx.set('guilds', guild.id, guild);
        throw new GuildError('INVITE_EXPIRED', 'Guild invite has expired');
      }
      if (Object.keys(guild.members).length >= this.maxMembers) {
        throw new GuildError('GUILD_FULL', `Guild has reached the maximum of ${this.maxMembers} members`);
      }

      const safeCallsign = sanitizeText(callsign || invite.targetCallsign || pid, 32) || pid;
      guild.members[pid] = {
        pilotId: pid,
        callsign: safeCallsign,
        rank: RANKS.MEMBER,
        joinedAt: now,
      };
      delete guild.invites[pid];
      tx.set('guilds', guild.id, guild);

      // Clear any other pending invites for this pilot across other guilds.
      for (const other of this._allGuilds(tx)) {
        if (other.id !== guild.id && other.invites && other.invites[pid]) {
          delete other.invites[pid];
          tx.set('guilds', other.id, other);
        }
      }

      tx.appendLedger(pid, 'guild_join', { guildId: guild.id, tag: guild.tag });
      return guild;
    });
  }

  decline(pilotId, guildId) {
    const pid = String(pilotId || '').trim();
    const gid = String(guildId || '').trim();
    if (!pid || !gid) {
      throw new GuildError('INVALID_ARGUMENT', 'pilotId and guildId are required');
    }

    return this.db.transaction(tx => {
      const guild = tx.get('guilds', gid);
      if (!guild || !guild.invites || !guild.invites[pid]) {
        throw new GuildError('INVITE_NOT_FOUND', 'No pending invite for this guild');
      }
      delete guild.invites[pid];
      tx.set('guilds', guild.id, guild);
      tx.appendLedger(pid, 'guild_invite_decline', { guildId: guild.id });
      return { declined: true, guildId: guild.id };
    });
  }

  leave(pilotId) {
    return this.db.transaction(tx => {
      const { guild, member, pid } = this._requireGuildAndMember(pilotId, tx);
      const memberIds = Object.keys(guild.members);

      if (member.rank === RANKS.LEADER) {
        if (memberIds.length > 1) {
          throw new GuildError(
            'LEADER_MUST_TRANSFER_OR_DISBAND',
            'Guild leader must transfer leadership or disband the guild before leaving',
          );
        }
        // Sole member leaving disbands the guild cleanly.
        tx.del('guilds', guild.id);
        tx.appendLedger(pid, 'guild_disband', { guildId: guild.id, reason: 'sole_member_left' });
        return { left: true, disbanded: true, guildId: guild.id };
      }

      delete guild.members[pid];
      tx.set('guilds', guild.id, guild);
      tx.appendLedger(pid, 'guild_leave', { guildId: guild.id });
      return { left: true, disbanded: false, guildId: guild.id };
    });
  }

  kick(actorId, targetPilotId) {
    const targetPid = String(targetPilotId || '').trim();
    return this.db.transaction(tx => {
      const { guild, member: actor, pid } = this._requireGuildAndMember(actorId, tx);
      if (pid === targetPid) {
        throw new GuildError('CANNOT_KICK_SELF', 'Use leave() instead of kick() on yourself');
      }
      const target = guild.members[targetPid];
      if (!target) {
        throw new GuildError('MEMBER_NOT_FOUND', 'Target pilot is not a member of your guild');
      }
      if (!isOfficerOrLeader(actor.rank)) {
        throw new GuildError('FORBIDDEN', 'Only guild leader or officers can kick members');
      }
      if (RANK_WEIGHT[actor.rank] <= RANK_WEIGHT[target.rank]) {
        throw new GuildError('FORBIDDEN', 'Cannot kick a member of equal or higher rank');
      }

      delete guild.members[targetPid];
      tx.set('guilds', guild.id, guild);
      tx.appendLedger(pid, 'guild_kick', {
        guildId: guild.id,
        targetPilotId: targetPid,
        targetRank: target.rank,
      });
      return guild;
    });
  }

  promote(actorId, targetPilotId) {
    const targetPid = String(targetPilotId || '').trim();
    return this.db.transaction(tx => {
      const { guild, member: actor, pid } = this._requireGuildAndMember(actorId, tx);
      if (actor.rank !== RANKS.LEADER) {
        throw new GuildError('FORBIDDEN', 'Only the guild leader can promote members');
      }
      const target = guild.members[targetPid];
      if (!target) {
        throw new GuildError('MEMBER_NOT_FOUND', 'Target pilot is not a member of your guild');
      }
      if (target.rank !== RANKS.MEMBER) {
        throw new GuildError('INVALID_RANK_CHANGE', 'Only members can be promoted to officer');
      }

      target.rank = RANKS.OFFICER;
      tx.set('guilds', guild.id, guild);
      tx.appendLedger(pid, 'guild_promote', {
        guildId: guild.id,
        targetPilotId: targetPid,
        newRank: RANKS.OFFICER,
      });
      return guild;
    });
  }

  demote(actorId, targetPilotId) {
    const targetPid = String(targetPilotId || '').trim();
    return this.db.transaction(tx => {
      const { guild, member: actor, pid } = this._requireGuildAndMember(actorId, tx);
      if (actor.rank !== RANKS.LEADER) {
        throw new GuildError('FORBIDDEN', 'Only the guild leader can demote officers');
      }
      const target = guild.members[targetPid];
      if (!target) {
        throw new GuildError('MEMBER_NOT_FOUND', 'Target pilot is not a member of your guild');
      }
      if (target.rank !== RANKS.OFFICER) {
        throw new GuildError('INVALID_RANK_CHANGE', 'Only officers can be demoted to member');
      }

      target.rank = RANKS.MEMBER;
      tx.set('guilds', guild.id, guild);
      tx.appendLedger(pid, 'guild_demote', {
        guildId: guild.id,
        targetPilotId: targetPid,
        newRank: RANKS.MEMBER,
      });
      return guild;
    });
  }

  transferLeadership(actorId, targetPilotId) {
    const targetPid = String(targetPilotId || '').trim();
    return this.db.transaction(tx => {
      const { guild, member: actor, pid } = this._requireGuildAndMember(actorId, tx);
      if (actor.rank !== RANKS.LEADER) {
        throw new GuildError('FORBIDDEN', 'Only the guild leader can transfer leadership');
      }
      if (pid === targetPid) {
        throw new GuildError('INVALID_ARGUMENT', 'You are already the guild leader');
      }
      const target = guild.members[targetPid];
      if (!target) {
        throw new GuildError('MEMBER_NOT_FOUND', 'Target pilot is not a member of your guild');
      }

      actor.rank = RANKS.OFFICER;
      target.rank = RANKS.LEADER;
      guild.leaderId = targetPid;
      tx.set('guilds', guild.id, guild);
      tx.appendLedger(pid, 'guild_transfer_leadership', {
        guildId: guild.id,
        newLeaderId: targetPid,
      });
      return guild;
    });
  }

  setMotd(actorId, motd) {
    return this.db.transaction(tx => {
      const { guild, member, pid } = this._requireGuildAndMember(actorId, tx);
      if (!isOfficerOrLeader(member.rank)) {
        throw new GuildError('FORBIDDEN', 'Only guild leader or officers can update the MOTD');
      }
      guild.motd = sanitizeText(String(motd ?? ''), MAX_MOTD_LENGTH);
      tx.set('guilds', guild.id, guild);
      tx.appendLedger(pid, 'guild_set_motd', { guildId: guild.id, motd: guild.motd });
      return guild;
    });
  }

  disband(actorId) {
    return this.db.transaction(tx => {
      const { guild, member, pid } = this._requireGuildAndMember(actorId, tx);
      if (member.rank !== RANKS.LEADER) {
        throw new GuildError('FORBIDDEN', 'Only the guild leader can disband the guild');
      }
      tx.del('guilds', guild.id);
      tx.appendLedger(pid, 'guild_disband', {
        guildId: guild.id,
        name: guild.name,
        tag: guild.tag,
        memberCount: Object.keys(guild.members).length,
      });
      return { disbanded: true, guildId: guild.id };
    });
  }

  // --- Shared Guild Vault ---

  depositCredits(pilotId, amount) {
    assertPositiveInt(amount, 'INVALID_AMOUNT', 'Deposit amount');
    return this.db.transaction(tx => {
      const { guild, member, pid } = this._requireGuildAndMember(pilotId, tx);

      if (this.onSpendCredits) {
        const ok = this.onSpendCredits(pid, amount, 'guild_vault_deposit');
        if (ok === false) {
          throw new GuildError('INSUFFICIENT_FUNDS', 'Insufficient credits to deposit');
        }
      }

      guild.vault.credits += amount;
      const entry = {
        id: makeId('vlg'),
        ts: Date.now(),
        pilotId: pid,
        callsign: member.callsign,
        action: 'deposit_credits',
        amount,
        balanceAfter: guild.vault.credits,
      };
      this._pushVaultLedger(guild, entry);
      tx.set('guilds', guild.id, guild);
      tx.appendLedger(pid, 'guild_vault_deposit_credits', {
        guildId: guild.id,
        amount,
        balanceAfter: guild.vault.credits,
      });
      return { credits: guild.vault.credits, entry };
    });
  }

  withdrawCredits(pilotId, amount) {
    assertPositiveInt(amount, 'INVALID_AMOUNT', 'Withdrawal amount');
    return this.db.transaction(tx => {
      const { guild, member, pid } = this._requireGuildAndMember(pilotId, tx);
      if (!isOfficerOrLeader(member.rank)) {
        throw new GuildError('FORBIDDEN', 'Only guild leader or officers can withdraw credits');
      }
      if (guild.vault.credits < amount) {
        throw new GuildError('VAULT_INSUFFICIENT_CREDITS', 'Insufficient credits in guild vault');
      }

      guild.vault.credits -= amount;
      if (this.onGrantCredits) {
        this.onGrantCredits(pid, amount, 'guild_vault_withdraw');
      }

      const entry = {
        id: makeId('vlg'),
        ts: Date.now(),
        pilotId: pid,
        callsign: member.callsign,
        action: 'withdraw_credits',
        amount,
        balanceAfter: guild.vault.credits,
      };
      this._pushVaultLedger(guild, entry);
      tx.set('guilds', guild.id, guild);
      tx.appendLedger(pid, 'guild_vault_withdraw_credits', {
        guildId: guild.id,
        amount,
        balanceAfter: guild.vault.credits,
      });
      return { credits: guild.vault.credits, entry };
    });
  }

  depositItem(pilotId, item) {
    if (!item || typeof item !== 'object') {
      throw new GuildError('INVALID_ITEM', 'Item payload is required');
    }
    const itemId = sanitizeText(String(item.itemId || ''), 64);
    if (!itemId) {
      throw new GuildError('INVALID_ITEM', 'itemId is required');
    }
    const qty = item.qty === undefined ? 1 : item.qty;
    assertPositiveInt(qty, 'INVALID_QTY', 'Item quantity');
    const itemName = sanitizeText(String(item.name || itemId), 64) || itemId;
    const itemKind = sanitizeText(String(item.kind || 'cargo'), 32) || 'cargo';

    return this.db.transaction(tx => {
      const { guild, member, pid } = this._requireGuildAndMember(pilotId, tx);
      const existing = guild.vault.items.find(it => it.itemId === itemId);
      if (!existing && guild.vault.items.length >= this.maxVaultSlots) {
        throw new GuildError('VAULT_FULL', `Guild vault is full (${this.maxVaultSlots} slots)`);
      }

      if (this.onTakeItem) {
        const ok = this.onTakeItem(pid, { itemId, name: itemName, kind: itemKind }, qty);
        if (ok === false) {
          throw new GuildError('INSUFFICIENT_ITEMS', 'Pilot does not have enough of that item');
        }
      }

      if (existing) {
        existing.qty += qty;
      } else {
        guild.vault.items.push({
          itemId,
          name: itemName,
          kind: itemKind,
          qty,
        });
      }

      const entry = {
        id: makeId('vlg'),
        ts: Date.now(),
        pilotId: pid,
        callsign: member.callsign,
        action: 'deposit_item',
        itemId,
        itemName,
        qty,
      };
      this._pushVaultLedger(guild, entry);
      tx.set('guilds', guild.id, guild);
      tx.appendLedger(pid, 'guild_vault_deposit_item', {
        guildId: guild.id,
        itemId,
        itemName,
        qty,
      });
      return { items: guild.vault.items, entry };
    });
  }

  withdrawItem(pilotId, itemId, qty = 1) {
    const cleanId = sanitizeText(String(itemId || ''), 64);
    if (!cleanId) {
      throw new GuildError('INVALID_ITEM', 'itemId is required');
    }
    assertPositiveInt(qty, 'INVALID_QTY', 'Item quantity');

    return this.db.transaction(tx => {
      const { guild, member, pid } = this._requireGuildAndMember(pilotId, tx);
      if (!isOfficerOrLeader(member.rank)) {
        throw new GuildError('FORBIDDEN', 'Only guild leader or officers can withdraw items');
      }

      const idx = guild.vault.items.findIndex(it => it.itemId === cleanId);
      if (idx === -1 || guild.vault.items[idx].qty < qty) {
        throw new GuildError('VAULT_INSUFFICIENT_ITEMS', 'Insufficient item quantity in guild vault');
      }

      const stack = guild.vault.items[idx];
      const itemName = stack.name;
      const itemKind = stack.kind;
      stack.qty -= qty;
      if (stack.qty <= 0) {
        guild.vault.items.splice(idx, 1);
      }

      if (this.onGiveItem) {
        this.onGiveItem(pid, { itemId: cleanId, name: itemName, kind: itemKind }, qty);
      }

      const entry = {
        id: makeId('vlg'),
        ts: Date.now(),
        pilotId: pid,
        callsign: member.callsign,
        action: 'withdraw_item',
        itemId: cleanId,
        itemName,
        qty,
      };
      this._pushVaultLedger(guild, entry);
      tx.set('guilds', guild.id, guild);
      tx.appendLedger(pid, 'guild_vault_withdraw_item', {
        guildId: guild.id,
        itemId: cleanId,
        itemName,
        qty,
      });
      return { items: guild.vault.items, entry };
    });
  }

  // --- Guild Chat Buffer (last 40 messages) ---

  postChat(pilotId, text) {
    const clean = sanitizeText(String(text ?? ''), MAX_CHAT_LENGTH);
    if (!clean) {
      throw new GuildError('INVALID_MESSAGE', 'Guild chat message cannot be empty');
    }

    return this.db.transaction(tx => {
      const { guild, member, pid } = this._requireGuildAndMember(pilotId, tx);
      const msg = {
        id: makeId('gmsg'),
        ts: Date.now(),
        pilotId: pid,
        callsign: member.callsign,
        rank: member.rank,
        text: clean,
      };
      if (!Array.isArray(guild.chat)) {
        guild.chat = [];
      }
      guild.chat.push(msg);
      if (guild.chat.length > this.maxChatMessages) {
        guild.chat = guild.chat.slice(-this.maxChatMessages);
      }
      tx.set('guilds', guild.id, guild);
      return msg;
    });
  }

  getChat(pilotId) {
    const { guild } = this._requireGuildAndMember(pilotId);
    return Array.isArray(guild.chat) ? guild.chat.slice() : [];
  }

  // --- Read / Summary Helpers ---

  getGuild(guildId) {
    if (!guildId) return null;
    return this.db.get('guilds', String(guildId));
  }

  getGuildByPilot(pilotId) {
    if (!pilotId) return null;
    return this._findGuildByPilot(String(pilotId));
  }

  publicSummary(guildId) {
    const guild = this.getGuild(guildId);
    if (!guild) return null;
    const leader = guild.members && guild.members[guild.leaderId];
    return {
      id: guild.id,
      name: guild.name,
      tag: guild.tag,
      crestColor: guild.crestColor,
      motd: guild.motd || '',
      memberCount: guild.members ? Object.keys(guild.members).length : 0,
      leaderId: guild.leaderId,
      leaderCallsign: leader ? leader.callsign : '',
      createdAt: guild.createdAt,
    };
  }

  listGuilds() {
    return this._allGuilds()
      .map(g => this.publicSummary(g.id))
      .filter(Boolean)
      .sort((a, b) => b.memberCount - a.memberCount || a.name.localeCompare(b.name));
  }

  listInvites(pilotId) {
    const pid = String(pilotId || '').trim();
    if (!pid) return [];
    const now = Date.now();
    const invites = [];
    for (const guild of this._allGuilds()) {
      const inv = guild.invites && guild.invites[pid];
      if (inv && (typeof inv.expiresAt !== 'number' || inv.expiresAt > now)) {
        invites.push(inv);
      }
    }
    invites.sort((a, b) => b.invitedAt - a.invitedAt);
    return invites;
  }

  memberTag(pilotId) {
    if (!pilotId) return '';
    const guild = this._findGuildByPilot(String(pilotId));
    if (!guild || !guild.tag) return '';
    return `[${guild.tag}]`;
  }

  formatCallsign(pilotId, callsign) {
    const base = String(callsign || '');
    const tag = this.memberTag(pilotId);
    return tag ? `${tag} ${base}`.trim() : base;
  }

  getClientSnapshot(pilotId) {
    const pid = String(pilotId || '').trim();
    const guild = pid ? this._findGuildByPilot(pid) : null;
    const invites = pid ? this.listInvites(pid) : [];
    if (!guild) {
      return {
        guild: null,
        selfRank: null,
        invites,
      };
    }

    const roster = Object.values(guild.members).sort((a, b) => {
      const diff = (RANK_WEIGHT[b.rank] || 0) - (RANK_WEIGHT[a.rank] || 0);
      if (diff !== 0) return diff;
      return a.joinedAt - b.joinedAt;
    });

    return {
      guild: {
        id: guild.id,
        name: guild.name,
        tag: guild.tag,
        crestColor: guild.crestColor,
        motd: guild.motd || '',
        createdAt: guild.createdAt,
        leaderId: guild.leaderId,
        roster,
        vault: {
          credits: guild.vault.credits,
          items: guild.vault.items,
          ledger: guild.vault.ledger,
        },
        chat: guild.chat,
      },
      selfRank: guild.members[pid] ? guild.members[pid].rank : null,
      invites,
    };
  }
}

module.exports = {
  RANKS,
  RANK_WEIGHT,
  MAX_LEDGER_ENTRIES,
  MAX_CHAT_MESSAGES,
  DEFAULT_FOUNDING_COST,
  DEFAULT_CREST_COLOR,
  GuildError,
  GuildService,
};
