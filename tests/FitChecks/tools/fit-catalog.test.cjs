'use strict';
// Source-derived labels only: no sockets, installed catalog edits or fixture refreshes.
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const { spawnSync } = require('node:child_process');
const root = path.resolve(__dirname, '../../..');
const table = 'native/Unity/Assets/QUB3/Core/VerifiedFitCatalog.cs';
function run(sourceRoot) {
  const result = spawnSync(process.execPath, ['tests/FitChecks/tools/fit-profile-oracle.cjs'], {
    cwd: root,
    env: { PATH: path.dirname(process.execPath), C: sourceRoot, NODE_NO_WARNINGS: '1' },
    encoding: 'utf8',
    timeout: 30000,
  });
  assert.ifError(result.error);
  return result;
}
test('current compiled display labels agree exactly with live shared and exported catalog', () => {
  const result = run(root);
  assert.equal(result.status, 0, result.stdout + result.stderr);
  assert.match(result.stdout, /PASS 80 current compiled CRAFT labels and slots/);
});
for (const [name, from, to] of [
  ['wrong label', 'CraftLabel("Scatter Flak Mk I", "gun")', 'CraftLabel("Incorrect Label", "gun")'],
  ['wrong slot', 'CraftLabel("Scatter Flak Mk I", "gun")', 'CraftLabel("Scatter Flak Mk I", "tool")'],
])
  test(`compiled ${name} fails source equality without rewriting a golden`, () => {
    const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-fit-catalog-'));
    const fixture = 'native/fixtures/fit-profile.json';
    const before = fs.readFileSync(path.join(root, fixture));
    try {
      for (const file of [
        'server.js',
        'shared.js',
        'progression.js',
        'native/Unity/Assets/Resources/service-catalog.json',
        fixture,
        table,
      ]) {
        const dest = path.join(dir, file);
        fs.mkdirSync(path.dirname(dest), { recursive: true });
        fs.copyFileSync(path.join(root, file), dest);
      }
      fs.symlinkSync(path.join(root, 'node_modules'), path.join(dir, 'node_modules'), 'junction');
      const file = path.join(dir, table),
        original = fs.readFileSync(file, 'utf8');
      assert.ok(original.includes(from), 'Exact label mutation seam');
      fs.writeFileSync(file, original.replace(from, to));
      const result = run(dir);
      assert.notEqual(result.status, 0, result.stdout + result.stderr);
      assert.match(result.stderr, /compiled fitted labels must cover the current source-derived catalog exactly/);
      assert.deepEqual(fs.readFileSync(path.join(dir, fixture)), before);
    } finally {
      fs.rmSync(dir, { recursive: true, force: true });
      assert.deepEqual(fs.readFileSync(path.join(root, fixture)), before);
    }
  });
