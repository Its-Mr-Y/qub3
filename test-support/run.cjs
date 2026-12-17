// Never run a test server or a debug build in the source checkout.
const fs = require('node:fs'),
  path = require('node:path'),
  net = require('node:net'),
  crypto = require('node:crypto'),
  { spawn, spawnSync } = require('node:child_process');
const { authFixture, stageTests } = require('./stage-tests.cjs');
const repo = path.resolve(__dirname, '..'),
  runs = path.join(repo, '.test-runs');
fs.mkdirSync(runs, { recursive: true });
const lock = path.join(runs, 'active.lock');
let lockFd;
try {
  lockFd = fs.openSync(lock, 'wx');
  fs.writeFileSync(lockFd, String(process.pid));
} catch (e) {
  console.error(
    'Another review run holds ' + lock + '. If interrupted, confirm its PID has exited before removing this file.',
  );
  process.exit(1);
}
const dir = fs.mkdtempSync(path.join(runs, 'run-')),
  stage = path.join(dir, 'source'),
  logs = path.join(dir, 'logs');
fs.mkdirSync(stage);
fs.mkdirSync(logs);
fs.mkdirSync(path.join(dir, 'test-results'));
// Keep production settings out of disposable fixtures; retain only explicit test options.
const env = require('./environment.cjs').isolatedEnvironment(process.env, dir);
const storeFindings = () => {
  try {
    return fs.readFileSync(env.QUB3_STORE_VERIFY_LOG, 'utf8').split('\n').filter(Boolean).length;
  } catch (e) {
    return 0;
  }
};
const args = process.argv.slice(2),
  unitOnly = args.includes('--unit'),
  all = args.includes('--all'),
  selected = args.find(x => x.startsWith('--suite='))?.slice(8),
  shard = args.find(x => x.startsWith('--shard='));
