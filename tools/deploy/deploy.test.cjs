'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const {
  TOP,
  PROTECTED,
  MONITOR_FILTER,
  LEGACY_MONITOR_HASH,
  monitorUpgradeAllowed,
  sha,
  write,
  read,
  allowed,
  safe,
  manifest,
  validateManifest,
} = require('./common.cjs');
const { inventory, apply, restore, rollback, configCheck, adapter, protectedHashes } = require('./install.cjs');
const { transport } = require('./ship.cjs');
const { probeLookup } = require('./install.cjs');

test('the private probe route resolves only the configured HTTPS hostname', () => {
  const calls = [];
  const lookup = (...args) => calls.push(args);
  const cb = () => {};
  const opts = { all: true };
  const resolve = probeLookup('https://space.example', '192.0.2.1', lookup);
  resolve('space.example', opts, cb);
  resolve('elsewhere.example', cb);
  assert.deepEqual(calls, [
    ['192.0.2.1', opts, cb],
    ['elsewhere.example', cb],
  ]);
  assert.throws(() => probeLookup('http://space.example', '192.0.2.1', lookup), /HTTPS/);
  assert.throws(() => probeLookup('https://space.example', 'invalid address', lookup), /route/);
});

test('Proxmox transport targets only the explicit container and cleans up host uploads', () => {
  const calls = [];
  const command = (exe, args) => {
    calls.push({ exe, args });
    return args.at(-1).includes('mktemp') ? '/var/tmp/qub3-upload-abc123' : '';
  };
  const t = transport({ sshAlias: 'pve-test', containerId: 108 }, command);
  t.exec("echo 'test'");
  const remote = '/var/tmp/qub3-' + 'a'.repeat(40) + '/bundle.tar.gz';
  t.upload('local.tar.gz', remote);
  assert.match(calls[0].args.at(-1), /^pct exec 108 -- sh -c /);
  assert.ok(calls.some(c => c.args.at(-1) === `pct push 108 /var/tmp/qub3-upload-abc123 ${remote} --perms 0600`));
  assert.equal(calls.at(-1).args.at(-1), 'rm -f -- /var/tmp/qub3-upload-abc123');
  assert.throws(() => transport({ sshAlias: 'pve-test', containerId: '108; reboot' }), /container ID/);
  assert.throws(() => t.upload('local', remote + '/../bad'), /Unsafe upload/);
});
function fixture() {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-deploy-test-'));
  const c = {
    root: path.join(dir, 'live'),
    stage: path.join(dir, 'stage'),
    data: path.join(dir, 'data'),
    config: path.join(dir, 'config'),
    state: path.join(dir, 'state'),
    service: 'fixture',
    serviceUser: 'qub3',
    serviceFile: path.join(dir, 'service'),
    noticeSeconds: 60,
    publicUrl: 'https://example.invalid',
  };
  for (const k of ['root', 'stage', 'data', 'config', 'state']) fs.mkdirSync(c[k]);
  fs.writeFileSync(c.serviceFile, 'service fixture');
  fs.writeFileSync(path.join(c.config, 'site.env'), 'preserved');
  write(path.join(c.data, 'qub3.json'), { players: { pilot: { credits: 7 } }, accounts: { account: {} } });
  write(path.join(c.data, 'testers.json'), { tester: 'preserved' });
  const m = { commit: 'a'.repeat(40), build: 'b'.repeat(10), files: {} };
  for (const f of [...TOP, 'public/index.html', 'public/_client.js', 'public/new.png']) {
    const bytes =
      f === 'public/index.html'
        ? `const BUILD='${m.build}'; const ALLOW_WEBGPU = false;`
        : f === 'public/monitor-app.js'
          ? MONITOR_FILTER + '; // new dashboard'
          : 'new ' + f;
    const dest = path.join(c.stage, f);
    fs.mkdirSync(path.dirname(dest), { recursive: true });
    fs.writeFileSync(dest, bytes);
    m.files[f] = sha(bytes);
    if (f !== 'public/new.png') {
      const old = path.join(c.root, f);
      fs.mkdirSync(path.dirname(old), { recursive: true });
      fs.writeFileSync(old, f === 'public/monitor-app.js' ? MONITOR_FILTER + '; // old dashboard' : 'old ' + f);
    }
  }
  write(path.join(c.stage, 'release.json'), m);
  for (const f of [...PROTECTED, 'downloads/client.zip']) {
    fs.mkdirSync(path.dirname(path.join(c.root, f)), { recursive: true });
    fs.writeFileSync(path.join(c.root, f), f === 'public/monitor-app.js' ? MONITOR_FILTER : 'protected ' + f);
    // Extra files in an extracted stage must never be installed, even if present.
    fs.mkdirSync(path.dirname(path.join(c.stage, f)), { recursive: true });
    fs.writeFileSync(path.join(c.stage, f), 'DO NOT INSTALL ' + f);
  }
  const events = [];
  let running = true;
  const a = {
    diskReport() {},
    freeBytes: () => Number.MAX_SAFE_INTEGER,
    runtime() {},
    dependencies() {},
    health: async () => {
      assert.equal(running, true);
    },
    status: () => ({
      ActiveState: running ? 'active' : 'inactive',
      MainPID: running ? '42' : '0',
      NRestarts: '0',
      ExecMainStatus: '0',
      Result: 'success',
    }),
    online: async () => 0,
    notice: async () => {
      events.push('notice');
      return { delivered: true, recipients: 2 };
    },
    wait: async () => events.push('wait'),
    stop: async () => {
      events.push('stop');
      running = false;
    },
    start: async () => {
      events.push('start');
      running = true;
    },
    verify: async () => events.push('verify'),
  };
  return { dir, c, m, a, events, cleanup: () => fs.rmSync(dir, { recursive: true, force: true }) };
}
test('reject traversal, secret paths, absolute paths and links', () => {
  for (const p of [
    '../server.js',
    'public/../../qub3.json',
    '/server.js',
    'public/.env',
    'public/link/../x.js',
    'data/qub3.json',
    'testers.json',
    'public/a\\b.js',
  ])
    assert.equal(allowed(p), false, p);
  const f = fixture();
  try {
    fs.mkdirSync(path.join(f.dir, 'elsewhere'));
    fs.symlinkSync(path.join(f.dir, 'elsewhere'), path.join(f.c.root, 'public/link'), 'junction');
    assert.throws(() => safe(f.c.root, 'public/link/a.js'), /Symlink/);
    assert.throws(() => configCheck({ ...f.c, data: f.c.root }), /distinct/);
  } finally {
    f.cleanup();
  }
});
test('approval and runtime drift fail before stopping the service', async () => {
  const f = fixture();
  try {
    const b = await inventory(f.c, f.a);
    await assert.rejects(apply(f.c, b, 'wrong', f.a), /approval/);
    fs.writeFileSync(path.join(f.c.root, 'server.js'), 'unreviewed drift');
    await assert.rejects(apply(f.c, b, f.m.commit, f.a), /drift/);
    assert.deepEqual(f.events, []);
  } finally {
    f.cleanup();
  }
});
test('tampered artifact fails before service operations', async () => {
  const f = fixture();
  try {
    fs.appendFileSync(path.join(f.c.stage, 'server.js'), 'tampered');
    assert.throws(() => manifest(f.c.stage), /Invalid staged/);
    assert.deepEqual(f.events, []);
  } finally {
    f.cleanup();
  }
});

