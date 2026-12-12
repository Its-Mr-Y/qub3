// Disposable preview server. Does not run in or write data into the source checkout.
const fs = require('node:fs'),
  path = require('node:path'),
  os = require('node:os'),
  { spawn } = require('node:child_process');
const { isolatedEnvironment } = require('../../test-support/environment.cjs');
const root = path.resolve(__dirname, '../..'),
  dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-native-preview-')),
  stage = path.join(dir, 'source');
fs.mkdirSync(stage);
for (const e of fs.readdirSync(root, { withFileTypes: true }))
  if (e.isFile() && /\.(?:js|cjs)$/.test(e.name)) fs.copyFileSync(path.join(root, e.name), path.join(stage, e.name));
fs.copyFileSync(path.join(root, 'package.json'), path.join(stage, 'package.json'));
fs.cpSync(path.join(root, 'public'), path.join(stage, 'public'), { recursive: true });
fs.symlinkSync(
  path.join(root, 'node_modules'),
  path.join(stage, 'node_modules'),
  process.platform === 'win32' ? 'junction' : 'dir',
);
const port = Number(process.argv[2] || 18080);
if (!Number.isInteger(port) || port < 1024 || port > 65534) throw Error('Expected a local port from 1024 to 65534');
const env = {
  ...isolatedEnvironment(process.env, dir),
  HOST: '127.0.0.1',
  PORT: String(port),
  ADMIN_PORT: String(port + 1),
  QUB3_ACCOUNTS: 'on',
  QUB3_NATIVE: '1',
  QUB3_TEST: '0',
  QUB3_ALLOW_FRESH: '1',
  QUB3_PLAY_PASS: 'native-disposable-only',
  STEAM_KEY: '',
  STEAM_API: '',
  STEAM_APP: '',
  REQUIRE_STEAM: '',
  STEAM_PUBLISHER: '',
  QUB3_DATA: path.join(dir, 'qub3.json'),
  QUB3_LEDGER: path.join(dir, 'ledger.jsonl'),
};
let log = '',
  created = false;
const server = spawn(process.execPath, ['server.js'], {
  cwd: stage,
  env,
  stdio: ['ignore', 'pipe', 'pipe'],
  windowsHide: true,
});
server.stdout.on('data', async b => {
  process.stdout.write(b);
  log += b;
  if (!created && log.includes('QUB3 server on')) {
    created = true;
    try {
      const r = await fetch('http://127.0.0.1:' + port + '/api/account/signup', {
        method: 'POST',
        headers: { 'content-type': 'application/json' },
        body: JSON.stringify({
          user: 'nativefixture',
          name: 'Native Fixture',
          pass: 'fixture-native-password',
          invite: env.QUB3_PLAY_PASS,
        }),
      });
      if (!r.ok) throw Error('Fixture signup returned ' + r.status);
      console.log(
        '\nDISPOSABLE NATIVE PREVIEW http://127.0.0.1:' +
          port +
          '\nLocal fixture user: nativefixture / password: fixture-native-password\nNo production data. Temporary directory: ' +
          dir,
      );
    } catch (e) {
      console.error(e);
      server.kill();
    }
  }
});
server.stderr.on('data', b => process.stderr.write(b));
for (const signal of ['SIGINT', 'SIGTERM']) process.on(signal, () => server.kill());
server.on('exit', code => {
  fs.rmSync(dir, { recursive: true, force: true });
  process.exitCode = code || 0;
});
