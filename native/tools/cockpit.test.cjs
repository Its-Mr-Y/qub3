const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const crypto = require('node:crypto');
const path = require('node:path');
const { exportModel, verifyExport } = require('./export-cockpit.cjs');
const root = path.resolve(__dirname, '../..');
const bytes = fs.readFileSync(path.join(root, 'native/Unity/Assets/Resources/OriginalCockpit/cockpit.json'), 'utf8');
const model = JSON.parse(bytes);
test('cockpit frozen original constructor/export parity and full canopy coverage', () => {
  assert.equal(
    crypto.createHash('sha256').update(bytes).digest('hex'),
    'bdd81ea8b8f17a86ac39b762843b24bd272ef5eae075f5a38948cfabbdc39302',
  );
  // Cross-realm arrays from the offline VM are normalized through the actual JSON format.
  assert.equal(bytes, JSON.stringify(exportModel()));
  assert.equal(model.meshes.length, 124);
  assert.equal(
    model.meshes.reduce((n, m) => n + m.indices.length / 3, 0),
    1417,
  );
  assert.equal(model.coverage.length, 25);
  assert.ok(model.coverage.every(c => c.rays === 393 && c.missed === 0));
  assert.deepEqual(
    model.screens.map(s => [s.id, s.width, s.height]),
    [
      ['quest', 768, 351],
      ['nav', 768, 351],
      ['flight', 768, 479],
      ['cargo', 768, 351],
      ['abilities', 768, 351],
    ],
  );
  assert.ok(model.meshes.every(m => m.material.depthTest === false));
});
test('export verifier rejects altered geometry, colors, winding, screen dimensions and source provenance', () => {
  const mutations = [
    m => (m.meshes[0].positions[0] += 0.1),
    m => (m.meshes[0].material.color[0] += 0.1),
    m => m.meshes[1].indices.reverse(),
    m => m.screens[0].height++,
    m => (m.sourceHashes['public/_cockpit.js'] = 'bad'),
  ];
  for (const mutate of mutations) {
    const altered = JSON.parse(bytes);
    mutate(altered);
    assert.throws(() => verifyExport(JSON.stringify(altered)), /source\/export mismatch/);
  }
});