test('transport sidecars cannot authorize protected or traversing archive parents', () => {
  const f = fixture();
  try {
    validateManifest(f.m);
    for (const file of ['../server.js/child', '/etc/qub3/site.env/child', 'public/../site.js', ...PROTECTED]) {
      assert.throws(
        () => validateManifest({ ...f.m, files: { ...f.m.files, [file]: sha('forged') } }),
        /Invalid staged file/,
      );
    }
  } finally {
    f.cleanup();
  }
});
test('online players receive warning and countdown before stop; successful deployment preserves data', async () => {
  const f = fixture();
  try {
    let checks = 0;
    f.a.online = async () => (checks++ === 0 ? 2 : 0);
    const before = fs.readFileSync(path.join(f.c.data, 'qub3.json'), 'utf8');
    const result = await apply(f.c, await inventory(f.c, f.a), f.m.commit, f.a);
    assert.deepEqual(f.events, ['notice', 'wait', 'stop', 'start', 'verify', 'wait']);
    assert.equal(result.passed, true);
    assert.equal(fs.readFileSync(path.join(f.c.data, 'qub3.json'), 'utf8'), before);
    assert.equal(fs.readFileSync(path.join(f.c.config, 'site.env'), 'utf8'), 'preserved');
    assert.equal(fs.readFileSync(path.join(f.c.root, 'server.js'), 'utf8'), 'new server.js');
    assert.equal(read(path.join(result.backup, 'receipt.json')).dataRestored, false);
  } finally {
    f.cleanup();
  }
});
test('warning failure and late joins prevent restart', async () => {
  const f = fixture();
  try {
    f.a.online = async () => 1;
    f.a.notice = async () => {
      throw Error('notice not delivered');
    };
    await assert.rejects(apply(f.c, await inventory(f.c, f.a), f.m.commit, f.a), /notice/);
    let count = 0;
    f.a.online = async () => count++;
    await assert.rejects(apply(f.c, await inventory(f.c, f.a), f.m.commit, f.a), /player joined/);
    assert.deepEqual(f.events, []);
  } finally {
    f.cleanup();
  }
});
test('failed startup restores code/removes new files while preserving newer player data', async () => {
  const f = fixture();
  try {
    f.a.verify = async () => {
      write(path.join(f.c.data, 'qub3.json'), { players: { pilot: { credits: 99 } }, accounts: { account: {} } });
      throw Error('public smoke failed');
    };
    await assert.rejects(apply(f.c, await inventory(f.c, f.a), f.m.commit, f.a), /public smoke failed/);
    assert.equal(fs.readFileSync(path.join(f.c.root, 'server.js'), 'utf8'), 'old server.js');
    assert.equal(fs.existsSync(path.join(f.c.root, 'public/new.png')), false);
    assert.equal(read(path.join(f.c.data, 'qub3.json')).players.pilot.credits, 99);
    const backup = path.join(
      f.dir,
      fs.readdirSync(f.dir).find(p => p.startsWith('live.bak-pre-')),
    );
    assert.equal(read(path.join(backup, 'receipt.json')).codeRollback, 'completed');
    fs.writeFileSync(path.join(backup, 'runtime/server.js'), 'corrupt backup');
    assert.throws(() => restore(f.c, backup), /corrupt/);
  } finally {
    f.cleanup();
  }
});

