'use strict';
// Offline current-source and fail-closed CLI controls. Never refresh historical goldens.
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const crypto = require('node:crypto');
const { spawnSync } = require('node:child_process');
const repo = path.resolve(__dirname, '../..');
const kinds = ['mesh', 'actor'];
const sources = ['shared.js', 'public/_partA.js', 'public/_partB.js', 'public/_world.js', 'public/_garden.js'];
const fixtures = kinds.map(kind => `native/fixtures/sector-${kind}-reference.json`);
const digest = bytes => crypto.createHash('sha256').update(bytes).digest('hex');
const sha = file => digest(fs.readFileSync(file));
const fixturePins = fixtures.map(file => sha(path.join(repo, file)));
const oldGuidance =
  'Haven is safe. The Drift has pirates but keeps your items on death. Black Rim has open PvP. Your cargo drops on death and you keep your fitted modules.';
const reviewedGuidance =
  'Mine in Haven or start in Solara Belt (Lv 1–10). The Drift has pirates. Black Rim has Hunters (Lv 50–60 PvE). You keep your cargo on death.';
const reviewedPartB = '5e3a8016efef0ffc92f69a08c73450951aed0c07f0aadf42f8b3b2337d965d2c';
function disposable(fn) {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-sector-current-'));
  try {
    for (const file of [
      ...sources,
      ...fixtures,
      ...kinds.map(kind => `native/tools/verify-sector-${kind}-reference.cjs`),
    ]) {
      const target = path.join(root, file);
      fs.mkdirSync(path.dirname(target), { recursive: true });
      fs.copyFileSync(path.join(repo, file), target);
    }
    // Only the exact already-reviewed worker1 guidance sentence may be composed
    // in this disposable source copy before lead integrates it. Reject all other
    // changes via the complete resulting receipt, not a broad source wildcard.
    const partB = path.join(root, 'public/_partB.js');
    const text = fs.readFileSync(partB, 'utf8').replace(oldGuidance, reviewedGuidance);
    assert.equal(digest(text), reviewedPartB, 'Expected reviewed bb4235e2 partB receipt');
    fs.writeFileSync(partB, text);
    fs.symlinkSync(path.join(repo, 'node_modules'), path.join(root, 'node_modules'), 'junction');
    fn(root);
  } finally {
    fs.rmSync(root, { recursive: true, force: true });
    assert.deepEqual(
      fixtures.map(file => sha(path.join(repo, file))),
      fixturePins,
      'Candidate goldens changed',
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
  assert.match(result.stdout + result.stderr, pattern);
  assert.deepEqual(
    fixtures.map(file => sha(path.join(root, file))),
    before,
    'Verifier wrote a golden',
  );
}
for (const kind of kinds) {
  test(`${kind}: explicit current executes frozen results and behavioral mutants read-only`, () =>
    disposable(root => {
      run(root, kind, ['--current'], true, /PASS current-source.*behavioral negative controls/);
      // Default/--verify must retain historical admission: no silent current fallback.
      run(root, kind, [], false, /Reviewed source drift/);
      run(root, kind, ['--verify'], false, /Reviewed source drift/);
    }));
  test(`${kind}: current cannot be combined with verification or generation`, () =>
    disposable(root => {
      run(root, kind, ['--current', '--verify'], false, /Use/);
      run(root, kind, ['--current', kind === 'mesh' ? '--export' : '--generate'], false, /Use/);
      run(root, kind, ['--current', '--invented'], false, /Use/);
    }));
  test(`${kind}: current refuses corrupt historical golden without refreshing it`, () =>
    disposable(root => {
      fs.appendFileSync(path.join(root, `native/fixtures/sector-${kind}-reference.json`), '\n');
      run(root, kind, ['--current'], false, /fixture drift/);
    }));
  test(`${kind}: current refuses changed source even with matching edited golden metadata`, () =>
    disposable(root => {
      const source = path.join(root, 'public/_partA.js');
      fs.appendFileSync(source, '\n// unreviewed source mutation\n');
      const file = path.join(root, `native/fixtures/sector-${kind}-reference.json`);
      const value = JSON.parse(fs.readFileSync(file));
      value[kind === 'mesh' ? 'sourceSha256' : 'sourceHashes']['public/_partA.js'] = sha(source);
      fs.writeFileSync(file, JSON.stringify(value));
      run(root, kind, ['--current'], false, /Reviewed source drift/);
    }));
}
test('actor: only the exact reviewed current guidance receipt is admitted', () =>
  disposable(root => {
    const file = path.join(root, 'public/_partB.js');
    fs.writeFileSync(file, fs.readFileSync(file, 'utf8').replace(reviewedGuidance, oldGuidance));
    run(root, 'actor', ['--current'], false, /Reviewed source drift: public\/_partB.js/);
  }));
test('actor: explicit current reference override is read-only and independently pinned', () =>
  disposable(root => {
    const file = path.join(root, 'explicit-reference.json');
    fs.copyFileSync(path.join(root, 'native/fixtures/sector-actor-reference.json'), file);
    run(root, 'actor', ['--current', '--reference', file], true, /PASS current-source actor execution/);
    fs.appendFileSync(file, '\n');
    const before = sha(file);
    run(root, 'actor', ['--current', '--reference', file], false, /fixture drift/);
    assert.equal(sha(file), before);
  }));
