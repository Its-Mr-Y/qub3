'use strict';
// Read-only identity verification. This is not semantic proof or a replacement
// for pins.cjs: the current gate must also execute its independent proof plan.
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const assert = require('node:assert/strict');
const hash = bytes => crypto.createHash('sha256').update(bytes).digest('hex');
function read(root, file) {
  assert(
    file && !path.isAbsolute(file) && !file.split('/').some(p => !p || p === '.' || p === '..'),
    'unsafe receipt path',
  );
  const dest = path.join(root, file);
  // These two installed dependency artifacts intentionally resolve through the
  // shared node_modules link. Their complete bytes are pinned, not their location.
  if (['node_modules/three/package.json', 'node_modules/three/build/three.cjs'].includes(file))
    return fs.readFileSync(dest);
  for (let p = dest; ; p = path.dirname(p)) {
    assert(!fs.lstatSync(p).isSymbolicLink(), 'source links refused: ' + file);
    if (p === path.dirname(p)) break;
  }
  assert(fs.statSync(dest).isFile(), 'source must be regular: ' + file);
  return fs.readFileSync(dest);
}
function inventory(root, directory, expected) {
  const entries = {};
  function walk(relative) {
    const dest = path.join(root, relative);
    assert(!fs.lstatSync(dest).isSymbolicLink(), 'source directory link refused');
    for (const entry of fs.readdirSync(dest, { withFileTypes: true }).sort((a, b) => a.name.localeCompare(b.name))) {
      const file = relative + '/' + entry.name;
      assert(!entry.isSymbolicLink(), 'source links refused: ' + file);
      if (entry.isDirectory()) {
        entries[file] = 'directory';
        walk(file);
      } else {
        assert(entry.isFile(), 'source special file refused: ' + file);
        entries[file] = null;
      }
    }
  }
  walk(directory);
  if (expected)
    assert.deepEqual(
      Object.keys(entries).sort(),
      Object.keys(expected).sort(),
      'current complete directory inventory drift: ' + directory,
    );
  // Reject unknown names before reading any unexpected file's contents.
  for (const file of Object.keys(entries)) if (entries[file] === null) entries[file] = hash(read(root, file));
  return entries;
}
function between(source, start, end) {
  const a = source.indexOf(start),
    b = source.indexOf(end, a + start.length);
  assert(a >= 0 && b > a, 'fragment boundaries: ' + start);
  assert.equal(source.indexOf(start, a + start.length), -1, 'fragment start must be unique: ' + start);
  return source.slice(a, b);
}
function observe(root, receipt) {
  return {
    files: Object.fromEntries(
      Object.keys(receipt.files)
        .sort()
        .map(file => [file, hash(read(root, file))]),
    ),
    directories: Object.fromEntries(
      Object.keys(receipt.directories)
        .sort()
        .map(dir => [dir, inventory(root, dir, receipt.directories[dir])]),
    ),
    fragments: Object.fromEntries(
      Object.entries(receipt.fragments).map(([name, f]) => [
        name,
        hash(between(read(root, f.file).toString(), f.start, f.end)),
      ]),
    ),
  };
}
function classifications(root, receipt) {
  const frozen = JSON.parse(read(root, 'tests/CombatChecks/tools/pins.json'));
  assert.equal(
    hash(read(root, 'tests/CombatChecks/tools/pins.json')),
    receipt.historicalPinsSha256,
    'historical combat pins must stay frozen',
  );
  const core = 'native/Unity/Assets/QUB3/Core';
  assert.deepEqual(
    Object.keys(receipt.directories),
    [core, 'native/Unity/Assets/Resources/CurrentSectorsV325'],
    'complete Core and current resource directories must be admitted, without exclusions',
  );
  const names = new Set([
    ...Object.keys(frozen),
    ...Object.keys(receipt.directories[core]).filter(file => file.endsWith('.cs')),
  ]);
  const rows = new Map(receipt.classification.map(row => [row.input, row]));
  assert.equal(rows.size, receipt.classification.length, 'duplicate classification');
  const expected = [];
  for (const name of names) {
    const value = name.startsWith('fragment: ')
      ? receipt.fragments[name.slice('fragment: '.length)]?.sha256
      : receipt.directories[core][name] || receipt.files[name];
    assert.match(value || '', /^[a-f0-9]{64}$/, 'missing current input: ' + name);
    if (frozen[name] === value) continue;
    expected.push(name);
    const row = rows.get(name);
    assert(row, 'unclassified changed historical input: ' + name);
    assert.equal(row.currentSha256, value, name);
    assert.equal(row.historicalSha256, frozen[name] || null, name);
    assert(row.review && row.proof, 'classification requires a specific review and proof: ' + name);
    if (row.relationToRetained.startsWith('byte-identical'))
      assert.equal(row.retainedSha256, value, 'false retained equality: ' + name);
  }
  assert.deepEqual([...rows.keys()].sort(), expected.sort(), 'all and only historical drift inputs must be classified');
  assert.equal(rows.size, 102, 'reviewed 102-input scope changed; re-review inventory');
}
function verify(root, receipt) {
  classifications(root, receipt);
  const actual = observe(root, receipt);
  assert.deepEqual(actual.files, receipt.files, 'current full-file receipt drift');
  assert.deepEqual(
    actual.directories,
    receipt.directories,
    'current complete Core inventory drift (additions/deletions/bytes)',
  );
  assert.deepEqual(
    actual.fragments,
    Object.fromEntries(Object.entries(receipt.fragments).map(([name, f]) => [name, f.sha256])),
    'current fragment receipt drift',
  );
  return actual;
}
function releaseReady(receipt) {
  assert.equal(
    receipt.pending.length,
    0,
    'CURRENT COMBAT RELEASE BLOCKED: ' + receipt.pending.map(p => p.reason).join('; '),
  );
  assert.equal(receipt.releaseAdmission, 'independently-proven-current', 'review snapshot is not release admission');
}
module.exports = { hash, read, inventory, between, observe, verify, releaseReady, classifications };
