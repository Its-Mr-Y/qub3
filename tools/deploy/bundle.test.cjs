'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const { run, PROTECTED, read } = require('./common.cjs');
const { bundle } = require('./package.cjs');
const { verifyBundle } = require('./verify-bundle.cjs');
test('committed artifact excludes every protected file', () => {
  const repo = path.resolve(__dirname, '../..');
  const out = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-artifact-paths-'));
  try {
    const commit = run('git', ['rev-parse', 'HEAD'], { cwd: repo });
    const archive = bundle(repo, out, commit);
    const members = run('tar', ['-tzf', archive])
      .split('\n')
      .map(f => f.replace(/^\.\//, ''));
    const m = read(archive + '.json');
    for (const file of PROTECTED) {
      assert.equal(members.includes(file), false, file);
      assert.equal(Object.hasOwn(m.files, file), false, file);
    }
  } finally {
    fs.rmSync(out, { recursive: true, force: true });
  }
});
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
