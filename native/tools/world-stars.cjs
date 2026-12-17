'use strict';
// Deterministic equirectangular RGB atlas per named world. Zero runtime particle updates.
const fs = require('node:fs');
const path = require('node:path');
const { deflateSync } = require('node:zlib');
const { createHash } = require('node:crypto');
const dir = path.join(__dirname, '../Unity/Assets/Resources/WorldSkies');
const profiles = require(path.join(dir, 'profiles.json'));
const width = 3072,
  height = width / 2;
function uint(n) {
  const b = Buffer.alloc(4);
  b.writeUInt32BE(n >>> 0);
  return b;
}
function chunk(type, data) {
  const contents = Buffer.concat([Buffer.from(type), data]);
  let crc = -1;
  for (const x of contents) {
    crc ^= x;
    for (let b = 0; b < 8; b++) crc = (crc >>> 1) ^ (crc & 1 ? 0xedb88320 : 0);
  }
  return Buffer.concat([uint(data.length), contents, uint(~crc)]);
}
function render(id, profile) {
  let state = createHash('sha256')
    .update('QUB3-stars-' + (profile.seed || id))
    .digest()
    .readUInt32BE();
  const rng = () => (state = (Math.imul(1664525, state) + 1013904223) >>> 0) / 4294967296;
  const stride = width * 3 + 1,
    bytes = Buffer.alloc(stride * height);
  const palette = profile.colors.map(hex => Buffer.from(hex, 'hex'));
  for (let k = 0; k < profile.count; k++) {
    const x = rng() * width;
    const lat = Math.asin((2 * rng() - 1) * 0.99998);
    const y = height * (0.5 - lat / Math.PI);
    const cos = Math.cos(lat);
    const rgb = palette[Math.floor(rng() * palette.length)];
    const magnitude = rng() ** 3;
    const r = profile.radius * (0.45 + 0.75 * magnitude);
    const brightness = 0.24 + 0.76 * magnitude;
    // Wrap the seam and widen texels near the pole so points stay circular on the sky.
    const rx = Math.ceil((3 * r) / cos),
      ry = Math.ceil(3 * r);
    for (let j = Math.max(0, Math.floor(y) - ry); j <= Math.min(height - 1, Math.floor(y) + ry); j++) {
      for (let i = Math.floor(x) - rx; i <= Math.floor(x) + rx; i++) {
        const d = (((i + 0.5 - x) * cos) ** 2 + (j + 0.5 - y) ** 2) / (r * r);
        const weight = brightness * (Math.exp(-1.42 * d) + 0.1 * magnitude * Math.exp(-0.35 * d));
        if (weight < 0.002) continue;
        const offset = j * stride + 1 + ((i + width) % width) * 3;
        for (let ch = 0; ch < 3; ch++)
          bytes[offset + ch] = Math.min(255, bytes[offset + ch] + Math.round(rgb[ch] * weight));
      }
    }
  }
  return Buffer.concat([
    Buffer.from('89504e470d0a1a0a', 'hex'),
    chunk('IHDR', Buffer.concat([uint(width), uint(height), Buffer.from([8, 2, 0, 0, 0])])),
    chunk('IDAT', deflateSync(bytes, { level: 6 })),
    chunk('IEND', Buffer.alloc(0)),
  ]);
}
if (require.main === module) {
  for (const [id, p] of Object.entries(profiles)) {
    const file = path.join(dir, id + '-stars.png');
    const png = render(id, p);
    if (process.argv.includes('--check')) {
      if (!png.equals(fs.readFileSync(file))) throw Error('Stale star map: ' + id);
    } else fs.writeFileSync(file, png);
    console.log(id, p.count, p.period, png.length);
  }
}
module.exports = { render };
