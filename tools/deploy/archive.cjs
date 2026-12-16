'use strict';
const fs = require('node:fs');
const { read, run, sha, allowed, TOP, validateManifest } = require('./common.cjs');
function validateArchive(archive, requireReady = false) {
  const m = read(archive + '.json');
  if (
    !/^[a-f0-9]{40}$/.test(m.commit) ||
    !/^[a-f0-9]{10}$/.test(m.build) ||
    !/^[a-f0-9]{64}$/.test(m.archiveSha256) ||
    sha(fs.readFileSync(archive)) !== m.archiveSha256 ||
    !m.files ||
    typeof m.files !== 'object' ||
    Array.isArray(m.files)
  )
    throw Error('Bundle identity/hash mismatch');
  for (const [file, hash] of Object.entries(m.files))
    if (!allowed(file) || !/^[a-f0-9]{64}$/.test(hash)) throw Error('Invalid archive manifest');
  for (const file of [...TOP, 'public/index.html', 'public/_client.js'])
    if (!m.files[file]) throw Error('Missing runtime file: ' + file);
  validateManifest(m);
  const names = run('tar', ['-tzf', archive]).split(/\r?\n/);
  const seen = new Set();
  let releaseName;
  for (const original of names) {
    const name = original.replace(/^\.\//, '').replace(/\/$/, '');
    if (!name) continue;
    if (seen.has(name)) throw Error('Duplicate archive member: ' + name);
    seen.add(name);
    const directory = original.endsWith('/');
    if (
      directory
        ? !Object.keys(m.files).some(f => f.startsWith(name + '/'))
        : name !== 'release.json' && !Object.hasOwn(m.files, name)
    )
      throw Error('Unexpected archive member: ' + original);
    if (name === 'release.json') releaseName = original;
  }
  for (const file of [...Object.keys(m.files), 'release.json'])
    if (!seen.has(file)) throw Error('Missing archive member: ' + file);
  if (
    run('tar', ['-tvzf', archive])
      .split(/\r?\n/)
      .some(line => !/^[-d]/.test(line))
  )
    throw Error('Archive links/special files are forbidden');
  const embedded = JSON.parse(run('tar', ['-xOf', archive, releaseName]));
  const { archiveSha256, ...expected } = m;
  if (JSON.stringify(embedded) !== JSON.stringify(expected)) throw Error('Archive and sidecar manifests differ');
  if (requireReady) {
    const receipt = read(archive + '.ci.json');
    if (
      receipt.commit !== m.commit ||
      receipt.ciCommit !== m.ciCommit ||
      receipt.verificationHash !== m.verificationHash ||
      receipt.archiveSha256 !== archiveSha256 ||
      receipt.conclusion !== 'success' ||
      receipt.smokePassed !== true
    )
      throw Error('Missing successful release preparation receipt');
  }
  return m;
}
module.exports = { validateArchive };
