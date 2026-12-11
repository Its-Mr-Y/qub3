'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const { EventEmitter } = require('node:events');
const { pathToFileURL } = require('node:url');
const root = path.resolve(__dirname, '..');
const source = fs.readFileSync(path.join(root, 'main.js'), 'utf8');
const requireMain = require('node:module').createRequire(path.join(root, 'main.js'));
const tick = () => new Promise(resolve => setImmediate(resolve));

async function boot(options = {}) {
  const handlers = new Map(),
    logs = [],
    writes = [],
    intervals = [],
    timers = [],
    windows = [];
  const calls = {
    checks: 0,
    installs: 0,
    updaterLoads: 0,
    steamLoads: 0,
    dialogs: [],
    external: [],
    flags: [],
    quit: 0,
    relaunch: 0,
  };
  const app = new EventEmitter();
  Object.assign(app, {
    isPackaged: options.packaged !== false,
    setName: name => {
      calls.name = name;
    },
    setPath: (key, value) => {
      calls[key] = value;
    },
    getPath: key => (key === 'appData' ? 'C:\\FakeAppData' : calls.userData),
    getVersion: () => '0.3.0',
    requestSingleInstanceLock: () => options.primary !== false,
    commandLine: { appendSwitch: flag => calls.flags.push(flag) },
    whenReady: () => Promise.resolve(),
    quit: () => {
      calls.quit++;
      app.emit('before-quit');
    },
    relaunch: () => {
      calls.relaunch++;
    },
    exit: () => {},
  });
  class Window extends EventEmitter {
    constructor(config) {
      super();
      this.config = config;
      this.visible = false;
      this.urls = [];
      this.webContents = new EventEmitter();
      Object.assign(this.webContents, {
        mainFrame: { url: 'https://qub3.dev/play/' },
        send: () => {},
        setWindowOpenHandler: handler => {
          this.openHandler = handler;
        },
        toggleDevTools: () => {},
      });
      windows.push(this);
    }
    show() {
      this.visible = true;
      this.emit('show');
    }
    isVisible() {
      return this.visible;
    }
    isDestroyed() {
      return false;
    }
    loadURL(url) {
      this.webContents.mainFrame.url = url;
      this.urls.push(url);
      return Promise.resolve();
    }
    loadFile(file, options) {
      this.webContents.mainFrame.url = pathToFileURL(file).href;
      this.offline = { file, options };
      return Promise.resolve();
    }
    isFullScreen() {
      return !!this.config.fullscreen;
    }
    isMaximized() {
      return false;
    }
    isMinimized() {
      return false;
    }
    setFullScreen(value) {
      this.config.fullscreen = value;
    }
    getSize() {
      return [1280, 720];
    }
    reload() {}
    focus() {}
  }
  const updater = new EventEmitter();
  updater.checkForUpdates = async () => {
    calls.checks++;
    updater.emit('checking-for-update');
    if (options.check) return options.check(updater);
    updater.emit('update-not-available', { version: '0.3.0' });
    return null;
  };
  updater.quitAndInstall = (...args) => {
    calls.installs++;
    calls.installArgs = args;
  };
  const dialog = {
    showErrorBox: (...args) => calls.dialogs.push(args),
    showMessageBox: async (...args) => {
      calls.dialogs.push(args.at(-1));
      if (options.dialogError) throw new Error('dialog unavailable');
      return { response: options.response ?? 1 };
    },
  };
  const fakeProcess = new EventEmitter();
  Object.assign(fakeProcess, {
    argv: ['electron', ...(options.args || [])],
    versions: { electron: '45.6.1' },
    platform: 'win32',
    arch: 'x64',
  });
  const context = vm.createContext({
    URL,
    AbortSignal,
    __dirname: root,
    process: fakeProcess,
    setImmediate,
    setTimeout: (fn, ms) => {
      const timer = { fn, ms };
      timers.push(timer);
      return timer;
    },
    clearTimeout: timer => {
      timer.cleared = true;
    },
    setInterval: (fn, ms) => {
      const timer = { fn, ms, unref() {} };
      intervals.push(timer);
      return timer;
    },
    clearInterval: timer => {
      if (timer) timer.cleared = true;
    },
    require: name => {
      if (name === 'electron')
        return {
          app,
          net: { fetch: async () => ({ ok: true, text: async () => 'ok' }) },
          BrowserWindow: Window,
          ipcMain: { handle: (name, fn) => handlers.set(name, fn) },
          shell: {
            openExternal: async url => {
              calls.external.push(url);
            },
          },
          Menu: { setApplicationMenu() {} },
          dialog,
        };
      if (name === 'fs')
        return {
          readFileSync: () => JSON.stringify(options.config || {}),
          mkdirSync() {},
          writeFileSync: (...args) => writes.push(args),
          appendFileSync: (file, line) => logs.push(line),
        };
      if (name === './package.json') return { qub3Distribution: options.distribution || 'nsis' };
      if (name === 'electron-updater') {
        calls.updaterLoads++;
        if (options.updaterError) throw new Error('updater missing');
        return { autoUpdater: updater };
      }
      if (name === 'steamworks.js') {
        calls.steamLoads++;
        if (options.steamAppId !== undefined)
          return {
            init(...args) {
              calls.steamInitArgs = args;
              return {
                utils: { getAppId: () => options.steamAppId },
                localplayer: { getName: () => 'Fixture', getSteamId: () => ({ steamId64: 1n }) },
              };
            },
          };
        throw new Error('Steam unavailable');
      }
      return requireMain(name);
    },
  });
  vm.runInContext(source, context, { filename: 'main.js' });
  await tick();
  const win = windows[0];
  const event = win && { sender: win.webContents, senderFrame: win.webContents.mainFrame };
  const invoke = (name, ...args) => handlers.get(name)(event, ...args);
  const show = async () => {
    win.emit('ready-to-show');
    await tick();
    await tick();
  };
  return { app, calls, handlers, logs, writes, intervals, timers, win, event, updater, invoke, show };
}