test('players remaining after warning or joining during backup prevent stopping', async () => {
  for (const lateJoin of [false, true]) {
    const f = fixture();
    try {
      let checks = 0;
      f.a.online = async () => (lateJoin ? (checks++ >= 2 ? 1 : 0) : 1);
      await assert.rejects(apply(f.c, await inventory(f.c, f.a), f.m.commit, f.a), /online|joined/);
      assert.equal(f.events.includes('stop'), false);
      assert.equal(fs.readFileSync(path.join(f.c.root, 'server.js'), 'utf8'), 'old server.js');
    } finally {
      f.cleanup();
    }
  }
});

test('protected-file drift and disk exhaustion during countdown abort before backup or stop', async () => {
  for (const change of ['protected', 'disk']) {
    const f = fixture();
    try {
      const baseline = await inventory(f.c, f.a);
      let checks = 0;
      f.a.online = async () => (checks++ === 0 ? 1 : 0);
      f.a.wait = async () => {
        if (change === 'protected') fs.appendFileSync(path.join(f.c.root, 'site.js'), ' drift');
        else f.a.freeBytes = () => 0;
      };
      await assert.rejects(apply(f.c, baseline, f.m.commit, f.a), /Protected runtime drift|Insufficient disk/);
      assert.deepEqual(f.events, ['notice']);
      assert.equal(
        fs.readdirSync(f.dir).some(p => p.includes('.bak-pre-')),
        false,
      );
    } finally {
      f.cleanup();
    }
  }
});
test('unclean shutdown never installs candidate files', async () => {
  const f = fixture();
  try {
    const status = f.a.status;
    f.a.status = () => ({ ...status(), Result: status().ActiveState === 'active' ? 'success' : 'timeout' });
    await assert.rejects(apply(f.c, await inventory(f.c, f.a), f.m.commit, f.a), /flush cleanly/);
    assert.equal(fs.readFileSync(path.join(f.c.root, 'server.js'), 'utf8'), 'old server.js');
  } finally {
    f.cleanup();
  }
});
test('protected files and external trees survive installation and failed-health rollback byte for byte', async () => {
  for (const fail of [false, true]) {
    const f = fixture();
    try {
      const before = protectedHashes(f.c);
      const config = fs.readFileSync(path.join(f.c.config, 'site.env'));
      const data = fs.readFileSync(path.join(f.c.data, 'qub3.json'));
      if (fail)
        f.a.verify = async () => {
          throw Error('HTTP health failed');
        };
      const deployment = apply(f.c, await inventory(f.c, f.a), f.m.commit, f.a);
      if (fail) {
        await assert.rejects(deployment, /HTTP health failed/);
        assert.deepEqual(f.events, ['stop', 'start', 'stop', 'start', 'wait']);
      } else await deployment;
      assert.deepEqual(protectedHashes(f.c), before);
      assert.deepEqual(fs.readFileSync(path.join(f.c.config, 'site.env')), config);
      assert.deepEqual(fs.readFileSync(path.join(f.c.data, 'qub3.json')), data);
      const backup = path.join(
        f.dir,
        fs.readdirSync(f.dir).find(p => p.startsWith('live.bak-pre-')),
      );
      assert.deepEqual(fs.readFileSync(path.join(backup, 'data-flushed/qub3.json')), data);
      assert.equal(fs.readFileSync(path.join(backup, 'runtime/site.js'), 'utf8'), 'protected site.js');
    } finally {
      f.cleanup();
    }
  }
});
test('manifests and rollback metadata cannot authorize protected paths', async () => {
  const f = fixture();
  try {
    for (const file of [
      ...PROTECTED,
      'downloads/client.js',
      'public/downloads/client.js',
      '/etc/qub3/site.env',
      '/var/lib/qub3/qub3.json',
      'public/../site.js',
    ]) {
      assert.equal(allowed(file), false, file);
      write(path.join(f.c.stage, 'release.json'), { ...f.m, files: { ...f.m.files, [file]: sha('malicious') } });
      await assert.rejects(inventory(f.c, f.a), /Invalid staged file/);
    }
    write(path.join(f.c.stage, 'release.json'), f.m);
    const result = await apply(f.c, await inventory(f.c, f.a), f.m.commit, f.a);
    const rollbackFile = path.join(result.backup, 'rollback.json');
    const saved = read(rollbackFile);
    for (const file of PROTECTED) {
      write(rollbackFile, { ...saved, files: { ...saved.files, [file]: null } });
      assert.throws(() => restore(f.c, result.backup), /Not a runtime path/);
    }
  } finally {
    f.cleanup();
  }
});
test('low disk space and unreadable service-user dependencies abort before stop or backup', async () => {
  const f = fixture();
  try {
    const b = await inventory(f.c, f.a);
    let reports = 0;
    f.a.diskReport = () => reports++;
    f.a.freeBytes = () => 349 * 1024 * 1024;
    await assert.rejects(apply(f.c, b, f.m.commit, f.a), /Insufficient disk/);
    assert.equal(reports, 1);
    f.a.freeBytes = () => Number.MAX_SAFE_INTEGER;
    f.a.runtime = () => {
      throw Error("Cannot find module 'three'");
    };
    await assert.rejects(apply(f.c, b, f.m.commit, f.a), /Cannot find module/);
    assert.deepEqual(f.events, []);
    assert.equal(
      fs.readdirSync(f.dir).some(p => p.includes('.bak-pre-')),
      false,
    );
  } finally {
    f.cleanup();
  }
});
test('adapter reports df and runs require three from the live root as qub3', () => {
  const f = fixture();
  try {
    const calls = [];
    const a = adapter(f.c, (exe, args, options) => {
      calls.push({ exe, args, options });
      return 'qub3';
    });
    a.diskReport();
    a.runtime();
    assert.deepEqual(calls[0].args, ['-h', '/']);
    assert.equal(calls[0].exe, 'df');
    assert.equal(calls[2].exe, 'runuser');
    assert.deepEqual(calls[2].args, ['-u', 'qub3', '--', process.execPath, '-e', "require('three')"]);
    assert.equal(calls[2].options.cwd, f.c.root);
    assert.throws(() => adapter(f.c, () => 'root').runtime(), /Service account/);
  } finally {
    f.cleanup();
  }
});
test('dependency check runs after installation and before restart; failure restores code', async () => {
  const f = fixture();
  try {
    f.a.runtime = () => {
      if (fs.readFileSync(path.join(f.c.root, 'server.js'), 'utf8').startsWith('new'))
        throw Error('new runtime inaccessible');
    };
    await assert.rejects(apply(f.c, await inventory(f.c, f.a), f.m.commit, f.a), /inaccessible/);
    assert.deepEqual(f.events, ['stop', 'stop', 'start', 'wait']);
    assert.equal(fs.readFileSync(path.join(f.c.root, 'server.js'), 'utf8'), 'old server.js');
  } finally {
    f.cleanup();
  }
});
test('restart loops trigger rollback and failed recovery is recorded', async () => {
  for (const recoveryFails of [false, true]) {
    const f = fixture();
    try {
      const status = f.a.status;
      let restarts = '0';
      const start = f.a.start;
      f.a.start = async () => {
        restarts = '0';
        await start();
      };
      f.a.status = () => ({ ...status(), NRestarts: restarts });
      f.a.verify = async () => {
        restarts = '1';
      };
      const health = f.a.health;
      f.a.health = async () => {
        if (recoveryFails && f.events.filter(e => e === 'start').length > 1) throw Error('recovery unhealthy');
        await health();
      };
      await assert.rejects(apply(f.c, await inventory(f.c, f.a), f.m.commit, f.a), /unstable/);
      const backup = path.join(
        f.dir,
        fs.readdirSync(f.dir).find(p => p.startsWith('live.bak-pre-')),
      );
      const receipt = read(path.join(backup, 'receipt.json'));
      assert.equal(receipt.passed, false);
      if (recoveryFails) assert.match(receipt.codeRollbackError, /recovery unhealthy/);
      else assert.equal(receipt.codeRollback, 'completed');
      assert.equal(fs.readFileSync(path.join(f.c.root, 'server.js'), 'utf8'), 'old server.js');
    } finally {
      f.cleanup();
    }
  }
});
test('missing monitor filter and protected-directory targets fail closed', async () => {
  const f = fixture();
  try {
    fs.writeFileSync(path.join(f.c.root, 'public/monitor-app.js'), 'filter removed');
    await assert.rejects(inventory(f.c, f.a), /tester filter/);
    for (const root of ['/etc/qub3', '/var/lib/qub3', '/opt/qub3/downloads'])
      assert.throws(() => configCheck({ ...f.c, root: path.resolve(root) }), /Protected deployment/);
  } finally {
    f.cleanup();
  }
});
test('failed post-start HTTP health automatically restores and restarts the backup', async () => {
  const f = fixture();
  try {
    const health = f.a.health;
    f.a.health = async () => {
      await health();
      if (fs.readFileSync(path.join(f.c.root, 'server.js'), 'utf8') === 'new server.js')
        throw Error('HTTP health failed after restart');
    };
    await assert.rejects(apply(f.c, await inventory(f.c, f.a), f.m.commit, f.a), /HTTP health failed/);
    assert.deepEqual(f.events, ['stop', 'start', 'verify', 'stop', 'start', 'wait']);
    assert.equal(fs.readFileSync(path.join(f.c.root, 'server.js'), 'utf8'), 'old server.js');
  } finally {
    f.cleanup();
  }
});
test(
  'root-only umask cannot create unreadable runtime files or directories',
  { skip: process.platform === 'win32' },
  async () => {
    const f = fixture();
    const previous = process.umask(0o077);
    try {
      const file = 'public/new-directory/asset.js';
      fs.mkdirSync(path.dirname(path.join(f.c.stage, file)));
      fs.writeFileSync(path.join(f.c.stage, file), 'new asset');
      f.m.files[file] = sha('new asset');
      write(path.join(f.c.stage, 'release.json'), f.m);
      await apply(f.c, await inventory(f.c, f.a), f.m.commit, f.a);
      assert.equal(fs.statSync(path.join(f.c.root, file)).mode & 0o777, 0o644);
      assert.equal(fs.statSync(path.dirname(path.join(f.c.root, file))).mode & 0o777, 0o755);
    } finally {
      process.umask(previous);
      f.cleanup();
    }
  },
);

