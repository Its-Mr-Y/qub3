'use strict';
// No Git/history access. Exact full-file hashes prove unchanged sources and each
// reconstructed retained file. The original five public-game reverse deltas stay
// immutable; a separate integrated-current receipt covers the reviewed label edit.
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const assert = require('node:assert/strict');
const manifestBytes = fs.readFileSync(path.join(__dirname, 'source-manifest.json'));
const manifest = JSON.parse(manifestBytes);
const sha = bytes => crypto.createHash('sha256').update(bytes).digest('hex');
assert.equal(
  sha(manifestBytes),
  'fb810403a4130fbebe35bb4c750c8086de41d286aeb76991067be9d6c5a0e013',
  'retained public-source manifest content address; do not refresh historical receipts',
);
// This is an additive receipt for the reviewed integrated label/comment edit.
// It neither replaces source-manifest.json nor supplies any retained identity.
const integratedBytes = fs.readFileSync(path.join(__dirname, 'integrated-current-preimages.json'));
assert.equal(
  sha(integratedBytes),
  '9cb6ea2c173475a2908b9e821c9c47c875c0703b7d7e49fb91293b18165b4432',
  'integrated-current receipt content address',
);
const integrated = JSON.parse(integratedBytes);
assert.equal(integrated.baseManifestSha256, sha(manifestBytes), 'integrated receipt must anchor original manifest');
assert.equal(integrated.preimages.length, 1, 'only the reviewed label file may differ');
const labelReceipt = integrated.preimages[0];
assert.equal(labelReceipt.name, 'VerifiedFitCatalog.cs');
const originalLabel = manifest.core.find(entry => entry.name === labelReceipt.name);
assert.equal(labelReceipt.baseCurrentSha256, originalLabel.currentSha256);
assert.equal(labelReceipt.retainedSha256, originalLabel.retainedSha256, 'never refresh released label identity');
assert.equal(labelReceipt.addedDisplayLabels.length, 25, 'exact reviewed additive label inventory');
function integratedBase(bytes, entry) {
  assert.equal(sha(bytes), labelReceipt.integratedSha256, entry.name + ' integrated current preimage drift');
  const patch = fs.readFileSync(path.join(__dirname, 'integrated-patches', labelReceipt.reverseDeltaSha256 + '.json'));
  assert.equal(sha(patch), labelReceipt.reverseDeltaSha256, 'integrated reverse-delta content address');
  let source = bytes.toString('utf8');
  const lines = source.match(/[^\n]*\n|[^\n]+$/g);
  for (const edit of JSON.parse(patch).reverse()) {
    const offset = lines.slice(0, edit.atLine).join('').length;
    assert.equal(
      source.slice(offset, offset + edit.before.length),
      edit.before,
      'integrated label/comment reverse preimage',
    );
    source = source.slice(0, offset) + edit.after + source.slice(offset + edit.before.length);
  }
  assert.equal(sha(source), entry.currentSha256, 'complete original pre-label file verification');
  assert.equal(sha(source), entry.retainedSha256, 'complete unchanged released label file verification');
  return source;
}
function stage(root, destination, current = false) {
  const inventory = fs
    .readdirSync(path.join(root, 'native/Unity/Assets/QUB3/Core'))
    .filter(name => name.endsWith('.cs'))
    .sort();
  assert.deepEqual(
    inventory,
    [...manifest.core, ...manifest.currentOnly].map(entry => entry.name).sort(),
    'complete reviewed Core inventory',
  );
  fs.mkdirSync(destination, { recursive: true });
  for (const entry of manifest.core) {
    const bytes = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Core', entry.name));
    let source;
    let expectedCurrent = entry.currentSha256;
    if (entry.name === labelReceipt.name && sha(bytes) !== entry.currentSha256) {
      source = integratedBase(bytes, entry);
      expectedCurrent = labelReceipt.integratedSha256;
    } else {
      assert.equal(
        sha(bytes),
        entry.currentSha256,
        entry.name + ' current preimage drift; do not refresh retained receipts',
      );
      source = bytes.toString('utf8');
    }
    // Retained uses the fully verified original file; current compiles the actual
    // integrated labels, never the reverse-projected file.
    if (current) source = bytes.toString('utf8');
    if (!current && entry.patchSha256) {
      const patch = fs.readFileSync(path.join(__dirname, 'patches', entry.patchSha256 + '.json'));
      assert.equal(sha(patch), entry.patchSha256, entry.name + ' reverse-delta content address');
      const lines = source.match(/[^\n]*\n|[^\n]+$/g);
      for (const edit of JSON.parse(patch).reverse()) {
        const offset = lines.slice(0, edit.atLine).join('').length;
        assert.equal(source.slice(offset, offset + edit.before.length), edit.before, entry.name + ' reverse preimage');
        source = source.slice(0, offset) + edit.after + source.slice(offset + edit.before.length);
      }
    }
    assert.equal(
      sha(source),
      current ? expectedCurrent : entry.retainedSha256,
      entry.name + ' complete source receipt',
    );
    fs.writeFileSync(path.join(destination, entry.name), source);
  }
  // Current Core has one additive OAuth class absent from retained v32.4. Never
  // include it in the retained compile or silently replace a retained source.
  if (current)
    for (const entry of manifest.currentOnly) {
      const bytes = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Core', entry.name));
      assert.equal(sha(bytes), entry.sha256, entry.name + ' current-only source drift');
      fs.writeFileSync(path.join(destination, entry.name), bytes);
    }
}
module.exports = { manifest, integrated, sha, stage };
