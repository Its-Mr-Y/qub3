if (process.argv.includes('--current')) {
  require('./verify-current-fixtures.cjs');
  return;
}
const fs = require('node:fs'),
  path = require('node:path'),
  crypto = require('node:crypto'),
  assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../..'),
  read = p => fs.readFileSync(path.join(root, p), 'utf8'),
  sha = s => crypto.createHash('sha256').update(s).digest('hex');
const fixture = JSON.parse(read('native/fixtures/movement.json')),
  text = read('public/_partB.js'),
  start = text.indexOf('function applyCmd(s, c, replay) {'),
  end = text.indexOf('// authoritative state from the server:', start);
assert.ok(start >= 0 && end > start, 'browser function extraction changed');
assert.equal(
  fixture.sharedSha256,
  sha(read('shared.js')),
  'shared rules drifted: review/re-record fixtures deliberately',
);
assert.equal(fixture.browserApplySha256, sha(text.slice(start, end)), 'browser predictor drifted');
const docking = JSON.parse(read('native/fixtures/docking.json'));
assert.equal(docking.sharedSha256, fixture.sharedSha256, 'docking shared rules drifted');
assert.equal(docking.browserApplySha256, fixture.browserApplySha256, 'docking browser predictor drifted');
assert.equal(docking.cases.length, 121);
const reverse = JSON.parse(read('native/fixtures/reverse-limit.json'));
assert.equal(reverse.sharedSha256, fixture.sharedSha256, 'reverse shared rules drifted');
assert.equal(reverse.browserApplySha256, fixture.browserApplySha256, 'reverse browser predictor drifted');
assert.equal(reverse.cases.length, 1);
const recording = JSON.parse(read('native/fixtures/recorded-session.json'));
assert.equal(recording.synthetic, true);
function noSecrets(value) {
  if (!value || typeof value !== 'object') return;
  for (const [key, v] of Object.entries(value)) {
    assert.ok(
      !/^(cookie|token|password|pass|secret|hash|acct|accounts|players)$/i.test(key),
      'credential/private data field in fixture: ' + key,
    );
    noSecrets(v);
  }
}
noSecrets(recording);
console.log('PASS golden current-source hashes and sanitized synthetic recording');