test('manual rollback validates backup before stop and preserves current saves', async () => {
  const f = fixture();
  try {
    const result = await apply(f.c, await inventory(f.c, f.a), f.m.commit, f.a);
    f.events.length = 0;
    const saved = path.join(result.backup, 'runtime/server.js');
    fs.writeFileSync(saved, 'corrupt');
    await assert.rejects(rollback(f.c, result.backup, f.m.commit, f.a), /corrupt/);
    assert.deepEqual(f.events, []);
    fs.writeFileSync(saved, 'old server.js');
    write(path.join(f.c.data, 'qub3.json'), { players: { pilot: { credits: 99 } }, accounts: { account: {} } });
    await assert.rejects(rollback(f.c, result.backup, 'wrong', f.a), /Approve/);
    assert.deepEqual(f.events, []);
    await rollback(f.c, result.backup, f.m.commit, f.a);
    assert.deepEqual(f.events, ['stop', 'start', 'wait']);
    assert.equal(read(path.join(f.c.data, 'qub3.json')).players.pilot.credits, 99);
    assert.equal(fs.readFileSync(path.join(f.c.root, 'server.js'), 'utf8'), 'old server.js');
  } finally {
    f.cleanup();
  }
});
test('manual rollback rejects unclean shutdown and restores service without overwriting code', async () => {
  const f = fixture();
  try {
    const result = await apply(f.c, await inventory(f.c, f.a), f.m.commit, f.a);
    f.events.length = 0;
    const status = f.a.status;
    f.a.status = () => ({ ...status(), Result: status().ActiveState === 'inactive' ? 'timeout' : 'success' });
    await assert.rejects(rollback(f.c, result.backup, f.m.commit, f.a), /flush cleanly/);
    assert.deepEqual(f.events, ['stop', 'start', 'wait']);
    assert.equal(fs.readFileSync(path.join(f.c.root, 'server.js'), 'utf8'), 'new server.js');
  } finally {
    f.cleanup();
  }
});

