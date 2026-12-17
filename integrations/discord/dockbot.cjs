#!/usr/bin/env node
'use strict';

// Dockbot — QUB3's Grand Hub Ship-Repair Droid Discord Bot (CT 108)
// Runs live Gateway presence, #patch-notes automatic release feed, #server-status live card,
// automatic Tester role assignment on join, and /status /patch /launcher /dockbot slash commands.
// Secrets live ONLY in /etc/qub3/discord.env (mode 0600); never logged.

const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const { execFileSync } = require('node:child_process');
const { Client, GatewayIntentBits, ActivityType, EmbedBuilder, PermissionsBitField } = require('discord.js');

const BOT_TOKEN = (process.env.DISCORD_BOT_TOKEN || '').trim();
const GUILD_ID = (process.env.DISCORD_GUILD_ID || '1582432894549368978').trim();
const PATCH_CHANNEL_ID = (process.env.DISCORD_PATCH_CHANNEL_ID || '1582469848175214642').trim();
const STATUS_CHANNEL_ID = (process.env.DISCORD_STATUS_CHANNEL_ID || '1582486927465128098').trim();
const TESTER_ROLE_ID = (process.env.DISCORD_TESTER_ROLE_ID || '1582468429187645650').trim();
const EMOJI_DOCKBOT = process.env.EMOJI_DOCKBOT || '1582569618353168556';
const EMOJI_CUBE = process.env.EMOJI_CUBE || '1582465641380839495';
const EMOJI_CRUMBPOD = process.env.EMOJI_CRUMBPOD || '1582467186629288067';

const POLL_MS = Math.max(20, Number(process.env.POLL_SECONDS || 30)) * 1000;
const STATUS_EVERY_MS = 60 * 1000;
const STATE_FILE = process.env.STATE_FILE || '/var/lib/qub3-discord/state.json';
const HEALTH_URL = process.env.QUB3_HEALTH_URL || 'http://127.0.0.1:8080/api/health';
const VERSION_URL = process.env.QUB3_VERSION_URL || 'http://127.0.0.1:8080/api/version';
const NEWS_FILE = '/opt/qub3/downloads/launcher-news.yml';
const WIN_YML = '/opt/qub3/downloads/native-latest.yml';
const MAC_YML = '/opt/qub3/downloads/mac-latest.yml';
const RELEASE_FILE = '/opt/qub3/release.json';
const LIVE_FILE = '/var/lib/qub3/tester-live.json';

const COLOR_CYAN = 0x3ee8d2; // QUB3 cyan / Dockbot optics
const COLOR_GOLD = 0xe4a948; // Dockbot armor gold (major patches & /dockbot)
const COLOR_OFFLINE = 0xff5a4c;

const DOCKBOT_QUIPS = [
  '*bzzt-whirrr!* Rolled out of the deck hatch with fresh welds — a new QUB3 patch just dropped!',
  '*clank-spark!* Plasma torch is hot and the holo-scanner is green — here is what just shipped!',
  '*beep-boop!* Just bolted a fresh update onto the Grand Hub — full patch breakdown below!',
  '*whirrr-click!* Hull inspection complete — new features and fixes are live right now!',
  '*spark-bzzt!* Fresh rivets across the galaxy — check out what rolled off the dock!',
  '*chirp!* Amber beacon flashing — a brand-new QUB3 build is live on Windows & macOS!',
];

const BOOT_TIME = Math.floor(Date.now() / 1000);

function log(...args) {
  console.log(new Date().toISOString(), ...args);
}

function loadState() {
  try {
    return JSON.parse(fs.readFileSync(STATE_FILE, 'utf8'));
  } catch {
    return {
      botStatusMessageId: null,
      initializedNews: false,
      seenNews: [],
      lastClientCommit: null,
      pendingCommit: null,
      pendingCommitTicks: 0,
      quipIndex: 0,
    };
  }
}

function saveState(state) {
  fs.mkdirSync(path.dirname(STATE_FILE), { recursive: true });
  const tmp = STATE_FILE + '.tmp';
  fs.writeFileSync(tmp, JSON.stringify(state, null, 2) + '\n', { mode: 0o600 });
  fs.renameSync(tmp, STATE_FILE);
}

