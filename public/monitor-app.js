'use strict';
const $ = s => document.querySelector(s);
const esc = s =>
  String(s ?? '').replace(
    /[&<>"']/g,
    c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c],
  );
const dur = sec => {
  sec = Math.max(0, Math.floor(sec || 0));
  const h = Math.floor(sec / 3600),
    m = Math.floor((sec % 3600) / 60);
  return h ? `${h}h ${m}m` : m ? `${m}m` : sec ? `${sec}s` : '0m';
};
const rel = iso => {
  if (!iso) return 'Never';
  const s = Math.max(0, Math.floor((Date.now() - Date.parse(iso)) / 1000));
  if (s < 60) return 'Just now';
  if (s < 3600) return Math.floor(s / 60) + 'm ago';
  if (s < 86400) return Math.floor(s / 3600) + 'h ago';
  if (s < 7 * 86400) return Math.floor(s / 86400) + 'd ago';
  return new Date(iso).toLocaleDateString();
};
const fmtTime = iso => (iso ? new Date(iso).toLocaleString([], { dateStyle: 'medium', timeStyle: 'short' }) : '—');
const metric = (l, v, sub) =>
  `<div class="metric"><span>${esc(l)}</span><strong>${esc(v)}</strong>${sub ? `<small>${esc(sub)}</small>` : ''}</div>`;

let data = null,
  selected = null,
  view = 'testers';

const filtered = () => {
  const q = $('#search').value.trim().toLowerCase(),
    p = $('#presence').value,
    week = Date.now() - 7 * 864e5;
  return (data?.testers || [])
    .filter(t => t.registered && !/^tester-\d+$/i.test(t.label))
    .filter(t => {
      if (p === 'online' && !t.online) return false;
      if (p === 'active' && (!t.lastSeen || Date.parse(t.lastSeen) < week)) return false;
      if (!q) return true;
      return [
        t.label,
        t.id,
        ...t.accounts.map(a => a.user),
        ...t.pilots.map(x => `${x.name} ${x.mmo?.guildTag || ''} ${x.mmo?.archetype || ''}`),
      ]
        .join(' ')
        .toLowerCase()
        .includes(q);
    })
    .sort((a, b) => b.online - a.online || b.playSec - a.playSec || (b.lastSeen || '').localeCompare(a.lastSeen || ''));
};

function renderEngineBar() {
  const e = data.engine || {};
  const ntfy = e.ntfyConfigured
    ? '<span class="pill ok">ntfy Push: Active</span>'
    : '<span class="pill warn">ntfy Push: Needs Topic URL</span>';
  const mail = data.mailConfigured
    ? '<span class="pill ok">Spacemail SMTP: Ready</span>'
    : '<span class="pill warn">SMTP: Unconfigured</span>';
  $('#engineBar').innerHTML =
    `<span class="pill engine">Engine: ${esc(e.name || 'Unity Native')}</span>` +
    `<span class="pill">Windows OTA: <b>${esc(e.winVersion || '—')}</b></span>` +
    `<span class="pill">macOS OTA: <b>${esc(e.macVersion || '—')}</b></span>` +
    `<span class="pill">Server: <b>${esc(e.serverCommit || 'live')}</b></span>` +
    ntfy +
    mail;

  const qLink = $('#queueLink');
  const queueUrl = data.world?.approvals?.queueUrl;
  const pending = data.summary?.pendingSignups ?? 0;
  if (queueUrl) {
    qLink.href = queueUrl;
    qLink.textContent = pending > 0 ? `Approval Queue (${pending})` : 'Approval Queue';
    qLink.hidden = false;
  } else {
    qLink.hidden = true;
  }
}