const jobs = [
  {
    name: 'unit',
    args: [
      '--test',
      'test-support/staging.test.cjs',
      'test-support/environment.test.cjs',
      'fishing.test.js',
      'milestones.test.cjs',
      'fishing-clouds.test.js',
      'racing.test.js',
      'monitor.test.cjs',
      'progression.test.cjs',
      'hub-first-flight.test.cjs',
      'hub-disc-visual.test.cjs',
      'hub-unstuck-browser.test.cjs',
      'quiet-deck-trace.test.cjs',
      'store.test.cjs',
      'native-contract.test.cjs',
      'native-client-version.test.cjs',
      'greenhouse-orbit.test.cjs',
      'landmark-rock-clearance.test.cjs',
      'native-bio-menu.test.cjs',
      'discord-presence.test.cjs',
      'native-overload.test.cjs',
      'native-ship-trial.test.cjs',
      'native-station-correlation.test.cjs',
      'native-drift-plot.test.cjs',
      'trading.test.cjs',
      'dockbot.test.cjs',
      'crafting.test.cjs',
      'flight-qol.test.cjs',
      'guidance.test.cjs',
      'engine-stealth.test.cjs',
      'pulse-beam.test.cjs',
      'balance-hitreg.test.cjs',
    ],
  },
  { name: 'greenhouse-browser', args: ['greenhouse-orbit-browser.cjs'], debug: true, ports: [] },
  { name: 'greenhouse-cutover', args: ['--test', 'greenhouse-cutover.test.cjs'], auth: true, ports: [] },
  { name: 'native-protocol', args: ['native-protocol.test.cjs'], auth: true, ports: [] },
  { name: 'save-safety', args: ['--test', 'safety-fixes.test.cjs'], ports: [] },
  { name: 'direct-salvage', args: ['--test', 'direct-salvage.test.cjs'], auth: true, ports: [] },
  { name: 'creature-art', args: ['--test', 'fishvox.test.cjs'] },
  { name: 'creature-browser', args: ['creature-browser.cjs'], debug: true, ports: [8300, 8301] },
  { name: 'physics', args: ['quiet-hub.test.cjs'] },
  { name: 'hub-disc-visual', args: ['hub-disc-visual.test.cjs'], ports: [], optional: true },
  { name: 'hub-unstuck-browser', args: ['hub-unstuck-browser.test.cjs'], ports: [], optional: true },
  { name: 'boost-brake', args: ['boost-brake.cjs'], ports: [8434, 8435] },
  { name: 'world-routes', args: ['living-world.test.cjs'] },
  { name: 'achievement-trails', args: ['achievement-trails.cjs'], debug: true, ports: [8420, 8421] },
  { name: 'startup', args: ['hub-startup-test.cjs'] },
  { name: 'leaderboards', args: ['leaderboards-test.cjs'] },
  { name: 'landing-gear', args: ['landing-gear-browser.cjs'] },
  { name: 'quiet-flight', args: ['quiet-hub-browser.cjs'], ports: [8116, 8117] },
  { name: 'music', args: ['music-playlist.test.cjs'], ports: [8126, 8127] },
  { name: 'monitor', args: ['monitor-browser.test.cjs'] },
  { name: 'hub-skybox', args: ['hub-skybox.test.cjs'], auth: true, debug: true, ports: [8400, 8401] },
  { name: 'production-client', args: ['production-smoke.cjs'] },
  { name: 'crafting', args: ['hub-market-test.js', '--crafting'], ports: [] },
  { name: 'hub-market', args: ['hub-market-test.js'], ports: [] },
  { name: 'pilot-style', args: ['test-pilot-style.cjs'], ports: [] },
  { name: 'trading-protocol', args: ['test-runner.cjs', 'market'] },
  { name: 'rim-cargo', args: ['test-runner.cjs', 'rim'], ports: [8099, 8100] },
  { name: 'fishing-protocol', args: ['test-runner.cjs', 'fish'], ports: [8099, 8100] },
  { name: 'fishing-rope', args: ['fishing-rope-protocol.cjs'], ports: [8274, 8275] },
  { name: 'mounted-ships', args: ['test-runner.cjs', 'mounts'], ports: [8099, 8100] },
  { name: 'social', args: ['social.test.cjs'], ports: [8180, 8181] },
  { name: 'social-edge', args: ['social-edge.test.cjs'] },
  { name: 'living-world', args: ['living-world-browser.cjs'], debug: true, softwareTimeout: 600000 },
  { name: 'fishing-browser', args: ['browser-test.cjs'], debug: true },
  { name: 'chat-access', args: ['chat-access.test.cjs'], auth: true },
  { name: 'tester-liveries', args: ['--test', 'tester-liveries.test.cjs'], auth: true, ports: [8420, 8421] },
  { name: 'cosmetics', args: ['cosmetics-browser.cjs'], auth: true, debug: true, ports: [8422, 8423] },
  { name: 'malformed-requests', args: ['--test', 'malformed-requests.test.cjs'], auth: true, ports: [8393, 8394] },
  { name: 'onboarding', args: ['onboarding-review.cjs'], debug: true, ports: [8188, 8189] },
  { name: 'station', args: ['station-review.cjs'], debug: true, ports: [8188, 8189], softwareTimeout: 600000 },
  { name: 'cockpit', args: ['cockpit-review.cjs'], debug: true, softwareTimeout: 600000 },
  { name: 'engine-stealth', args: ['engine-stealth.cjs'], debug: true, ports: [8368, 8369] },
  { name: 'flight-qol', args: ['flight-qol.cjs'], debug: true, ports: [8366, 8367] },
  { name: 'pulse-beam', args: ['pulse-beam-browser.cjs'], debug: true, ports: [8370, 8371] },
  { name: 'controller-overlay', args: ['controller-overlay.cjs'], debug: true, ports: [8360, 8361] },
  { name: 'hub-first-flight', args: ['hub-first-flight-browser.cjs'], debug: true, ports: [8196, 8197] },
  { name: 'three-render', args: ['three-review.cjs'], debug: true, ports: [8198, 8199] },
  { name: 'esc-menu', args: ['esc-menu-review.cjs'], debug: true, ports: [8230, 8231], optional: true },
  { name: 'graphics-matrix', args: ['graphics-matrix.cjs'], debug: true, ports: [8200, 8201], optional: true },
  { name: 'guidance', args: ['--test', 'guidance.test.cjs'], optional: true },
  { name: 'pacing-review', args: ['pacing-review.cjs'], optional: true },
  { name: 'network-review', args: ['network-review.cjs'], debug: true, optional: true, ports: [8350, 8351, 8352] },
  { name: 'docking-review', args: ['docking-review.cjs'], debug: true, optional: true, ports: [8354, 8355] },
  { name: 'cockpit-fov', args: ['cockpit-fov-review.cjs'], debug: true, optional: true, ports: [8292, 8293] },
  { name: 'performance', args: ['performance-review.cjs'], debug: true, optional: true },
  { name: 'webgpu', args: ['webgpu-review.cjs'], debug: true, optional: true, ports: [8198, 8199] },
  { name: 'webgpu-production', args: ['production-smoke.cjs', '--webgpu'], optional: true, ports: [8102, 8103] },
  { name: 'visuals', args: ['visuals-review.cjs'], debug: true, optional: true, ports: [8240, 8241] },
  { name: 'flight-shadows', args: ['flight-shadows.cjs'], debug: true, optional: true, ports: [8364, 8365] },
  { name: 'visualfx', args: ['visualfx-review.cjs'], debug: true, optional: true, ports: [8280, 8281] },
  { name: 'visualfx-load', args: ['visualfx-load.cjs'], debug: true, optional: true, ports: [8282, 8283] },
  { name: 'visuals-production', args: ['production-smoke.cjs', '--visuals'], optional: true, ports: [8102, 8103] },
  { name: 'onboarding-audit', args: ['onboarding-review.cjs', '--audit'], debug: true, optional: true },
];
let chosen = selected
  ? jobs.filter(j => j.name === selected)
  : unitOnly
    ? jobs.filter(j => ['unit', 'physics', 'world-routes', 'creature-art'].includes(j.name))
    : all
      ? jobs
      : jobs.filter(j => !j.optional);
