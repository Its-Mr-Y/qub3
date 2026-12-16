'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const { verify, releaseReady, classifications } = require('./current-receipt.cjs');
const review = require('./current-review-v325.json');
const root = path.resolve(__dirname, '../../..');
function copy(t) {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-combat-receipt-'));
  t.after(() => fs.rmSync(dir, { recursive: true, force: true }));
  for (const file of [
    ...Object.keys(review.files),
    ...Object.values(review.directories).flatMap(entries => Object.keys(entries)),
  ]) {
    if (file.startsWith('node_modules/')) continue;
    const dest = path.join(dir, file);
    fs.mkdirSync(path.dirname(dest), { recursive: true });
    fs.copyFileSync(path.join(root, file), dest);
  }
  fs.symlinkSync(path.join(root, 'node_modules'), path.join(dir, 'node_modules'), 'junction');
  for (let p = dir; ; p = path.dirname(p)) {
    assert.equal(fs.existsSync(path.join(p, '.git')), false, 'copy must have no Git/object-store ancestor');
    if (p === path.dirname(p)) break;
  }
  return dir;
}
test('all 102 changed historical inputs have explicit reviewed retained/candidate classifications', () => {
  classifications(root, review);
  assert.equal(review.classification.filter(r => r.relationToRetained === 'byte-identical released source').length, 87);
  assert.equal(review.classification.filter(r => r.relationToRetained === 'reviewed candidate delta').length, 10);
  assert.equal(review.classification.filter(r => r.relationToRetained === 'new candidate source').length, 1);
  const incomplete = structuredClone(review);
  incomplete.classification.pop();
  assert.throws(() => classifications(root, incomplete), /unclassified/);
  const dishonest = structuredClone(review);
  const row = dishonest.classification.find(r => r.relationToRetained === 'reviewed candidate delta');
  row.relationToRetained = 'byte-identical released source';
  assert.throws(() => classifications(root, dishonest), /false retained equality/);
});
test('Git-free exact Core inventory rejects additions, deletion, byte drift, metadata, empty directories and links', t => {
  const dir = copy(t);
  verify(dir, review);
  const core = 'native/Unity/Assets/QUB3/Core/';
  const added = path.join(dir, core + 'Unreviewed.cs');
  fs.writeFileSync(added, '// synthetic addition');
  assert.throws(() => verify(dir, review), /inventory drift/);
  fs.unlinkSync(added);
  const source = path.join(dir, core + 'FireInput.cs'),
    original = fs.readFileSync(source);
  fs.unlinkSync(source);
  assert.throws(() => verify(dir, review), /inventory drift/);
  fs.writeFileSync(source, original);
  fs.appendFileSync(source, '\n// unreviewed drift');
  assert.throws(() => verify(dir, review), /inventory drift/);
  fs.writeFileSync(source, original);
  const meta = path.join(dir, core + 'FireInput.cs.meta'),
    metaBytes = fs.readFileSync(meta);
  fs.appendFileSync(meta, '\n# changed');
  assert.throws(() => verify(dir, review), /inventory drift/);
  fs.writeFileSync(meta, metaBytes);
  const empty = path.join(dir, core + 'EmptyDirectory');
  fs.mkdirSync(empty);
  assert.throws(() => verify(dir, review), /inventory drift/);
  fs.rmdirSync(empty);
  const link = path.join(dir, core + 'Alias.cs');
  fs.symlinkSync(source, link);
  assert.throws(() => verify(dir, review), /links refused/);
  fs.unlinkSync(link);
  const server = path.join(dir, 'server.js');
  fs.appendFileSync(server, '\n// pending beam correction is not pre-approved');
  assert.throws(() => verify(dir, review), /full-file receipt drift/);
});
test('pending or unidentified future sources cannot inherit current release admission', () => {
  verify(root, review);
  assert.doesNotThrow(() => releaseReady(review)); // Metadata condition only; CLI additionally executes every proof.
  const pending = { ...review, pending: [{ reason: 'unknown runtime resource bytes and capital correction' }] };
  assert.throws(() => releaseReady(pending), /CURRENT COMBAT RELEASE BLOCKED/);
  const unproven = { ...review, releaseAdmission: 'blocked-review-snapshot' };
  assert.throws(() => releaseReady(unproven), /review snapshot is not release admission/);
});

test('current CLI rejects threshold overrides and has no write, update or waiver switches', () => {
  const { spawnSync } = require('node:child_process');
  for (const args of [['--write'], ['--skip'], ['--accept-current']]) {
    const result = spawnSync(process.execPath, [path.join(__dirname, 'current-gate.cjs'), ...args], {
      encoding: 'utf8',
    });
    assert.notEqual(result.status, 0);
    assert.match(result.stderr, /No update\/write\/waiver switches/);
  }
  for (const name of ['BALANCE_MEASURE', 'BALANCE_BASELINE', 'BALANCE_MAXREW']) {
    const result = spawnSync(process.execPath, [path.join(__dirname, 'current-gate.cjs')], {
      encoding: 'utf8',
      env: { ...process.env, [name]: '1' },
    });
    assert.notEqual(result.status, 0);
    assert.match(result.stderr, /hit agreement override forbidden/);
  }
});

test('timed practice fixture still executes exactly once with its unchanged assertions, outside compiler concurrency', () => {
  const source = fs.readFileSync(path.join(__dirname, 'current-gate.cjs'), 'utf8');
  const isolated = "node(['--test', 'mmo/test-gravlab-bots.cjs']);";
  assert.equal(source.split(isolated).length, 2, 'range check must execute once, not be skipped or retried');
  const concurrent = source.slice(
    source.indexOf("node([\n      '--test',"),
    source.indexOf("coreProject(\n      'CombatChecks'"),
  );
  assert(concurrent.includes('native/tools/current-sector-consumers.test.cjs'));
  assert(!concurrent.includes('mmo/test-gravlab-bots.cjs'), 'wall-clock practice input must not overlap C# compiles');
  const { hash } = require('./current-receipt.cjs');
  assert.equal(
    hash(fs.readFileSync(path.join(root, 'mmo/test-gravlab-bots.cjs'))),
    review.files['mmo/test-gravlab-bots.cjs'],
  );
});
