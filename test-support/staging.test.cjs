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
  assert.equal(map[0].sha256, require('node:crypto').createHash('sha256').update(bytes).digest('hex'));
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

// The runner intentionally does not stage independent native CI projects. Their
// directory-local names/imports are not root-relative browser/integration inputs.
test('explicit legacy groups and direct tests stage without flattening native harnesses', t => {
  const f = fixture(t);
  for (const group of ['browser', 'fixtures', 'integration', 'performance', 'protocol', 'unit'])
    f.write(`tests/${group}/${group}.cjs`, group);
  f.write('tests/direct.test.cjs', 'direct');
  f.write('tests/direct.js', 'direct js');
  f.write('tests/unit/helpers/nested.cjs', 'nested legacy helper');
  for (const group of ['RetainedClientChecks', 'RationMenuChecks', 'FishingWireChecks', 'future-native-project']) {
    f.write(`tests/${group}/run.cjs`, 'independent runner');
    f.write(`tests/${group}/source.cjs`, 'independent source helper');
    f.write(`tests/${group}/portability.test.cjs`, 'independent native test');
    f.write(`tests/${group}/tools/server.js`, 'must not enter staged runtime');
  }
  f.write('tests/legacy/obsolete.cjs', 'historical');
  f.write('tests/fixtures/site-stub-for-tests.js', 'fixture auth');
  fs.writeFileSync(path.join(f.stage, 'server.js'), 'runtime');
  const map = stageTests(f.repo, f.stage);
  assert.equal(map.length, 9);
  assert(
    map.every(row =>
      /^tests\/(?:[^/]+\.(?:c?js)|(?:browser|fixtures|integration|performance|protocol|unit)\/)/.test(row.source),
    ),
  );
  assert(map.some(row => row.source === 'tests/unit/helpers/nested.cjs'));
  assert.equal(fs.readFileSync(path.join(f.stage, 'server.js'), 'utf8'), 'runtime');
  assert.equal(fs.existsSync(path.join(f.stage, 'run.cjs')), false);
  assert.equal(fs.existsSync(path.join(f.stage, 'source.cjs')), false);
});

test('direct tests cannot evade runtime/auth or case-insensitive group collision preflight', t => {
  for (const [name, existing] of [
    ['SERVER.js', 'server.js'],
    ['SITE.js', 'site.js'],
  ]) {
    const f = fixture(t);
    f.write('tests/unit/a.cjs', 'would otherwise copy first');
    f.write('tests/' + name, 'untrusted replacement');
    fs.writeFileSync(path.join(f.stage, existing), 'protected runtime');
    assert.throws(() => stageTests(f.repo, f.stage), /destination collision/);
    assert.deepEqual(fs.readdirSync(f.stage), [existing]);
    assert.equal(fs.readFileSync(path.join(f.stage, existing), 'utf8'), 'protected runtime');
  }
  const f = fixture(t);
  f.write('tests/DIRECT.cjs', 'direct');
  f.write('tests/protocol/direct.cjs', 'group');
  assert.throws(() => stageTests(f.repo, f.stage), /destination collision/);
  assert.deepEqual(fs.readdirSync(f.stage), []);
});

for (const kind of ['file', 'group', 'nested directory', 'tests root'])
  test('symlink ' + kind + ' is refused before any supported input copies', t => {
    const f = fixture(t);
    f.write('tests/unit/a.cjs', 'would otherwise copy first');
    f.write('outside/input.cjs', 'outside staged source scope');
    if (kind === 'file') fs.symlinkSync(path.join(f.repo, 'outside/input.cjs'), path.join(f.repo, 'tests/unit/z.cjs'));
    else if (kind === 'group')
      fs.symlinkSync(path.join(f.repo, 'outside'), path.join(f.repo, 'tests/protocol'), 'junction');
    else if (kind === 'nested directory')
      fs.symlinkSync(path.join(f.repo, 'outside'), path.join(f.repo, 'tests/unit/z'), 'junction');
    else {
      fs.renameSync(path.join(f.repo, 'tests'), path.join(f.repo, 'real-tests'));
      fs.symlinkSync(path.join(f.repo, 'real-tests'), path.join(f.repo, 'tests'), 'junction');
    }
    assert.throws(() => stageTests(f.repo, f.stage), /must not be a symlink/);
    assert.deepEqual(fs.readdirSync(f.stage), []);
  });

test('every declared default or explicit job input remains staged with exact source hashes', t => {
  const vm = require('node:vm');
  const crypto = require('node:crypto');
  const { collectTests } = require('./stage-tests.cjs');
  const root = path.resolve(__dirname, '..');
  const runner = fs.readFileSync(path.join(root, 'test-support/run.cjs'), 'utf8');
  const begin = runner.indexOf('const jobs = [');
  const end = runner.indexOf('];\nlet chosen', begin);
  assert(begin >= 0 && end > begin, 'actual runner job-list extraction boundary');
  // Evaluate the literal declaration only: never launch or import the runner.
  const jobs = vm.runInNewContext(
    '(' + runner.slice(begin + 'const jobs = '.length, end + 1) + ')',
    {},
    { timeout: 1000 },
  );
  const inputs = [];
  for (const job of jobs) for (const arg of job.args) if (/\.(?:c?js)$/.test(arg)) inputs.push(arg);
  assert(jobs.length > 0 && inputs.length > 0, 'declared inventory must not be empty');
  let stage, map;
  if (fs.existsSync(path.join(root, 'tests/unit'))) {
    const f = fixture(t);
    stage = f.stage;
    // The runner copies test-support intact separately, not via the flatten map.
    for (const file of new Set(inputs.filter(file => file.startsWith('test-support/')))) {
      fs.mkdirSync(path.dirname(path.join(stage, file)), { recursive: true });
      fs.copyFileSync(path.join(root, file), path.join(stage, file), fs.constants.COPYFILE_EXCL);
    }
    map = stageTests(root, stage);
    assert.deepEqual(
      map.map(row => row.source),
      collectTests(root).map(row => row.source),
    );
    for (const row of map)
      assert.deepEqual(fs.readFileSync(path.join(stage, row.target)), fs.readFileSync(path.join(root, row.source)));
  } else {
    // The same unit test executes inside run.cjs's disposable flat checkout.
    // Audit its actual preflighted map and destinations rather than skipping it.
    stage = root;
    map = JSON.parse(fs.readFileSync(path.join(root, '../test-source-map.json'), 'utf8'));
  }
  for (const row of map) {
    assert.match(
      row.source,
      /^tests\/(?:[^/]+\.(?:c?js)|(?:browser|fixtures|integration|performance|protocol|unit)\/)/,
    );
    assert.equal(
      crypto
        .createHash('sha256')
        .update(fs.readFileSync(path.join(stage, row.target)))
        .digest('hex'),
      row.sha256,
    );
  }
  for (const input of inputs) {
    assert.equal(fs.statSync(path.join(stage, input)).isFile(), true, 'declared input staged: ' + input);
    if (!input.startsWith('test-support/'))
      assert(
        map.some(row => row.target === input),
        'declared script belongs to supported staging scope: ' + input,
      );
  }
  t.diagnostic(
    `${map.length} source-mapped inputs; ${jobs.length} declared jobs; ${inputs.length} script references / ${new Set(inputs).size} unique scripts preserved`,
  );
});
