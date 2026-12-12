// Offline negative controls for the actual pinned reference tools. Never refreshes goldens.
'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const crypto = require('node:crypto');
const { spawnSync } = require('node:child_process');
const repo = path.resolve(__dirname, '../..');
const files = ['shared.js', 'public/_partA.js', 'public/_partB.js', 'public/_world.js', 'public/_garden.js'];
const sha = file => crypto.createHash('sha256').update(fs.readFileSync(file)).digest('hex');
const fixtures = ['mesh', 'actor'].map(kind => `native/fixtures/sector-${kind}-reference.json`);
const original = fixtures.map(file => sha(path.join(repo, file)));
function disposable(fn) {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-reference-negative-'));
  try {
    for (const file of [
      ...files,
      ...fixtures,
      ...['mesh', 'actor'].map(kind => `native/tools/verify-sector-${kind}-reference.cjs`),
    ]) {
      const target = path.join(root, file);
      fs.mkdirSync(path.dirname(target), { recursive: true });
      fs.copyFileSync(path.join(repo, file), target);
    }
    fs.symlinkSync(path.join(repo, 'node_modules'), path.join(root, 'node_modules'), 'junction');
    fn(root);
  } finally {
    fs.rmSync(root, { recursive: true, force: true });
    assert.deepEqual(
      fixtures.map(file => sha(path.join(repo, file))),
      original,
      'actual goldens changed',
    );
  }
}
function run(root, kind, args, success, pattern) {
  const before = fixtures.map(file => sha(path.join(root, file)));
  const result = spawnSync(
    process.execPath,
    [path.join(root, `native/tools/verify-sector-${kind}-reference.cjs`), ...args],
    {
      cwd: root,
      encoding: 'utf8',
      timeout: 60000,
      maxBuffer: 4 * 1024 * 1024,
      env: { PATH: path.dirname(process.execPath), NODE_NO_WARNINGS: '1' },
    },
  );
  assert.ifError(result.error);
  assert.equal(result.status === 0, success, result.stdout + result.stderr);
  if (pattern) assert.match(result.stdout + result.stderr, pattern);
  assert.deepEqual(
    fixtures.map(file => sha(path.join(root, file))),
    before,
    'verification wrote a fixture',
  );
}
for (const kind of ['mesh', 'actor']) {
  test(`${kind}: portable default and explicit verification use actual original source read-only`, () =>
    disposable(root => {
      run(root, kind, [], true, /PASS/);
      run(root, kind, ['--verify'], true, /PASS/);
    }));
  test(`${kind}: ambiguous and unknown modes reject before writing`, () =>
    disposable(root => {
      run(root, kind, ['--verify', kind === 'mesh' ? '--export' : '--generate'], false, /Use/);
      run(root, kind, ['--invented'], false, /Use/);
    }));
  test(`${kind}: corrupt golden rejects and is not silently refreshed`, () =>
    disposable(root => {
      const file = path.join(root, `native/fixtures/sector-${kind}-reference.json`);
      fs.appendFileSync(file, '\n');
      run(root, kind, ['--verify'], false, /fixture drift/);
    }));
  test(`${kind}: changing original source AND golden metadata cannot bless drift`, () =>
    disposable(root => {
      const source = path.join(root, 'public/_partA.js');
      fs.appendFileSync(source, '\n// negative-control source mutation\n');
      const file = path.join(root, `native/fixtures/sector-${kind}-reference.json`);
      const fixture = JSON.parse(fs.readFileSync(file));
      fixture[kind === 'mesh' ? 'sourceSha256' : 'sourceHashes']['public/_partA.js'] = sha(source);
      fs.writeFileSync(file, JSON.stringify(fixture));
      run(root, kind, ['--verify'], false, /Reviewed source drift/);
    }));
}
test('actor: explicit reviewed fixture override is read-only and still independently pinned', () =>
  disposable(root => {
    const file = path.join(root, 'explicit-reference.json');
    fs.copyFileSync(path.join(root, 'native/fixtures/sector-actor-reference.json'), file);
    run(root, 'actor', ['--reference', file], true, /PASS/);
    fs.appendFileSync(file, '\n');
    const before = sha(file);
    run(root, 'actor', ['--verify', '--reference', file], false, /fixture drift/);
    assert.equal(sha(file), before);
  }));
test('actor: missing, repeated or option-valued reference arguments reject before authoring', () =>
  disposable(root => {
    run(root, 'actor', ['--generate', '--reference'], false, /Use/);
    run(root, 'actor', ['--reference', '--generate'], false, /Use/);
    run(root, 'actor', ['--reference', 'a', '--reference', 'b'], false, /Use/);
    assert.equal(fs.existsSync(path.join(root, 'a')), false);
    assert.equal(fs.existsSync(path.join(root, 'b')), false);
  }));
