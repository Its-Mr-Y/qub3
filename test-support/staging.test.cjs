const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { stageTests } = require('./stage-tests.cjs');

function fixture(t) {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-staging-'));
  const repo = path.join(root, 'repo');
  const stage = path.join(root, 'stage');
  fs.mkdirSync(stage, { recursive: true });
  t.after(() => {
    const resolved = fs.realpathSync(root);
    assert.equal(path.dirname(resolved), fs.realpathSync(os.tmpdir()));
    assert.match(path.basename(resolved), /^qub3-staging-/);
    fs.rmSync(resolved, { recursive: true, force: true });
  });
  function write(file, data) {
    const target = path.join(repo, file);
    fs.mkdirSync(path.dirname(target), { recursive: true });
    fs.writeFileSync(target, data);
  }
  return { repo, stage, write };
}

test('organized test inputs retain exact bytes and exclude auth and legacy sources', t => {
  const f = fixture(t);
  const bytes = Buffer.from('// retained CRLF\r\nmodule.exports = 1;\r\n');
  f.write('tests/unit/example.test.cjs', bytes);
  f.write('tests/fixtures/site-stub-for-tests.js', 'fixture auth');
  f.write('tests/legacy/old.js', 'historical');
  const map = stageTests(f.repo, f.stage);
  assert.deepEqual(
    map.map(({ source, target }) => ({ source, target })),
    [{ source: 'tests/unit/example.test.cjs', target: 'example.test.cjs' }],
  );
  assert.deepEqual(fs.readFileSync(path.join(f.stage, 'example.test.cjs')), bytes);
  assert.deepEqual(fs.readdirSync(f.stage), ['example.test.cjs']);
});

test('a test cannot overwrite runtime source, and collision rejection copies nothing', t => {
  const f = fixture(t);
  f.write('tests/unit/a.test.cjs', 'first');
  f.write('tests/integration/server.js', 'untrusted replacement');
  fs.writeFileSync(path.join(f.stage, 'server.js'), 'real server');
  assert.throws(() => stageTests(f.repo, f.stage), /destination collision/);
  assert.deepEqual(fs.readdirSync(f.stage), ['server.js']);
  assert.equal(fs.readFileSync(path.join(f.stage, 'server.js'), 'utf8'), 'real server');
});

test('duplicate basenames are rejected across source groups, including case differences', t => {
  const f = fixture(t);
  f.write('tests/unit/Example.cjs', 'one');
  f.write('tests/browser/example.cjs', 'two');
  assert.throws(() => stageTests(f.repo, f.stage), /destination collision/);
  assert.deepEqual(fs.readdirSync(f.stage), []);
});
