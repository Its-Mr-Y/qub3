'use strict';
// Independent retained Editor guard receipts. No Unity importer stubs or golden refresh.
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const root = path.resolve(__dirname, '../..');
const file = 'native/Unity/Assets/QUB3/Editor/AudioImport.cs';
const source = fs.readFileSync(path.join(root, file), 'utf8');
const hash = bytes => crypto.createHash('sha256').update(bytes).digest('hex');
function section(text, start, end) {
  const a = text.indexOf(start),
    b = text.indexOf(end, a);
  assert.ok(a >= 0 && b > a, 'Editor guard boundaries');
  return text.slice(a, b).trimEnd();
}
const guards = [
  [
    'media table',
    '        private static readonly string[] Names =',
    '        private void OnPreprocessAudio()',
    'c209a65a6e902f04b4ffe1f6d7731fdb0e60c5a4a5083664b42f0a6ac53a5cb7',
  ],
  [
    'import preprocessing',
    '        private void OnPreprocessAudio()',
    '        private static string Sha256',
    '0c4f5eabb0b5c4927e30315a24d051f855217a8a452608ed0a7d9ac63c276bb9',
  ],
  [
    'five media/import checks',
    '            const string catalogPath =',
    '            string currentMetadata =',
    '4202748a7b583423c402ec74e0e86f76eb790f76ef587affb05c98073e9f0930',
  ],
];
function retained(text) {
  for (const [name, start, end, pin] of guards) assert.equal(hash(section(text, start, end)), pin, name + ' changed');
}
test('all five media identities, preprocessing and importer/decoded-clip checks stay exact', () => {
  retained(source);
  assert.match(source, /OriginalAudioResourceValidation\.Validate\(Folder, catalog, Names\)/);
  assert.match(source, /receipt\["currentCatalogSha256"\] = currentMetadata/);
});
test('removing a media or importer setting guard fails the independent retained receipts', () => {
  for (const token of [
    '|| sample.compressionFormat != AudioCompressionFormat.PCM',
    '|| sample.preloadAudioData',
    '|| !importer.loadInBackground',
    '|| Sha256(path) != Hashes[i]',
  ]) {
    assert.ok(source.includes(token), 'mutation seam ' + token);
    assert.throws(() => retained(source.replace(token, '')), /changed/);
  }
});
test('both metadata catalogs remain the reviewed bytes and publish identical media/aliases', () => {
  const folder = path.join(root, 'native/Unity/Assets/Resources/OriginalAudio');
  const old = fs.readFileSync(path.join(folder, 'catalog.json'));
  const current = fs.readFileSync(path.join(folder, 'catalog-current-v325.json'));
  assert.equal(hash(old), '1e1bc72f0bd73c50cbd809718767a5386d375b3e615258347a1f8710c7b14c85');
  assert.equal(hash(current), '30f08888cde55379f145de4932b24c6d9b3b97c350015b552fdc2a5d81c14ec8');
  const a = JSON.parse(old),
    b = JSON.parse(current);
  assert.deepEqual(a.tracks, b.tracks);
  assert.deepEqual(a.aliases, b.aliases);
  const changed = Object.keys(a.sourceSha256).filter(k => a.sourceSha256[k] !== b.sourceSha256[k]);
  assert.deepEqual(changed, ['public/_partB.js']);
});
