#!/usr/bin/env node
// Builds a release bundle of exactly what is on origin/main, after the checks pass. Same steps every time,
// instead of each release being worked out again by hand.
//
//   pnpm release          fetch; require a clean checkout equal to origin/main; pnpm check; unit, save-safety and
//                         malformed-request tests; bundle; boot the bundle and check /api/version
//   pnpm release --full   the same, with the whole default test suite instead
//
// Output, in release/ (ignored by git):
//   qub3-<build>-<commit>.tar.gz          the runtime files, plus release.json
//   qub3-<build>-<commit>.release.json    the same release.json: commit, build, time, sha256 of every file
// The server reports release.json at /api/version, including whether its files still match it.
//
// Shipping the bundle to the server is a separate step (not part of this script yet).
'use strict';
const { execFileSync, spawn, spawnSync } = require('node:child_process');
const crypto = require('node:crypto'),
  fs = require('node:fs'),
  net = require('node:net'),
  os = require('node:os'),
  path = require('node:path');

const root = path.join(__dirname, '..'),
  full = process.argv.includes('--full'),
  outDir = path.join(root, 'release');
const git = (...args) => execFileSync('git', args, { cwd: root, encoding: 'utf8' }).trim();
const step = msg => console.log(`\n== ${msg}`);
const stop = msg => {
  console.error(`\nrelease: STOPPED. ${msg}`);
  process.exit(1);
};
const sha256 = buf => crypto.createHash('sha256').update(buf).digest('hex');
const run = (label, args) => {
  console.log(`$ node ${args.join(' ')}`);
  const r = spawnSync(process.execPath, args, { cwd: root, stdio: 'inherit' });
  if (r.status !== 0) stop(`${label} failed.`);
};

// What the server needs: top-level code and package files, and everything under public/. Tests, tools, docs and
// repository settings stay out. The smoke boot at the end fails the release if this misses a runtime file.
const RUNTIME = f =>
  (!f.includes('/') && /\.(js|cjs)$/.test(f)) ||
  f === 'package.json' ||
  f === 'pnpm-lock.yaml' ||
  f.startsWith('public/');

async function main() {
  // 1. exactly origin/main, nothing local
  step('Checking the checkout matches origin/main');
  git('fetch', '--quiet', 'origin', 'main');
  const head = git('rev-parse', 'HEAD'),
    main = git('rev-parse', 'origin/main');
  if (head !== main) {
    const ahead = git('rev-list', '--count', 'origin/main..HEAD'),
      behind = git('rev-list', '--count', 'HEAD..origin/main');
    stop(
      `HEAD (${head.slice(0, 7)}) is not origin/main (${main.slice(0, 7)}): ${ahead} commit(s) ahead, ${behind} behind.\n` +
        'Releases are built only from what is on main: merge your work through a pull request, then `git switch main && git pull`.',
    );
  }
  const dirty = git('status', '--porcelain');
  if (dirty)
    stop(
      'The checkout has uncommitted or untracked files:\n' +
        dirty +
        '\nCommit them through a pull request, or remove them.',
    );
  console.log(`ok: ${head} (origin/main), clean`);

  // 2. checks and tests
  step('Formatting, and build output matches its sources');
  run('pnpm check', ['tools/check.cjs']);
  step(full ? 'Full default test suite' : 'Unit, save-safety and malformed-request tests');
  if (full) run('Tests', ['test-support/run.cjs']);
  else {
    run('Unit tests', ['test-support/run.cjs', '--unit']);
    run('save-safety', ['test-support/run.cjs', '--suite=save-safety']);
    run('malformed-requests', ['test-support/run.cjs', '--suite=malformed-requests']);
  }
  if (git('status', '--porcelain')) stop('The checks changed files in the checkout:\n' + git('status', '--porcelain'));

  // 3. bundle
  step('Bundling');
  const files = git('ls-tree', '-r', '--name-only', '-z', 'HEAD').split('\0').filter(Boolean).filter(RUNTIME).sort();
  const build = (/const BUILD='([0-9a-f]+)'/.exec(fs.readFileSync(path.join(root, 'public/index.html'), 'utf8')) ||
    [])[1];
  if (!build) stop('public/index.html has no build id.');
  const hashes = {};
  // the checkout is clean and equal to HEAD, and .gitattributes keeps text files LF, so these are the committed bytes
  for (const f of files) hashes[f] = sha256(fs.readFileSync(path.join(root, f)));
  const name = `qub3-${build}-${head.slice(0, 7)}`;
  const release = {
    name,
    commit: head,
    build,
    builtAt: new Date().toISOString(),
    node: JSON.parse(fs.readFileSync(path.join(root, 'package.json'), 'utf8')).engines?.node || null,
    files: hashes,
  };
  const releaseJson = JSON.stringify(release, null, 2) + '\n';
  fs.mkdirSync(outDir, { recursive: true });
  const tarball = path.join(outDir, name + '.tar.gz');
  git(
    'archive',
    '--format=tar.gz',
    `--prefix=${name}/`,
    `--add-virtual-file=${name}/release.json:${releaseJson}`,
    '-o',
    tarball,
    'HEAD',
    '--',
    ...files,
  );
  fs.writeFileSync(path.join(outDir, name + '.release.json'), releaseJson);
  console.log(`${files.length} files, ${(fs.statSync(tarball).size / 1e6).toFixed(1)} MB`);

  // 4. boot the bundle and ask it what it is running
  step('Booting the bundle');
  await smoke(tarball, name, release);

  console.log(`\nrelease: READY
  bundle   release/${name}.tar.gz
  sha256   ${sha256(fs.readFileSync(tarball))}
  commit   ${head}
  build    ${build}`);
}

