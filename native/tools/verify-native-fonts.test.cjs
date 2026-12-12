'use strict';
const assert = require('node:assert/strict');
const { test } = require('node:test');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { verify, entries } = require('./verify-native-fonts.cjs');
const root = path.resolve(__dirname, '..');

test('all seven original fonts and license files verify offline', () => {
  assert.equal(verify(), 7);
});

test('rejects tampered font, omitted license, and rewritten manifest (synthetic copies only)', () => {
  const temporary = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-font-check-'));
  try {
    fs.mkdirSync(path.join(temporary, 'fixtures'));
    fs.copyFileSync(
      path.join(root, 'fixtures/font-provenance.json'),
      path.join(temporary, 'fixtures/font-provenance.json'),
    );
    for (const [file] of entries) {
      fs.mkdirSync(path.dirname(path.join(temporary, file)), { recursive: true });
      fs.copyFileSync(path.join(root, file), path.join(temporary, file));
    }
    assert.equal(verify(temporary), 7);
    const font = path.join(temporary, entries[0][0]);
    fs.appendFileSync(font, Buffer.from([0]));
    assert.throws(() => verify(temporary), /SHA256 mismatch/);
    fs.copyFileSync(path.join(root, entries[0][0]), font);
    const license = path.join(temporary, entries[6][0]);
    fs.unlinkSync(license);
    assert.throws(() => verify(temporary), /ENOENT/);
    fs.copyFileSync(path.join(root, entries[6][0]), license);
    const manifest = path.join(temporary, 'fixtures/font-provenance.json');
    const data = JSON.parse(fs.readFileSync(manifest, 'utf8'));
    data.files[0].sha256 = '0'.repeat(64);
    fs.writeFileSync(manifest, JSON.stringify(data));
    assert.throws(() => verify(temporary), /frozen upstream pins/);
  } finally {
    fs.rmSync(temporary, { recursive: true, force: true });
  }
});