function parseSimpleYaml(file) {
  const out = {};
  try {
    const raw = fs.readFileSync(file, 'utf8');
    for (const line of raw.split(/\r?\n/)) {
      const m = line.match(/^\s*([A-Za-z0-9_]+)\s*:\s*(.+?)\s*$/);
      if (m) out[m[1]] = m[2].replace(/^['"]|['"]$/g, '');
    }
  } catch {}
  return out;
}

function readJsonSafe(file) {
  try {
    return JSON.parse(fs.readFileSync(file, 'utf8'));
  } catch {
    return null;
  }
}

function unquoteYamlValue(raw) {
  const s = String(raw || '').trim();
  if (s.startsWith('"') && s.endsWith('"') && s.length >= 2) {
    try {
      return JSON.parse(s);
    } catch {
      return s.slice(1, -1).replace(/\\"/g, '"').replace(/\\n/g, '\n');
    }
  }
  if (s.startsWith("'") && s.endsWith("'") && s.length >= 2) {
    return s.slice(1, -1).replace(/''/g, "'");
  }
  return s;
}

// Hybrid YAML + JSON parser for /opt/qub3/downloads/launcher-news.yml
function collectNewsEntries() {
  let raw = '';
  try {
    raw = fs.readFileSync(NEWS_FILE, 'utf8');
  } catch {
    return [];
  }

  const flat = [];
  const seenKey = new Set();
  const pushEntry = (date, title, body) => {
    const cleanTitle = String(title || '').trim();
    if (!cleanTitle) return;
    const cleanDate = String(date || '').trim() || new Date().toISOString().slice(0, 10);
    const cleanBody = String(body || '').trim();
    const normKey = cleanTitle.toLowerCase();
    if (seenKey.has(normKey)) return;
    seenKey.add(normKey);
    const hash = crypto.createHash('sha256').update(`title::${normKey}`).digest('hex').slice(0, 16);
    flat.push({ hash, date: cleanDate, title: cleanTitle, body: cleanBody });
  };

  const jsonStart = raw.search(/^\s*\{/m);
  const yamlPart = jsonStart >= 0 ? raw.slice(0, jsonStart) : raw;
  if (yamlPart.trim()) {
    const lines = yamlPart.split(/\r?\n/);
    let cur = null;
    let lastField = null;
    const flush = () => {
      if (cur && cur.title) pushEntry(cur.date, cur.title, cur.body);
      cur = null;
      lastField = null;
    };
    for (const line of lines) {
      if (/^\s*#/.test(line) || !line.trim()) continue;
      const itemStart = line.match(/^\s*-\s+([A-Za-z0-9_]+)\s*:\s*(.*)$/);
      if (itemStart) {
        flush();
        cur = { date: '', title: '', body: '' };
        const k = itemStart[1].toLowerCase();
        cur[k] = unquoteYamlValue(itemStart[2]);
        lastField = k;
        continue;
      }
      if (cur) {
        const kv = line.match(/^\s+([A-Za-z0-9_]+)\s*:\s*(.*)$/);
        if (kv) {
          const k = kv[1].toLowerCase();
          const val = kv[2].trim();
          cur[k] = val === '|' || val === '>' ? '' : unquoteYamlValue(val);
          lastField = k;
        } else if (lastField && /^\s{4,}/.test(line)) {
          cur[lastField] = (cur[lastField] ? cur[lastField] + '\n' : '') + line.trim();
        }
      }
    }
    flush();
  }

  if (jsonStart >= 0) {
    try {
      const news = JSON.parse(raw.slice(jsonStart));
      if (news && Array.isArray(news.groups)) {
        for (const g of news.groups) {
          const date = String(g.date || '').trim() || new Date().toISOString().slice(0, 10);
          if (!Array.isArray(g.entries)) continue;
          for (const e of g.entries) pushEntry(date, e.title, e.body);
        }
      }
    } catch {}
  }

  return flat; // newest-first
}

function getServiceInfo() {
  let active = false;
  let startedUnix = null;
  try {
    const st = execFileSync('systemctl', ['is-active', 'qub3'], { encoding: 'utf8', timeout: 4000 }).trim();
    active = st === 'active';
  } catch {}
  if (active) {
    try {
      const raw = execFileSync('systemctl', ['show', 'qub3', '-p', 'ActiveEnterTimestamp', '--value'], {
        encoding: 'utf8',
        timeout: 4000,
      }).trim();
      const ms = Date.parse(raw);
      if (Number.isFinite(ms)) startedUnix = Math.floor(ms / 1000);
    } catch {}
  }
  return { active, startedUnix };
}

function getOnlinePilotCount(serviceActive) {
  if (!serviceActive) return 0;
  const live = readJsonSafe(LIVE_FILE);
  if (!live || !Array.isArray(live.open)) return 0;
  const atMs = Date.parse(live.at || '');
  if (Number.isFinite(atMs) && Date.now() - atMs > 5 * 60 * 1000) return 0;
  const unique = new Set();
  for (const s of live.open) unique.add(s.pid || s.acct || s.id || JSON.stringify(s));
  return unique.size;
}

async function probeLocal() {
  let healthOk = false;
  let versionJson = null;
  try {
    const ctrl = new AbortController();
    const timer = setTimeout(() => ctrl.abort(), 6000);
    const res = await fetch(HEALTH_URL, { signal: ctrl.signal });
    clearTimeout(timer);
    healthOk = res.ok && (await res.text()).trim().toLowerCase() === 'ok';
  } catch {}
  try {
    const ctrl = new AbortController();
    const timer = setTimeout(() => ctrl.abort(), 6000);
    const res = await fetch(VERSION_URL, { signal: ctrl.signal });
    clearTimeout(timer);
    if (res.ok) versionJson = await res.json();
  } catch {}
  return { healthOk, versionJson };
}

async function getTelemetry() {
  const svc = getServiceInfo();
  const pub = await probeLocal();
  const win = parseSimpleYaml(WIN_YML);
  const mac = parseSimpleYaml(MAC_YML);
  const rel = readJsonSafe(RELEASE_FILE) || {};
  const online = svc.active && pub.healthOk;
  const pilots = getOnlinePilotCount(online);
  return {
    online,
    svc,
    pilots,
    win,
    mac,
    serverBuild: (pub.versionJson && pub.versionJson.build) || rel.build || 'unknown',
    serverCommit: ((pub.versionJson && pub.versionJson.commit) || rel.commit || '').slice(0, 8) || 'unknown',
  };
}

function buildStatusEmbed(t, avatarUrl) {
  const winVer = t.win.version || 'n/a';
  const launcherVer = t.win.launcherVersion ? `v${t.win.launcherVersion}` : '';
  const macVer = t.mac.version || 'n/a';
  const uptimeText = t.online && t.svc.startedUnix ? `Since <t:${t.svc.startedUnix}:R>` : 'Offline';
  const statusBadge = t.online ? '🟢 Online' : t.svc.active ? '🟡 Degraded (health probe failed)' : '🔴 Offline';

  const eb = new EmbedBuilder()
    .setTitle('🛰️ QUB3 Live Server Status')
    .setDescription(
      t.online
        ? '🟢 **ONLINE** — The Grand Hub and all sectors are live and accepting connections.'
        : '🔴 **OFFLINE / MAINTENANCE** — The QUB3 server is currently restarting or under maintenance.',
    )
    .setColor(t.online ? COLOR_CYAN : COLOR_OFFLINE)
    .addFields(
      { name: 'Server Status', value: statusBadge, inline: true },
      { name: 'Pilots Online', value: `**${t.pilots}** active`, inline: true },
      { name: 'Uptime', value: uptimeText, inline: true },
      {
        name: 'Windows Client',
        value: `\`${winVer}\`${launcherVer ? ` • Launcher \`${launcherVer}\`` : ''}`,
        inline: true,
      },
      { name: 'macOS Client', value: `\`${macVer}\` • Universal`, inline: true },
      { name: 'Server Build', value: `\`${t.serverBuild}\` (\`${t.serverCommit}\`)`, inline: true },
      {
        name: 'Launcher & Source',
        value:
          '[Download QUB3 Launcher (qub3.dev)](https://qub3.dev) • [GitHub Repository](https://github.com/Its-Mr-Y/qub3)',
        inline: false,
      },
    )
    .setFooter({ text: 'Dockbot Station Telemetry • Auto-updates every 60s' })
    .setTimestamp();

  if (avatarUrl) eb.setThumbnail(avatarUrl);
  return eb;
}

function formatPatchBody(body) {
  const text = String(body || '').trim();
  if (!text) return 'New QUB3 update is live on the Grand Hub!';
  if (text.includes('\n')) return text.slice(0, 3900);
  if (text.length > 260 && text.includes('; ')) {
    const bullets = text
      .split(/;\s+/)
      .map(s => s.trim().replace(/\.$/, ''))
      .filter(Boolean)
      .map(s => `• ${s.charAt(0).toUpperCase() + s.slice(1)}.`);
    if (bullets.length >= 2) return bullets.join('\n').slice(0, 3900);
  }
  return text.slice(0, 3900);
}

function buildPatchEmbed(title, body, dateLabel, win, mac) {
  const winVer = win.version || 'latest';
  const macVer = mac.version || winVer;
  const commitShort = (win.commit || '').slice(0, 8);
  const launcherVer = win.launcherVersion ? ` • Launcher \`v${win.launcherVersion}\`` : '';
  const versionField =
    winVer === macVer
      ? `\`${winVer}\`${commitShort && !winVer.includes(commitShort) ? ` (\`${commitShort}\`)` : ''} — Windows & macOS${launcherVer}`
      : `Win \`${winVer}\` • Mac \`${macVer}\`${launcherVer}`;

  const isMajor = /\bv\d+\.\d+/i.test(title) || /\bv\d+\.\d+/i.test(winVer);

  return new EmbedBuilder()
    .setTitle(`🔧 ${title}`.slice(0, 256))
    .setDescription(formatPatchBody(body))
    .setColor(isMajor ? COLOR_GOLD : COLOR_CYAN)
    .addFields(
      { name: 'Live Build', value: versionField, inline: false },
      {
        name: 'How to Update',
        value: 'Open **QUB3 Launcher** to auto-update, or download it at [qub3.dev](https://qub3.dev)',
        inline: false,
      },
    )
    .setFooter({ text: `Dockbot • Grand Hub Repair Bay • ${dateLabel}` })
    .setTimestamp();
}

const client = new Client({
  intents: [GatewayIntentBits.Guilds, GatewayIntentBits.GuildMembers],
});

async function updatePresence(t) {
  if (!client.user) return;
  const ver = t.win.version || 'QUB3';
  if (!t.online) {
    client.user.setPresence({
      status: 'idle',
      activities: [{ name: '🔧 Welding The Hub (Maintenance)', type: ActivityType.Custom }],
    });
    return;
  }
  const text =
    t.pilots > 0
      ? `🟢 ${t.pilots} ${t.pilots === 1 ? 'pilot' : 'pilots'} online • ${ver}`
      : `🔧 Repairing ships at The Hub • ${ver}`;
  client.user.setPresence({
    status: 'online',
    activities: [{ name: text, type: ActivityType.Custom }],
  });
}

async function syncStatusCard(state, t) {
  const ch = await client.channels.fetch(STATUS_CHANNEL_ID).catch(() => null);
  if (!ch || !ch.isTextBased()) return;
  const embed = buildStatusEmbed(t, client.user ? client.user.displayAvatarURL({ size: 128 }) : null);

  // One-time cleanup of old webhook status card if botStatusMessageId not created yet
  if (!state.botStatusMessageId && state.statusMessageId) {
    try {
      const oldMsg = await ch.messages.fetch(state.statusMessageId).catch(() => null);
      if (oldMsg && oldMsg.deletable) await oldMsg.delete().catch(() => {});
    } catch {}
    state.statusMessageId = null;
  }

  if (state.botStatusMessageId) {
    try {
      const msg = await ch.messages.fetch(state.botStatusMessageId);
      await msg.edit({ content: '', embeds: [embed] });
      return;
    } catch (err) {
      if (err && err.code !== 10008) {
        log('status edit error:', err.message);
        return;
      }
      state.botStatusMessageId = null;
    }
  }

  const sent = await ch.send({ embeds: [embed] });
  state.botStatusMessageId = sent.id;
  saveState(state);
  log('Dockbot created live #server-status card:', sent.id);
}

async function postPatchAsDockbot(ch, title, body, dateLabel, win, mac, state) {
  const idx = Number(state.quipIndex || 0) % DOCKBOT_QUIPS.length;
  const quip = DOCKBOT_QUIPS[idx];
  state.quipIndex = idx + 1;

  const embed = buildPatchEmbed(title, body, dateLabel, win, mac);
  const msg = await ch.send({ content: quip, embeds: [embed] });

  // Add :dockbot: and :qub3_cube: reactions cleanly
  await msg.react(EMOJI_DOCKBOT).catch(() => {});
  await msg.react(EMOJI_CUBE).catch(() => {});

  // Auto-crosspost if Announcement channel and permitted
  if (msg.crosspostable) {
    await msg.crosspost().catch(() => {});
  }
  return msg;
}

async function syncPatchNotes(state) {
  const ch = await client.channels.fetch(PATCH_CHANNEL_ID).catch(() => null);
  if (!ch || !ch.isTextBased()) return;

  const entries = collectNewsEntries();
  const win = parseSimpleYaml(WIN_YML);
  const mac = parseSimpleYaml(MAC_YML);
  const seen = new Set(Array.isArray(state.seenNews) ? state.seenNews : []);
  const currentCommit = (win.commit || '').trim() || null;

  if (!state.initializedNews) {
    if (entries.length > 0) {
      const latest = entries[0];
      await postPatchAsDockbot(ch, latest.title, latest.body, latest.date, win, mac, state);
      log('Dockbot posted inaugural patch note:', latest.title);
    }
    state.seenNews = entries.map(e => e.hash);
    state.initializedNews = true;
    state.lastClientCommit = currentCommit;
    state.pendingCommit = null;
    state.pendingCommitTicks = 0;
    saveState(state);
    return;
  }

  const fresh = entries.filter(e => !seen.has(e.hash)).reverse();
  if (fresh.length > 0) {
    for (const item of fresh) {
      await postPatchAsDockbot(ch, item.title, item.body, item.date, win, mac, state);
      seen.add(item.hash);
      log('Dockbot posted new patch note:', item.title);
      await new Promise(r => setTimeout(r, 1500));
    }
    state.seenNews = [...seen].slice(-300);
    state.lastClientCommit = currentCommit;
    state.pendingCommit = null;
    state.pendingCommitTicks = 0;
    saveState(state);
    return;
  }

  // Fallback if OTA client ships without launcher-news.yml update after 4 ticks (~2 min grace)
  if (currentCommit && state.lastClientCommit && currentCommit !== state.lastClientCommit) {
    if (state.pendingCommit !== currentCommit) {
      state.pendingCommit = currentCommit;
      state.pendingCommitTicks = 1;
      saveState(state);
    } else {
      state.pendingCommitTicks = (state.pendingCommitTicks || 0) + 1;
      if (state.pendingCommitTicks >= 4) {
        const ver = win.version || currentCommit;
        const dateLabel = (win.releasedAt || win.releaseDate || new Date().toISOString()).slice(0, 10);
        await postPatchAsDockbot(
          ch,
          `QUB3 Client Update (${ver})`,
          'Fresh client build just cleared the docking bay for Windows and macOS! Open your **QUB3 Launcher** to automatically pull and verify the update.',
          dateLabel,
          win,
          mac,
          state,
        );
        log('Dockbot posted fallback OTA patch note for commit:', currentCommit);
        state.lastClientCommit = currentCommit;
        state.pendingCommit = null;
        state.pendingCommitTicks = 0;
        saveState(state);
      } else {
        saveState(state);
      }
    }
  }
}

// Auto-assign Tester role to every new member who joins QUB3
client.on('guildMemberAdd', async member => {
  if (member.guild.id !== GUILD_ID || member.user.bot || !TESTER_ROLE_ID) return;
  try {
    if (!member.roles.cache.has(TESTER_ROLE_ID)) {
      await member.roles.add(TESTER_ROLE_ID, 'Auto-assign Tester role until further notice');
      log('Dockbot granted Tester role to new member:', member.user.id);
    }
  } catch (err) {
    log('Auto-Tester role skipped (ensure Dockbot role is above Tester):', err.message);
  }
});

// The local game service holds only a short-lived digest. The private reply is the sole delivery path.
function privateCode(user) {
  return new Promise((resolve, reject) => {
    const socket = require('node:net').createConnection(
      process.env.QUB3_DISCORD_SOCKET || '/run/qub3-auth/dockbot.sock',
    );
    let code = '';
    socket.setTimeout(3500, () => socket.destroy(new Error('Timeout')));
    socket.on('connect', () => socket.write(JSON.stringify({ id: user.id, name: user.username }) + '\n'));
    socket.on('data', bytes => {
      code += bytes;
      if (code.length > 16) socket.destroy(new Error('Invalid reply'));
    });
    socket.on('error', reject);
    socket.on('end', () => (/^[A-F0-9]{16}$/.test(code) ? resolve(code) : reject(new Error('No code'))));
  });
}

// Slash commands: /login, /status, /patch, /launcher, /dockbot
client.on('interactionCreate', async interaction => {
  if (!interaction.isChatInputCommand()) return;
  try {
    const avatarUrl = client.user ? client.user.displayAvatarURL({ size: 128 }) : null;

    if (interaction.commandName === 'login') {
      if (interaction.guildId !== GUILD_ID || interaction.user.bot) return;
      await interaction.deferReply({ flags: 64 });
      let content;
      try {
        const code = await privateCode(interaction.user);
        content =
          '**Your private QUB3 sign-in code**\n\n`' +
          code +
          '`\n\n' +
          'Choose **Sign in with Discord** in the launcher. First time? Choose **Link account** and enter your Discord username **' +
          interaction.user.username +
          '** with your QUB3 login in the game.\n' +
          'This code works once for 3 minutes. Only enter it in QUB3. Never share it, even with staff. Never send a password to Discord.';
      } catch {
        content = 'Sign-in codes are temporarily unavailable. Your normal QUB3 login still works.';
      }
      await interaction.editReply({ content, allowedMentions: { parse: [] } }).catch(() => {});
      return;
    }
    if (interaction.commandName === 'status') {
      await interaction.deferReply();
      const t = await getTelemetry();
      await interaction.editReply({ embeds: [buildStatusEmbed(t, avatarUrl)] });
      return;
    }

    if (interaction.commandName === 'patch') {
      await interaction.deferReply();
      const count = Math.min(3, Math.max(1, interaction.options.getInteger('count') || 1));
      const entries = collectNewsEntries();
      const win = parseSimpleYaml(WIN_YML);
      const mac = parseSimpleYaml(MAC_YML);
      if (entries.length === 0) {
        await interaction.editReply(
          '*bzzt!* No patch logs found in my memory core yet — check <#1582469848175214642>!',
        );
        return;
      }
      const embeds = entries.slice(0, count).map(e => buildPatchEmbed(e.title, e.body, e.date, win, mac));
      await interaction.editReply({
        content:
          count === 1
            ? '*beep-boop!* Here is the latest QUB3 patch off the dock:'
            : `*beep-boop!* Here are the last ${embeds.length} QUB3 patches:`,
        embeds,
      });
      return;
    }

    if (interaction.commandName === 'launcher') {
      const win = parseSimpleYaml(WIN_YML);
      const ver = win.version || 'latest';
      const lver = win.launcherVersion ? `v${win.launcherVersion}` : 'latest';
      const embed = new EmbedBuilder()
        .setTitle('🚀 Get the QUB3 Launcher')
        .setDescription(
          'Download the official self-updating **QUB3 Launcher** for **Windows** or **macOS** directly from the website:\n\n' +
            '### https://qub3.dev\n\n' +
            'The launcher automatically downloads and verifies every new game patch as soon as it drops.',
        )
        .setColor(COLOR_CYAN)
        .addFields(
          { name: 'Current Game Build', value: `\`${ver}\``, inline: true },
          { name: 'Launcher Version', value: `\`${lver}\``, inline: true },
          { name: 'Source Code', value: '[GitHub](https://github.com/Its-Mr-Y/qub3)', inline: true },
        )
        .setFooter({ text: 'Dockbot • Grand Hub Repair Bay' });
      if (avatarUrl) embed.setThumbnail(avatarUrl);
      await interaction.reply({ embeds: [embed] });
      return;
    }

    if (interaction.commandName === 'dockbot') {
      const t = await getTelemetry();
      const embed = new EmbedBuilder()
        .setTitle(`<:dockbot:${EMOJI_DOCKBOT}> Dockbot Diagnostics — Online & Sparking`)
        .setDescription(
          '*bzzt-whirrr!* Hull-repair chassis nominal. Plasma welder calibrated, holo-scanner active, and watching the Grand Hub docking bay for fresh QUB3 patches 24/7!',
        )
        .setColor(COLOR_GOLD)
        .addFields(
          { name: 'Plasma Welder', value: '🔥 2,400 K (Nominal)', inline: true },
          { name: 'Holo-Scanner', value: '💠 Tracking `#patch-notes` (30s)', inline: true },
          { name: 'Bot Uptime', value: `Online <t:${BOOT_TIME}:R>`, inline: true },
          {
            name: 'Grand Hub Server',
            value: t.online ? `🟢 Online (${t.pilots} active)` : '🔴 Maintenance',
            inline: true,
          },
          { name: 'Latest Build', value: `\`${t.win.version || 'unknown'}\``, inline: true },
          { name: 'Deck Mascot', value: `<:crumbpod:${EMOJI_CRUMBPOD}> Crumbpod Approved`, inline: true },
        )
        .setFooter({ text: 'Use /status, /patch, or /launcher anytime!' });
      if (avatarUrl) embed.setThumbnail(avatarUrl);
      await interaction.reply({ embeds: [embed] });
    }
  } catch (err) {
    log('interaction error:', err.message);
    if (interaction.deferred || interaction.replied) {
      await interaction
        .editReply('*bzzt!* Hit a stray weld spark — try that command again in a second!')
        .catch(() => {});
    } else {
      await interaction
        .reply({ content: '*bzzt!* Hit a stray weld spark — try that command again!', ephemeral: true })
        .catch(() => {});
    }
  }
});

let ticking = false;
let lastStatusAt = 0;
async function tick() {
  if (ticking || !client.isReady()) return;
  ticking = true;
  try {
    const state = loadState();
    const now = Date.now();
    if (now - lastStatusAt >= STATUS_EVERY_MS - 1000) {
      const t = await getTelemetry();
      await updatePresence(t);
      try {
        await syncStatusCard(state, t);
      } catch (err) {
        log('syncStatusCard error:', err.message);
      }
      lastStatusAt = now;
    }
    try {
      await syncPatchNotes(state);
    } catch (err) {
      log('syncPatchNotes error:', err.message);
    }
  } catch (err) {
    log('tick error:', err && err.stack ? err.stack : String(err));
  } finally {
    ticking = false;
  }
}

client.once('clientReady', async () => {
  log(`Dockbot connected as ${client.user.tag} (${client.user.id})`);
  await tick();
  setInterval(tick, POLL_MS);
});

client.on('error', err => log('client error:', err.message));

if (!BOT_TOKEN) {
  console.error('Missing DISCORD_BOT_TOKEN');
  process.exit(1);
}

client.login(BOT_TOKEN);
