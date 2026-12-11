// QUB3 desktop shell: opens the game from the QUB3 server in a native window with gaming-friendly Chromium flags.
'use strict';
const { app, BrowserWindow, ipcMain, shell, Menu, dialog, net } = require('electron');
const { createUpdateController } = require('./update-controller.cjs');
const { createNewsFeed } = require('./launcher-news.cjs');
const fs = require('fs'),
  path = require('path');
const { pathToFileURL } = require('url');
const distribution = require('./package.json').qub3Distribution;
const steamPlaytest = distribution === 'steam-playtest';

// Use the same data directory in development, installed builds and ZIP builds.
app.setName('QUB3');
app.setPath('userData', path.join(app.getPath('appData'), 'QUB3'));

const CFG_FILE = path.join(app.getPath('userData'), 'qub3-desktop.json');
// steamApp: 480 is Valve's public test app (Spacewar) until QUB3 has its own App ID
const cfg = { server: 'https://qub3.dev', fullscreen: true, vsync: true, width: 1600, height: 900, steamApp: 480 };
// the game page lives at /play/ (qub3.dev itself is the coming-soon page)
const GAME = () => {
  try {
    return new URL('/play/', cfg.server).href;
  } catch (e) {
    return cfg.server;
  }
};
try {
  Object.assign(cfg, JSON.parse(fs.readFileSync(CFG_FILE, 'utf8')));
} catch (e) {}
// A saved config must not grant another website access to the native bridge.
cfg.server = 'https://qub3.dev';
const bootVsync = cfg.vsync;
// startup log: %APPDATA%\QUB3\qub3-start.log, rewritten each launch, so a launch that shows nothing can be diagnosed
const LOG_FILE = path.join(app.getPath('userData'), 'qub3-start.log');
const primary = app.requestSingleInstanceLock(); // a second copy only adds a line to the log and leaves Steam alone
try {
  fs.mkdirSync(path.dirname(LOG_FILE), { recursive: true });
  if (primary) fs.writeFileSync(LOG_FILE, '');
} catch (e) {}
const log = (...a) => {
  try {
    fs.appendFileSync(LOG_FILE, `${new Date().toISOString()} ${a.join(' ')}\n`);
  } catch (e) {}
};
log(
  `QUB3 ${app.getVersion()} starting · electron ${process.versions.electron} · ${process.platform} ${process.arch} · args: ${process.argv.slice(1).join(' ') || 'none'}`,
);
process.on('uncaughtException', e => {
  log('uncaught error:', (e && e.stack) || e);
  try {
    dialog.showErrorBox('QUB3 hit a problem', String((e && e.stack) || e) + '\n\nDetails are in ' + LOG_FILE);
  } catch (x) {}
});
app.on('child-process-gone', (e, d) => log('child process gone:', d.type, d.reason, 'exit', d.exitCode));
app.on('render-process-gone', (e, wc, d) => log('game page process gone:', d.reason, 'exit', d.exitCode));
const save = () => {
  try {
    fs.mkdirSync(path.dirname(CFG_FILE), { recursive: true });
    fs.writeFileSync(CFG_FILE, JSON.stringify(cfg, null, 2));
  } catch (e) {}
};

// Chromium flags must be set before the app is ready. VSync changes therefore need a restart.
if (!cfg.vsync) {
  app.commandLine.appendSwitch('disable-gpu-vsync');
  app.commandLine.appendSwitch('disable-frame-rate-limit');
}
app.commandLine.appendSwitch('ignore-gpu-blocklist');
app.commandLine.appendSwitch('enable-gpu-rasterization');
app.commandLine.appendSwitch('disable-renderer-backgrounding');
app.commandLine.appendSwitch('disable-background-timer-throttling');
app.commandLine.appendSwitch('disable-backgrounding-occluded-windows');
app.commandLine.appendSwitch('force_high_performance_gpu');

// ---------- Steam: identity for sign-in, rich presence, overlay. Without a running Steam client the game still works as a guest.
let steam = null,
  steamErr = '';
