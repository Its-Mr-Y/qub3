'use strict';

// electron-updater decides version eligibility and verifies downloaded installers.
// Keep a confirmed update required across retries until a fresh check clears it.
function createUpdateController({ installedVersion, notify, log, onReady }) {
  const state = {
    phase: 'checking',
    installedVersion,
    latestVersion: null,
    percent: null,
    requiresUpdate: false,
    error: null,
  };
  let updater = null;
  let checking = false;
  let downloading = false;
  let downloaded = false;
  let lastProgressBucket = -1;

  function change(patch) {
    Object.assign(state, patch);
    notify();
  }

  function fail(error) {
    const message = error instanceof Error ? error.message : String(error?.message || error);
    log('updater: error', message);
    change({ phase: downloaded ? 'ready' : 'error', percent: downloaded ? 100 : null, error: message });
  }

  function attach(provider) {
    updater = provider;
    updater.autoDownload = false;
    updater.autoInstallOnAppQuit = true;
    updater.allowPrerelease = false;
    updater.allowDowngrade = false;
    updater.on('checking-for-update', () => {
      log('updater: checking');
      change({ phase: 'checking', error: null, percent: null });
    });
    updater.on('update-not-available', info => {
      log('updater: not available', info.version);
      change({ phase: 'current', latestVersion: info.version, requiresUpdate: false, percent: null, error: null });
    });
    updater.on('update-available', info => {
      log('updater: available', info.version);
      change({ phase: 'available', latestVersion: info.version, requiresUpdate: true, percent: 0, error: null });
    });
    updater.on('download-progress', progress => {
      const percent = Number.isFinite(progress.percent) ? Math.min(100, Math.max(0, progress.percent)) : null;
      change({ phase: 'downloading', percent, requiresUpdate: true, error: null });
      const bucket = percent === null ? -1 : Math.floor(percent / 10);
      if (bucket > lastProgressBucket) {
        log('updater: download', bucket * 10 + '%');
        lastProgressBucket = bucket;
      }
    });
    updater.on('update-downloaded', info => {
      downloaded = true;
      log('updater: downloaded', info.version);
      change({ phase: 'ready', latestVersion: info.version, requiresUpdate: true, percent: 100, error: null });
      onReady(info.version);
    });
    updater.on('error', fail);
  }

  async function check() {
    if (!updater || checking || downloading || downloaded) return;
    checking = true;
    try {
      await updater.checkForUpdates();
    } catch (error) {
      fail(error);
    } finally {
      checking = false;
    }
  }

  async function download() {
    if (!updater || !state.requiresUpdate || downloading || downloaded) return;
    if (state.phase === 'error') await check();
    if (state.phase !== 'available' || downloading) return;
    downloading = true;
    lastProgressBucket = -1;
    change({ phase: 'downloading', percent: null, error: null });
    try {
      await updater.downloadUpdate();
    } catch (error) {
      fail(error);
    } finally {
      downloading = false;
    }
  }

  function install() {
    if (!updater || !downloaded || state.phase === 'installing') return false;
    change({ phase: 'installing', error: null });
    setImmediate(() => {
      try {
        log('updater: restarting to install', state.latestVersion);
        updater.quitAndInstall(false, true);
      } catch (error) {
        fail(error);
      }
    });
    return true;
  }

  function legacyState() {
    const names = { current: 'not-available', ready: 'downloaded', installing: 'downloaded', unavailable: 'disabled' };
    return {
      status: state.error ? 'error' : names[state.phase] || state.phase,
      version: state.latestVersion,
      percent: state.percent ?? 0,
      error: state.error,
    };
  }

  return {
    snapshot: () => ({ ...state }),
    legacyState,
    attach,
    check,
    download,
    install,
    fail,
    disable: () => change({ phase: 'unavailable', percent: null }),
  };
}

module.exports = { createUpdateController };
