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
function run(output, input = source, mode = '--verify') {
  return cp.spawnSync(node, [exportTool, input, output, mode], { encoding: 'utf8', timeout: 30000 });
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
  // Source pins must reject real byte drift before loading modules or writing an
  // export. A modified source plus a newly exported receipt cannot bless itself.
  const sourceCopy = path.join(temp, 'source');
  fs.mkdirSync(path.join(sourceCopy, 'public'), { recursive: true });
  for (const name of ['fishvox.js', 'shared.js', 'public/_fishart.js'])
    fs.copyFileSync(path.join(source, name), path.join(sourceCopy, name));
  for (const name of ['fishvox.js', 'shared.js', 'public/_fishart.js']) {
    const file = path.join(sourceCopy, name),
      originalBytes = fs.readFileSync(file);
    const changed = Buffer.from(originalBytes);
    changed[changed.length - 1] ^= 1;
    fs.writeFileSync(file, changed);
    try {
      for (const mode of ['--verify', '--export']) {
        const child = run(temp, sourceCopy, mode);
        assert.ifError(child.error);
        assert.equal(child.status, 1, 'source mutation must fail: ' + name + ' ' + mode);
        assert.match(child.stderr, /Reviewed creature source drift/);
      }
    } finally {
      fs.writeFileSync(file, originalBytes);
    }
  }
  console.log('PASS: nine negative controls reject geometry, palette, reference and source drift in verify/export');
} finally {
  fs.rmSync(temp, { recursive: true, force: true });
}
