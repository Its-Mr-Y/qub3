#!/usr/bin/env node
'use strict';
const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const { run, sha, allowed, write, manifest } = require('./common.cjs');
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
    const m = { commit, build, builtAt: new Date().toISOString(), files: {} };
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
async function main() {
  const git = (...args) => run('git', args, { cwd: root });
  git('fetch', 'origin', 'main');
  const commit = git('rev-parse', 'HEAD');
  if (commit !== git('rev-parse', 'origin/main') || git('status', '--porcelain'))
    throw Error('Use a clean checkout at origin/main');
  const token = process.env.GITHUB_TOKEN;
  if (!token) throw Error('GITHUB_TOKEN with actions:read is required to verify main CI');
  const url = `https://api.github.com/repos/Its-Mr-Y/qub3/actions/workflows/ci.yml/runs?head_sha=${commit}&event=push&per_page=100`;
  const response = await fetch(url, {
    headers: { Authorization: `Bearer ${token}`, Accept: 'application/vnd.github+json' },
    signal: AbortSignal.timeout(30000),
  });
  if (!response.ok) throw Error('Cannot verify CI: ' + response.status);
  const latest = (await response.json()).workflow_runs?.[0];
  if (latest?.conclusion !== 'success') throw Error('Latest main CI for this commit has not passed');
  const node = args => run(process.execPath, args, { cwd: root, stdio: 'inherit', timeout: 3600000 });
  node(['tools/check.cjs']);
  node(['--test', 'tools/check.test.cjs', 'tools/deploy/deploy.test.cjs', 'tools/deploy/bundle.test.cjs']);
  node(['test-support/run.cjs']);
  if (git('status', '--porcelain')) throw Error('Checks changed source files');
  const file = bundle(root, path.join(root, 'release'), commit);
  await require('./verify-bundle.cjs').verifyBundle(file, root);
  write(file + '.ci.json', { commit, run: latest.html_url, conclusion: latest.conclusion });
  console.log(file);
}
if (require.main === module)
  main().catch(e => {
    console.error(e.message);
    process.exitCode = 1;
  });
module.exports = { bundle };
