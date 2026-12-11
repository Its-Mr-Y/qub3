'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const { EventEmitter } = require('node:events');
const { createRequire } = require('node:module');
const { pathToFileURL } = require('node:url');

const root = path.resolve(__dirname, '..');
const appRequire = createRequire(path.join(root, 'main.js'));
const installedVersion = appRequire('./package.json').version;
const nextVersion = installedVersion.replace(/\d+$/, number => String(Number(number) + 1));
const gameUrl = 'https://qub3.dev/play/';
const tick = () => new Promise(resolve => setImmediate(resolve));

function deferred() {
  let resolve, reject;
  const promise = new Promise((pass, fail) => {
    resolve = pass;
    reject = fail;
  });
  return { promise, resolve, reject };
}

// Exercise the shipping main process and sandboxed preload together. Only native
// Electron APIs, timers, disk I/O and the update/health transport are doubles.
async function openLauncher({ check, download } = {}) {
  const handlers = new Map(),
    renderer = new EventEmitter(),
    updater = new EventEmitter();
  const navigation = [],
    installs = [],
    requests = [],
    dialogs = [];
  let checks = 0,
    downloads = 0,
    window;
  const fsMock = {
    readFileSync: () => '{}',
    mkdirSync() {},
    writeFileSync() {},
    appendFileSync() {},
  };
  const timer = () => ({ unref() {} });
  const app = Object.assign(new EventEmitter(), {
    isPackaged: true,
    setName() {},
    setPath() {},
    getPath: () => root,
    getVersion: () => installedVersion,
    requestSingleInstanceLock: () => true,
    commandLine: { appendSwitch() {} },
    whenReady: () => Promise.resolve(),
    quit() {},
    exit() {},
  });
  class TestWindow extends EventEmitter {
    constructor() {
      super();
      window = this;
      this.webContents = Object.assign(new EventEmitter(), {
        mainFrame: { url: 'about:blank' },
        setWindowOpenHandler() {},
        getURL: () => this.webContents.mainFrame.url,
        isDestroyed: () => false,
        send: (name, payload) => renderer.emit(name, { sender: this.webContents }, structuredClone(payload)),
      });
    }
    loadFile(file) {
      return this.navigate(pathToFileURL(file).href);
    }
    loadURL(url) {
      return this.navigate(url);
    }
    navigate(url) {
      navigation.push(url);
      this.webContents.mainFrame.url = url;
      return Promise.resolve();
    }
    show() {
      this.visible = true;
      this.emit('show');
    }
    isVisible() {
      return !!this.visible;
    }
    isDestroyed() {
      return false;
    }
    setProgressBar() {}
  }
  const fetchHealth = async input => {
    const url = String(input);
    requests.push(url);
    if (url === 'https://qub3.dev/api/health') return new Response('ok');
    throw Error('Unexpected request ' + url);
  };
  updater.checkForUpdates = async () => {
    checks++;
    updater.emit('checking-for-update');
    if (check) return check(updater, checks);
    updater.emit('update-not-available', { version: installedVersion });
    return { isUpdateAvailable: false, updateInfo: { version: installedVersion } };
  };
  updater.downloadUpdate = async () => {
    downloads++;
    return download?.(updater, downloads);
  };
  updater.quitAndInstall = (...args) => installs.push(args);
  const electron = {
    app,
    BrowserWindow: TestWindow,
    Menu: { setApplicationMenu() {} },
    shell: {},
    ipcMain: { handle: (channel, fn) => handlers.set(channel, fn) },
    net: { fetch: fetchHealth },
    dialog: {
      showMessageBox: async (...args) => {
        dialogs.push(args);
        return { response: 1 };
      },
    },
  };
  const fakeProcess = Object.assign(new EventEmitter(), {
    platform: 'win32',
    arch: 'x64',
    isMainFrame: true,
    versions: { electron: '45.6.1' },
    argv: ['electron', '--no-steam'],
  });
  vm.runInNewContext(
    fs.readFileSync(path.join(root, 'main.js'), 'utf8'),
    {
      URL,
      AbortSignal,
      AbortController,
      __dirname: root,
      process: fakeProcess,
      fetch: fetchHealth,
      setImmediate,
      setTimeout: timer,
      clearTimeout() {},
      setInterval: timer,
      clearInterval() {},
      require(name) {
        if (name === 'electron') return electron;
        if (name === 'electron-updater') return { autoUpdater: updater };
        if (name === 'fs' || name === 'node:fs') return fsMock;
        if (name === './package.json') return { ...appRequire(name), qub3Distribution: 'nsis' };
        return appRequire(name);
      },
    },
    { filename: 'main.js' },
  );
  await tick();
  window.emit('ready-to-show');
  await tick();
  await tick();

  const event = () => ({ sender: window.webContents, senderFrame: window.webContents.mainFrame });
  function loadPreload(location) {
    const exposed = {};
    renderer.invoke = async (channel, ...args) => handlers.get(channel)(event(), ...args);
    const contextBridge = {
      exposeInMainWorld: (name, api) => {
        exposed[name] = api;
      },
    };
    vm.runInNewContext(
      fs.readFileSync(path.join(root, 'preload.js'), 'utf8'),
      {
        location,
        window: { location },
        URL,
        process: fakeProcess,
        require: () => ({ contextBridge, ipcRenderer: renderer }),
      },
      { filename: 'preload.js' },
    );
    return exposed;
  }
  const launcherUrl = pathToFileURL(path.join(root, 'launcher', 'index.html')).href;
  const launcher = loadPreload(new URL(launcherUrl)).qub3Launcher;
  assert.ok(launcher, 'local launcher preload exposes its API');
  return {
    launcher,
    launcherUrl,
    navigation,
    handlers,
    window,
    updater,
    installs,
    dialogs,
    requests,
    loadPreload,
    event,
    get checks() {
      return checks;
    },
    get downloads() {
      return downloads;
    },
  };
}

