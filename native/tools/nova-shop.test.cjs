'use strict';
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { test } = require('node:test');
const { COSMETIC_POOL, BOON_CATALOG, CONSUMABLE_CATALOG, shopCatalog } = require('../../mmo/quests.js');

const folder = path.join(__dirname, '../Unity/Assets/QUB3/Runtime/Resources/NovaShop');
const ids = [...COSMETIC_POOL, ...BOON_CATALOG, ...CONSUMABLE_CATALOG].map(item => item.id).sort();

test('Nova Shop has one square RGBA Unity resource per authoritative reward ID', () => {
  assert.equal(new Set(ids).size, ids.length, 'reward IDs must be unique');
  const pngs = fs
    .readdirSync(folder)
    .filter(name => name.endsWith('.png'))
    .sort();
  assert.deepEqual(
    pngs,
    ids.map(id => `${id}.png`),
  );
  for (const name of pngs) {
    const png = fs.readFileSync(path.join(folder, name));
    assert.equal(png.subarray(0, 8).toString('hex'), '89504e470d0a1a0a', name);
    assert.equal(png.toString('ascii', 12, 16), 'IHDR', name);
    const size = png.readUInt32BE(16);
    assert.ok(size > 0 && size <= 256 && size === png.readUInt32BE(20), `${name}: texture size`);
    assert.equal(png[25], 6, `${name}: expected RGBA color type`);
    const meta = fs.readFileSync(path.join(folder, `${name}.meta`), 'utf8');
    assert.match(meta, /^TextureImporter:\r?$/m, name);
    assert.match(meta, /^  alphaIsTransparency: 1\r?$/m, name);
    const limits = [...meta.matchAll(/^ +maxTextureSize: (\d+)\r?$/gm)].map(match => Number(match[1]));
    assert.ok(limits.length && limits.every(limit => limit === 256), `${name}: import limit`);
  }
});

test('Nova Shop rotation boundaries never expose an unmapped reward', () => {
  const all = new Set();
  const start = Date.UTC(2026, 11, 14); // Monday of the v33.4 release week
  const week = 7 * 24 * 60 * 60 * 1000;
  for (let offset = 0; offset < 53; offset++) {
    const now = start + offset * week;
    const before = shopCatalog(now - 1);
    const after = shopCatalog(now);
    assert.notEqual(before.weeklyKey, after.weeklyKey);
    for (const { weeklyKey, items } of [before, after]) {
      for (const { id } of items) {
        assert.ok(fs.existsSync(path.join(folder, `${id}.png`)), `${weeklyKey}: ${id}`);
        all.add(id);
      }
    }
  }
  assert.deepEqual([...all].sort(), ids, 'rotation sweep must exercise every mapped icon');
});
