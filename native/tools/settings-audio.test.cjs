const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { spawnSync } = require('node:child_process');
const root = path.resolve(__dirname, '../..');
test('reviewed browser engine targets match frozen oracle recording', () => {
  const p = spawnSync(process.execPath, [path.join(__dirname, 'engine-audio-oracle.cjs')], { encoding: 'utf8' });
  assert.equal(p.status, 0, p.stderr);
  assert.equal(p.stdout, fs.readFileSync(path.join(root, 'native/fixtures/engine-audio-oracle.csv'), 'utf8'));
});
test('native settings defaults and ranges match actual reviewed browser source', () => {
  const p = spawnSync(process.execPath, [path.join(__dirname, 'settings-oracle.cjs')], { encoding: 'utf8' });
  assert.equal(p.status, 0, p.stderr);
  assert.match(p.stdout, /browser settings source oracle PASS/);
});
