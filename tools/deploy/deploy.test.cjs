'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { TOP, sha, write, read, allowed, safe, manifest } = require('./common.cjs');
const { inventory, apply, restore, rollback, configCheck } = require('./install.cjs');
function fixture() {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-deploy-test-'));
  const c = {
    root: path.join(dir, 'live'),
    stage: path.join(dir, 'stage'),
    data: path.join(dir, 'data'),
    config: path.join(dir, 'config'),
    state: path.join(dir, 'state'),
    service: 'fixture',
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
    const bytes = f === 'public/index.html' ? `const BUILD='${m.build}'; const ALLOW_WEBGPU = false;` : 'new ' + f;
    const dest = path.join(c.stage, f);
    fs.mkdirSync(path.dirname(dest), { recursive: true });
    fs.writeFileSync(dest, bytes);
    m.files[f] = sha(bytes);
    if (f !== 'public/new.png') {
      const old = path.join(c.root, f);
      fs.mkdirSync(path.dirname(old), { recursive: true });
      fs.writeFileSync(old, 'old ' + f);
    }
  }
  write(path.join(c.stage, 'release.json'), m);
  const events = [];
  let running = true;
  const a = {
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
test('online players receive warning and countdown before stop; successful deployment preserves data', async () => {
  const f = fixture();
  try {
    f.a.online = async () => 2;
    const before = fs.readFileSync(path.join(f.c.data, 'qub3.json'), 'utf8');
    const result = await apply(f.c, await inventory(f.c, f.a), f.m.commit, f.a);
    assert.deepEqual(f.events, ['notice', 'wait', 'stop', 'start', 'verify']);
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
    const backup = path.join(f.c.state, fs.readdirSync(f.c.state)[0]);
    assert.equal(read(path.join(backup, 'receipt.json')).codeRollback, 'completed');
    fs.writeFileSync(path.join(backup, 'runtime/server.js'), 'corrupt backup');
    assert.throws(() => restore(f.c, backup), /corrupt/);
  } finally {
    f.cleanup();
  }
});
test('unclean shutdown never installs candidate files', async () => {
  const f = fixture();
  try {
    const status = f.a.status;
    f.a.status = () => ({ ...status(), Result: 'timeout' });
    await assert.rejects(apply(f.c, await inventory(f.c, f.a), f.m.commit, f.a), /flush cleanly/);
    assert.equal(fs.readFileSync(path.join(f.c.root, 'server.js'), 'utf8'), 'old server.js');
  } finally {
    f.cleanup();
  }
});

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
    assert.deepEqual(f.events, ['stop', 'start']);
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
    f.a.status = () => ({ ...status(), Result: 'timeout' });
    await assert.rejects(rollback(f.c, result.backup, f.m.commit, f.a), /flush cleanly/);
    assert.deepEqual(f.events, ['stop', 'start']);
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
    await assert.rejects(apply(f.c, await inventory(f.c, f.a), f.m.commit, f.a), /unstable/);
    assert.equal(fs.readFileSync(path.join(f.c.root, 'server.js'), 'utf8'), 'old server.js');
  } finally {
    f.cleanup();
  }
});
test('root-only umask still installs service-readable new assets', { skip: process.platform === 'win32' }, async () => {
  const f = fixture();
  let previous;
  try {
    const file = 'public/new-directory/new.png';
    fs.mkdirSync(path.dirname(path.join(f.c.stage, file)), { recursive: true });
    fs.writeFileSync(path.join(f.c.stage, file), 'new artwork');
    f.m.files[file] = sha(Buffer.from('new artwork'));
    write(path.join(f.c.stage, 'release.json'), f.m);
    previous = process.umask(0o077);
    await apply(f.c, await inventory(f.c, f.a), f.m.commit, f.a);
    assert.equal(fs.statSync(path.join(f.c.root, 'public/new-directory')).mode & 0o777, 0o755);
    assert.equal(fs.statSync(path.join(f.c.root, file)).mode & 0o777, 0o644);
  } finally {
    if (previous !== undefined) process.umask(previous);
    f.cleanup();
  }
});