function renderPilot(p) {
  const m = p.mmo || {};
  const lvl = m.level || 1;
  const guild = m.guildTag ? `[${m.guildTag}] ` : '';
  const stats = m.stats || {};
  const statHtml = ['atk', 'def', 'dex', 'agi', 'mnd']
    .map(k => `<span class="statpill"><b>${k.toUpperCase()}</b> ${stats[k] || 0}</span>`)
    .join('');
  const weapons = Array.isArray(m.weapons) && m.weapons.length ? m.weapons.join(' + ') : 'Default';
  const skills = (p.skills || [])
    .map(
      s =>
        `<div class="skill"><span>${esc(s.name)}</span><span>Lv ${s.level}<small>${s.xp.toLocaleString()} xp</small></span></div>`,
    )
    .join('');
  const catches = (p.catches || [])
    .sort((a, b) => b.count - a.count)
    .map(c => `${esc(c.name)} ×${c.count}`)
    .join(' · ');
  return (
    `<div class="pilot">` +
    `<div class="pilothead"><div><h3>${esc(guild + p.name)}</h3>` +
    `<small>Lv ${lvl} · ${esc(m.archetype || 'Balanced')} · ${esc(p.hull || 'Starter Hull')}${p.user ? ' · @' + esc(p.user) : ''}</small></div>` +
    `<span class="badge ${p.online ? 'online' : ''}">${esc(p.activity)}</span></div>` +
    `<div class="statpills">${statHtml}<span class="statpill heal"><b>HEAL</b> Lv ${m.healingLevel || 1}</span></div>` +
    `<div class="loadoutline"><span>Weapons:</span> <b>${esc(weapons)}</b> · <span>Gear:</span> <b>${m.gearEquipped || 0} eq / ${m.gearBag || 0} bag</b></div>` +
    `<div class="numbers">` +
    `<div class="number"><span>Playtime</span><b>${dur(p.playSec)}</b></div>` +
    `<div class="number"><span>Rating</span><b>${p.rating}</b></div>` +
    `<div class="number"><span>Matches</span><b>${p.matches}</b></div>` +
    `<div class="number"><span>W-L-D</span><b>${p.wins}-${p.losses}-${p.draws}</b></div>` +
    `<div class="number"><span>K / D</span><b>${p.kills} / ${p.deaths}</b></div>` +
    `<div class="number"><span>Credits</span><b>${(p.credits || 0).toLocaleString()}</b></div>` +
    `</div>` +
    `<div class="skills">${skills || '<span class="muted">No skill XP recorded yet.</span>'}</div>` +
    `<details class="fish"><summary>Fishing log (${(p.catches || []).reduce((s, c) => s + c.count, 0)} catches)</summary><p>${catches || 'No catches yet.'}</p></details>` +
    `</div>`
  );
}

function renderWorld() {
  const w = data.world || {};
  const sectors = w.sectors || [];
  $('#sectorGrid').innerHTML =
    sectors
      .map(
        s =>
          `<div class="sectorcard ${s.online > 0 ? 'active' : ''} ${s.bossActive ? 'boss' : ''}">` +
          `<div class="sectorhead"><strong>${esc(s.name)}</strong><span class="badge ${s.online > 0 ? 'online' : ''}">${s.online} online</span></div>` +
          `<div class="sectorband">${esc(s.band)}</div>` +
          `<div class="sectormeta">Meta: <span>${esc(s.metaStage || 'Idle')}</span></div>` +
          (s.bossActive
            ? `<div class="bossbar"><b>WORLD BOSS:</b> ${esc(s.bossName || 'Active')}${s.bossHpPct != null ? ` (${s.bossHpPct}% HP)` : ''}</div>`
            : `<div class="sectormeta muted">No active World Boss</div>`) +
          `</div>`,
      )
      .join('') || '<p class="empty">Sector telemetry unavailable.</p>';

  const wvw = w.wvw || { solaris: 0, obsidian: 0, objectives: [] };
  const totalScore = Math.max(1, (wvw.solaris || 0) + (wvw.obsidian || 0));
  const solPct = Math.round(((wvw.solaris || 0) / totalScore) * 100);
  const obsPct = 100 - solPct;
  const objHtml = (wvw.objectives || [])
    .map(
      o => `<span class="keep ${esc(o.owner || 'neutral')}">${esc(o.name)}: <b>${esc(o.owner || 'neutral')}</b></span>`,
    )
    .join('');

  const ap = w.approvals || { pending: 0, approved: 0, joined: 0, declined: 0, total: 0 };
  const guilds = w.guilds || [];
  const guildRows = guilds.length
    ? guilds
        .map(g => `<tr><td><b>[${esc(g.tag || '---')}]</b> ${esc(g.name || 'Unnamed')}</td><td>${g.members}</td></tr>`)
        .join('')
    : '<tr><td colspan="2" class="muted">No guilds created yet.</td></tr>';

  $('#worldCols').innerHTML =
    `<div class="worldpanel">` +
    `<h3>The Crucible — 2-Faction Warfront</h3>` +
    `<p class="muted">Auto-balanced Solaris Vanguard vs Obsidian Syndicate (separate from Guilds).</p>` +
    `<div class="wvwscores"><span class="sol">Solaris: <b>${(wvw.solaris || 0).toLocaleString()}</b></span><span class="obs">Obsidian: <b>${(wvw.obsidian || 0).toLocaleString()}</b></span></div>` +
    `<div class="wvwbar"><div class="solfill" style="width:${solPct}%"></div><div class="obsfill" style="width:${obsPct}%"></div></div>` +
    `<div class="keeps">${objHtml || '<span class="muted">Objectives idle</span>'}</div>` +
    `</div>` +
    `<div class="worldpanel">` +
    `<h3>Playtest Signups &amp; Approvals</h3>` +
    `<p class="muted">Zero-code Spacemail 1-click approvals + ntfy push alerts.</p>` +
    `<div class="numbers">` +
    `<div class="number"><span>Pending</span><b>${ap.pending}</b></div>` +
    `<div class="number"><span>Approved</span><b>${ap.approved}</b></div>` +
    `<div class="number"><span>Joined</span><b>${ap.joined}</b></div>` +
    `</div>` +
    `<div class="panelactions">${ap.queueUrl ? `<a class="btnlink" href="${esc(ap.queueUrl)}">Open Batch Approval Queue</a>` : ''}<span class="muted">Market Listings: <b>${w.marketListings || 0}</b></span></div>` +
    `</div>` +
    `<div class="worldpanel">` +
    `<h3>Active Guilds (${guilds.length})</h3>` +
    `<div class="roster mini"><table><thead><tr><th>Guild</th><th>Members</th></tr></thead><tbody>${guildRows}</tbody></table></div>` +
    `</div>`;
}

