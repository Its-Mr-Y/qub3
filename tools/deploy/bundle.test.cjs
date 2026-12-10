'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const { run, read, write, sha } = require('./common.cjs');
const { bundle } = require('./package.cjs');
const { verifyBundle } = require('./verify-bundle.cjs');
test(
  'committed runtime archive boots with real authentication and matching public assets',
  { timeout: 120000 },
  async () => {
    const repo = path.resolve(__dirname, '../..');
    const out = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-artifact-test-'));
    try {
      const commit = run('git', ['rev-parse', 'HEAD'], { cwd: repo });
      const archive = bundle(repo, out, commit);
      await verifyBundle(archive, repo);
      // A real server with invalid release metadata must fail the boot probe and cleanly exit.
      const damaged = path.join(out, 'damaged');
      fs.mkdirSync(damaged);
      run('tar', ['-xzf', archive, '-C', damaged]);
      const manifest = read(path.join(damaged, 'release.json'));
      manifest.builtAt = 'invalid';
      write(path.join(damaged, 'release.json'), manifest);
      const bad = path.join(out, 'invalid-metadata.tar.gz');
      run('tar', ['-czf', bad, '-C', damaged, '.']);
      write(bad + '.json', { ...manifest, archiveSha256: sha(fs.readFileSync(bad)) });
      await assert.rejects(verifyBundle(bad, repo), /api\/version did not succeed/);
    } finally {
      fs.rmSync(out, { recursive: true, force: true });
    }
  },
);
