'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const { run, PROTECTED, read, write, sha, validateManifest } = require('./common.cjs');
const { execFileSync } = require('node:child_process');
const { bundle } = require('./package.cjs');
const { verifyBundle } = require('./verify-bundle.cjs');
test('committed artifact excludes every protected file', () => {
  const repo = path.resolve(__dirname, '../..');
  const out = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-artifact-paths-'));
  try {
    const commit = run('git', ['rev-parse', 'HEAD'], { cwd: repo });
    const archive = bundle(repo, out, commit);
    const members = run('tar', ['-tzf', archive])
      .split(/\r?\n/)
      .map(f => f.replace(/^\.\//, ''));
    const m = read(archive + '.json');
    // Discover runtime MMO sources independently of the packaging allowlist.
    // A boot-only smoke can miss optional/lazy modules, so require all of them.
    const tracked = run('git', ['ls-tree', '-r', '--name-only', commit], { cwd: repo }).split('\n');
    const mmo = tracked.filter(f => /^mmo\/(?!test-).*\.js$/.test(f));
    assert.ok(mmo.length > 0);
    for (const file of mmo) {
      assert.ok(members.includes(file), 'missing committed MMO module: ' + file);
      const bytes = execFileSync('git', ['show', `${commit}:${file}`], { cwd: repo });
      assert.equal(m.files[file], sha(bytes), file);
      const incomplete = structuredClone(m);
      delete incomplete.files[file];
      assert.throws(() => validateManifest(incomplete), /Missing runtime file/, file);
    }
    // Walk literal relative CommonJS dependencies without executing game code.
    const checked = new Set();
    const visit = file => {
      if (checked.has(file) || !/\.(?:c?js)$/.test(file)) return;
      checked.add(file);
      const text = run('git', ['show', `${commit}:${file}`], { cwd: repo });
      for (const match of text.matchAll(/\brequire\(\s*['"](\.[^'"]+)['"]\s*\)/g)) {
        const base = path.posix.normalize(path.posix.join(path.posix.dirname(file), match[1]));
        const dependency = [base, base + '.js', base + '.cjs', base + '.json'].find(f => tracked.includes(f));
        assert.ok(dependency, `unresolved local dependency: ${file} -> ${match[1]}`);
        assert.ok(
          Object.hasOwn(m.files, dependency) || PROTECTED.includes(dependency),
          `unbundled dependency: ${dependency}`,
        );
        visit(dependency);
      }
    };
    visit('server.js');
    assert.ok(checked.has('approvals.js'), 'preserved site code dependency must be shipped');
    assert.ok(checked.has('mmo/bio.js'), 'MMO dependency traversal is exercised');
    assert.equal(
      members.some(f => /^mmo\/test-/.test(f)),
      false,
    );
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
