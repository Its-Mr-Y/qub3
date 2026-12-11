'use strict';
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const { createRequire } = require('node:module');
const { spawnSync } = require('node:child_process');
// Use the same ASAR/YAML readers as the pinned builder.
const builderRequire = createRequire(require.resolve('app-builder-lib/package.json'));
const asar = builderRequire('@electron/asar');
const yaml = builderRequire('js-yaml');
const root = path.resolve(__dirname, '..');
const pkg = require('../package.json');
const isZip = process.argv.includes('--zip');
const isSteam = process.argv.includes('--steam-playtest');
const distribution = isSteam ? 'steam-playtest' : isZip ? 'zip' : 'nsis';
const dist = path.join(root, 'dist', distribution === 'nsis' ? '' : distribution);
const unpacked = path.join(dist, 'win-unpacked');
const archive = path.join(unpacked, 'resources', 'app.asar');
const packedPackage = JSON.parse(asar.extractFile(archive, 'package.json'));
assert.equal(packedPackage.version, pkg.version);
assert.equal(packedPackage.qub3Distribution, distribution);
const launcherFiles = fs
  .readdirSync(path.join(root, 'launcher'), { recursive: true })
  .map(name => path.join('launcher', name))
  .filter(name => fs.statSync(path.join(root, name)).isFile());
assert.ok(launcherFiles.includes(path.join('launcher', 'index.html')), 'local launcher entry is present');
for (const file of [
  'main.js',
  'preload.js',
  'update-controller.cjs',
  'launcher-news.cjs',
  'offline.html',
  'launcher.html',
  'launcher.css',
  'launcher.js',
  'starfield.js',
  ...launcherFiles,
]) {
  assert.deepEqual(asar.extractFile(archive, file), fs.readFileSync(path.join(root, file)), `${file} matches source`);
}
for (const file of ['steamworksjs.win32-x64-msvc.node', 'steam_api64.dll']) {
  const nativePath = path.join('node_modules', 'steamworks.js', 'dist', 'win64', file);
  assert.equal(asar.statFile(archive, nativePath).unpacked, true, `${file} marked unpacked`);
  assert.deepEqual(
    fs.readFileSync(path.join(archive + '.unpacked', nativePath)),
    fs.readFileSync(path.join(root, nativePath)),
  );
}
const steamDll = fs.readFileSync(path.join(root, 'node_modules/steamworks.js/dist/win64/steam_api64.dll'));
assert.deepEqual(fs.readFileSync(path.join(unpacked, 'steam_api64.dll')), steamDll);
assert.ok(asar.statFile(archive, path.join('node_modules', 'electron-updater', 'package.json')).size > 0);
// Verify transitive production dependencies too, not just the two direct ones.
function resolveDependency(parent, name) {
  for (let base = parent || '.'; ; base = path.dirname(base)) {
    const candidate = path.join(base, 'node_modules', name, 'package.json');
    try {
      asar.statFile(archive, candidate);
      return path.dirname(candidate);
    } catch {}
    if (base === '.') break;
  }
  throw new Error(`Missing packaged dependency ${name} required by ${parent || 'app'}`);
}
const visited = new Set(),
  queue = [{ directory: '', manifest: packedPackage }];
while (queue.length) {
  const { directory, manifest } = queue.shift();
  for (const name of Object.keys(manifest.dependencies || {})) {
    const dependency = resolveDependency(directory, name);
    if (visited.has(dependency)) continue;
    visited.add(dependency);
    queue.push({
      directory: dependency,
      manifest: JSON.parse(asar.extractFile(archive, path.join(dependency, 'package.json'))),
    });
  }
}
console.log(`Verified ${visited.size} packaged production dependencies.`);
if (isSteam) {
  assert.ok(fs.statSync(path.join(unpacked, 'QUB3.exe')).size > 0);
  for (const item of ['latest.yml', 'win-unpacked/resources/app-update.yml', 'win-unpacked/steam_appid.txt']) {
    assert.equal(fs.existsSync(path.join(dist, item)), false, item + ' must be absent from a Steam distribution');
  }
} else if (isZip) {
  assert.ok(fs.statSync(path.join(dist, `QUB3-${pkg.version}-win-x64.zip`)).size > 0);
  assert.equal(fs.existsSync(path.join(dist, 'latest.yml')), false, 'ZIP must not overwrite installer feed metadata');
} else {
  const news = yaml.load(fs.readFileSync(path.join(dist, 'launcher-news.yml'), 'utf8'), { schema: yaml.JSON_SCHEMA });
  assert.deepEqual(news, JSON.parse(asar.extractFile(archive, 'launcher/news.json').toString()));
  const feed = yaml.load(fs.readFileSync(path.join(unpacked, 'resources/app-update.yml'), 'utf8'));
  assert.equal(feed.provider, 'generic');
  assert.equal(feed.url, 'https://qub3.dev/download/');
  const latest = yaml.load(fs.readFileSync(path.join(dist, 'latest.yml'), 'utf8'));
  assert.equal(latest.version, pkg.version);
  const filename = `QUB3-Setup-${pkg.version}.exe`;
  const installer = fs.readFileSync(path.join(dist, filename));
  const sha512 = crypto.createHash('sha512').update(installer).digest('base64');
  assert.equal(latest.path, filename);
  assert.equal(latest.sha512, sha512);
  assert.equal(latest.files[0].url, filename);
  assert.equal(latest.files[0].size, installer.length);
  assert.equal(latest.files[0].sha512, sha512);
  assert.ok(fs.statSync(path.join(dist, filename + '.blockmap')).size > 0);
}
// Load the actual .node binary under the packaged Electron runtime. This does
// not call Steam init, open a game window, or change the user's settings.
const binding = path.join(
  archive + '.unpacked',
  'node_modules/steamworks.js/dist/win64/steamworksjs.win32-x64-msvc.node',
);
const result = spawnSync(
  path.join(unpacked, 'QUB3.exe'),
  [
    '-e',
    'const binding=require(process.argv[1]); if(typeof binding.init!=="function")process.exit(1); console.log("Native Steam binding loaded under Electron "+process.versions.electron);',
    binding,
  ],
  { env: { ...process.env, ELECTRON_RUN_AS_NODE: '1' }, encoding: 'utf8', windowsHide: true, timeout: 30000 },
);
assert.ifError(result.error);
assert.equal(result.status, 0, result.stderr || result.stdout);
console.log(result.stdout.trim());
console.log(`${distribution} artifact checks passed: version, source, Steam binaries and distribution metadata.`);
