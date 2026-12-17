'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const { createHash } = require('node:crypto');
const fs = require('node:fs');
const path = require('node:path');
const { inflateSync } = require('node:zlib');
const { render } = require('./world-stars.cjs');
const root = path.join(__dirname, '../Unity/Assets/Resources');
const dir = path.join(root, 'WorldSkies');
const profiles = require(path.join(dir, 'profiles.json'));
const { sectors } = require(path.join(root, 'CurrentSectorsV325/catalog.json'));
const art = {
  '6': '46ab6d79ffa84e2de0096effeb1796f3a458a3ead8478c717e654abed9cacb5c',
  '7': 'faf8e04049054ff3bbd6ede091743001d4f3dcf43df02fe4dfcd474a32ef27ef',
  '8': '2f94b355756e20061c8e36c19f99766d83e04adb202318c65405e47b8308798c',
  '9': '47850c99dfb36156ff63552edd0c946c9edeb7dc35b2895e9cc8241f94fa5802',
  '10': '2a9d84e7dcd7249b4aeade2a61bdca0cebaf7d105f3bfd9a1350092b6e2bcc8a',
};
const assignments = { quarry: 10, abyss: 8, foundry: 6, reach: 7, strike: 9 };
test('Each named world except the original Hub has an individual starfield', () => {
  const ids = Object.keys(profiles);
  assert.deepEqual(
    ids.sort(),
    Object.keys(sectors)
      .filter(id => id !== 'hub')
      .sort(),
  );
  for (const key of ['count', 'period', 'radius', 'colors']) {
    const values = Object.values(profiles).map(p => JSON.stringify(p[key]));
    assert.equal(new Set(values).size, ids.length, key);
  }
  for (const [id, p] of Object.entries(profiles)) {
    assert.equal(p.panorama, assignments[id] || 0);
    assert.ok(p.period > 0 && p.radius > 0 && p.count > 0);
    assert.ok(p.colors.length >= 2 && p.colors.every(c => /^[a-f0-9]{6}$/.test(c)));
  }
});
test('Published panoramas match the reviewed originals and all Unity GUIDs are distinct', () => {
  for (const [n, hash] of Object.entries(art)) {
    assert.equal(
      createHash('sha256')
        .update(fs.readFileSync(path.join(dir, 'sky-' + n + '.jpg')))
        .digest('hex'),
      hash,
    );
  }
  const guids = new Set();
  for (const f of [
    dir,
    ...fs
      .readdirSync(dir)
      .filter(f => !f.endsWith('.meta'))
      .map(f => path.join(dir, f)),
  ]) {
    const guid = fs.readFileSync(f + '.meta', 'utf8').match(/^guid: ([0-9a-f]{32})$/m)?.[1];
    assert.ok(guid && !guids.has(guid), f);
    guids.add(guid);
  }
});
// Compare raw scanlines, since identical pixels can compress differently across platforms.
function pixels(png) {
  assert.equal(png.subarray(0, 8).toString('hex'), '89504e470d0a1a0a');
  assert.equal(png.readUInt32BE(16), 3072);
  assert.equal(png.readUInt32BE(20), 1536);
  assert.equal(png.toString('ascii', 37, 41), 'IDAT');
  return inflateSync(png.subarray(41, 41 + png.readUInt32BE(33)));
}
test('All eleven star textures reproduce from the sector configuration', () => {
  for (const [id, p] of Object.entries(profiles)) {
    const stored = pixels(fs.readFileSync(path.join(dir, id + '-stars.png')));
    assert.ok(stored.equals(pixels(render(id, p))), id);
  }
});