test('successful explicit restart accepts reset historical restart count', async () => {
  const f = fixture();
  try {
    const status = f.a.status;
    f.a.status = () => ({ ...status(), NRestarts: f.events.includes('start') ? '0' : '3' });
    assert.equal((await apply(f.c, await inventory(f.c, f.a), f.m.commit, f.a)).passed, true);
  } finally {
    f.cleanup();
  }
});
test('a process replacement during verification triggers code recovery', async () => {
  const f = fixture();
  try {
    const status = f.a.status;
    f.a.verify = async () => {
      f.a.status = () => ({ ...status(), MainPID: status().MainPID === '0' ? '0' : '99' });
    };
    await assert.rejects(apply(f.c, await inventory(f.c, f.a), f.m.commit, f.a), /process changed/);
    assert.equal(fs.readFileSync(path.join(f.c.root, 'server.js'), 'utf8'), 'old server.js');
  } finally {
    f.cleanup();
  }
});

test('only the measured legacy dashboard is eligible for the filter repair', () => {
  assert.equal(monitorUpgradeAllowed(LEGACY_MONITOR_HASH, false), true);
  assert.equal(monitorUpgradeAllowed('a'.repeat(64), false), false);
  assert.equal(monitorUpgradeAllowed('a'.repeat(64), true), true);
});
test('every new staged dashboard must retain the registered-tester filter', () => {
  const f = fixture();
  try {
    const file = path.join(f.c.stage, 'public/monitor-app.js');
    fs.writeFileSync(file, 'filter removed');
    f.m.files['public/monitor-app.js'] = sha('filter removed');
    write(path.join(f.c.stage, 'release.json'), f.m);
    assert.throws(() => manifest(f.c.stage), /Staged tester filter/);
  } finally {
    f.cleanup();
  }
});