test('checks only after showing the window; repeats every 30 minutes and clears on quit', async () => {
  const h = await boot();
  assert.equal(h.calls.checks, 0);
  await h.show();
  assert.equal(h.calls.checks, 1);
  assert.equal(h.updater.autoDownload, false);
  assert.equal(h.updater.autoInstallOnAppQuit, true);
  assert.equal(h.intervals.find(timer => timer.ms === 1800000).ms, 1800000);
  h.intervals.find(timer => timer.ms === 1800000).fn();
  await tick();
  assert.equal(h.calls.checks, 2);
  h.app.quit();
  assert.equal(h.intervals.find(timer => timer.ms === 1800000).cleared, true);
});

test('five-second fallback also starts the updater', async () => {
  const h = await boot();
  const fallback = h.timers.find(t => t.ms === 5000);
  fallback.fn();
  await tick();
  assert.equal(h.win.visible, true);
  assert.equal(h.calls.checks, 1);
});

for (const options of [{ packaged: false }, { distribution: 'zip' }]) {
  test(`skips updater in ${JSON.stringify(options)}`, async () => {
    const h = await boot(options);
    await h.show();
    assert.equal(h.calls.updaterLoads, 0);
    assert.equal(h.invoke('update-state').status, 'disabled');
    assert.equal(h.invoke('update-restart'), false);
  });
}

test('second instance appends logs, avoids Steam/updater and does not rewrite data', async () => {
  const h = await boot({ primary: false });
  assert.equal(h.win, undefined);
  assert.equal(h.calls.steamLoads, 0);
  assert.equal(h.calls.updaterLoads, 0);
  assert.equal(h.writes.length, 0);
  assert.ok(h.logs.some(line => line.includes('already running')));
  assert.equal(h.calls.dialogs[0][0], 'QUB3 is already running');
});

test('Playtest uses the Steam launch context with legacy standalone preferences and opens the hosted login', async () => {
  const h = await boot({ distribution: 'steam-playtest', steamAppId: 123456, config: { steamApp: 480, steam: false } });
  await h.show();
  assert.deepEqual(h.calls.steamInitArgs, []);
  assert.equal(h.invoke('steam-info').app, 123456);
  assert.equal(h.invoke('launcher-state').needsSteamLaunch, false);
  assert.equal(h.calls.updaterLoads, 0);
  h.invoke('launcher-primary');
  assert.equal(h.win.urls[0], 'https://qub3.dev/play/');
  assert.equal(h.invoke('update-restart'), false);
});

test('a missing Steam context or Spacewar context leaves the Playtest at the launcher', async () => {
  for (const steamAppId of [undefined, 0, 480]) {
    const h = await boot({ distribution: 'steam-playtest', steamAppId });
    await h.show();
    assert.equal(h.invoke('launcher-state').needsSteamLaunch, true);
    assert.equal(h.invoke('steam-info').ok, false);
    h.invoke('launcher-primary');
    assert.equal(h.win.urls.length, 0);
    assert.equal(h.calls.updaterLoads, 0);
  }
});

