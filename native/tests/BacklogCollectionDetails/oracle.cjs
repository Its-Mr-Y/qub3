'use strict';
const fs = require('node:fs'),
  assert = require('node:assert/strict'),
  path = require('node:path');
const root = path.resolve(process.argv[2]);
const source = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
const core = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Core/CollectionEntryPresentation.cs'), 'utf8');
const a = source.indexOf('function fishLog()'),
  b = source.indexOf('// ---------- the hacking puzzle', a),
  log = source.slice(a, b);
for (const [key, regex] of [
  ['instructions', /<p class="note">(Craft Mk I[^<]+)<\/p>/],
  ['Peachskip', /<p class="note">(Peachskip[^<]+)<\/p>/],
]) {
  const match = regex.exec(log);
  assert.ok(match, key + ' original paragraph');
  assert.ok(core.includes(match[1]), key + ' exact original paragraph');
}
const catalog = JSON.parse(fs.readFileSync(path.join(root, 'native/Unity/Assets/Resources/service-catalog.json')));
assert.equal(catalog.FISH_KEYS.length, 36);
for (const sector of ['haven', 'drift', 'rim'])
  assert.equal(catalog.FISH_KEYS.filter(k => catalog.FISH[k].s === sector).length, 12);
console.log('PASS original fishLog instructions and Peachskip tip verbatim; source catalog sector order 12/12/12');