// The overlay (Shift+Tab) forces Chromium's GPU work into the main process, which crashed on startup for some PCs: off unless "steamOverlay": true
const noSteam = !primary || (!steamPlaytest && (process.argv.includes('--no-steam') || cfg.steam === false));
let activeSteamApp;
if (noSteam) {
  steamErr = 'Steam disabled for this launch';
  if (primary) log('steam: disabled');
} else
  try {
    const sw = require('steamworks.js');
    // Steam supplies the Playtest App ID at launch. Keep standalone preferences out of that context.
    steam = steamPlaytest ? sw.init() : sw.init(cfg.steamApp);
    activeSteamApp = steamPlaytest ? steam.utils.getAppId() : cfg.steamApp;
    if (steamPlaytest && (!Number.isInteger(activeSteamApp) || activeSteamApp <= 0 || activeSteamApp === 480)) {
      throw new Error('Launch QUB3 Playtest from your Steam Library.');
    }
    log('steam: signed in to app', activeSteamApp);
    if (cfg.steamOverlay === true) {
      sw.electronEnableSteamOverlay();
      log('steam: overlay on');
    }
  } catch (e) {
    steam = null;
    steamErr = String((e && e.message) || e);
    log('steam: not available (' + steamErr + ')');
  }
const STEAM_IDENTITY = 'qub3'; // must match the server's STEAM_IDENTITY

