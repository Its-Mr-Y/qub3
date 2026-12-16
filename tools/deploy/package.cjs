#!/usr/bin/env node
'use strict';
const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const { run, sha, allowed, write, manifest } = require('./common.cjs');
const { requireReleaseCI } = require('./provenance.cjs');
const root = path.resolve(__dirname, '../..');
function bundle(repo, output, commit, proof = {}) {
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
      ...(proof.ciCommit === undefined && proof.verificationHash === undefined
        ? {}
        : {
            ciCommit: proof.ciCommit,
            verificationHash: proof.verificationHash,
          }),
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
function requireCleanMain(repo, { remote = 'origin', fetchGit = 'git' } = {}) {
  if (!/^[a-zA-Z0-9][a-zA-Z0-9_-]*$/.test(remote)) throw Error('Invalid source remote');
  const git = (...args) => run('git', args, { cwd: repo });
  run(fetchGit, ['fetch', remote, 'main'], { cwd: repo });
  const commit = git('rev-parse', 'HEAD');
  if (commit !== git('rev-parse', `refs/remotes/${remote}/main`) || git('status', '--porcelain'))
    throw Error('Use a clean checkout at ' + remote + '/main');
  return commit;
}
function releaseOptions(args) {
  const options = {};
  for (const arg of args) {
    if (arg === '--full') continue;
    const m = /^--(source-remote|fetch-git)=(.+)$/.exec(arg);
    if (!m) throw Error('Usage: pnpm release [--full] [--source-remote=NAME] [--fetch-git=EXECUTABLE]');
    const key = m[1] === 'source-remote' ? 'remote' : 'fetchGit';
    if (options[key]) throw Error('Duplicate release option');
    options[key] = m[2];
  }
  return options;
}
async function main() {
  const options = releaseOptions(process.argv.slice(2));
  const commit = requireCleanMain(root, options);
  const latest = await requireReleaseCI(root, commit);
  const hour = 60 * 60 * 1000;
  const node = (args, timeout = hour) => run(process.execPath, args, { cwd: root, stdio: 'inherit', timeout });
  node(['tools/check.cjs']);
  node([
    '--test',
    'tools/check.test.cjs',
    'tools/deploy/deploy.test.cjs',
    'tools/deploy/release.test.cjs',
    'tools/deploy/provenance.test.cjs',
    'test-support/browser-site.test.cjs',
    'test-support/process-tree.test.cjs',
  ]);
  node(['test-support/run.cjs'], process.env.QUB3_SOFTWARE_WEBGL === '1' ? 2 * hour : hour);
  if (requireCleanMain(root, options) !== commit) throw Error('Main changed during checks');
  const latestAfter = await requireReleaseCI(root, commit);
  if (latestAfter.ciCommit !== latest.ciCommit || latestAfter.verificationHash !== latest.verificationHash)
    throw Error('Public verification changed during checks');
  const output = path.join(root, 'release');
  fs.mkdirSync(output, { recursive: true });
  const temp = fs.mkdtempSync(path.join(output, '.preparing-'));
  try {
    const file = bundle(root, temp, commit, {
      ciCommit: latestAfter.ciCommit,
      verificationHash: latestAfter.verificationHash,
    });
    await require('./verify-bundle.cjs').verifyBundle(file, root);
    write(file + '.ci.json', {
      commit,
      ciCommit: latestAfter.ciCommit,
      verificationHash: latestAfter.verificationHash,
      run: latestAfter.run || latest.run,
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
module.exports = { bundle, requireCleanMain, releaseOptions, main };
