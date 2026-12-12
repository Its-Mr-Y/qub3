#!/usr/bin/env node
'use strict';
// Offline only. node tools/export-creatures.cjs SOURCE_ROOT OUTPUT_ROOT [--verify]
// OUTPUT_ROOT is the handoff directory (contains native/Unity/Assets/Resources/OriginalCreatures).
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const src = path.resolve(process.argv[2] || '.'),
  out = path.resolve(process.argv[3] || path.join(__dirname, '../..'));
const verify = process.argv.includes('--verify');
const sha = bytes => crypto.createHash('sha256').update(bytes).digest('hex');
const read = file => fs.readFileSync(path.join(src, file));
const V = require(path.join(src, 'fishvox.js'));
const T = require(path.join(src, 'node_modules/three'));
const S = require(path.join(src, 'shared.js'))(T);
const keys = Object.keys(S.FISH),
  models = Object.keys(V.MODELS);
if (
  keys.length !== 45 ||
  models.length !== 45 ||
  keys.some(k => !V.MODELS[k]) ||
  models.some(k => !S.FISH[k]) ||
  S.FISH_KEYS.length !== 36
)
  throw Error('Catalogue changed: review every source model and update the explicit 45/36 guards');
const base = path.join(out, 'native/Unity/Assets/Resources/OriginalCreatures');
const fixture = path.join(out, 'native/fixtures/creature-differential.json');
const source = Object.fromEntries(
  ['fishvox.js', 'shared.js', 'public/_fishart.js'].map(file => [file, sha(read(file))]),
);
const catalogue = { format: 1, source, counts: { fish: 36, junk: 9, total: keys.length }, order: keys, models: {} };
const differential = { format: 1, source, models: {} };
function serialize(k, d) {
  const groups = Object.entries(d.groups).filter(([, g]) => g.positions.length);
  const chunks = [];
  const header = Buffer.alloc(8);
  header.write('QCR1');
  header.writeUInt32LE(groups.length, 4);
  chunks.push(header);
  for (const [shade, g] of groups) {
    if (shade.length !== 1 || g.positions.length !== g.normals.length || g.positions.length % 9 !== 0)
      throw Error('Invalid group ' + k + ':' + shade);
    const block = Buffer.alloc(5 + g.positions.length * 8);
    block.writeUInt8(shade.charCodeAt(0));
    block.writeUInt32LE(g.positions.length / 3, 1);
    for (let i = 0; i < g.positions.length; i++) {
      block.writeFloatLE(g.positions[i], 5 + i * 4);
      block.writeFloatLE(g.normals[i], 5 + g.positions.length * 4 + i * 4);
    }
    chunks.push(block);
  }
  return Buffer.concat(chunks);
}
function inspect(k, d) {
  const groups = {};
  for (const [shade, g] of Object.entries(d.groups)) {
    if (!g.positions.length) continue;
    const buffer = Buffer.alloc(g.positions.length * 8);
    for (let i = 0; i < g.positions.length; i++) {
      buffer.writeFloatLE(g.positions[i], i * 4);
      buffer.writeFloatLE(g.normals[i], g.positions.length * 4 + i * 4);
    }
    groups[shade] = {
      vertices: g.positions.length / 3,
      triangles: g.positions.length / 9,
      geometrySha256: sha(buffer),
    };
  }
  return { voxelCount: d.list.length, min: d.min, max: d.max, dir: d.dir, groups };
}
function assertFile(file, expected) {
  if (!fs.existsSync(file) || !fs.readFileSync(file).equals(expected))
    throw Error('Source/export differential: ' + file);
}
for (const k of keys) {
  if (!/^[a-z0-9_]+$/.test(k)) throw Error('Unsafe catalogue id');
  const d = V.model(k),
    f = S.FISH[k],
    p = V.palette(k, f);
  const asset = serialize(k, d);
  const name = k + '.bytes';
  const details = inspect(k, d);
  catalogue.models[k] = {
    name: f.n,
    sector: f.s,
    rarity: f.r,
    size: f.z,
    palette: p,
    min: d.min,
    max: d.max,
    direction: d.dir,
    asset: name,
    sha256: sha(asset),
    voxels: d.list.length,
    triangles: Object.values(details.groups).reduce((n, g) => n + g.triangles, 0),
    // Exact original halo selection: list order, max 12 sprites (occasionally 13 on modulo rounding).
    halo: d.list
      .filter(v => V.GLOW.has(v[3]))
      .filter((_, i, a) => i % Math.max(1, Math.ceil(a.length / 12)) === 0)
      .map(v => [v[0], v[1], v[2], v[3]]),
  };
  differential.models[k] = details;
  if (verify) assertFile(path.join(base, name), asset);
  else {
    fs.mkdirSync(base, { recursive: true });
    fs.writeFileSync(path.join(base, name), asset);
  }
}
for (const [file, data] of [
  [path.join(base, 'catalog.json'), catalogue],
  [fixture, differential],
]) {
  const bytes = Buffer.from(JSON.stringify(data, null, 2) + '\n');
  if (verify) assertFile(file, bytes);
  else {
    fs.mkdirSync(path.dirname(file), { recursive: true });
    fs.writeFileSync(file, bytes);
  }
}
if (verify && fs.readdirSync(base).filter(f => f.endsWith('.bytes')).length !== 45)
  throw Error('Unexpected model count in exported resources');
console.log(
  `${verify ? 'Verified' : 'Exported'} 36 creatures + 9 junk, 45 source-derived geometries; source ${source['fishvox.js']}`,
);