function render() {
  if (!data) return;
  const s = data.summary;
  $('#sync').textContent = 'Synced ' + new Date(data.at).toLocaleTimeString();
  renderEngineBar();

  $('#metrics').innerHTML = [
    metric('Online Pilots', s.online, `${s.activeWorldBosses || 0} World Bosses`),
    metric('Pending Signups', s.pendingSignups ?? 0, `${s.testers} approved testers`),
    metric('Active Guilds', s.guilds ?? 0, `${s.marketListings ?? 0} market listings`),
    metric('Total Accounts', s.accounts, 'Unity Native'),
    metric('Total Playtime', dur(s.playSec), `${s.matches} ranked matches`),
    metric('Feedback Queue', s.pendingSuggestions, data.mailConfigured ? 'SMTP ready' : 'Local outbox'),
  ].join('');

  const list = filtered();
  if (!list.some(t => t.id === selected)) selected = list[0]?.id || null;
  $('#roster').innerHTML = list.length
    ? `<table><thead><tr><th>Tester</th><th>Status</th><th>Last seen</th><th>7-day</th><th>Playtime</th><th>Pilots</th></tr></thead><tbody>` +
      list
        .map(t => {
          const topLv = Math.max(0, ...t.pilots.map(p => p.mmo?.level || 1));
          return (
            `<tr class="${t.id === selected ? 'selected' : ''}">` +
            `<td><button type="button" data-tester="${esc(t.id)}">${esc(t.label)}</button><small>${esc(t.accounts.map(a => a.user).join(', ') || 'No account')}</small></td>` +
            `<td><span class="badge ${t.online ? 'online' : ''}">${t.online ? 'Online' : 'Offline'}</span></td>` +
            `<td>${esc(rel(t.lastSeen))}</td><td>${dur(t.weekSec)}</td><td>${dur(t.playSec)}</td>` +
            `<td>${t.pilots.length}${topLv ? ` <small>Lv ${topLv}</small>` : ''}</td></tr>`
          );
        })
        .join('') +
      `</tbody></table>`
    : '<p class="empty">No testers match the current filter.</p>';

  const cur = list.find(t => t.id === selected);
  $('#detail').innerHTML = cur
    ? `<div class="detailtop"><div><h2>${esc(cur.label)}</h2><small>${cur.registered ? 'Approved tester' : 'Unassigned'} · ${cur.accounts.length} account(s)</small></div>` +
      `<span class="badge ${cur.online ? 'online' : ''}">${cur.online ? 'Online now' : 'Last seen ' + esc(rel(cur.lastSeen))}</span></div>` +
      `<div class="numbers"><div class="number"><span>Sessions</span><b>${cur.sessions}</b></div>` +
      `<div class="number"><span>Last 7 days</span><b>${dur(cur.weekSec)}</b></div>` +
      `<div class="number"><span>Total playtime</span><b>${dur(cur.playSec)}</b></div></div>` +
      (cur.pilots.length ? cur.pilots.map(renderPilot).join('') : '<p class="empty">No pilot profile yet.</p>')
    : '<p class="empty">Select a tester to inspect their Unity MMO progress.</p>';

  renderWorld();

  $('#sessionTable').innerHTML = data.sessions.length
    ? `<table><thead><tr><th>Tester</th><th>Pilot</th><th>Started</th><th>Duration</th><th>Status</th></tr></thead><tbody>` +
      data.sessions
        .map(
          x =>
            `<tr><td>${esc(x.label)}<small>${esc(x.acct || '')}</small></td><td>${esc(x.pilot || '—')}</td><td>${esc(fmtTime(x.start))}</td><td>${dur(x.secs)}</td>` +
            `<td><span class="badge ${x.live ? 'online' : ''}">${x.live ? 'Live' : 'Ended'}</span></td></tr>`,
        )
        .join('') +
      `</tbody></table>`
    : '<p class="empty">No recorded sessions yet.</p>';

  $('#feedback').innerHTML = data.suggestions.length
    ? data.suggestions
        .map(
          x =>
            `<article class="message"><div class="messageheader"><strong>${esc(x.category)}</strong>` +
            `<span class="badge ${x.status === 'sent' ? 'online' : 'pending'}">${esc(x.status)}</span></div>` +
            `<p>${esc(x.text)}</p><small>${esc(x.tester || x.user || 'Tester')} · ${esc(x.pilot || 'No pilot')} · ${esc(fmtTime(x.at))}</small></article>`,
        )
        .join('')
    : '<p class="empty">No tester feedback yet.</p>';
}

