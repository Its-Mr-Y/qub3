'use strict';

const api = window.qub3Launcher;
const native = window.qub3native;
const element = id => document.getElementById(id);
const primary = element('primary');
const check = element('check');
const bar = element('progress');
let pending = false;
let commandError = '';
let state = {
  installedVersion: null,
  latestVersion: null,
  phase: 'checking',
  percent: null,
  requiresUpdate: false,
  server: 'checking',
  error: null,
};

function presentation() {
  const target = state.latestVersion ? ' ' + state.latestVersion : '';
  const canPlay = state.server === 'online' && !state.requiresUpdate && !!api;
  const view = { message: '', label: 'Play', icon: 'play', value: 0, disabled: true };
  if (state.needsSteamLaunch) return { ...view, message: 'Open QUB3 Playtest from your Steam Library.' };
  if (state.steamPlaytest) return { ...view, message: 'Steam manages playtest updates.', disabled: !canPlay };
  switch (state.phase) {
    case 'checking':
      return { ...view, message: 'Checking for updates…', label: 'Checking', icon: 'busy', value: null };
    case 'current':
      if (!state.requiresUpdate) {
        return { ...view, message: 'Your desktop build is up to date.', value: 100, disabled: !canPlay };
      }
      // Keep the required update actionable if the feed changes during a check.
      return { ...view, message: 'A desktop update is required.', label: 'Update', icon: 'update', disabled: false };
    case 'available':
      return {
        ...view,
        message: 'Update required' + (target ? ' · Build' + target : '') + '.',
        label: 'Update',
        icon: 'update',
        disabled: false,
      };
    case 'downloading': {
      const value = Number.isFinite(state.percent) ? Math.min(100, Math.max(0, state.percent)) : null;
      return { ...view, message: 'Downloading build' + target + '…', label: 'Updating', icon: 'busy', value };
    }
    case 'ready':
      if (state.error) {
        return {
          ...view,
          message: 'Installation failed. Retry to install.',
          label: 'Retry install',
          icon: 'update',
          value: 100,
          disabled: false,
        };
      }
      return {
        ...view,
        message: 'Update downloaded. Restart to install.',
        label: 'Install update',
        icon: 'update',
        value: 100,
        disabled: false,
      };
    case 'installing':
      return { ...view, message: 'Restarting to install the update…', label: 'Installing', icon: 'busy', value: 100 };
    case 'error':
      return state.requiresUpdate
        ? {
            ...view,
            message: 'Update required. The last attempt failed.',
            label: 'Retry update',
            icon: 'update',
            disabled: false,
          }
        : { ...view, message: 'Couldn’t verify the latest build.', disabled: !canPlay };
    default:
      return state.requiresUpdate
        ? { ...view, message: 'Update required. Updater unavailable.', label: 'Update', icon: 'update' }
        : { ...view, message: 'Updater unavailable for this build.', disabled: !canPlay };
  }
}

function render() {
  const view = presentation();
  const server = { online: 'Online', offline: 'Offline', checking: 'Checking' };
  element('server-light').dataset.server = state.server;
  element('server-status').textContent = server[state.server] || 'Unknown';
  element('build-version').textContent = state.installedVersion || '—';
  element('build-status').textContent = commandError || view.message;
  element('build-status').title = typeof state.error === 'string' ? state.error : '';
  primary.disabled = pending || view.disabled;
  primary.title = view.label === 'Play' && state.server === 'offline' ? 'The game server is offline.' : '';
  element('action-icon').dataset.icon = view.icon;
  element('action-label').textContent = view.label;
  check.disabled = pending || !api || ['checking', 'downloading', 'ready', 'installing'].includes(state.phase);
  check.title = state.phase === 'unavailable' ? 'Refresh server status' : 'Check for updates and refresh server status';
  check.setAttribute('aria-label', check.title);
  if (view.value === null) bar.removeAttribute('value');
  else bar.value = view.value;
  element('percent').textContent =
    state.phase === 'downloading' && view.value !== null ? Math.floor(view.value) + '%' : '';
}

async function send(action) {
  if (pending || !api) return;
  pending = true;
  commandError = '';
  render();
  try {
    await action();
  } catch {
    commandError = 'The launcher couldn’t complete that action. Please retry.';
  } finally {
    pending = false;
    render();
  }
}

function receive(snapshot) {
  state = snapshot;
  commandError = '';
  render();
}

const feed = document.querySelector('.feed');
const newsDate = new Intl.DateTimeFormat('en', { month: 'long', day: 'numeric', year: 'numeric', timeZone: 'UTC' });

function renderNews(content) {
  const scrollTop = feed.scrollTop;
  const top = feed.getBoundingClientRect().top;
  const anchor =
    scrollTop > 0 && [...feed.querySelectorAll('article')].find(row => row.getBoundingClientRect().bottom > top);
  const offset = anchor ? anchor.getBoundingClientRect().top - top : 0;
  let nextAnchor = null;
  const fragment = document.createDocumentFragment();
  for (const group of content.groups) {
    const section = document.createElement('section');
    const time = document.createElement('time');
    time.className = 'edition';
    time.dateTime = group.date;
    time.textContent = newsDate.format(new Date(group.date + 'T00:00:00Z'));
    section.setAttribute('aria-label', time.textContent);
    section.append(time);
    for (const entry of group.entries) {
      const row = document.createElement('article');
      const title = document.createElement('h3');
      const body = document.createElement('p');
      title.textContent = entry.title;
      body.textContent = entry.body;
      row.dataset.key = group.date + '/' + entry.title;
      row.append(title, body);
      section.append(row);
      if (anchor && anchor.dataset.key === row.dataset.key) nextAnchor = row;
    }
    fragment.append(section);
  }
  feed.replaceChildren(fragment);
  feed.scrollTop = scrollTop;
  if (nextAnchor) feed.scrollTop += nextAnchor.getBoundingClientRect().top - top - offset;
}

async function startNews() {
  const placeholder = element('news-placeholder');
  if (!api?.getNews) {
    placeholder.textContent = 'Game news is unavailable.';
    return;
  }
  let pushed = false;
  const unsubscribe = api.onNews(content => {
    pushed = true;
    renderNews(content);
  });
  window.addEventListener('pagehide', unsubscribe, { once: true });
  try {
    const content = await api.getNews();
    if (!pushed) renderNews(content);
  } catch {
    if (!pushed) placeholder.textContent = 'Game news is unavailable.';
  }
}

primary.addEventListener('click', () => send(() => api.primary()));
check.addEventListener('click', () => send(() => api.check()));
if (typeof native?.quit === 'function') {
  element('quit').hidden = false;
  element('quit').addEventListener('click', () => native.quit());
}

async function start() {
  if (!api) {
    receive({ ...state, phase: 'unavailable', server: 'unknown' });
    return;
  }
  // A pushed update can arrive before the initial IPC response.
  let pushed = false;
  const unsubscribe = api.onState(snapshot => {
    pushed = true;
    receive(snapshot);
  });
  window.addEventListener('pagehide', unsubscribe, { once: true });
  try {
    const initial = await api.getState();
    if (!pushed) receive(initial);
  } catch {
    if (!pushed) receive({ ...state, phase: 'error', server: 'unknown' });
  }
}

render();
start();
startNews();
