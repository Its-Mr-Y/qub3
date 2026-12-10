'use strict';
const $ = s => document.querySelector(s),
  esc = s =>
    String(s ?? '').replace(
      /[&<>"']/g,
      c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c],
    );
const num = n => Number(n || 0).toLocaleString(),
  duration = s => (s >= 3600 ? `${Math.floor(s / 3600)}h ${Math.floor((s % 3600) / 60)}m` : `${Math.floor(s / 60)}m`),
  when = s => (s ? new Date(s).toLocaleString() : 'Never');
let data = null,
  selected = null,
  busy = false,
  view = 'testers';
function filtered() {
  const q = $('#search').value.trim().toLowerCase(),
    p = $('#presence').value;
  return data.testers
    .filter(t => t.registered && !/^tester-\d+$/i.test(t.label))
    .filter(
      t =>
        (p === 'all' || (p === 'online') === t.online > 0) &&
        [t.label, ...t.accounts.map(a => a.user), ...t.pilots.map(p => p.name)].join(' ').toLowerCase().includes(q),
    )
    .sort((a, b) => b.online - a.online || b.playSec - a.playSec || a.label.localeCompare(b.label));
}
function render() {
  if (!data) return;
  const s = data.summary;
  $('#metrics').innerHTML = [
    ['Online now', s.online],
    ['Registered testers', s.testers],
    ['Player accounts', s.accounts],
    ['Gameplay time', duration(s.playSec)],
    ['Ranked matches*', s.matches],
    ['Queued emails', s.pendingSuggestions],
  ]
    .map(([label, value]) => `<article class="metric"><span>${label}</span><strong>${esc(value)}</strong></article>`)
    .join('');
  $('#pending').textContent = s.pendingSuggestions ? `(${s.pendingSuggestions})` : '';
  const rows = filtered();
  if (!rows.some(t => t.id === selected)) selected = rows[0]?.id || null;
  $('#rows').innerHTML = rows
    .map(
      t =>
        `<tr class="${t.id === selected ? 'selected' : ''}"><td><button data-tester="${esc(t.id)}" aria-pressed="${t.id === selected}">${esc(t.label)}</button><small>${esc(t.accounts.map(a => a.user).join(', ') || 'No linked account')}${t.registered ? '' : ' · Historical / unassigned'}</small></td><td><span class="badge ${t.online ? 'online' : ''}">${t.online ? `${t.online} online` : 'Offline'}</span></td><td>${duration(t.playSec)}<small>${duration(t.weekSec)} connected / 7d</small></td><td>${num(t.matches)}<small>pilot results</small></td></tr>`,
    )
    .join('');
  $('#empty').hidden = rows.length > 0;
  renderDetail(rows.find(t => t.id === selected));
  $('#sessionrows').innerHTML =
    data.sessions
      .map(
        s =>
          `<tr><td>${esc(s.pilot || 'Unknown pilot')}<small>${esc(s.acct || 'Legacy session')}</small></td><td>${esc(s.label)}</td><td>${esc(when(s.start))}</td><td>${duration(s.secs)}</td><td><span class="badge ${s.live ? 'online' : ''}">${s.live ? 'Connected' : 'Ended'}</span></td></tr>`,
      )
      .join('') || '<tr><td colspan="5">No sessions recorded yet.</td></tr>';
  $('#mailstate').textContent = data.mailConfigured
    ? 'Email delivery configured'
    : 'Email not configured · submissions saved';
  $('#feedback').innerHTML =
    data.suggestions
      .map(
        r =>
          `<article class="message"><div class="messageheader"><b>${esc(r.category)} · ${esc(r.pilot || r.user)}</b><span class="badge ${r.status === 'sent' ? 'online' : 'pending'}">${r.status === 'sent' ? 'Accepted by mail server' : 'Queued for email'}</span></div><small>${esc(r.user)} / ${esc(r.tester)} · ${esc(when(r.at))}</small><p>${esc(r.text)}</p><small>Reference ${esc(r.id)}${r.attempts ? ` · ${r.attempts} delivery attempt(s)` : ''}</small></article>`,
      )
      .join('') || '<p class="empty">No suggestions yet. Testers can send one from the game menu.</p>';
}
const number = (name, value) => `<div class="number"><span>${esc(name)}</span><b>${esc(value)}</b></div>`;
function renderDetail(t) {
  if (!t) {
    $('#detail').innerHTML = '<p class="muted">No tester selected.</p>';
    return;
  }
  $('#detail').innerHTML =
    `<div class="detailtop"><div><p class="eyebrow">TESTER DETAILS</p><h2>${esc(t.label)}</h2></div><span class="badge ${t.online ? 'online' : ''}">${t.online ? 'Online' : 'Offline'}</span></div><p class="muted">${t.accounts.length} account(s) · ${t.pilots.length} pilot(s)</p><div class="numbers">${number('Gameplay', duration(t.playSec))}${number('Connected', duration(t.connectedSec))}${number('Sessions', num(t.sessions))}</div><p><small>Last seen: ${esc(when(t.lastSeen))}</small></p>${t.accounts.map(a => `<small>${esc(a.user)} · ${a.disabled ? 'Disabled' : 'Active'} · last login ${esc(when(a.lastLogin))}</small><br>`).join('')}${t.pilots.map(p => `<section class="pilot"><div class="pilothead"><div><h3>${esc(p.name)}</h3><small>${esc(p.hull)} · ${esc(p.activity)}</small></div><span class="badge">Rating ${num(p.rating)}</span></div><div class="numbers">${number('Credits', num(p.credits))}${number('Gameplay', duration(p.playSec))}${number('Win rate', p.matches ? Math.round((p.wins / p.matches) * 100) + '%' : '—')}${number('W / L / D', `${p.wins} / ${p.losses} / ${p.draws}`)}${number('Kills / deaths', `${p.kills} / ${p.deaths}`)}${number('K/D', p.deaths ? (p.kills / p.deaths).toFixed(2) : p.kills ? '∞' : '—')}</div><p><small>Tutorial ${p.tutorial ? 'completed' : 'not completed'} · ${num(p.matches)} ranked results</small></p><div class="skills">${p.skills.map(k => `<div class="skill"><span>${esc(k.name)}<small>${num(k.xp)} XP</small></span><b>Lv ${k.level}</b></div>`).join('')}</div><details class="fish"><summary>Fish collection · ${p.catches.length} species / ${num(p.catches.reduce((s, c) => s + c.count, 0))} catches</summary>${p.catches.map(c => `<div>${esc(c.name)} · ${num(c.count)}</div>`).join('') || '<p>No fish caught yet.</p>'}</details></section>`).join('') || '<p class="muted">No pilot stats yet.</p>'}`;
}
async function refresh() {
  if (busy) return;
  busy = true;
  $('#refresh').disabled = true;
  try {
    const r = await fetch('/api/monitor', {
      credentials: 'same-origin',
      cache: 'no-store',
      signal: AbortSignal.timeout(12000),
    });
    if (!r.ok)
      throw Error(
        r.status === 401
          ? 'Your session expired. Sign in at /login, then return here.'
          : r.status === 403
            ? 'This account does not have dashboard access.'
            : `Could not refresh (${r.status}).`,
      );
    data = await r.json();
    $('#status').hidden = true;
    $('#sync').textContent = `Updated ${new Date(data.at).toLocaleTimeString()}`;
    render();
  } catch (e) {
    $('#status').hidden = false;
    $('#status').textContent = e.message + (data ? ' Showing the last successful snapshot.' : '');
    $('#sync').textContent = 'Refresh failed';
  } finally {
    busy = false;
    $('#refresh').disabled = false;
  }
}
$('#rows').addEventListener('click', e => {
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
      for (const v of ['testers', 'sessions', 'suggestions']) $('#' + v).hidden = v !== view;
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
  a.download = 'qub3-testers-' + new Date().toISOString().slice(0, 10) + '.csv';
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