if (!primary) log('another copy of QUB3 is already running');
Menu.setApplicationMenu(null);
let win = null;
const OFFLINE_URL = pathToFileURL(path.join(__dirname, 'offline.html')).href;
const LAUNCHER_FILE = path.join(__dirname, 'launcher', 'index.html');
const LAUNCHER_URL = pathToFileURL(LAUNCHER_FILE).href;
const fromGame = e => {
  try {
    if (!win || win.isDestroyed() || e.sender !== win.webContents || e.senderFrame !== win.webContents.mainFrame)
      return false;
    const url = new URL(e.senderFrame.url);
    return (
      url.origin === new URL(cfg.server).origin ||
      (url.protocol === 'file:' && [OFFLINE_URL, LAUNCHER_URL].includes(url.href.split(/[?#]/)[0]))
    );
  } catch (x) {
    return false;
  }
};

function isLauncher() {
  return !!win && !win.isDestroyed() && win.webContents.mainFrame?.url === LAUNCHER_URL;
}
function fromLauncher(event) {
  return fromGame(event) && event.senderFrame.url === LAUNCHER_URL;
}

const news = createNewsFeed({
  fetchNews: (url, options) => net.fetch(url, options),
  log,
  onChange(content) {
    if (isLauncher()) win.webContents.send('launcher-news-changed', content);
  },
});
let newsTimer = null;
function refreshLauncherNews() {
  if (isLauncher()) void news.refresh();
}

let server = 'checking';
let probing = false;
let healthTimer = null;
let updateTimer = null;
let enteringGame = false;
const updates = createUpdateController({
  installedVersion: app.getVersion(),
  log,
  notify() {
    if (isLauncher()) win.webContents.send('launcher-changed', launcherState());
  },
  onReady(version) {
    // The launcher has its own Install button. An already-running pilot may defer a restart.
    if (!win || win.isDestroyed() || !win.webContents.mainFrame?.url.startsWith(cfg.server + '/')) return;
    const options = {
      type: 'info',
      title: 'QUB3 update',
      message: `QUB3 ${version} is ready. Restart now to update?`,
      buttons: ['Restart now', 'Later'],
      defaultId: 1,
      cancelId: 1,
      noLink: true,
    };
    void dialog
      .showMessageBox(win, options)
      .then(({ response }) => {
        if (response === 0) updates.install();
        else log('updater: deferred until quit');
      })
      .catch(error => log('updater: dialog error', error.message));
  },
});
function launcherState() {
  return { ...updates.snapshot(), server, steamPlaytest, needsSteamLaunch: steamPlaytest && !steam };
}

async function checkHealth() {
  if (probing || !isLauncher()) return;
  probing = true;
  try {
    const response = await net.fetch(new URL('/api/health', cfg.server).href, {
      cache: 'no-store',
      credentials: 'omit',
      redirect: 'error',
      signal: AbortSignal.timeout(5000),
    });
    server = response.ok && (await response.text()).trim() === 'ok' ? 'online' : 'offline';
  } catch {
    server = 'offline';
  } finally {
    probing = false;
    if (isLauncher()) win.webContents.send('launcher-changed', launcherState());
  }
}

async function checkForUpdates() {
  await updates.check();
  // Retain background desktop updates once a player has entered the game.
  if (
    win &&
    !win.isDestroyed() &&
    win.webContents.mainFrame?.url.startsWith(cfg.server + '/') &&
    updates.snapshot().phase === 'available'
  ) {
    await updates.download();
  }
}

function startUpdater() {
  newsTimer = setInterval(refreshLauncherNews, 15 * 60 * 1000);
  newsTimer.unref();
  void checkHealth();
  healthTimer = setInterval(() => void checkHealth(), 60000);
  healthTimer.unref();
  if (!primary || !app.isPackaged || process.platform !== 'win32' || distribution === 'zip' || steamPlaytest) {
    updates.disable();
    log('updater: standalone installer updates disabled for this launch');
    return;
  }
  try {
    const updater = require('electron-updater').autoUpdater;
    updater.logger = {
      info: (...args) => log('updater:', ...args),
      warn: (...args) => log('updater: warning', ...args),
      error: (...args) => log('updater:', ...args),
      debug() {},
    };
    updates.attach(updater);
    void checkForUpdates();
    updateTimer = setInterval(() => void checkForUpdates(), 30 * 60 * 1000);
    updateTimer.unref();
  } catch (error) {
    updates.fail(error);
  }
}

app.on('before-quit', () => {
  clearInterval(newsTimer);
  if (updateTimer) clearInterval(updateTimer);
  if (healthTimer) clearInterval(healthTimer);
});

let gameLoadTimer = null,
  loadAttempt = 0;
function clearGameLoadTimer() {
  if (gameLoadTimer) {
    clearTimeout(gameLoadTimer);
    gameLoadTimer = null;
  }
}
function showOffline(message) {
  enteringGame = false;
  clearGameLoadTimer();
  if (!win || win.isDestroyed()) return;
  void win
    .loadFile(path.join(__dirname, 'offline.html'), { query: { server: cfg.server, err: message } })
    .catch(error => log('offline page failed:', error.message));
}
function loadGame() {
  if (!win || win.isDestroyed()) return;
  clearGameLoadTimer();
  log('loading', GAME());
  // A stalled connection must not strand players on an endless loading screen.
  gameLoadTimer = setTimeout(() => {
    log('game connection timed out');
    showOffline('Connection timed out');
  }, 30000);
  void win.loadURL(GAME()).catch(error => log('page load rejected:', error.message));
}
async function showLauncher() {
  ++loadAttempt;
  enteringGame = false;
  clearGameLoadTimer();
  if (!win || win.isDestroyed()) return;
  try {
    await win.loadFile(LAUNCHER_FILE);
    refreshLauncherNews();
    await checkHealth();
  } catch (error) {
    log('launcher page failed:', error.message);
    showOffline('Could not open the launcher');
  }
}

function launcherPrimary(event) {
  if (!fromLauncher(event) || enteringGame || (steamPlaytest && !steam)) return;
  const { phase, requiresUpdate } = updates.snapshot();
  if (phase === 'ready') {
    updates.install();
    return;
  }
  if (phase === 'available' || (phase === 'error' && requiresUpdate)) return updates.download();
  if (requiresUpdate || !['current', 'unavailable', 'error'].includes(phase)) return;
  enteringGame = true;
  loadGame();
}

function create() {
  win = new BrowserWindow({
    width: cfg.width,
    height: cfg.height,
    minWidth: 960,
    minHeight: 540,
    fullscreen: !!cfg.fullscreen,
    backgroundColor: '#070a12',
    title: 'QUB3',
    icon: path.join(__dirname, 'icon.png'),
    show: false,
    webPreferences: {
      preload: path.join(__dirname, 'preload.js'),
      contextIsolation: true,
      nodeIntegration: false,
      sandbox: true,
      backgroundThrottling: false,
      spellcheck: false,
    },
  });
  win.once('show', () => setImmediate(startUpdater));
  win.once('ready-to-show', () => {
    log('window ready');
    win.show();
  });
  // never stay invisible: if the first frame is slow (or the GPU struggles), show the window anyway
  setTimeout(() => {
    if (win && !win.isDestroyed() && !win.isVisible()) {
      log('window shown by fallback timer');
      win.show();
    }
  }, 5000);
  win.webContents.on('did-finish-load', () => {
    log('page loaded');
    clearGameLoadTimer();
  });
  win.webContents.on('did-fail-load', (e, code, desc, url, isMain) => {
    if (isMain) log('page failed to load:', code, desc);
    if (isMain && code !== -3 && !url.startsWith('file:')) {
      const attempt = loadAttempt;
      // Navigating synchronously from did-fail-load can leave Chromium's new
      // document without a compositor surface (a responsive but black window).
      setImmediate(() => {
        if (attempt === loadAttempt) showOffline(desc);
      });
    }
  });
  win.on('closed', () => {
    ++loadAttempt;
    clearGameLoadTimer();
    win = null;
  });
  void showLauncher();
  // other sites open in the normal browser, never inside the game window
  const openExternal = url => shell.openExternal(url).catch(error => log('external link failed:', error.message));
  win.webContents.setWindowOpenHandler(({ url }) => {
    if (/^https?:/.test(url)) openExternal(url);
    return { action: 'deny' };
  });
  const guardNavigation = (e, url) => {
    try {
      if (new URL(url).origin !== new URL(cfg.server).origin) {
        e.preventDefault();
        if (/^https?:/.test(url)) openExternal(url);
      }
    } catch (x) {
      e.preventDefault();
    }
  };
  win.webContents.on('will-navigate', guardNavigation);
  win.webContents.on('will-redirect', guardNavigation);
  win.webContents.on('before-input-event', (e, input) => {
    if (input.type !== 'keyDown') return;
    if (input.key === 'F11' || (input.key === 'Enter' && input.alt)) {
      win.setFullScreen(!win.isFullScreen());
      e.preventDefault();
    }
    if (input.key === 'F5') {
      win.reload();
      e.preventDefault();
    }
    if (input.key === 'F12' && input.control && input.shift) {
      win.webContents.toggleDevTools();
      e.preventDefault();
    }
  });
  win.on('enter-full-screen', () => {
    cfg.fullscreen = true;
    save();
  });
  win.on('leave-full-screen', () => {
    cfg.fullscreen = false;
    save();
  });
  win.on('resize', () => {
    if (!win.isFullScreen() && !win.isMaximized()) {
      const [w, h] = win.getSize();
      cfg.width = w;
      cfg.height = h;
      save();
    }
  });
}
ipcMain.handle('get', e =>
  fromGame(e) ? Object.assign({}, cfg, { bootVsync, version: app.getVersion(), platform: process.platform }) : null,
);
ipcMain.handle('set', (e, patch) => {
  if (!fromGame(e) || !patch || typeof patch !== 'object') return null;
  if (typeof patch.fullscreen === 'boolean') {
    cfg.fullscreen = patch.fullscreen;
    if (win) win.setFullScreen(patch.fullscreen);
  }
  if (typeof patch.vsync === 'boolean') cfg.vsync = patch.vsync;
  save();
  return Object.assign({}, cfg, { bootVsync, version: app.getVersion(), platform: process.platform });
});
ipcMain.handle('steam-info', e => {
  if (!fromGame(e)) return null;
  if (!steam) return { ok: false, err: steamErr || 'Steam is not running' };
  try {
    return {
      ok: true,
      app: activeSteamApp,
      name: steam.localplayer.getName(),
      id: String(steam.localplayer.getSteamId().steamId64),
    };
  } catch (x) {
    return { ok: false, err: String(x.message || x) };
  }
});
ipcMain.handle('steam-ticket', async e => {
  if (!fromGame(e) || !steam) return null;
  try {
    const t = await steam.auth.getAuthTicketForWebApi(STEAM_IDENTITY, 10);
    return t.getBytes().toString('hex');
  } catch (x) {
    return null;
  }
});
ipcMain.handle('steam-presence', (e, text) => {
  if (!fromGame(e) || !steam || typeof text !== 'string') return;
  try {
    steam.localplayer.setRichPresence('status', text.slice(0, 120));
  } catch (x) {}
});
ipcMain.handle('launcher-state', e => (fromLauncher(e) ? launcherState() : null));
ipcMain.handle('launcher-news', e => (fromLauncher(e) ? news.snapshot() : null));
ipcMain.handle('launcher-primary', launcherPrimary);
ipcMain.handle('launcher-check', async e => {
  if (fromLauncher(e)) await Promise.all([checkForUpdates(), checkHealth()]);
});
ipcMain.handle('update-state', e => (fromGame(e) ? updates.legacyState() : null));
ipcMain.handle('update-restart', e => (fromGame(e) ? updates.install() : false));
ipcMain.handle('relaunch', e => {
  if (fromGame(e)) {
    if (updates.snapshot().phase === 'installing' || updates.install()) return;
    app.relaunch();
    app.exit(0);
  }
});
ipcMain.handle('quit', e => {
  if (fromGame(e)) app.quit();
});
ipcMain.handle('retry', e => {
  if (fromGame(e)) void showLauncher();
});
app.on('second-instance', () => {
  if (win) {
    if (win.isMinimized()) win.restore();
    win.focus();
  }
});
app.whenReady().then(() => {
  if (primary) {
    log('creating window');
    create();
    return;
  }
  dialog.showErrorBox(
    'QUB3 is already running',
    "Another copy of QUB3 is open. If you can't see it, open Task Manager, end QUB3.exe, and start QUB3 again.",
  );
  app.quit();
});
app.on('window-all-closed', () => app.quit());
