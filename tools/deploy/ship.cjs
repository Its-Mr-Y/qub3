#!/usr/bin/env node
// Transport through a preconfigured SSH alias; no credentials or host addresses in Git.
'use strict';
const fs = require('node:fs');
const path = require('node:path');
const { read, run } = require('./common.cjs');
const { validateArchive } = require('./archive.cjs');
const { requireGreenMain } = require('./github.cjs');
async function main() {
  const [mode, archive, targetFile, approved] = process.argv.slice(2);
  if (!['stage', 'apply'].includes(mode) || !archive || !targetFile)
    throw Error('Usage: node ship.cjs stage|apply ARCHIVE TARGET_JSON [APPROVED_SHA]');
  const m = validateArchive(archive, true);
  const target = read(targetFile);
  if (!/^[a-zA-Z0-9_-]+$/.test(target.sshAlias)) throw Error('Use a configured SSH alias');
  for (const key of ['config', 'state'])
    if (!/^\/[a-zA-Z0-9_./-]+$/.test(target[key]) || target[key].split('/').includes('..'))
      throw Error('Unsafe remote path: ' + key);
  await requireGreenMain(m.commit);
  if (mode === 'apply' && approved !== m.commit) throw Error('Apply requires the approved exact commit SHA');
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