// Unpack into a temporary folder, link the installed dependencies, start the server on free localhost ports with
// throwaway data, and require /api/version to report this commit and build with every file matching.
async function smoke(tarball, name, release) {
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-release-'));
  const dir = path.join(tmp, name);
  let server,
    out = '';
  const link = path.join(dir, 'node_modules');
  try {
    untar(tarball, tmp);
    fs.symlinkSync(path.join(root, 'node_modules'), link, 'junction');
    const [port, adminPort] = [await freePort(), await freePort()];
    const env = Object.fromEntries(
      Object.entries(process.env).filter(([k]) => !/^(QUB3_|PORT$|ADMIN_PORT$|HOST$)/.test(k)),
    );
    Object.assign(env, {
      HOST: '127.0.0.1',
      PORT: String(port),
      ADMIN_PORT: String(adminPort),
      QUB3_DATA: path.join(tmp, 'data', 'qub3.json'),
      QUB3_LEDGER: path.join(tmp, 'data', 'ledger.jsonl'),
      QUB3_PLAY_PASS: 'release-smoke-only',
      QUB3_ACCOUNTS: 'on',
      QUB3_SMTP_HOST: '',
    });
    server = spawn(process.execPath, ['server.js'], { cwd: dir, env, windowsHide: true });
    server.stdout.on('data', d => (out += d));
    server.stderr.on('data', d => (out += d));
    const base = `http://127.0.0.1:${port}`;
    let v = null;
    for (let i = 0; i < 150 && !v; i++) {
      if (server.exitCode !== null) break;
      try {
        const r = await fetch(base + '/api/version');
        if (r.ok) v = await r.json();
      } catch (e) {}
      if (!v) await new Promise(r => setTimeout(r, 200));
    }
    if (!v) stop('The bundled server did not start:\n' + out.slice(-3000));
    console.log('/api/version: ' + JSON.stringify(v));
    const problems = [];
    if (v.commit !== release.commit) problems.push(`commit ${v.commit}, expected ${release.commit}`);
    if (v.build !== release.build) problems.push(`build ${v.build}, expected ${release.build}`);
    if (v.unchanged !== true) problems.push(`${v.changedFiles} file(s) differ from release.json`);
    if ((await fetch(base + '/api/health')).status !== 200) problems.push('/api/health did not answer 200');
    if (problems.length) stop('The bundled server is not running this release: ' + problems.join('; '));
    console.log('ok: the bundle starts and reports this commit and build, all files matching');
  } finally {
    if (server && server.exitCode === null) server.kill();
    if (server) await new Promise(r => (server.exitCode !== null ? r() : server.once('exit', r)));
    // remove the link itself first, and only then the folder, so cleanup can never reach the installed packages
    for (const rm of [fs.unlinkSync, fs.rmdirSync])
      try {
        if (fs.lstatSync(link, { throwIfNoEntry: false })) rm(link);
      } catch (e) {}
    if (fs.lstatSync(link, { throwIfNoEntry: false }))
      console.warn(`release: could not remove the link ${link}; left ${tmp} in place`);
    else fs.rmSync(tmp, { recursive: true, force: true });
  }
}

// Unpack a .tar.gz from git archive (ustar entries plus pax headers), so the bundle checked is the file shipped.
function untar(file, into) {
  const buf = require('node:zlib').gunzipSync(fs.readFileSync(file));
  const field = (o, n) => buf.toString('latin1', o, o + n).replace(/\0.*$/s, '');
  let pos = 0,
    paxPath = null;
  while (pos + 512 <= buf.length && buf[pos] !== 0) {
    const size = parseInt(field(pos + 124, 12).trim() || '0', 8),
      type = field(pos + 156, 1) || '0',
      prefix = field(pos + 345, 155),
      body = buf.subarray(pos + 512, pos + 512 + size);
    let name = paxPath || (prefix ? prefix + '/' : '') + field(pos, 100);
    paxPath = null;
    if (type === 'x') {
      const m = /\d+ path=([^\n]*)\n/.exec(body.toString('utf8'));
      if (m) paxPath = m[1];
    } else if (type === '0' || type === '5') {
      const dest = path.resolve(into, name);
      if (!dest.startsWith(path.resolve(into) + path.sep)) throw Error('unsafe path in bundle: ' + name);
      if (type === '5') fs.mkdirSync(dest, { recursive: true });
      else {
        fs.mkdirSync(path.dirname(dest), { recursive: true });
        fs.writeFileSync(dest, body);
      }
    } // 'g' (git's global header with the commit id) and other types carry no files
    pos += 512 + Math.ceil(size / 512) * 512;
  }
}

const freePort = () =>
  new Promise((ok, no) => {
    const s = net.createServer();
    s.unref();
    s.on('error', no);
    s.listen(0, '127.0.0.1', () => {
      const { port } = s.address();
      s.close(() => ok(port));
    });
  });

main().catch(e => stop(e.stack || e.message));
