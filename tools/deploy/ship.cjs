#!/usr/bin/env node
// Transport through a preconfigured SSH alias; no credentials or host addresses in Git.
'use strict';
const fs = require('node:fs');
const path = require('node:path');
const { read, run, sha, allowed } = require('./common.cjs');
async function main() {
  const [mode, archive, targetFile, approved] = process.argv.slice(2);
  if (!['stage', 'apply'].includes(mode) || !archive || !targetFile)
    throw Error('Usage: node ship.cjs stage|apply ARCHIVE TARGET_JSON [APPROVED_SHA]');
  const m = read(archive + '.json');
  const target = read(targetFile);
  if (!/^[a-f0-9]{40}$/.test(m.commit) || sha(fs.readFileSync(archive)) !== m.archiveSha256)
    throw Error('Bundle identity/hash mismatch');
  if (!/^[a-zA-Z0-9_-]+$/.test(target.sshAlias)) throw Error('Use a configured SSH alias');
  for (const key of ['config', 'state'])
    if (!/^\/[a-zA-Z0-9_./-]+$/.test(target[key]) || target[key].split('/').includes('..'))
      throw Error('Unsafe remote path: ' + key);
  const token = process.env.GITHUB_TOKEN;
  if (!token) throw Error('GITHUB_TOKEN is required to recheck main and CI');
  const api = async suffix => {
    const r = await fetch('https://api.github.com/repos/Its-Mr-Y/qub3/' + suffix, {
      headers: { Authorization: `Bearer ${token}`, Accept: 'application/vnd.github+json' },
      signal: AbortSignal.timeout(30000),
    });
    if (!r.ok) throw Error('GitHub verification failed: ' + r.status);
    return r.json();
  };
  if ((await api('git/ref/heads/main')).object.sha !== m.commit)
    throw Error('Release must match current main; rebuild after new merges');
  const ci = await api(`actions/workflows/ci.yml/runs?head_sha=${m.commit}&event=push&per_page=100`);
  if (ci.workflow_runs?.[0]?.conclusion !== 'success') throw Error('Latest CI has not passed');
  if (mode === 'apply' && approved !== m.commit) throw Error('Apply requires the approved exact commit SHA');
  // Only regular files/directories with our allowlisted relative names may be extracted.
  for (const f of run('tar', ['-tzf', archive]).split('\n')) {
    const name = f.replace(/^\.\//, '').replace(/\/$/, '');
    if (name && name !== 'release.json' && !allowed(name) && !Object.keys(m.files).some(p => p.startsWith(name + '/')))
      throw Error('Unexpected archive member: ' + f);
  }
  if (
    run('tar', ['-tvzf', archive])
      .split('\n')
      .some(line => !/^[-d]/.test(line))
  )
    throw Error('Archive links/special files are forbidden');
  const remote = '/var/tmp/qub3-' + m.commit;
  const ssh = command =>
    run('ssh', ['-o', 'BatchMode=yes', '-o', 'StrictHostKeyChecking=yes', target.sshAlias, command], {
      stdio: 'inherit',
      timeout: 3600000,
    });
  if (mode === 'stage') {
    // Exclusive directory: never overwrite a previous attempt's evidence.
    ssh(`umask 077 && mkdir ${remote} && mkdir ${remote}/source ${remote}/tools`);
    run(
      'scp',
      ['-o', 'BatchMode=yes', '-o', 'StrictHostKeyChecking=yes', archive, `${target.sshAlias}:${remote}/bundle.tar.gz`],
      { stdio: 'inherit' },
    );
    for (const file of ['common.cjs', 'install.cjs', 'smoke.cjs'])
      run(
        'scp',
        [
          '-o',
          'BatchMode=yes',
          '-o',
          'StrictHostKeyChecking=yes',
          path.join(__dirname, file),
          `${target.sshAlias}:${remote}/tools/${file}`,
        ],
        { stdio: 'inherit' },
      );
    ssh(
      `cd ${remote} && echo '${m.archiveSha256}  bundle.tar.gz' | sha256sum -c - && tar -xzf bundle.tar.gz -C source && QUB3_DEPLOY_STAGE=${remote}/source node tools/install.cjs inventory ${target.config}`,
    );
  } else {
    ssh(
      `QUB3_DEPLOY_STAGE=${remote}/source node ${remote}/tools/install.cjs apply ${target.config} ${target.state}/baseline-${m.commit}.json ${approved}`,
    );
  }
}
if (require.main === module)
  main().catch(e => {
    console.error(e.message);
    process.exitCode = 1;
  });