async function refresh() {
  $('#refresh').disabled = true;
  try {
    const r = await fetch('/api/monitor', { cache: 'no-store' });
    if (r.status === 401) {
      location.href = '/login';
      return;
    }
    const j = await r.json();
    if (!r.ok) throw new Error(j.error || 'Could not load dashboard.');
    data = j;
    $('#status').hidden = true;
    render();
  } catch (e) {
    $('#status').hidden = false;
    $('#status').textContent = e.message;
  } finally {
    $('#refresh').disabled = false;
  }
}

$('#roster').addEventListener('click', e => {
  const b = e.target.closest('[data-tester]');
  if (b) {
    selected = b.dataset.tester;
    render();
  }
});
$('#search').addEventListener('input', render);
$('#presence').addEventListener('change', render);
$('#refresh').onclick = refresh;
document.querySelectorAll('[data-view]').forEach(
  b =>
    (b.onclick = () => {
      view = b.dataset.view;
      for (const v of ['testers', 'world', 'sessions', 'suggestions']) $('#' + v).hidden = v !== view;
      document.querySelectorAll('[data-view]').forEach(x => x.setAttribute('aria-pressed', String(x === b)));
    }),
);
$('#export').onclick = () => {
  if (!data) return;
  const rows = [
    [
      'Tester',
      'Account',
      'Pilot',
      'Guild',
      'Pilot Level',
      'Build Archetype',
      'Healing Lv',
      'Weapons',
      'Online',
      'Gameplay minutes',
      'Rating',
      'Matches',
      'Wins',
      'Losses',
      'Kills',
      'Deaths',
      'Credits',
    ],
    ...filtered().flatMap(t =>
      t.pilots.map(p => [
        t.label,
        p.user || '',
        p.name,
        p.mmo?.guildTag || '',
        p.mmo?.level || 1,
        p.mmo?.archetype || 'Balanced',
        p.mmo?.healingLevel || 1,
        (p.mmo?.weapons || []).join(' + '),
        p.online,
        Math.floor(p.playSec / 60),
        p.rating,
        p.matches,
        p.wins,
        p.losses,
        p.kills,
        p.deaths,
        p.credits,
      ]),
    ),
  ];
  const csv = rows
    .map(r =>
      r
        .map(
          v =>
            '"' +
            String(v)
              .replace(/^[=+@\-\t\r]/, "'$&")
              .replace(/"/g, '""') +
            '"',
        )
        .join(','),
    )
    .join('\r\n');
  const url = URL.createObjectURL(new Blob(['\ufeff' + csv], { type: 'text/csv;charset=utf-8' })),
    a = document.createElement('a');
  a.href = url;
  a.download = 'qub3-unity-testers-' + new Date().toISOString().slice(0, 10) + '.csv';
  a.click();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
};
refresh();
setInterval(() => {
  if (!document.hidden) refresh();
}, 15000);
document.addEventListener('visibilitychange', () => {
  if (!document.hidden) refresh();
});