function available(updater) {
  updater.emit('update-available', { version: nextVersion });
  return { isUpdateAvailable: true, updateInfo: { version: nextVersion } };
}

test('a current installed build waits for Play, then opens the game', async () => {
  const h = await openLauncher();
  assert.deepEqual(h.navigation, [h.launcherUrl]);
  const state = await h.launcher.getState();
  assert.equal(state.phase, 'current');
  assert.equal(state.installedVersion, installedVersion);
  assert.equal(state.requiresUpdate, false);
  assert.equal(state.server, 'online');
  assert.ok(h.requests.includes('https://qub3.dev/api/health'));
  await h.launcher.primary();
  assert.deepEqual(h.navigation, [h.launcherUrl, gameUrl]);
  assert.equal(h.downloads, 0);
});

test('outdated desktop build downloads on demand, reports real progress, and installs once', async () => {
  const transfer = deferred();
  const h = await openLauncher({ check: available, download: () => transfer.promise });
  const state = await h.launcher.getState();
  assert.equal(state.phase, 'available');
  assert.equal(state.requiresUpdate, true);
  assert.equal(state.latestVersion, nextVersion);
  assert.equal(h.updater.autoDownload, false);
  assert.equal(h.downloads, 0);
  const updates = [];
  const unsubscribe = h.launcher.onState((...args) => {
    assert.equal(args.length, 1, 'only the state object crosses the renderer bridge');
    updates.push(args[0]);
  });
  const first = h.launcher.primary();
  await tick();
  const second = h.launcher.primary();
  h.updater.emit('download-progress', { percent: 42.5, transferred: 425, total: 1000 });
  await tick();
  const progress = await h.launcher.getState();
  assert.equal(progress.phase, 'downloading');
  assert.equal(progress.percent, 42.5);
  assert.ok(updates.some(state => state.phase === 'downloading' && state.percent === 42.5));
  assert.equal(h.downloads, 1);
  assert.equal(h.navigation.length, 1);
  h.updater.emit('update-downloaded', { version: nextVersion });
  transfer.resolve(['verified-installer.exe']);
  await Promise.all([first, second]);
  const ready = await h.launcher.getState();
  assert.equal(ready.phase, 'ready');
  assert.equal(ready.percent, 100);
  assert.deepEqual(h.dialogs, [], 'the launcher already has an explicit install button');
  assert.equal(h.installs.length, 0);
  unsubscribe();
  const count = updates.length;
  await Promise.all([h.launcher.primary(), h.launcher.primary()]);
  await tick();
  assert.deepEqual(h.installs, [[false, true]]);
  assert.equal(updates.length, count);
});

test('a failed version check is unknown, and a successful retry can restore Play', async () => {
  const h = await openLauncher({
    check(updater, attempt) {
      if (attempt === 1) throw Error('Feed unavailable');
      updater.emit('update-not-available', { version: installedVersion });
    },
  });
  assert.equal((await h.launcher.getState()).phase, 'error');
  await h.launcher.check();
  await tick();
  assert.equal(h.checks, 2);
  assert.equal((await h.launcher.getState()).phase, 'current');
  await h.launcher.primary();
  assert.equal(h.navigation.at(-1), gameUrl);
});

test('an interrupted download retains the newer build and primary retries the transfer', async () => {
  const h = await openLauncher({
    check: available,
    download(updater, attempt) {
      if (attempt === 1) {
        const error = Error('Interrupted transfer');
        updater.emit('error', error);
        throw error;
      }
      updater.emit('update-downloaded', { version: nextVersion });
    },
  });
  await h.launcher.primary();
  await tick();
  const failed = await h.launcher.getState();
  assert.equal(failed.requiresUpdate, true);
  assert.equal(failed.latestVersion, nextVersion);
  assert.ok(failed.error);
  await h.launcher.primary();
  await tick();
  assert.equal(h.downloads, 2);
  assert.equal((await h.launcher.getState()).phase, 'ready');
  assert.deepEqual(h.navigation, [h.launcherUrl]);
});

test('launcher privileges are limited to the launch window main frame', async () => {
  const h = await openLauncher({ check: available });
  assert.equal(h.loadPreload(new URL(gameUrl)).qub3Launcher, undefined);
  const expectedChecks = h.checks;
  for (const event of [
    { ...h.event(), senderFrame: { url: h.launcherUrl } },
    { ...h.event(), sender: new EventEmitter() },
  ]) {
    await h.handlers.get('launcher-primary')(event);
    await h.handlers.get('launcher-check')(event);
    assert.ok(!(await h.handlers.get('launcher-state')(event)));
  }
  h.window.webContents.mainFrame.url = gameUrl;
  await h.handlers.get('launcher-primary')(h.event());
  await h.handlers.get('launcher-check')(h.event());
  assert.ok(!(await h.handlers.get('launcher-state')(h.event())));
  assert.equal(h.downloads, 0);
  assert.equal(h.checks, expectedChecks);
  assert.equal(h.installs.length, 0);
});
