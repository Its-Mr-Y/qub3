#!/usr/bin/env node
'use strict';
const fs = require('node:fs');
const path = require('node:path');
const { createRequire } = require('node:module');
const { read, write, run, safe, fileHash, manifest, tree, same } = require('./common.cjs');
const { smoke } = require('./smoke.cjs');
const sleep = ms => new Promise(r => setTimeout(r, ms));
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
  if (!/^[a-zA-Z0-9_-]+$/.test(c.service)) throw Error('Invalid service name');
  if (!Number.isInteger(c.noticeSeconds) || c.noticeSeconds < 60 || c.noticeSeconds > 3600)
    throw Error('Notice must be 60–3600 seconds');
  if (!c.publicUrl?.startsWith('https://')) throw Error('Public HTTPS URL required');
}
function runtimeHashes(root, files) {
  return Object.fromEntries(files.map(f => [f, fileHash(safe(root, f))]));
}
function copy(src, root, file, uid, gid) {
  const dest = safe(root, file);
  // The root-only deployment umask must not make new asset directories unreadable to the service.
  const missing = [];
  for (let dir = path.dirname(dest); !fs.existsSync(dir); dir = path.dirname(dir)) missing.push(dir);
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
function adapter(c) {
  const local = `http://127.0.0.1:${c.port}`;
  const get = async url => {
    const r = await fetch(url, { signal: AbortSignal.timeout(5000) });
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
  const requiredBytes =
    Object.keys(m.files).reduce((n, f) => n + fs.statSync(safe(c.stage, f)).size, 0) +
    Object.keys(tree(c.data)).reduce((n, f) => n + fs.statSync(path.join(c.data, f)).size, 0) +
    256 * 1024 * 1024;
  for (const dir of [c.root, c.state]) {
    const stat = fs.statfsSync(dir);
    if (stat.bavail * stat.bsize < requiredBytes) throw Error('Insufficient disk space for install and backup');
  }
  a.dependencies(m);
  await a.health();
  const status = a.status();
  if (status.ActiveState !== 'active' || status.MainPID === '0') throw Error('Service must be active');
  const files = [...Object.keys(m.files), 'release.json'];
  // Inventory only records hashes/counts. It never exports player/account contents.
  return {
    commit: m.commit,
    build: m.build,
    root: path.resolve(c.root),
    capturedAt: new Date().toISOString(),
    service: status,
    files: runtimeHashes(c.root, files),
  };
}
function validateBackup(c, backup) {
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
  const saved = validateBackup(c, backup);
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
  if (!path.resolve(backup).startsWith(path.resolve(c.state) + path.sep))
    throw Error('Backup must be under deployment state directory');
  // Validate all recovery bytes while the current service is still running.
  const saved = validateBackup(c, backup);
  if (saved.commit !== approved) throw Error('Approve the commit being rolled back');
  const online = await a.online();
  if (online) {
    await a.notice(online);
    await a.wait(c.noticeSeconds * 1000);
  } else if (await a.online()) throw Error('A player joined: rerun to send a warning');
  try {
    await a.stop();
    requireStopped(a.status());
  } catch (error) {
    // No runtime files have changed; recover the original service if stop failed.
    await a.start();
    await a.health();
    throw error;
  }
  restore(c, backup);
  await a.start();
  await a.health();
}
async function apply(c, baseline, approved, a = adapter(c)) {
  const now = await inventory(c, a);
  if (approved !== now.commit) throw Error('Explicit approval must name the exact release commit');
  if (baseline.commit !== now.commit || baseline.root !== now.root) throw Error('Baseline is for another deployment');
  same(now.files, baseline.files, 'Live runtime drifted since inventory');
  if (now.service.MainPID !== baseline.service.MainPID) throw Error('Service restarted since inventory');
  const m = manifest(c.stage);
  const online = await a.online();
  let notice = null;
  if (online) {
    notice = await a.notice(online);
    await a.wait(c.noticeSeconds * 1000);
  }
  // If a player joined an initially empty server, restart the warning procedure.
  if (!notice && (await a.online())) throw Error('A player joined: rerun to send a warning');
  same(runtimeHashes(c.root, Object.keys(now.files)), now.files, 'Runtime drift during notice');
  const backup = path.join(c.state, 'backup-' + Date.now() + '-' + m.commit.slice(0, 8));
  fs.mkdirSync(backup, { recursive: false, mode: 0o700 });
  const owner = fs.statSync(safe(c.root, 'server.js'));
  const rollback = { root: now.root, commit: m.commit, files: now.files, uid: owner.uid, gid: owner.gid };
  for (const [file, hash] of Object.entries(now.files))
    if (hash !== null) {
      const dest = safe(path.join(backup, 'runtime'), file);
      fs.mkdirSync(path.dirname(dest), { recursive: true });
      fs.copyFileSync(safe(c.root, file), dest);
    }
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
    stopping = true;
    await a.stop();
    requireStopped(a.status());
    const flushed = read(path.join(c.data, 'qub3.json'));
    assertPlayers(beforeDb, flushed);
    const savedData = tree(c.data);
    fs.cpSync(c.data, path.join(backup, 'data-flushed'), { recursive: true, errorOnExist: true, force: false });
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
    if (fileHash(c.serviceFile) !== serviceHash) throw Error('Service configuration changed');
    await a.start();
    const started = a.status();
    await a.verify(m);
    const after = a.status();
    // systemctl stop/start resets NRestarts. Verify the new process, not the historical counter.
    if (
      after.ActiveState !== 'active' ||
      after.MainPID === '0' ||
      after.MainPID !== started.MainPID ||
      started.NRestarts !== '0' ||
      after.NRestarts !== '0'
    )
      throw Error('Service unstable after restart');
    assertPlayers(flushed, read(path.join(c.data, 'qub3.json')));
    if (fileHash(path.join(c.data, 'testers.json')) !== (savedData['testers.json'] ?? null))
      throw Error('Tester registry changed');
    same(tree(c.config), protectedConfig, 'Configuration changed after startup');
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
        await a.start();
        await a.health();
        receipt.codeRollback = 'completed';
      } catch (recovery) {
        receipt.codeRollbackError = recovery.message;
      }
    }
    write(path.join(backup, 'receipt.json'), { ...receipt, passed: false, phase: 'failed' });
    throw Error(`${error.message}; recovery evidence: ${backup}`);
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
      await rollback(c, path.resolve(input), approved);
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
module.exports = { configCheck, inventory, apply, restore, rollback, assertPlayers };
