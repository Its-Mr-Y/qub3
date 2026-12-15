#!/usr/bin/env node
'use strict';
const fs = require('node:fs'),
  path = require('node:path'),
  os = require('node:os'),
  cp = require('node:child_process'),
  assert = require('node:assert/strict');
const source = path.resolve(process.argv[2]),
  original = path.resolve(process.argv[3] || path.join(__dirname, '../..'));
const temp = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-creature-negative-'));
const node = process.execPath,
  exportTool = path.join(__dirname, 'export-creatures.cjs');
function run(output) {
  return cp.spawnSync(node, [exportTool, source, output, '--verify'], { encoding: 'utf8' });
}
try {
  let folder = path.join(temp, 'native/Unity/Assets/Resources/OriginalCreatures');
  fs.mkdirSync(folder, { recursive: true });
  for (const name of fs.readdirSync(path.join(original, 'native/Unity/Assets/Resources/OriginalCreatures')))
    if (name.endsWith('.bytes') || name === 'catalog.json')
      fs.copyFileSync(
        path.join(original, 'native/Unity/Assets/Resources/OriginalCreatures', name),
        path.join(folder, name),
      );
  fs.mkdirSync(path.join(temp, 'native/fixtures'));
  fs.copyFileSync(
    path.join(original, 'native/fixtures/creature-differential.json'),
    path.join(temp, 'native/fixtures/creature-differential.json'),
  );
  assert.equal(run(temp).status, 0, 'clean copy verifies');
  let file = path.join(folder, 'junk_cargo_tab.bytes'),
    b = fs.readFileSync(file);
  b[12] ^= 1;
  fs.writeFileSync(file, b);
  assert.notEqual(run(temp).status, 0, 'single byte geometry mutation must fail');
  fs.copyFileSync(path.join(original, 'native/Unity/Assets/Resources/OriginalCreatures/junk_cargo_tab.bytes'), file);
  file = path.join(folder, 'catalog.json');
  b = fs.readFileSync(file, 'utf8').replace('#d7c9a5', '#d7c9a6');
  fs.writeFileSync(file, b);
  assert.notEqual(run(temp).status, 0, 'palette mutation must fail');
  fs.copyFileSync(path.join(original, 'native/Unity/Assets/Resources/OriginalCreatures/catalog.json'), file);
  file = path.join(temp, 'native/fixtures/creature-differential.json');
  b = fs.readFileSync(file, 'utf8').replace('"voxelCount":', '"voxelCounter":');
  fs.writeFileSync(file, b);
  assert.notEqual(run(temp).status, 0, 'differential mutation must fail');
  console.log('PASS: three independent negative controls reject corrupted geometry, palette and reference');
} finally {
  fs.rmSync(temp, { recursive: true, force: true });
}