const hash = f => crypto.createHash('sha256').update(fs.readFileSync(f)).digest('hex');
const protectedFiles = [
  'server.js',
  'native-protocol.cjs',
  'milestones.js',
  'release-info.cjs',
  'store.js',
  'public/monitor-app.js',
  'public/media/qub3-skybox-4-b9d05f58.jpg',
  'public/media/qub3-skybox-1-starless-d0aab598.jpg',
  'public/media/qub3-skybox-3-unsmooth-315aa31f.jpg',
  'public/media/qub3-skybox-5-starless-5722bc71.jpg',
  'public/media/qub3-starbox-v1.png',
  'shared.js',
  'accounts.js',
  'discord-login.cjs',
  'monitor.js',
  'progression.js',
  'trading.js',
  'dockbot.js',
  'public/_market.js',
  'racing.js',
  'site.js',
  'testers.js',
  'public/_head.html',
  'public/_partA.js',
  'public/_partB.js',
  'public/_mounts.js',
  'public/_freecam.js',
  'public/_partC.js',
  'public/_world.js',
  'public/_liveries.js',
  'public/_cockpit.js',
  'public/_visuals.js',
  'public/_visualfx.js',
  'public/_fishart.js',
  'fishvox.js',
  'guidance.js',
  'public/_guidance.js',
  'public/_garden.js',
  'public/index.html',
  'public/_client.js',
  'build.cjs',
  'package.json',
  'pnpm-lock.yaml',
];
// Source-contract fixtures for opt-in Discord activity; never copy native build
// outputs, caches or a whole developer checkout into a test server.
const presenceSources = [
  'native/Unity/Assets/QUB3/Runtime/NativeApp.cs',
  'native/Unity/Assets/QUB3/Runtime/NativeApp.AccountScreen.cs',
  'native/Unity/Assets/QUB3/Runtime/NativeDiscordPresence.cs',
  'native/Unity/Assets/QUB3/Core/DiscordOAuth.cs',
];
protectedFiles.push(...presenceSources);
protectedFiles.push(
  'test-support/run.cjs',
  'test-support/browser-site.cjs',
  'test-support/browser-site.test.cjs',
  'test-support/process-tree.cjs',
  'test-support/process-tree.test.cjs',
  'test-support/browser.cjs',
  'test-support/check-browser.cjs',
  'test-support/environment.cjs',
  'test-support/environment.test.cjs',
  'test-support/stage-tests.cjs',
  'test-support/staging.test.cjs',
  authFixture,
);
const before = Object.fromEntries(protectedFiles.map(f => [f, hash(path.join(repo, f))]));
let stopping = false;
let active,
  results = [],
  testMap = [];
