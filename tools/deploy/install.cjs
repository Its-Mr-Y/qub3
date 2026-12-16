#!/usr/bin/env node
'use strict';
const fs = require('node:fs');
const path = require('node:path');
const dns = require('node:dns');
const { isIPv4 } = require('node:net');
const { createRequire } = require('node:module');
const {
  read,
  write,
  run,
  safe,
  fileHash,
  manifest,
  tree,
  same,
  PROTECTED,
  MONITOR_FILTER,
  monitorUpgradeAllowed,
} = require('./common.cjs');
const { smoke } = require('./smoke.cjs');
const sleep = ms => new Promise(r => setTimeout(r, ms));
// The installer is a separate process. In a split-DNS deployment it may reach
// the real TLS proxy on a private interface. Keep the public URL and SNI for
// both HTTP and WebSockets, and resolve all other hostnames normally.
function probeLookup(publicUrl, address, lookup) {
  const url = new URL(publicUrl);
  if (url.protocol !== 'https:' || !isIPv4(address)) throw Error('Invalid HTTPS probe route');
  return (host, ...args) => lookup(host === url.hostname ? address : host, ...args);
}
function configCheck(c) {
  for (const key of ['root', 'data', 'config', 'state', 'stage']) {
    if (!path.isAbsolute(c[key])) throw Error('Absolute path required: ' + key);
    if (path.resolve(c[key]) === path.parse(c[key]).root) throw Error('Filesystem root is not a deployment directory');
    safe(c[key], 'release.json');
  }
  const dirs = ['root', 'data', 'config', 'state', 'stage'].map(k => path.resolve(c[k]));
  for (const a of dirs)
    for (const b of dirs)
      if (a !== b && (a.startsWith(b + path.sep) || b.startsWith(a + path.sep)))
        throw Error('Deployment directories must be separate');
  if (new Set(dirs).size !== 5) throw Error('Deployment directories must be distinct');
  for (const key of ['root', 'state', 'stage']) {
    const dir = path.resolve(c[key]);
    for (const protectedDir of ['/etc/qub3', '/var/lib/qub3', '/opt/qub3/downloads']) {
      const p = path.resolve(protectedDir);
      if (dir === p || dir.startsWith(p + path.sep)) throw Error('Protected deployment directory: ' + key);
    }
  }
  if (!/^[a-zA-Z0-9_-]+$/.test(c.service)) throw Error('Invalid service name');
  if (c.serviceUser !== 'qub3') throw Error('Service user must be qub3');
  if (!Number.isInteger(c.noticeSeconds) || c.noticeSeconds < 60 || c.noticeSeconds > 3600)
    throw Error('Notice must be 60–3600 seconds');
  if (!c.publicUrl?.startsWith('https://')) throw Error('Public HTTPS URL required');
}
function protectedHashes(c) {
  const files = Object.fromEntries(PROTECTED.map(f => [f, fileHash(path.join(c.root, f))]));
  for (const f of ['site.js', 'testers.js']) if (!files[f]) throw Error('Missing protected runtime file: ' + f);
  const dashboard = path.join(c.root, 'public/monitor-app.js');
  const dashboardHash = fileHash(dashboard);
  if (
    !dashboardHash ||
    !monitorUpgradeAllowed(dashboardHash, fs.readFileSync(dashboard, 'utf8').includes(MONITOR_FILTER))
  )
    throw Error('Protected tester filter is missing');
  const downloads = path.join(c.root, 'downloads');
  return {
    ...files,
    ...Object.fromEntries(
      Object.entries(fs.existsSync(downloads) ? tree(downloads) : {}).map(([k, v]) => ['downloads/' + k, v]),
    ),
  };
}
function sizeOf(root) {
  const s = fs.lstatSync(root);
  if (!s.isDirectory() || s.isSymbolicLink()) return s.size;
  return fs.readdirSync(root).reduce((n, f) => n + sizeOf(path.join(root, f)), 0);
}
function diskCheck(c, a) {
  a.diskReport(); // Operator-visible `df -h /`, followed by machine-readable checks.
  const required = Math.max(350 * 1024 * 1024, sizeOf(c.root) + sizeOf(c.data) + sizeOf(c.stage) + 64 * 1024 * 1024);
  for (const dir of [path.parse(c.root).root, c.root, path.dirname(c.root), c.state]) {
    if (a.freeBytes(dir) < required)
      throw Error('Insufficient disk space for install and backup (need ' + required + ' bytes)');
  }
}
function active(status) {
  if (
    status.ActiveState !== 'active' ||
    !/^[1-9]\d*$/.test(status.MainPID) ||
    status.ExecMainStatus !== '0' ||
    status.Result !== 'success'
  )
    throw Error('Service is not healthy and active');
}
async function stable(a) {
  await a.health();
  const first = a.status();
  active(first);
  await a.wait(5000);
  await a.health();
  const last = a.status();
  active(last);
  // Explicit stop/start resets systemd's restart counter; any new restart is a failure.
  if (first.MainPID !== last.MainPID || first.NRestarts !== '0' || last.NRestarts !== '0')
    throw Error('Service unstable after restart');
  return last;
}
function runtimeHashes(root, files) {
  return Object.fromEntries(files.map(f => [f, fileHash(safe(root, f))]));
}
function copy(src, root, file, uid, gid) {
  const dest = safe(root, file);
  // An inherited root-only umask must not create mode-700 runtime directories.
  const missing = [];
  for (let p = path.dirname(dest); !fs.existsSync(p); p = path.dirname(p)) missing.push(p);
  for (const dir of missing.reverse()) {
    fs.mkdirSync(dir);
    fs.chmodSync(dir, 0o755);
    if (process.platform !== 'win32') fs.chownSync(dir, uid, gid);
  }
  const temp = dest + '.deploy-new';
  const fd = fs.openSync(temp, 'wx', 0o644);
  try {
    fs.writeFileSync(fd, fs.readFileSync(src));
    fs.fchmodSync(fd, 0o644);
    if (process.platform !== 'win32') fs.fchownSync(fd, uid, gid);
    fs.fsyncSync(fd);
  } finally {
    fs.closeSync(fd);
  }
  fs.renameSync(temp, dest);
}
function assertPlayers(before, after) {
  for (const key of ['players', 'accounts']) {
    if (!before[key] || !after[key] || Array.isArray(after[key])) throw Error('Invalid database ' + key);
    for (const id of Object.keys(before[key]))
      if (!Object.hasOwn(after[key], id)) throw Error('Missing ' + key + ' entry');
  }
}
function adapter(c, command = run) {
  const local = `http://127.0.0.1:${c.port}`;
  const get = async url => {
    // Hashing and backup can outlast the service's HTTP keep-alive timeout.
    const r = await fetch(url, { headers: { Connection: 'close' }, signal: AbortSignal.timeout(5000) });
    if (!r.ok) throw Error('HTTP ' + r.status);
    return r;
  };
  const status = () =>
    Object.fromEntries(
      run('systemctl', [
        'show',
        c.service,
        '-p',
        'MainPID',
        '-p',
        'NRestarts',
        '-p',
        'ActiveState',
        '-p',
        'ExecMainStatus',
        '-p',
        'Result',
      ])
        .split('\n')
        .map(x => x.split('=')),
    );
  return {
    diskReport: () => command('df', ['-h', '/'], { stdio: 'inherit' }),
    freeBytes: dir => {
      const s = fs.statfsSync(dir);
      return s.bavail * s.bsize;
    },
    runtime: () => {
      const user = command('systemctl', ['show', c.service, '-p', 'User', '--value']);
      if (user !== c.serviceUser) throw Error('Service account differs from qub3');
      command('runuser', ['-u', c.serviceUser, '--', process.execPath, '-e', "require('three')"], { cwd: c.root });
      command('runuser', ['-u', c.serviceUser, '--', process.execPath, '-e', "require('ws')"], { cwd: c.root });
      if (c.requireMailer)
        command('runuser', ['-u', c.serviceUser, '--', process.execPath, '-e', "require('nodemailer')"], {
          cwd: c.root,
        });
    },
    status,
    online: async () => {
      // /find truncates at 50 pilots, so it cannot safely determine occupancy.
      const { online } = await (await get(local + '/api/ladder')).json();
      if (!Number.isInteger(online) || online < 0) throw Error('Invalid online count');
      return online;
    },
    health: async () => {
      for (let i = 0; i < 60; i++) {
        try {
          if ((await (await get(local + '/api/health')).text()) === 'ok') return;
        } catch {}
        await sleep(500);
      }
      throw Error('Unhealthy service');
    },
    notice: async count => {
      if (!c.noticeCommand?.length) throw Error('Players online: configure a tested noticeCommand before deployment');
      const result = JSON.parse(
        run(c.noticeCommand[0], c.noticeCommand.slice(1), {
          env: { ...process.env, QUB3_NOTICE_SECONDS: String(c.noticeSeconds), QUB3_NOTICE_PLAYERS: String(count) },
        }),
      );
      if (result.delivered !== true || !Number.isInteger(result.recipients) || result.recipients < count)
        throw Error('Notice delivery was not verified');
      return result;
    },
    wait: sleep,
    stop: () => run('systemctl', ['stop', c.service]),
    start: () => run('systemctl', ['start', c.service]),
    verify: async m => {
      let ready = false;
      for (let i = 0; i < 60; i++) {
        try {
          if ((await (await get(local + '/api/health')).text()) === 'ok') {
            ready = true;
            break;
          }
        } catch {}
        await sleep(500);
      }
      if (!ready) throw Error('Startup health timed out');
      await smoke(c.publicUrl, m, c.root);
      await sleep(5000);
    },
    dependencies: m => {
      const before = read(safe(c.root, 'package.json'));
      const after = read(safe(c.stage, 'package.json'));
      same(before.dependencies, after.dependencies, 'Dependency changes need a separately reviewed dependency rollout');
      if (fileHash(safe(c.root, 'pnpm-lock.yaml')) !== m.files['pnpm-lock.yaml'])
        throw Error('Lockfile changed: dependency rollout required');
      const req = createRequire(path.join(c.root, 'package.json'));
      for (const [name, version] of Object.entries(after.dependencies)) {
        if (!/^(?:@[a-z0-9_-]+\/)?[a-z0-9_-]+$/i.test(name)) throw Error('Invalid dependency name');
        if (read(path.join(c.root, 'node_modules', name, 'package.json')).version !== version)
          throw Error('Installed dependency mismatch: ' + name);
      }
      if (c.requireMailer) req('nodemailer');
    },
  };
}
async function inventory(c, a = adapter(c)) {
  configCheck(c);
  const m = manifest(c.stage);
  diskCheck(c, a);
  a.dependencies(m);
  a.runtime();
  await a.health();
  const status = a.status();
  active(status);
  const files = [...Object.keys(m.files), 'release.json'];
  // Inventory only records hashes/counts. It never exports player/account contents.
  return {
    commit: m.commit,
    build: m.build,
    root: path.resolve(c.root),
    capturedAt: new Date().toISOString(),
    service: status,
    files: runtimeHashes(c.root, files),
    protected: protectedHashes(c),
  };
}
function rollbackPlan(c, backup) {
  const saved = read(path.join(backup, 'rollback.json'));
  if (saved.root !== path.resolve(c.root)) throw Error('Rollback root mismatch');
  for (const [file, hash] of Object.entries(saved.files)) {
    safe(c.root, file);
    if (hash !== null && fileHash(safe(path.join(backup, 'runtime'), file)) !== hash)
      throw Error('Rollback backup corrupt: ' + file);
  }
  return saved;
}
function restore(c, backup) {
  const saved = rollbackPlan(c, backup);
  for (const [file, hash] of Object.entries(saved.files)) {
    const temp = safe(c.root, file) + '.deploy-new';
    if (fs.existsSync(temp)) fs.unlinkSync(temp);
    if (hash === null) fs.rmSync(safe(c.root, file), { force: true });
    else copy(safe(path.join(backup, 'runtime'), file), c.root, file, saved.uid, saved.gid);
  }
  same(runtimeHashes(c.root, Object.keys(saved.files)), saved.files, 'Rollback verification failed');
  return saved;
}
function requireStopped(status) {
  if (
    status.ActiveState !== 'inactive' ||
    status.MainPID !== '0' ||
    status.ExecMainStatus !== '0' ||
    status.Result !== 'success'
  )
    throw Error('Service did not stop/flush cleanly');
}
async function rollback(c, backup, approved, a = adapter(c)) {
  backup = path.resolve(backup);
  if (
    path.dirname(backup) !== path.dirname(c.root) ||
    !path.basename(backup).startsWith(path.basename(c.root) + '.bak-pre-')
  )
    throw Error('Backup must be a pre-release sibling of the runtime directory');
  const saved = rollbackPlan(c, backup);
  if (saved.commit !== approved) throw Error('Approve the commit being rolled back');
  const online = await a.online();
  if (online) {
    await a.notice(online);
    await a.wait(c.noticeSeconds * 1000);
  }
  if (await a.online()) throw Error('Players remain online: wait for an empty server before rollback');
  try {
    await a.stop();
    requireStopped(a.status());
  } catch (error) {
    a.runtime();
    await a.start();
    await stable(a);
    throw error;
  }
  restore(c, backup);
  a.runtime();
  await a.start();
  await stable(a);
}
async function apply(c, baseline, approved, a = adapter(c)) {
  const now = await inventory(c, a);
  if (approved !== now.commit) throw Error('Explicit approval must name the exact release commit');
  if (baseline.commit !== now.commit || baseline.root !== now.root) throw Error('Baseline is for another deployment');
  same(now.files, baseline.files, 'Live runtime drifted since inventory');
  same(now.protected, baseline.protected, 'Protected runtime drifted since inventory');
  if (now.service.MainPID !== baseline.service.MainPID) throw Error('Service restarted since inventory');
  const m = manifest(c.stage);
  const online = await a.online();
  let notice = null;
  if (online) {
    notice = await a.notice(online);
    await a.wait(c.noticeSeconds * 1000);
  }
  // A warning is not permission to disconnect pilots. Wait for an empty server.
  if (await a.online()) throw Error('Players remain online or a player joined: wait for an empty server and retry');
  same(runtimeHashes(c.root, Object.keys(now.files)), now.files, 'Runtime drift during notice');
  same(protectedHashes(c), now.protected, 'Protected runtime drift during notice');
  diskCheck(c, a);
  const backup = path.resolve(c.root) + '.bak-pre-' + m.commit.slice(0, 8) + '-' + Date.now();
  fs.mkdirSync(backup, { recursive: false, mode: 0o700 });
  const owner = fs.statSync(safe(c.root, 'server.js'));
  const rollback = { root: now.root, commit: m.commit, files: now.files, uid: owner.uid, gid: owner.gid };
  fs.cpSync(c.root, path.join(backup, 'runtime'), {
    recursive: true,
    errorOnExist: true,
    force: false,
    verbatimSymlinks: true,
  });
  same(
    runtimeHashes(path.join(backup, 'runtime'), Object.keys(now.files)),
    now.files,
    'Runtime backup verification failed',
  );
  write(path.join(backup, 'rollback.json'), rollback);
  const protectedConfig = tree(c.config);
  const serviceHash = fileHash(c.serviceFile);
  const beforeDb = read(path.join(c.data, 'qub3.json'));
  let stopping = false,
    changed = false;
  const receipt = {
    commit: m.commit,
    build: m.build,
    backup,
    notice,
    dataRestored: false,
    startedAt: new Date().toISOString(),
  };
  write(path.join(backup, 'receipt.json'), { ...receipt, phase: 'prepared' });
  try {
    // Backups can take time; recheck immediately before the graceful stop.
    if (await a.online()) throw Error('A player joined during backup: wait for an empty server and retry');
    stopping = true;
    await a.stop();
    requireStopped(a.status());
    const flushed = read(path.join(c.data, 'qub3.json'));
    assertPlayers(beforeDb, flushed);
    const savedData = tree(c.data);
    fs.cpSync(c.data, path.join(backup, 'data-flushed'), { recursive: true, errorOnExist: true, force: false });
    same(tree(path.join(backup, 'data-flushed')), savedData, 'Data snapshot verification failed');
    write(path.join(backup, 'data-hashes.json'), savedData);
    write(path.join(backup, 'receipt.json'), { ...receipt, phase: 'installing' });
    for (const file of [
      ...Object.keys(m.files).filter(f => f !== 'public/index.html'),
      'public/index.html',
      'release.json',
    ]) {
      changed = true;
      copy(safe(c.stage, file), c.root, file, owner.uid, owner.gid);
    }
    same(runtimeHashes(c.root, Object.keys(m.files)), m.files, 'Installed runtime mismatch');
    same(tree(c.data), savedData, 'Data changed during installation');
    same(tree(c.config), protectedConfig, 'Configuration changed');
    same(protectedHashes(c), now.protected, 'Protected runtime changed');
    if (fileHash(c.serviceFile) !== serviceHash) throw Error('Service configuration changed');
    a.runtime();
    await a.start();
    const started = a.status();
    await a.verify(m);
    const after = await stable(a);
    if (after.MainPID !== started.MainPID) throw Error('Service process changed during verification');
    assertPlayers(flushed, read(path.join(c.data, 'qub3.json')));
    if (fileHash(path.join(c.data, 'testers.json')) !== (savedData['testers.json'] ?? null))
      throw Error('Tester registry changed');
    same(tree(c.config), protectedConfig, 'Configuration changed after startup');
    same(protectedHashes(c), now.protected, 'Protected runtime changed after startup');
    same(runtimeHashes(c.root, Object.keys(m.files)), m.files, 'Runtime changed after startup');
    Object.assign(receipt, {
      passed: true,
      phase: 'verified',
      completedAt: new Date().toISOString(),
      service: after,
      pilots: Object.keys(flushed.players).length,
      accounts: Object.keys(flushed.accounts).length,
    });
    write(path.join(backup, 'receipt.json'), receipt);
    return receipt;
  } catch (error) {
    receipt.error = error.message;
    if (stopping) {
      try {
        await a.stop();
        if (a.status().MainPID !== '0') throw Error('Cannot rollback while process is running');
        if (changed) restore(c, backup);
        a.runtime();
        await a.start();
        await stable(a);
        receipt.codeRollback = 'completed';
      } catch (recovery) {
        receipt.codeRollbackError = recovery.message;
      }
    }
    write(path.join(backup, 'receipt.json'), { ...receipt, passed: false, phase: 'failed' });
    throw Error(
      `${error.message}; recovery: ${receipt.codeRollbackError || receipt.codeRollback || 'not attempted'}; evidence: ${backup}`,
    );
  }
}
async function main() {
  const [command, configFile, input, approved] = process.argv.slice(2);
  if (!['inventory', 'apply', 'rollback'].includes(command) || !configFile)
    throw Error(
      'Usage: node install.cjs inventory CONFIG | apply CONFIG BASELINE APPROVED_SHA | rollback CONFIG BACKUP APPROVED_SHA',
    );
  if (process.platform !== 'linux' || process.getuid() !== 0) throw Error('Run on the Linux service host as root');
  process.umask(0o077);
  const c = read(configFile);
  if (process.env.QUB3_DEPLOY_STAGE) c.stage = process.env.QUB3_DEPLOY_STAGE;
  configCheck(c);
  if (process.env.QUB3_DEPLOY_PROBE_IPV4) {
    dns.lookup = probeLookup(c.publicUrl, process.env.QUB3_DEPLOY_PROBE_IPV4, dns.lookup);
  }
  fs.mkdirSync(c.state, { recursive: true, mode: 0o700 });
  const lock = path.join(c.state, 'deployment.lock');
  const fd = fs.openSync(lock, 'wx', 0o600);
  fs.writeFileSync(fd, String(process.pid));
  try {
    if (command === 'inventory') {
      const result = await inventory(c);
      write(path.join(c.state, 'baseline-' + result.commit + '.json'), result);
      console.log(JSON.stringify(result, null, 2));
    } else if (command === 'apply') console.log(JSON.stringify(await apply(c, read(input), approved), null, 2));
    else {
      await rollback(c, input, approved);
      console.log('Code rollback complete. Player data was not restored.');
    }
  } finally {
    fs.closeSync(fd);
    fs.unlinkSync(lock);
  }
}
if (require.main === module)
  main().catch(e => {
    console.error(e.stack);
    process.exitCode = 1;
  });
module.exports = {
  probeLookup,
  configCheck,
  inventory,
  apply,
  restore,
  assertPlayers,
  adapter,
  diskCheck,
  protectedHashes,
  rollback,
};
