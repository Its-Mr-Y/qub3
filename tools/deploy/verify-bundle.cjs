#!/usr/bin/env node
'use strict';
const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const net = require('node:net');
const { spawn } = require('node:child_process');
const { run, manifest } = require('./common.cjs');
const { smoke } = require('./smoke.cjs');
const { validateArchive } = require('./archive.cjs');
const freePort = () =>
  new Promise((resolve, reject) => {
    const s = net.createServer();
    s.on('error', reject);
    s.listen(0, '127.0.0.1', () => {
      const p = s.address().port;
      s.close(() => resolve(p));
    });
  });
async function verifyBundle(archive, repo) {
  validateArchive(archive);
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-bundle-smoke-'));
  const source = path.join(tmp, 'source');
  fs.mkdirSync(source);
  let child,
    output = '';
  const link = path.join(source, 'node_modules');
  try {
    // Only call for the archive just created locally by package.cjs or downloaded from trusted CI.
    run('tar', ['-xzf', path.resolve(archive), '-C', source]);
    const m = manifest(source);
    // These host-owned files are deliberately absent from the install archive.
    // Supply committed copies only inside this disposable local smoke fixture.
    for (const file of ['site.js', 'testers.js', 'public/soon.html']) {
      fs.writeFileSync(path.join(source, file), run('git', ['show', `${m.commit}:${file}`], { cwd: repo }));
    }
    fs.symlinkSync(path.join(repo, 'node_modules'), link, 'junction');
    const port = await freePort();
    let admin = await freePort();
    while (admin === port) admin = await freePort();
    const env = Object.fromEntries(
      Object.entries(process.env).filter(
        ([k]) => !/^(QUB3_|HOST$|PORT$|ADMIN_PORT$|STUB_OPEN$|LAG_MS$|PIRATES$|RIM_HUNTERS$)/.test(k),
      ),
    );
    Object.assign(env, {
      HOST: '127.0.0.1',
      PORT: String(port),
      ADMIN_PORT: String(admin),
      QUB3_DATA: path.join(tmp, 'data/qub3.json'),
      QUB3_LEDGER: path.join(tmp, 'data/ledger.jsonl'),
      QUB3_PLAY_PASS: 'local-release-fixture',
      QUB3_ACCOUNTS: 'on',
      QUB3_SMTP_HOST: '',
      QUB3_SMTP_USER: '',
      QUB3_SMTP_PASS: '',
    });
    child = spawn(process.execPath, ['server.js'], {
      cwd: source,
      env,
      windowsHide: true,
      stdio: ['ignore', 'pipe', 'pipe'],
    });
    let spawnError;
    child.on('error', e => {
      spawnError = e;
    });
    child.stdout.on('data', d => {
      output = (output + d).slice(-8000);
    });
    child.stderr.on('data', d => {
      output = (output + d).slice(-8000);
    });
    const base = `http://127.0.0.1:${port}`;
    let ready = false;
    for (let i = 0; i < 120; i++) {
      if (spawnError) throw spawnError;
      if (child.exitCode !== null) throw Error('Bundled server exited: ' + output);
      try {
        ready = (await (await fetch(base + '/api/health', { signal: AbortSignal.timeout(1000) })).text()) === 'ok';
      } catch {}
      if (ready) break;
      await new Promise(r => setTimeout(r, 250));
    }
    if (!ready) throw Error('Bundled server startup timeout: ' + output);
    await smoke(base, m, source);
    console.log(`Bundle smoke passed: ${m.commit}, ${m.build}, ${Object.keys(m.files).length} files`);
  } finally {
    if (child?.pid && child.exitCode === null) {
      child.kill();
      await new Promise(resolve => {
        const timer = setTimeout(() => {
          child.kill('SIGKILL');
        }, 5000);
        child.once('exit', () => {
          clearTimeout(timer);
          resolve();
        });
        if (child.exitCode !== null) {
          clearTimeout(timer);
          resolve();
        }
      });
    }
    if (fs.lstatSync(link, { throwIfNoEntry: false })) fs.unlinkSync(link);
    fs.rmSync(tmp, { recursive: true, force: true });
  }
}
if (require.main === module)
  verifyBundle(process.argv[2], path.resolve(__dirname, '../..')).catch(e => {
    console.error(e.stack);
    process.exitCode = 1;
  });
module.exports = { verifyBundle };