test('progress is exposed precisely and logged once per ten-percent bucket; Later keeps install-on-quit', async () => {
  const h = await boot();
  await h.show();
  h.invoke('launcher-primary');
  h.updater.emit('update-available', { version: '0.3.1' });
  for (const percent of [0, 1, 9, 10, 11, 49, 100]) h.updater.emit('download-progress', { percent });
  const progress = h.logs.filter(line => /updater: download \d/.test(line));
  assert.equal(progress.length, 4);
  h.updater.emit('update-downloaded', { version: '0.3.1' });
  await tick();
  assert.equal(h.invoke('update-state').status, 'downloaded');
  assert.equal(h.invoke('update-state').percent, 100);
  assert.equal(h.calls.dialogs[0].message, 'QUB3 0.3.1 is ready. Restart now to update?');
  assert.equal(h.calls.installs, 0);
  assert.equal(h.updater.autoInstallOnAppQuit, true);
  h.intervals.find(timer => timer.ms === 1800000).fn();
  await tick();
  assert.equal(h.calls.checks, 1, 'pending download is retained, without another check');
});

test('Restart now installs once even if the game also requests restart', async () => {
  const h = await boot({ response: 0 });
  await h.show();
  h.invoke('launcher-primary');
  assert.equal(h.invoke('update-restart'), false);
  h.updater.emit('update-downloaded', { version: '0.3.1' });
  await tick();
  await tick();
  assert.equal(h.calls.installs, 1);
  assert.equal(h.invoke('update-restart'), false);
  assert.deepEqual(h.calls.installArgs, [false, true]);
});

test('game restart and legacy relaunch install a pending update', async () => {
  for (const channel of ['update-restart', 'relaunch']) {
    const h = await boot();
    await h.show();
    h.updater.emit('update-downloaded', { version: '0.3.1' });
    await tick();
    h.invoke(channel);
    await tick();
    assert.equal(h.calls.installs, 1);
    assert.equal(h.calls.relaunch, 0);
  }
});

test('installer errors emitted by electron-updater allow a later retry', async () => {
  const h = await boot();
  await h.show();
  h.updater.emit('update-downloaded', { version: '0.3.1' });
  await tick();
  h.updater.quitAndInstall = () => h.updater.emit('error', new Error('installer could not start'));
  assert.equal(h.invoke('update-restart'), true);
  await tick();
  assert.equal(h.invoke('update-state').status, 'error');
  assert.equal(h.invoke('update-restart'), true);
  await tick();
  assert.equal(h.calls.quit, 0);
});

for (const failure of ['404', 'bad YAML', 'offline']) {
  test(`update failure (${failure}) leaves game running and permits next check`, async () => {
    const h = await boot({
      check: async () => {
        throw new Error(failure);
      },
    });
    await h.show();
    assert.equal(h.invoke('update-state').error, failure);
    assert.equal(h.win.visible, true);
    assert.equal(h.calls.quit, 0);
    h.intervals.find(timer => timer.ms === 1800000).fn();
    await tick();
    assert.equal(h.calls.checks, 2);
  });
}

test('download rejection is handled and concurrent interval checks are skipped', async () => {
  let rejectDownload;
  const h = await boot({ check: async updater => updater.emit('update-available', { version: '0.3.1' }) });
  h.updater.downloadUpdate = () =>
    new Promise((resolve, reject) => {
      rejectDownload = reject;
    });
  await h.show();
  const downloading = h.invoke('launcher-primary');
  h.intervals.find(timer => timer.ms === 1800000).fn();
  await tick();
  assert.equal(h.calls.checks, 1);
  rejectDownload(new Error('download interrupted'));
  await downloading;
  assert.equal(h.invoke('update-state').error, 'download interrupted');
});

test('updater initialization and dialog failures remain nonfatal', async () => {
  const missing = await boot({ updaterError: true });
  await missing.show();
  assert.equal(missing.invoke('update-state').status, 'error');
  assert.equal(missing.calls.quit, 0);
  const h = await boot({ dialogError: true });
  await h.show();
  h.invoke('launcher-primary');
  h.updater.emit('update-downloaded', { version: '0.3.1' });
  await tick();
  assert.equal(h.invoke('update-state').status, 'downloaded');
  assert.equal(h.invoke('update-restart'), true);
  await tick();
  assert.equal(h.calls.installs, 1);
});

test('all IPC rejects foreign senders, external pages, unrelated files and subframes', async () => {
  const h = await boot();
  await h.show();
  const before = h.win.urls.length;
  for (const url of ['https://evil.example/', 'file:///C:/unrelated.html']) {
    h.event.senderFrame.url = url;
    for (const handler of h.handlers.values()) await handler(h.event, { fullscreen: false });
  }
  const trustedUrl = 'https://qub3.dev/play/';
  for (const badEvent of [
    { sender: {}, senderFrame: { url: trustedUrl } },
    { sender: h.win.webContents, senderFrame: { url: trustedUrl } },
  ])
    for (const handler of h.handlers.values()) await handler(badEvent, {});
  assert.equal(h.calls.quit, 0);
  assert.equal(h.calls.relaunch, 0);
  assert.equal(h.calls.installs, 0);
  assert.equal(h.win.urls.length, before);
  h.event.senderFrame.url = pathToFileURL(path.join(root, 'offline.html')).href + '?err=offline';
  h.invoke('retry');
  await tick();
  assert.equal(h.win.urls.length, before, 'retry returns to the launcher');
  h.invoke('launcher-primary');
  assert.equal(h.win.urls.length, before + 1);
  assert.equal(h.invoke('get').version, '0.3.0');
});

