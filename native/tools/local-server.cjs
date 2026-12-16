// Disposable preview server. Does not run in or write data into the source checkout.
const fs = require('node:fs'),
  path = require('node:path'),
  os = require('node:os'),
  { spawn } = require('node:child_process');
const { isolatedEnvironment } = require('../../test-support/environment.cjs');
// Parse the opt-in hull fixture before allocating a temporary server or starting a process.
const hullArgs = process.argv.filter(arg => arg === '--skill-hull-fixture');
if (hullArgs.length > 1) throw Error('Expected one --skill-hull-fixture');
const hullIndex = process.argv.indexOf('--skill-hull-fixture');
const skillHullFixture = hullIndex < 0 ? null : process.argv[hullIndex + 1];
if (hullIndex >= 0 && (!skillHullFixture || skillHullFixture.startsWith('--')))
  throw Error('Expected a source hull id after --skill-hull-fixture');
if (
  skillHullFixture &&
  (process.argv.includes('--combat-fixture') || process.argv.includes('--combat-rocket-mag-fixture'))
)
  throw Error('Skill hull and combat equipment fixtures must use separate disposable servers');
const root = path.resolve(__dirname, '../..');
if (skillHullFixture) {
  const source = require(path.join(root, 'shared.js'))(require(path.join(root, 'node_modules/three')));
  if (!Object.prototype.hasOwnProperty.call(source.SHIPSKILL, skillHullFixture))
    throw Error('Unknown source SHIPSKILL hull: ' + skillHullFixture);
}
const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-native-preview-')),
  stage = path.join(dir, 'source');
fs.mkdirSync(stage);
for (const e of fs.readdirSync(root, { withFileTypes: true }))
  if (e.isFile() && /\.(?:js|cjs)$/.test(e.name)) fs.copyFileSync(path.join(root, e.name), path.join(stage, e.name));
fs.copyFileSync(path.join(root, 'package.json'), path.join(stage, 'package.json'));
fs.cpSync(path.join(root, 'public'), path.join(stage, 'public'), { recursive: true });
if (fs.existsSync(path.join(root, 'mmo')))
  fs.cpSync(path.join(root, 'mmo'), path.join(stage, 'mmo'), { recursive: true });
fs.symlinkSync(
  path.join(root, 'node_modules'),
  path.join(stage, 'node_modules'),
  process.platform === 'win32' ? 'junction' : 'dir',
);
const port = Number(process.argv[2] === '--skill-hull-fixture' ? 18080 : process.argv[2] || 18080);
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
// Optional station fixture is seeded OFFLINE in this helper-owned OS temporary database only.
// It never imports player data, exposes test hooks, or edits the source tree.
const combatFixture = process.argv.includes('--combat-fixture')
    ? ['laser', 'kinetic']
    : process.argv.includes('--combat-rocket-mag-fixture')
      ? ['rocket', 'mag']
      : null,
  stationFixture = process.argv.includes('--station-fixture') || !!combatFixture || !!skillHullFixture;
let log = '',
  created = false,
  server,
  restarting = false,
  readyPrinted = false,
  seeded = !stationFixture;
function ready() {
  if (readyPrinted) return;
  readyPrinted = true;
  console.log(
    '\nDISPOSABLE NATIVE PREVIEW http://127.0.0.1:' +
      port +
      '\nLocal fixture user: nativefixture / password: fixture-native-password' +
      '\nStation synthetic inventory fixture: ' +
      stationFixture +
      '\nOffline synthetic combat equipment: ' +
      (combatFixture ? combatFixture.join('/') : 'none') +
      '\nOffline synthetic skill hull: ' +
      (skillHullFixture || 'none') +
      '\nNo production data. Temporary directory: ' +
      dir,
  );
}
function launch() {
  log = '';
  server = spawn(process.execPath, ['server.js'], {
    cwd: stage,
    env,
    stdio: ['ignore', 'pipe', 'pipe'],
    windowsHide: true,
  });
  server.stdout.on('data', async b => {
    process.stdout.write(b);
    log += b;
    if (!log.includes('QUB3 server on')) return;
    if (created) {
      if (!restarting && seeded) ready();
      return;
    }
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
      if (!stationFixture) {
        ready();
        return;
      }
      for (let w = 0; w < 60 && !fs.existsSync(env.QUB3_DATA); w++)
        await new Promise(resolve => setTimeout(resolve, 100));
      restarting = true;
      const stopped = new Promise(resolve => server.once('exit', resolve));
      server.kill('SIGTERM');
      await stopped;
      const db = JSON.parse(fs.readFileSync(env.QUB3_DATA, 'utf8'));
      const pilots = Object.values(db.players);
      if (pilots.length !== 1 || pilots[0].callsign !== 'Native Fixture')
        throw Error('Unexpected synthetic fixture identity');
      const p = pilots[0],
        S = require(path.join(stage, 'shared.js'))(require(path.join(stage, 'node_modules/three')));
      p.credits = 10000;
      p.skills.engineering = S.XP_AT[20];
      for (const [key, n] of Object.entries({ plate: 200, scrap: 200, lens: 100, charge: 100 })) p.vault[key] = n;
      p.cargo[S.REFINE.plate.from] = 15;
      p.cargo.scrap = 2;
      p.haulAcc = 10;
      // Offline synthetic equipment only, before the restarted authoritative server boots.
      // No ship health, protection, AI, positions, cooldowns or combat outcomes are injected.
      if (combatFixture) {
        p.owned.wep = [...new Set([...p.owned.wep, ...combatFixture])];
        p.lo = S.cleanLo({ ...p.lo, wep: combatFixture[0], wep2: combatFixture[1] });
        p.priceV = 1;
        p.picked = true;
      }
      if (skillHullFixture) {
        // Only the newly signed-up, identity-checked pilot's offline equipment is changed.
        p.owned.hull = [...new Set([...p.owned.hull, skillHullFixture])];
        p.lo = S.cleanLo({ ...p.lo, hull: skillHullFixture });
        p.priceV = 1;
        p.picked = true;
      }
      // Explicit synthetic collection acceptance only; no imported or live pilot history.
      if (process.argv.includes('--collection-fixture')) p.flog[S.FISH_KEYS[0]] = 1;
      fs.writeFileSync(env.QUB3_DATA, JSON.stringify(db));
      restarting = false;
      seeded = true;
      launch();
    } catch (e) {
      console.error(e);
      restarting = false;
      if (server.exitCode === null) server.kill();
      else cleanup(1);
    }
  });
  server.stderr.on('data', b => process.stderr.write(b));
  server.on('exit', code => {
    if (!restarting) cleanup(code || 0);
  });
}
function cleanup(code) {
  fs.rmSync(dir, { recursive: true, force: true });
  process.exitCode = code;
}
for (const signal of ['SIGINT', 'SIGTERM'])
  process.on(signal, () => {
    restarting = false;
    server?.kill();
  });
launch();
