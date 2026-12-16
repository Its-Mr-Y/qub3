#!/usr/bin/env node
// Transport through a preconfigured SSH alias; no credentials or host addresses in Git.
'use strict';
const fs = require('node:fs');
const path = require('node:path');
const { isIPv4 } = require('node:net');
const { read, run } = require('./common.cjs');
const { validateArchive } = require('./archive.cjs');
const { requireReleaseCI } = require('./provenance.cjs');
const { requireCleanMain } = require('./package.cjs');
function transport(target, command = run) {
  if (!/^[a-zA-Z0-9_-]+$/.test(target.sshAlias)) throw Error('Use a configured SSH alias');
  const container = target.containerId;
  if (container !== undefined && (!Number.isInteger(container) || container < 100 || container > 999999))
    throw Error('Invalid Proxmox container ID');
  const options = ['-o', 'BatchMode=yes', '-o', 'StrictHostKeyChecking=yes'];
  if (target.sshConfig) options.unshift('-F', path.resolve(target.sshConfig));
  const host = text => command('ssh', [...options, target.sshAlias, text], { stdio: 'inherit', timeout: 3600000 });
  const quote = text => "'" + text.replace(/'/g, "'\\''") + "'";
  return {
    exec: text => host(container ? `pct exec ${container} -- sh -c ${quote(text)}` : text),
    upload: (local, remote) => {
      if (!/^\/var\/tmp\/qub3-[a-f0-9]{40}\/[a-zA-Z0-9/.-]+$/.test(remote) || remote.split('/').includes('..'))
        throw Error('Unsafe upload path');
      if (!container) {
        command('scp', [...options, local, `${target.sshAlias}:${remote}`], { stdio: 'inherit' });
        return;
      }
      // Reuse the existing Proxmox access; do not provision another root SSH key in the guest.
      const tmp = command('ssh', [...options, target.sshAlias, 'umask 077 && mktemp /var/tmp/qub3-upload-XXXXXXXX']);
      if (!/^\/var\/tmp\/qub3-upload-[a-zA-Z0-9]+$/.test(tmp)) throw Error('Invalid upload temporary path');
      try {
        command('scp', [...options, local, `${target.sshAlias}:${tmp}`], { stdio: 'inherit' });
        host(`pct push ${container} ${tmp} ${remote} --perms 0600`);
      } finally {
        host(`rm -f -- ${tmp}`);
      }
    },
  };
}
async function main() {
  const [mode, archive, targetFile, approved] = process.argv.slice(2);
  if (!['stage', 'apply'].includes(mode) || !archive || !targetFile)
    throw Error('Usage: node ship.cjs stage|apply ARCHIVE TARGET_JSON [APPROVED_SHA]');
  const m = validateArchive(archive, true);
  const target = read(targetFile);
  const address = target.publicProbeIPv4;
  if (address !== undefined && !isIPv4(address)) throw Error('Invalid public probe IPv4 address');
  if (!/^[a-zA-Z0-9_-]+$/.test(target.sshAlias)) throw Error('Use a configured SSH alias');
  for (const key of ['config', 'state'])
    if (!/^\/[a-zA-Z0-9_./-]+$/.test(target[key]) || target[key].split('/').includes('..'))
      throw Error('Unsafe remote path: ' + key);
  const repo = path.resolve(__dirname, '../..');
  if (
    requireCleanMain(repo, { remote: target.sourceRemote || 'origin', fetchGit: target.fetchGit || 'git' }) !== m.commit
  )
    throw Error('Bundle must match current source main');
  const proof = await requireReleaseCI(repo, m.commit);
  if (proof.ciCommit !== m.ciCommit || proof.verificationHash !== m.verificationHash)
    throw Error('Bundle provenance differs from current public CI');
  if (mode === 'apply' && approved !== m.commit) throw Error('Apply requires the approved exact commit SHA');
  const remote = '/var/tmp/qub3-' + m.commit;
  const connection = transport(target);
  const ssh = connection.exec;
  if (mode === 'stage') {
    // Exclusive directory: never overwrite a previous attempt's evidence.
    ssh(`umask 077 && mkdir ${remote} && mkdir ${remote}/source ${remote}/tools`);
    connection.upload(archive, `${remote}/bundle.tar.gz`);
    for (const file of ['common.cjs', 'install.cjs', 'smoke.cjs'])
      connection.upload(path.join(__dirname, file), `${remote}/tools/${file}`);
    ssh(
      `cd ${remote} && echo '${m.archiveSha256}  bundle.tar.gz' | sha256sum -c - && tar -xzf bundle.tar.gz -C source && QUB3_DEPLOY_STAGE=${remote}/source node tools/install.cjs inventory ${target.config}`,
    );
  } else {
    const probe = address ? 'QUB3_DEPLOY_PROBE_IPV4=' + address + ' ' : '';
    ssh(
      `${probe}QUB3_DEPLOY_STAGE=${remote}/source node ${remote}/tools/install.cjs apply ${target.config} ${target.state}/baseline-${m.commit}.json ${approved}`,
    );
  }
}
if (require.main === module)
  main().catch(e => {
    console.error(e.message);
    process.exitCode = 1;
  });
module.exports = { transport };