test('unrecognized missing-filter dashboards fail real preflight even one digest bit from the legacy pin', async () => {
  // This checks the pin's exactness, not the provenance of the original measured host bytes.
  for (let i = 0; i < LEGACY_MONITOR_HASH.length; i++) {
    const changed =
      LEGACY_MONITOR_HASH.slice(0, i) +
      (parseInt(LEGACY_MONITOR_HASH[i], 16) ^ 1).toString(16) +
      LEGACY_MONITOR_HASH.slice(i + 1);
    assert.equal(monitorUpgradeAllowed(changed, false), false);
  }
  for (const bytes of [
    'filter removed',
    'registered legacy dashboard',
    MONITOR_FILTER.replace('registered', 'online'),
  ]) {
    const f = fixture();
    try {
      fs.writeFileSync(path.join(f.c.root, 'public/monitor-app.js'), bytes);
      await assert.rejects(inventory(f.c, f.a), /tester filter/);
      assert.deepEqual(f.events, []);
      assert.equal(
        fs.readdirSync(f.dir).some(p => p.includes('.bak-pre-')),
        false,
      );
    } finally {
      f.cleanup();
    }
  }
});

test('loss of an existing pilot or account during flush prevents any candidate installation', async () => {
  for (const key of ['players', 'accounts']) {
    const f = fixture();
    try {
      const stop = f.a.stop;
      f.a.stop = async () => {
        await stop();
        const db = read(path.join(f.c.data, 'qub3.json'));
        db[key] = {};
        write(path.join(f.c.data, 'qub3.json'), db);
      };
      await assert.rejects(
        apply(f.c, await inventory(f.c, f.a), f.m.commit, f.a),
        new RegExp('Missing ' + key + ' entry'),
      );
      assert.equal(fs.readFileSync(path.join(f.c.root, 'server.js'), 'utf8'), 'old server.js');
      assert.equal(fs.existsSync(path.join(f.c.root, 'public/new.png')), false);
      const backup = path.join(
        f.dir,
        fs.readdirSync(f.dir).find(p => p.startsWith('live.bak-pre-')),
      );
      assert.equal(fs.existsSync(path.join(backup, 'data-flushed')), false);
      assert.equal(read(path.join(backup, 'receipt.json')).dataRestored, false);
    } finally {
      f.cleanup();
    }
  }
});

