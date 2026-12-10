'use strict';
const fs = require('node:fs/promises');
const path = require('node:path');
const crypto = require('node:crypto');

function validateRelease(r) {
  if (
    !r ||
    !/^[a-f0-9]{40}$/.test(r.commit) ||
    !/^[a-f0-9]{10}$/.test(r.build) ||
    typeof r.builtAt !== 'string' ||
    !Number.isFinite(Date.parse(r.builtAt)) ||
    !r.files ||
    typeof r.files !== 'object' ||
    Array.isArray(r.files) ||
    !r.files['server.js'] ||
    !r.files['public/index.html']
  )
    throw Error('Invalid release manifest');
  for (const [file, hash] of Object.entries(r.files)) {
    if (
      !/^[a-zA-Z0-9_./-]+$/.test(file) ||
      file.split('/').some(p => !p || p.startsWith('.')) ||
      file === 'release.json' ||
      !/^[a-f0-9]{64}$/.test(hash)
    )
      throw Error('Invalid release file');
  }
  return r;
}

async function readRelease(root) {
  let raw;
  try {
    const file = path.join(root, 'release.json');
    if (!(await fs.lstat(file)).isFile()) throw Error('Invalid release manifest file');
    raw = await fs.readFile(file, 'utf8');
  } catch (error) {
    if (error.code !== 'ENOENT') throw error;
    return { commit: null, builtAt: null, unchanged: null, changedFiles: 0 };
  }
  const r = validateRelease(JSON.parse(raw));
  let changedFiles = 0;
  for (const [file, hash] of Object.entries(r.files)) {
    let actual = null;
    try {
      let current = root;
      for (const part of file.split('/')) {
        current = path.join(current, part);
        if ((await fs.lstat(current)).isSymbolicLink()) throw Error('Release file is a symlink');
      }
      if (!(await fs.lstat(current)).isFile()) throw Error('Release file is not regular');
      actual = crypto
        .createHash('sha256')
        .update(await fs.readFile(current))
        .digest('hex');
    } catch {}
    if (actual !== hash) changedFiles++;
  }
  return { commit: r.commit, builtAt: r.builtAt, unchanged: changedFiles === 0, changedFiles };
}

function createReleaseInfo(root, { now = Date.now, ttl = 60000 } = {}) {
  let pending,
    cached,
    until = 0;
  return function releaseInfo() {
    if (pending) return pending;
    if (cached && now() < until) return cached;
    // One scan in flight, even when reading a large release takes longer than the TTL.
    pending = readRelease(root);
    cached = pending;
    pending.then(
      () => {
        until = now() + ttl;
        pending = null;
      },
      () => {
        until = now() + ttl;
        pending = null;
      },
    );
    return pending;
  };
}
module.exports = { validateRelease, readRelease, createReleaseInfo };
