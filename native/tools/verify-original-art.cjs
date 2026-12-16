// Fail on source drift, missing exports or modified binary art. Unity also compares actual rendered mesh data.
const fs = require('node:fs'),
  path = require('node:path'),
  crypto = require('node:crypto'),
  assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../..'),
  art = path.join(root, 'native/Unity/Assets/Resources/OriginalArt'),
  manifest = JSON.parse(fs.readFileSync(path.join(art, 'manifest.json'))),
  reference = JSON.parse(fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Editor/VisualReference.json'))),
  catalog = JSON.parse(fs.readFileSync(path.join(art, 'catalog.json'))),
  sha = bytes => crypto.createHash('sha256').update(bytes).digest('hex');
const current = process.argv.includes('--current');
if (current) require('./art-current-proof.cjs').verify(root);
else
  for (const [file, hash] of Object.entries(manifest.sourceHashes)) {
    assert.equal(sha(fs.readFileSync(path.join(root, file))), hash, 'Original art source drift: ' + file);
    assert.equal(reference.sourceHashes[file], hash, 'Visual reference source drift: ' + file);
  }
for (const [model, entry] of Object.entries(manifest.models)) {
  const bytes = fs.readFileSync(path.join(art, model + '.bytes'));
  assert.equal(bytes.length, entry.bytes);
  assert.equal(sha(bytes), entry.sha256, 'Modified model: ' + model);
  assert.equal(bytes.subarray(4, 14).toString(), 'QUB3-ART-2');
  assert.ok(entry.triangles > 0);
}
for (const [sector, file] of Object.entries(manifest.panoramas))
  assert.equal(
    sha(fs.readFileSync(path.join(root, 'public/media', file))),
    sha(fs.readFileSync(path.join(art, sector + '-sky.jpg'))),
  );
assert.equal(
  sha(fs.readFileSync(path.join(root, 'public/media/qub3-starbox-v1.png'))),
  sha(fs.readFileSync(path.join(art, 'stars.png'))),
);
assert.equal(Object.keys(catalog.hulls).length, 16);
assert.equal(catalog.paints.length, 78);
assert.equal(catalog.engines.length, 9);
assert.equal(Object.keys(catalog.garden).length, 6);
assert.equal(manifest.hubMotion.length, 11);
assert.equal(reference.cases.length, 251);
for (const hull of Object.keys(catalog.hulls)) {
  assert.equal(reference.cases.filter(c => c.lo.hull === hull && !c.lo.skin && c.stage > 0).length, 3);
  assert.equal(reference.cases.filter(c => c.lo.hull === hull && c.lo.skin).length, 6);
}
console.log(
  current
    ? 'PASS retained art binary hashes, 16 hulls, 78 paints, 9 engines, 6 skins; legacy Hub resources preserved, not current-Hub presentation evidence'
    : 'PASS original art source/binary hashes, 16 hulls, 78 paints, 9 engines, 6 skins, 11 animated Hub nodes, 251 source-derived appearance cases',
);