test('startup waits for Play before loading the remote game, with a timeout fallback', async () => {
  const h = await boot();
  assert.equal(h.win.offline.file, path.join(root, 'launcher', 'index.html'));
  assert.equal(h.win.urls.length, 0);
  assert.equal(
    h.timers.some(timer => timer.ms === 200),
    false,
    'navigation waits for first local frame',
  );
  await h.show();
  h.invoke('launcher-primary');
  assert.equal(h.win.urls[0], 'https://qub3.dev/play/');
  h.timers.find(timer => timer.ms === 30000).fn();
  assert.equal(h.win.offline.file, path.join(root, 'offline.html'));
  assert.equal(h.win.offline.options.query.err, 'Connection timed out');
});

test('successful navigation cancels the connection timeout', async () => {
  const h = await boot();
  await h.show();
  h.invoke('launcher-primary');
  const timeout = h.timers.find(timer => timer.ms === 30000);
  h.win.webContents.emit('did-finish-load');
  assert.equal(timeout.cleared, true);
});

test('closing the launcher prevents a stale Play request from loading the game', async () => {
  const h = await boot();
  await h.show();
  h.win.emit('closed');
  h.invoke('launcher-primary');
  assert.equal(h.win.urls.length, 0);
});

test('bundled startup page can read version and quit through the guarded bridge', async () => {
  const h = await boot();
  h.event.senderFrame.url = pathToFileURL(path.join(root, 'launcher', 'index.html')).href;
  assert.equal(h.invoke('get').version, '0.3.0');
  h.invoke('quit');
  assert.equal(h.calls.quit, 1);
});

test('guest startup, config paths, sandbox, flags and settings remain available', async () => {
  const h = await boot({ config: { vsync: false, steamOverlay: false } });
  assert.equal(h.calls.userData, path.join('C:\\FakeAppData', 'QUB3'));
  assert.equal(h.invoke('steam-info').ok, false);
  assert.equal(await h.invoke('steam-ticket'), null);
  assert.ok(h.calls.flags.includes('disable-gpu-vsync'));
  assert.ok(h.calls.flags.includes('disable-background-timer-throttling'));
  assert.equal(h.win.config.webPreferences.sandbox, true);
  assert.equal(h.win.config.webPreferences.contextIsolation, true);
  assert.equal(h.win.config.webPreferences.nodeIntegration, false);
  assert.equal(h.invoke('set', { vsync: true }).bootVsync, false);
  assert.equal(h.invoke('get').vsync, true);
  const disabled = await boot({ args: ['--no-steam'] });
  assert.equal(disabled.calls.steamLoads, 0);
});

test('external navigation and redirects are blocked; offline page loads on failure', async () => {
  const h = await boot();
  for (const eventName of ['will-navigate', 'will-redirect']) {
    let blocked = false;
    h.win.webContents.emit(
      eventName,
      {
        preventDefault: () => {
          blocked = true;
        },
      },
      'https://elsewhere.example/',
    );
    assert.equal(blocked, true);
  }
  assert.equal(h.calls.external.length, 2);
  h.win.webContents.emit('did-fail-load', {}, -105, 'ERR_NAME_NOT_RESOLVED', 'https://qub3.dev/play/', true);
  assert.equal(h.win.offline.file, path.join(root, 'launcher', 'index.html'), 'fallback must not navigate reentrantly');
  await tick();
  assert.equal(h.win.offline.file, path.join(root, 'offline.html'));
});

test('game preload preserves the existing API and its two updater methods', () => {
  let bridge;
  const invoked = [];
  vm.runInNewContext(fs.readFileSync(path.join(root, 'preload.js'), 'utf8'), {
    location: new URL('https://qub3.dev/play/'),
    require: () => ({
      contextBridge: {
        exposeInMainWorld: (name, api) => {
          assert.equal(name, 'qub3native');
          bridge = api;
        },
      },
      ipcRenderer: {
        invoke: (...args) => {
          invoked.push(args);
        },
      },
    }),
  });
  for (const name of ['get', 'set', 'relaunch', 'quit', 'retry']) assert.equal(typeof bridge[name], 'function');
  for (const name of ['info', 'ticket', 'presence']) assert.equal(typeof bridge.steam[name], 'function');
  bridge.update.state();
  bridge.update.restart();
  assert.deepEqual(invoked, [['update-state'], ['update-restart']]);
});
