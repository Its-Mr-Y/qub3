'use strict';
const { test } = require('node:test');
const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const { run } = require('./common.cjs');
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
      await verifyBundle(bundle(repo, out, commit), repo);
    } finally {
      fs.rmSync(out, { recursive: true, force: true });
    }
  },
);