test('post-start registry or identity loss triggers code-only rollback without restoring older data', async () => {
  for (const key of ['players', 'accounts', 'testers']) {
    const f = fixture();
    try {
      let changed;
      f.a.verify = async () => {
        const db = read(path.join(f.c.data, 'qub3.json'));
        if (key !== 'testers') db[key] = {};
        else write(path.join(f.c.data, 'testers.json'), { newer: 'do not overwrite' });
        db.newer = 'must survive recovery';
        write(path.join(f.c.data, 'qub3.json'), db);
        changed = fs.readFileSync(path.join(f.c.data, 'qub3.json'));
      };
      await assert.rejects(
        apply(f.c, await inventory(f.c, f.a), f.m.commit, f.a),
        /Missing .* entry|Tester registry changed/,
      );
      assert.equal(fs.readFileSync(path.join(f.c.root, 'server.js'), 'utf8'), 'old server.js');
      assert.deepEqual(fs.readFileSync(path.join(f.c.data, 'qub3.json')), changed);
      if (key === 'testers') assert.deepEqual(read(path.join(f.c.data, 'testers.json')), { newer: 'do not overwrite' });
      const backup = path.join(
        f.dir,
        fs.readdirSync(f.dir).find(p => p.startsWith('live.bak-pre-')),
      );
      const receipt = read(path.join(backup, 'receipt.json'));
      assert.equal(receipt.passed, false);
      assert.equal(receipt.codeRollback, 'completed');
      assert.equal(receipt.dataRestored, false);
      assert.equal(read(path.join(backup, 'data-flushed/qub3.json')).players.pilot.credits, 7);
    } finally {
      f.cleanup();
    }
  }
});
