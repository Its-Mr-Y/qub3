'use strict';
// Offline only. The strict C# lane consumes expected cells verbatim, not native-input formulas.
const { test, before } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const crypto = require('node:crypto');
const { spawnSync } = require('node:child_process');
const root = path.resolve(__dirname, '../..');
const oldFile = path.join(root, 'native/fixtures/flight-input.tsv');
const currentFile = path.join(root, 'native/fixtures/flight-input-v325.tsv');
const original = fs.readFileSync(oldFile);
const versioned = fs.readFileSync(currentFile);
const hash = bytes => crypto.createHash('sha256').update(bytes).digest('hex');
const env = { ...process.env, QUB3_ORACLE_SOURCE: 'current-v32.5-2' };
function exec(command, args, cwd = root) {
  const r = spawnSync(command, args, { cwd, env, encoding: 'utf8', timeout: 60000 });
  assert.ifError(r.error);
  return r;
}
function native(file) {
  return exec(process.env.DOTNET || 'dotnet', [
    'native/tests/bin/Debug/net8.0/NativeChecks.dll',
    '--current-flight-input',
    file,
  ]);
}
before(() => {
  const r = exec(process.env.DOTNET || 'dotnet', ['build', 'native/tests/NativeChecks.csproj', '-t:Rebuild']);
  assert.equal(r.status, 0, r.stdout + r.stderr);
});
test('separate current fixture changes exactly the reviewed OR-buttons boost cell', () => {
  assert.equal(hash(original), '3f9102398b0c1d8035f67131e120c044f3a555371844781a13444105a5582436');
  assert.equal(hash(versioned), 'd01986710652e44059b4a264b1f7f5335b89be5472b148cd80cb6ad1ceb32ee6');
  const a = original
    .toString()
    .trimEnd()
    .split('\n')
    .map(r => r.split('\t'));
  const b = versioned
    .toString()
    .trimEnd()
    .split('\n')
    .map(r => r.split('\t'));
  const diff = [];
  assert.equal(a.length, 645);
  assert.equal(b.length, 645);
  for (let i = 0; i < a.length; i++) {
    assert.equal(a[i].length, 59);
    assert.equal(b[i].length, 59);
    for (let j = 0; j < 59; j++) if (a[i][j] !== b[i][j]) diff.push([a[i][0], j, a[i][j], b[i][j]]);
  }
  assert.deepEqual(diff, [['OR-buttons', 50, '0', '1']]);
});
test('actual current browser execution and strict native cells both pass', () => {
  const oracle = exec(process.execPath, ['native/tools/flight-input-oracle.cjs', '--current-fixture']);
  assert.equal(oracle.status, 0, oracle.stdout + oracle.stderr);
  assert.match(oracle.stdout, /Executed browser source 645 rows; controls/);
  const r = native(currentFile);
  assert.equal(r.status, 0, r.stdout + r.stderr);
  assert.match(r.stdout, /645 rows.*strict current cells \(no expected-value adaptation\)/);
});
test('strict current API rejects the historical boost cell instead of adapting it', () => {
  const r = native(oldFile);
  assert.notEqual(r.status, 0);
  assert.match(r.stderr, /OR-buttons boost actual=1 expected=0/);
  assert.deepEqual(fs.readFileSync(oldFile), original);
});
for (const [name, column, value, error] of [
  ['brake', 51, '0', /OR-buttons brake actual=1 expected=0/],
  ['throttle', 57, '0.1', /OR-buttons actual throttle actual=0 expected=0.1/],
  ['unrelated yaw', 44, '0.01', /mouse-right yaw/],
])
  test(`strict native cells reject wrong ${name} expectations`, () => {
    const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-flight-input-'));
    try {
      const rows = versioned
        .toString()
        .trimEnd()
        .split('\n')
        .map(r => r.split('\t'));
      const row = rows.find(r => r[0] === (name === 'unrelated yaw' ? 'mouse-right' : 'OR-buttons'));
      row[column] = value;
      const file = path.join(dir, 'wrong-current.tsv');
      fs.writeFileSync(file, rows.map(r => r.join('\t')).join('\n') + '\n');
      fs.copyFileSync(path.join(root, 'native/fixtures/throttle.tsv'), path.join(dir, 'throttle.tsv'));
      const r = native(file);
      assert.notEqual(r.status, 0);
      assert.match(r.stderr, error);
    } finally {
      fs.rmSync(dir, { recursive: true, force: true });
    }
  });
test('current Node oracle rejects other rounding changes and extra versioned fixture deltas', () => {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-flight-oracle-'));
  try {
    for (const file of [
      'public/_partA.js',
      'public/_partB.js',
      'public/_partC.js',
      'native/tools/flight-input-oracle.cjs',
      'native/tools/source-admission.cjs',
      'native/tools/current-source-receipts.json',
      'native/fixtures/flight-input.tsv',
      'native/fixtures/flight-input-v325.tsv',
    ]) {
      const dest = path.join(dir, file);
      fs.mkdirSync(path.dirname(dest), { recursive: true });
      fs.copyFileSync(path.join(root, file), dest);
    }
    // Inject wrong results only in this disposable copy. A generic 1-ULP
    // tolerance would accept the first two on an exact-output platform.
    const tool = path.join(dir, 'native/tools/flight-input-oracle.cjs');
    const source = fs.readFileSync(tool, 'utf8');
    const hook = 'const o = Array.from(ctx.go(t));';
    assert.ok(source.includes(hook));
    for (const mutation of [
      "if (name === 'mouse-right') o[8] += 2 ** -46;",
      "if (name === 'random-509') o[8] = -198.46326590966115;",
      "if (name === 'random-509') o[8] += 2 ** -44;",
    ]) {
      fs.writeFileSync(tool, source.replace(hook, hook + '\n  ' + mutation));
      const drift = exec(process.execPath, [tool, '--current-fixture'], dir);
      assert.notEqual(drift.status, 0);
      assert.match(drift.stderr, /frozen flight-input fixture drift/);
    }
    fs.writeFileSync(tool, source);
    const file = path.join(dir, 'native/fixtures/flight-input-v325.tsv');
    fs.writeFileSync(file, versioned.toString().replace('mouse-right', 'unreviewed-row'));
    const r = exec(process.execPath, ['native/tools/flight-input-oracle.cjs', '--current-fixture'], dir);
    assert.notEqual(r.status, 0);
    assert.match(r.stderr, /differs beyond reviewed OR-buttons boost cell/);
    assert.deepEqual(fs.readFileSync(path.join(dir, 'native/fixtures/flight-input.tsv')), original);
  } finally {
    fs.rmSync(dir, { recursive: true, force: true });
    assert.deepEqual(fs.readFileSync(oldFile), original);
    assert.deepEqual(fs.readFileSync(currentFile), versioned);
  }
});
