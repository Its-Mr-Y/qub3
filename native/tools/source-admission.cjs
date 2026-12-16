'use strict';
// Current identities coexist with, never replace, historical source guards.
// No Git commands/objects are needed. An admitted identity is NOT a passing oracle:
// each caller must still execute source and compare immutable outputs/controls.
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const assert = require('node:assert/strict');
const receipt = require('./current-source-receipts.json');
const requested = process.env.QUB3_ORACLE_SOURCE || (process.argv.includes('--current') ? receipt.version : null);
const known = [receipt, receipt.integrated, receipt.integratedCombat];
const selected = known.find(row => row.version === requested);
assert(!requested || selected, 'unknown current-source receipt version');
const current = !!requested;
const files = selected?.files || receipt.files;
const hash = value => crypto.createHash('sha256').update(value).digest('hex');
function admit(root, file, historical) {
  const bytes = fs.readFileSync(path.join(root, file));
  if (current) assert(!process.argv.includes('--write'), 'current verification cannot overwrite historical goldens');
  const expected = current ? files[file] : historical;
  assert.match(expected || '', /^[a-f0-9]{64}$/, 'missing explicit source receipt: ' + file);
  assert.equal(hash(bytes), expected, (current ? requested : 'historical') + ' source drift: ' + file);
  return bytes;
}
function unchanged(name, value) {
  if (current) assert.equal(hash(value), receipt.unchanged[name]?.sha256, 'historical function drift: ' + name);
  return value;
}
module.exports = { current, admit, unchanged, hash, receipt, files, version: requested };
