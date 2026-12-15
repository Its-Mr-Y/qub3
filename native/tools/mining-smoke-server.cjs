// Disposable ORIGINAL Node server for native mining acceptance. Offline seed is confined
// to exactly one fresh identity-checked pilot in this helper's own OS temp directory.
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { spawn } = require('node:child_process');
const { isolatedEnvironment } = require('../../test-support/environment.cjs');
const root = path.resolve(__dirname, '../..');
const argv = process.argv.slice(2);
const ports = argv;
if (ports.length !== 1 || !/^\d+$/.test(ports[0])) throw Error('Usage: mining-smoke-server.cjs PORT');
const port = Number(ports[0]);
if (!Number.isInteger(port) || port < 1024 || port > 65534) throw Error('Expected a disposable loopback port');
const S = require(path.join(root, 'shared.js'))(require(path.join(root, 'node_modules/three')));
const level = S.ORE_LVL[0];
if (
  S.ORES[0] !== 'ferrite' ||
  S.MINE_RANGE !== 170 ||
  !S.ORE_XP[0] ||
  !Number.isSafeInteger(level) ||
  level < 1 ||
  !Number.isFinite(S.XP_AT[level]) ||
  S.levelOf(S.XP_AT[level]) !== level
)
  throw Error('Source ferrite mining catalog changed; refuse fixture');
const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-mining-smoke-'));
const stage = path.join(dir, 'source');
fs.mkdirSync(stage);
for (const entry of fs.readdirSync(root, { withFileTypes: true }))
  if (entry.isFile() && /\.(?:js|cjs)$/.test(entry.name))
    fs.copyFileSync(path.join(root, entry.name), path.join(stage, entry.name));
fs.copyFileSync(path.join(root, 'package.json'), path.join(stage, 'package.json'));
fs.cpSync(path.join(root, 'public'), path.join(stage, 'public'), { recursive: true });
fs.symlinkSync(
  path.join(root, 'node_modules'),
  path.join(stage, 'node_modules'),
  process.platform === 'win32' ? 'junction' : 'dir',
);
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
let server,
  launched = 0,
  stopping = false,
  completed = false,
  failed = false;
function cleanup(code) {
  if (completed) return;
  completed = true;
  fs.rmSync(dir, { recursive: true, force: true });
  process.exitCode = code;
}
function abort(reason) {
  if (failed) return;
  failed = true;
  stopping = false;
  console.error('Mining fixture refused: ' + reason);
  if (server && server.exitCode === null && !server.killed) server.kill('SIGTERM');
  else cleanup(1);
}
async function seed() {
  const res = await fetch('http://127.0.0.1:' + port + '/api/account/signup', {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify({
      user: 'nativefixture',
      name: 'Native Fixture',
      pass: 'fixture-native-password',
      invite: env.QUB3_PLAY_PASS,
    }),
  });
  if (!res.ok) throw Error('fresh signup rejected (' + res.status + ')');
  for (let w = 0; w < 60 && !fs.existsSync(env.QUB3_DATA); w++) await new Promise(resolve => setTimeout(resolve, 100));
  stopping = true;
  const stopped = new Promise(resolve => server.once('exit', resolve));
  server.kill('SIGTERM');
  await stopped;
  const db = JSON.parse(fs.readFileSync(env.QUB3_DATA, 'utf8'));
  const pilots = Object.values(db.players || {});
  if (
    pilots.length !== 1 ||
    pilots[0].callsign !== 'Native Fixture' ||
    !pilots[0].created ||
    !pilots[0].fit ||
    !pilots[0].skills ||
    !pilots[0].vault ||
    pilots[0].fit.tool != null ||
    pilots[0].bait != null
  )
    throw Error('not exactly one fresh unmodified source pilot');
  const p = pilots[0];
  // Source standard laser requires a KNOWN EMPTY tool slot (null), never a missing fit.
  // Only a new identity-checked disposable pilot receives source-legal level 1 XP.
  p.skills.mining = S.XP_AT[level];
  if (!Number.isSafeInteger(p.cargo.ferrite) || p.cargo.ferrite !== 0) throw Error('Fresh ferrite cargo must be zero');
  p.priceV = 1;
  p.picked = true; // source existing fresh station/flight fixtures
  fs.writeFileSync(env.QUB3_DATA, JSON.stringify(db));
  stopping = false;
  launch();
}
function launch() {
  launched++;
  let buffer = '';
  server = spawn(process.execPath, ['server.js'], {
    cwd: stage,
    env,
    stdio: ['ignore', 'pipe', 'pipe'],
    windowsHide: true,
  });
  let seenReady = false;
  server.stdout.on('data', chunk => {
    process.stdout.write(chunk);
    buffer += chunk;
    if (seenReady || !buffer.includes('QUB3 server on')) return;
    seenReady = true;
    if (launched === 1) seed().catch(e => abort(e.message));
    else
      console.log(
        '\nDISPOSABLE MINING http://127.0.0.1:' +
          port +
          '\nPilot: nativefixture / fixture-native-password' +
          '\nKnown-empty original standard mining laser; source ferrite level: ' +
          level +
          '\nNo external data; all changes in temporary directory: ' +
          dir,
      );
  });
  server.stderr.on('data', chunk => process.stderr.write(chunk));
  server.on('exit', code => {
    if (!stopping) cleanup(failed ? 1 : code || 0);
  });
}
for (const signal of ['SIGINT', 'SIGTERM'])
  process.on(signal, () => {
    stopping = false;
    if (server && server.exitCode === null) server.kill('SIGTERM');
    else cleanup(0);
  });
launch();