function stopTree() {
  if (!active || active.exitCode !== null) return;
  try {
    if (process.platform === 'win32')
      spawn('taskkill', ['/PID', String(active.pid), '/T', '/F'], { windowsHide: true, stdio: 'ignore' });
    else {
      const listing = spawnSync('ps', ['-eo', 'pid=,ppid='], { encoding: 'utf8', timeout: 5000 });
      if (listing.status === 0)
        for (const pid of require('./process-tree.cjs').descendants(listing.stdout, active.pid))
          try {
            process.kill(pid, 'SIGKILL');
          } catch {}
      process.kill(-active.pid, 'SIGKILL');
    }
  } catch {}
}
process.on('SIGINT', () => {
  stopping = true;
  stopTree();
  process.exitCode = 130;
});
process.on('SIGTERM', () => {
  stopping = true;
  stopTree();
  process.exitCode = 143;
});
async function freePort(port) {
  await new Promise((resolve, reject) => {
    const s = net.createServer();
    s.once('error', () => reject(Error('Test port ' + port + ' is in use; no process was stopped.')));
    s.listen(port, '127.0.0.1', () => s.close(resolve));
  });
}
async function execute(name, argv, timeout = 300000) {
  const file = path.join(logs, name + '.log'),
    at = Date.now();
  fs.writeFileSync(file, '');
  console.log('RUN ' + name);
  active = spawn(process.execPath, argv, {
    cwd: stage,
    env,
    windowsHide: true,
    detached: process.platform !== 'win32',
    stdio: ['ignore', 'pipe', 'pipe'],
  });
  for (const stream of [active.stdout, active.stderr]) stream.on('data', d => fs.appendFileSync(file, d));
  let timedOut = false;
  const code = await new Promise(resolve => {
    const timer = setTimeout(() => {
      timedOut = true;
      stopTree();
    }, timeout);
    active.once('error', e => {
      fs.appendFileSync(file, e.stack);
      clearTimeout(timer);
      resolve(1);
    });
    active.once('exit', code => {
      clearTimeout(timer);
      resolve(timedOut ? 124 : (code ?? 1));
    });
  });
  active = null;
  const output = fs.readFileSync(file, 'utf8');
  const ok = code === 0 && !/\bFAIL(?:ED)?\b|SOME FAILED|match step error|handler error/.test(output);
  results.push({
    name,
    passed: ok,
    exitCode: code,
    seconds: +((Date.now() - at) / 1000).toFixed(1),
    log: path.relative(dir, file),
  });
  fs.writeFileSync(path.join(dir, 'results.json'), JSON.stringify({ results }, null, 2));
  console.log((ok ? 'PASS ' : 'FAIL ') + name);
  if (!ok) console.error(output.slice(-2000));
  return ok;
}
(async () => {
  try {
    if ([!!selected, unitOnly, all, !!shard].filter(Boolean).length > 1)
      throw Error('Choose only one of --suite, --unit, --all or --shard');
    if (shard) {
      const match = /^--shard=([1-9]\d*)\/([1-9]\d*)$/.exec(shard);
      if (!match || Number(match[1]) > Number(match[2]) || Number(match[2]) > chosen.length)
        throw Error('Expected --shard=INDEX/COUNT, with 1 <= INDEX <= COUNT <= the number of default suites');
      const index = Number(match[1]) - 1;
      const count = Number(match[2]);
      chosen = chosen.filter((_, i) => i % count === index);
      console.log('Running ' + shard + ': ' + chosen.map(job => job.name).join(', '));
    }
    if (!chosen.length) throw Error('Unknown suite ' + selected);
    const legacyPorts = chosen.some(j => !j.ports)
      ? [
          8099, 8100, 8102, 8103, 8106, 8107, 8112, 8113, 8114, 8115, 8116, 8117, 8118, 8119, 8122, 8123, 8126, 8127,
          8132, 8133, 8180, 8181, 8184, 8185, 8188, 8189, 8190, 8191, 8192, 8193, 8196, 8197, 8198, 8199, 8274, 8275,
          8391, 8392, 8300, 8301,
        ]
      : [];
    if (!unitOnly) for (const p of new Set([...legacyPorts, ...chosen.flatMap(j => j.ports || [])])) await freePort(p);
    for (const ent of fs.readdirSync(repo, { withFileTypes: true }))
      if (ent.isFile() && /\.(?:c?js|json)$/.test(ent.name))
        fs.copyFileSync(path.join(repo, ent.name), path.join(stage, ent.name));
    for (const sub of ['public', 'test-support', 'mmo'])
      fs.cpSync(path.join(repo, sub), path.join(stage, sub), { recursive: true });
    for (const file of presenceSources) {
      const target = path.join(stage, file);
      fs.mkdirSync(path.dirname(target), { recursive: true });
      fs.copyFileSync(path.join(repo, file), target, fs.constants.COPYFILE_EXCL);
    }
    testMap = stageTests(repo, stage);
    fs.writeFileSync(path.join(dir, 'test-source-map.json'), JSON.stringify(testMap, null, 2));
    for (const job of chosen)
      for (const file of job.args.filter(a => /\.(?:c?js)$/.test(a)))
        if (!fs.existsSync(path.join(stage, file))) throw Error('Suite input missing: ' + job.name + ' -> ' + file);
    fs.symlinkSync(
      path.join(repo, 'node_modules'),
      path.join(stage, 'node_modules'),
      process.platform === 'win32' ? 'junction' : 'dir',
    );
    const stub = fs.readFileSync(path.join(repo, authFixture));
    for (const job of chosen) {
      if (stopping) break;
      fs.writeFileSync(path.join(stage, 'site.js'), job.auth ? fs.readFileSync(path.join(repo, 'site.js')) : stub);
      if (
        [
          'creature-browser',
          'greenhouse-browser',
          'achievement-trails',
          'startup',
          'leaderboards',
          'landing-gear',
          'quiet-flight',
          'music',
          'monitor',
          'hub-skybox',
          'production-client',
          'living-world',
          'fishing-browser',
          'chat-access',
          'tester-liveries',
          'cosmetics',
          'onboarding',
          'station',
          'cockpit',
          'engine-stealth',
          'flight-qol',
          'pulse-beam',
          'controller-overlay',
          'hub-first-flight',
          'three-render',
          'esc-menu',
          'graphics-matrix',
          'network-review',
          'docking-review',
          'cockpit-fov',
          'performance',
          'webgpu',
          'webgpu-production',
          'visuals',
          'flight-shadows',
          'visualfx',
          'visualfx-load',
          'visuals-production',
          'onboarding-audit',
        ].includes(job.name)
      )
        fs.appendFileSync(
          path.join(stage, 'site.js'),
          '\nrequire("./test-support/browser-site.cjs").mount(module.exports, __dirname);\n',
        );
      if (
        !['unit', 'physics', 'world-routes'].includes(job.name) &&
        !(await execute('build-' + job.name, [
          'build.cjs',
          ...(job.debug ? ['--debug'] : []),
          ...(job.name === 'webgpu' ? ['--experimental-webgpu'] : []),
        ]))
      ) {
        process.exitCode = 1;
        break;
      }
      const findingsBefore = storeFindings();
      const timeout = env.QUB3_SOFTWARE_WEBGL === '1' ? job.softwareTimeout : undefined;
      if (!(await execute(job.name, job.args, timeout))) process.exitCode = 1;
      const findings = storeFindings() - findingsBefore;
      if (findings) {
        console.log(
          `FAIL ${job.name}: ${findings} save finding(s) from store.js verify mode; see ${env.QUB3_STORE_VERIFY_LOG}`,
        );
        process.exitCode = 1;
      }
    }
  } catch (e) {
    console.error(e.stack);
    process.exitCode = 1;
  } finally {
    const unchanged =
      protectedFiles.every(f => before[f] === hash(path.join(repo, f))) &&
      testMap.every(f => f.sha256 === hash(path.join(repo, f.source)));
    if (!unchanged) {
      console.error('Source checkout changed during tests.');
      process.exitCode = 1;
    }
    fs.writeFileSync(
      path.join(dir, 'summary.json'),
      JSON.stringify(
        {
          passed: !process.exitCode,
          sourceUnchanged: unchanged,
          sourceHashes: before,
          testSourceMap: 'test-source-map.json',
          results,
        },
        null,
        2,
      ),
    );
    fs.writeFileSync(
      path.join(runs, 'latest.json'),
      JSON.stringify({ directory: dir, passed: !process.exitCode }, null, 2),
    );
    fs.closeSync(lockFd);
    fs.unlinkSync(lock);
    console.log('Results: ' + dir);
    console.log('Source checkout ' + (unchanged ? 'unchanged' : 'CHANGED'));
  }
})();
