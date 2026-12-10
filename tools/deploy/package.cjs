#!/usr/bin/env node
'use strict';
const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const { run, sha, allowed, write, manifest } = require('./common.cjs');
const { requireGreenMain } = require('./github.cjs');
const root = path.resolve(__dirname, '../..');
function bundle(repo, output, commit) {
  const git = (...args) => run('git', args, { cwd: repo, maxBuffer: 128 * 1024 * 1024 });
  const entries = git('ls-tree', '-r', '--name-only', commit).split('\n').filter(allowed);
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-package-'));
  try {
    const source = path.join(tmp, 'source');
    fs.mkdirSync(source);
    // Archive committed bytes, never working-tree bytes or untracked server data.
    git('archive', '--format=tar', '-o', path.join(tmp, 'source.tar'), commit, '--', ...entries);
    run('tar', ['-xf', path.join(tmp, 'source.tar'), '-C', source]);
    const html = fs.readFileSync(path.join(source, 'public/index.html'), 'utf8');
    const build = /const BUILD='([a-f0-9]{10})'/.exec(html)?.[1];
    const m = {
      commit,
      build,
      builtAt: new Date().toISOString(),
      node: JSON.parse(fs.readFileSync(path.join(source, 'package.json'), 'utf8')).engines.node,
      files: {},
    };
    for (const f of entries) m.files[f] = sha(fs.readFileSync(path.join(source, f)));
    write(path.join(source, 'release.json'), m);
    manifest(source);
    fs.mkdirSync(output, { recursive: true });
    const file = path.join(output, `qub3-${commit}.tar.gz`);
    run('tar', ['-czf', file, '-C', source, '.']);
    write(file + '.json', { ...m, archiveSha256: sha(fs.readFileSync(file)) });
    return file;
  } finally {
    fs.rmSync(tmp, { recursive: true, force: true });
  }
}
function requireCleanMain(repo) {
  const git = (...args) => run('git', args, { cwd: repo });
  git('fetch', 'origin', 'main');
  const commit = git('rev-parse', 'HEAD');
  if (commit !== git('rev-parse', 'origin/main') || git('status', '--porcelain'))
    throw Error('Use a clean checkout at origin/main');
  return commit;
}
async function main() {
  if (process.argv.slice(2).some(arg => arg !== '--full'))
    throw Error('Usage: pnpm release [--full]; full regression is always required');
  const commit = requireCleanMain(root);
  const latest = await requireGreenMain(commit);
  const hour = 60 * 60 * 1000;
  const node = (args, timeout = hour) => run(process.execPath, args, { cwd: root, stdio: 'inherit', timeout });
  node(['tools/check.cjs']);
  node(['--test', 'tools/check.test.cjs', 'tools/deploy/deploy.test.cjs', 'tools/deploy/release.test.cjs']);
  node(['test-support/run.cjs'], process.env.QUB3_SOFTWARE_WEBGL === '1' ? 2 * hour : hour);
  if (requireCleanMain(root) !== commit) throw Error('Main changed during checks');
  const latestAfter = await requireGreenMain(commit);
  const output = path.join(root, 'release');
  fs.mkdirSync(output, { recursive: true });
  const temp = fs.mkdtempSync(path.join(output, '.preparing-'));
  try {
    const file = bundle(root, temp, commit);
    await require('./verify-bundle.cjs').verifyBundle(file, root);
    write(file + '.ci.json', {
      commit,
      run: latestAfter.html_url || latest.html_url,
      conclusion: 'success',
      archiveSha256: sha(fs.readFileSync(file)),
      smokePassed: true,
    });
    // Publish the readiness receipt last. Failed checks never produce a shippable artifact.
    const dest = path.join(output, path.basename(file));
    for (const suffix of ['', '.json', '.ci.json']) fs.renameSync(file + suffix, dest + suffix);
    console.log(dest);
  } finally {
    fs.rmSync(temp, { recursive: true, force: true });
  }
}
if (require.main === module)
  main().catch(e => {
    console.error(e.message);
    process.exitCode = 1;
  });
module.exports = { bundle, requireCleanMain, main };
