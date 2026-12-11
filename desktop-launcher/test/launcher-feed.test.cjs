'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const { createHash } = require('node:crypto');
const fs = require('node:fs/promises');
const http = require('node:http');
const os = require('node:os');
const path = require('node:path');
const { NsisUpdater } = require('electron-updater');
const { ElectronHttpExecutor } = require('electron-updater/out/electronHttpExecutor');
const { createUpdateController } = require('../update-controller.cjs');

test('generic update feed checks, verifies and retries a real file transfer', async t => {
  // The sole served payload is inert data. No app is launched and the harness
  // deliberately never calls quitAndInstall or invokes the app-quit hook.
  const payload = Buffer.alloc(256 * 1024, 'QUB3 fixture bytes\n');
  const corrupted = Buffer.from(payload);
  corrupted[0] ^= 1;
  const checksum = createHash('sha512').update(payload).digest('base64');
  const tempRoot = await fs.realpath(os.tmpdir());
  const scratch = await fs.mkdtemp(path.join(tempRoot, 'qub3-launcher-feed-'));
  t.after(async () => {
    assert.equal(path.dirname(scratch), tempRoot);
    assert.ok(path.basename(scratch).startsWith('qub3-launcher-feed-'));
    await fs.rm(scratch, { recursive: true, force: true });
  });

  const installed = '1.0.0',
    newer = '1.1.0',
    filename = 'QUB3-Setup-fixture.exe';
  let advertised = installed,
    damaged = true,
    transfers = 0;
  const server = http.createServer((req, res) => {
    const pathname = new URL(req.url, 'http://127.0.0.1').pathname;
    if (/^\/latest(?:-[a-z0-9-]+)?\.yml$/.test(pathname)) {
      res.setHeader('Content-Type', 'text/yaml');
      return res.end(
        [
          'version: ' + advertised,
          'files:',
          '  - url: ' + filename,
          '    size: ' + payload.length,
          '    sha512: ' + checksum,
          'path: ' + filename,
          'sha512: ' + checksum,
          "releaseDate: '2026-12-10T00:00:00Z'",
        ].join('\n'),
      );
    }
    if (pathname === '/' + filename) {
      transfers++;
      res.writeHead(200, { 'Content-Length': payload.length, 'Content-Type': 'application/octet-stream' });
      return res.end(damaged ? corrupted : payload);
    }
    res.writeHead(404);
    res.end();
  });
  await new Promise((resolve, reject) => {
    server.once('error', reject);
    server.listen(0, '127.0.0.1', resolve);
  });
  t.after(() => new Promise(resolve => server.close(resolve)));
  const feed = 'http://127.0.0.1:' + server.address().port + '/';
  const app = {
    version: installed,
    name: 'QUB3 QA',
    isPackaged: true,
    appUpdateConfigPath: path.join(scratch, 'app-update.yml'),
    userDataPath: scratch,
    baseCachePath: scratch,
    whenReady: async () => {},
    onQuit() {},
  };
  // Match the unsigned installer feed's actual configuration. electron-updater
  // still validates the advertised SHA-512 before emitting update-downloaded.
  await fs.writeFile(
    app.appUpdateConfigPath,
    'provider: generic\nurl: ' + feed + '\nupdaterCacheDirName: fixture-cache\n',
  );
  const updater = new NsisUpdater(null, app);
  updater.logger = null;
  updater.disableDifferentialDownload = true;
  const executor = new ElectronHttpExecutor();
  executor.createRequest = (options, callback) => {
    assert.equal(options.hostname, '127.0.0.1');
    return http.request(options, callback);
  };
  updater.httpExecutor = executor;
  updater.setFeedURL({ provider: 'generic', url: feed });
  const progress = [];
  let readyCount = 0;
  const controller = createUpdateController({
    installedVersion: installed,
    notify() {},
    log() {},
    onReady: () => {
      readyCount++;
    },
  });
  controller.attach(updater);
  updater.on('download-progress', data => progress.push(data));
  await controller.check();
  assert.equal(controller.snapshot().phase, 'current');
  assert.equal(transfers, 0);

  advertised = newer;
  await controller.check();
  assert.equal(controller.snapshot().phase, 'available');
  assert.equal(controller.snapshot().latestVersion, newer);
  assert.equal(transfers, 0, 'manifest checks never download the installer');

  await controller.download();
  const failed = controller.snapshot();
  assert.equal(failed.phase, 'error');
  assert.equal(failed.requiresUpdate, true);
  assert.match(failed.error, /sha512 checksum mismatch/i);
  assert.equal(readyCount, 0);
  assert.equal(updater.installerPath, null);

  damaged = false;
  await controller.download();
  const ready = controller.snapshot();
  assert.equal(transfers, 2);
  assert.equal(ready.phase, 'ready');
  assert.equal(ready.percent, 100);
  assert.equal(readyCount, 1);
  assert.ok(progress.some(item => item.percent === 100 && item.transferred === payload.length));
  assert.deepEqual(await fs.readFile(updater.installerPath), payload);
});
