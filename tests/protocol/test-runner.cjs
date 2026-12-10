// Run each legacy protocol suite against its own disposable database and local-only server.
const fs = require('fs'),
  path = require('path'),
  { spawn, spawnSync } = require('child_process');
const root = __dirname,
  out = path.resolve(root, '../test-results');
fs.mkdirSync(out, { recursive: true });
const suites = process.argv.slice(2);
if (!suites.length) suites.push('fish', 'hub', 'tier', 'econ', 'race', 'hack', 'account');
const sleep = ms => new Promise(r => setTimeout(r, ms));
async function run(name) {
  const db = path.join(out, name + '.json'),
    ledger = path.join(out, name + '.jsonl');
  const seed = spawnSync(process.execPath, [name + '-test.js', '--seed', db], { cwd: root, encoding: 'utf8' });
  if (seed.status !== 0) throw Error(seed.stderr);
  const env = {
    ...process.env,
    HOST: '127.0.0.1',
    PORT: process.env.TEST_PORT || '8099',
    URL: 'ws://localhost:' + (process.env.TEST_PORT || '8099') + '/ws',
    ADMIN_PORT: name === 'account' ? '8199' : String(+(process.env.TEST_PORT || 8099) + 1),
    QUB3_DATA: db,
    QUB3_LEDGER: ledger,
    QUB3_TEST: '1',
    QUB3_ACCOUNTS: name === 'account' ? 'on' : 'off',
    STUB_OPEN: name === 'account' ? '0' : '1',
    PIRATES: '0',
    RIM_HUNTERS: '0',
  };
  env.TEST_SERVER_LOG = path.join(out, name + '-server.log');
  fs.writeFileSync(env.TEST_SERVER_LOG, '');
  fs.writeFileSync(ledger, '');
  let serverLog = '',
    testLog = '';
  const server = spawn(process.execPath, ['server.js'], {
    cwd: root,
    env,
    stdio: ['ignore', 'pipe', 'pipe'],
    windowsHide: true,
  });
  const log = d => {
    serverLog += d;
    fs.appendFileSync(env.TEST_SERVER_LOG, d);
  };
  server.stdout.on('data', log);
  server.stderr.on('data', log);
  try {
    for (let i = 0; i < 100 && !serverLog.includes('QUB3 server on'); i++) await sleep(100);
    if (!serverLog.includes('QUB3 server on')) throw Error('Server failed: ' + serverLog);
    console.log('RUN', name);
    const result = await new Promise(resolve => {
      const p = spawn(process.execPath, [name + '-test.js'], { cwd: root, env, windowsHide: true });
      p.stdout.on('data', d => {
        testLog += d;
        process.stdout.write(d);
      });
      p.stderr.on('data', d => {
        testLog += d;
        process.stdout.write(d);
      });
      const timer = setTimeout(
        () => {
          p.kill();
          resolve(124);
        },
        name === 'race' ? 600000 : 240000,
      );
      p.on('exit', code => {
        clearTimeout(timer);
        resolve(code);
      });
    });
    await sleep(1800);
    fs.writeFileSync(path.join(out, name + '.log'), testLog);
    if (result !== 0 || /\bFAIL(?:ED)?\b|SOME FAILED|match step error/.test(testLog + serverLog))
      throw Error(name + ' failed (exit ' + result + ')');
    console.log('SUITE PASS', name);
  } finally {
    server.kill();
    await new Promise(r => server.once('exit', r));
    fs.writeFileSync(path.join(out, name + '-server.log'), serverLog);
  }
}
(async () => {
  for (const name of suites) await run(name);
  console.log('ALL SUITES PASS');
})().catch(e => {
  console.error(e);
  process.exitCode = 1;
});
