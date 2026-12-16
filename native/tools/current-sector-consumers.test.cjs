'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const { spawnSync } = require('node:child_process');
const root = path.resolve(__dirname, '../..');
const runtime = 'native/Unity/Assets/QUB3/Runtime/';
const read = rel => fs.readFileSync(path.join(root, rel), 'utf8');
const catalog = JSON.parse(read('native/Unity/Assets/Resources/CurrentSectorsV325/catalog.json'));
test('all four real player consumers bind current fail-closed resources, not historical fallbacks', () => {
  for (const file of ['SectorSky.cs', 'SectorGateVisual.cs', 'WorldView.cs', 'NativeApp.cs']) {
    const text = read(runtime + file);
    assert.doesNotMatch(text, /OriginalSectors\//, file + ' must not load old resources');
    assert.match(text, /CurrentSectorResources\./, file + ' uses the shared validated binding');
  }
  const gate = read(runtime + 'SectorGateVisual.cs');
  assert.equal((gate.match(/CurrentSectorResources\.GateVariant\(catalog, to\)/g) || []).length, 2);
  assert.doesNotMatch(gate, /to == "rim"\s*\?\s*"red"/);
  assert.match(gate, /CurrentSectorResources\.LoadJson\(\(string\)catalog\["gateGeometry"\]\)/);
  const world = read(runtime + 'WorldView.cs');
  const binding = world.slice(
    world.indexOf('JArray exportedClouds;'),
    world.indexOf('cloudView = new SectorClouds();'),
  );
  assert.match(binding, /if \(arena \|\| lesson\)/);
  assert.doesNotMatch(binding, /sectorName ==/);
  assert.match(binding, /exportedClouds = CurrentSectorResources\.LoadClouds\(catalog, sectorName\);/);
  assert.match(binding, /ValidateClouds\(world.Clouds, exportedClouds, sectorName\)/);
  assert.match(
    world,
    /CurrentSectorResources\.ValidateClouds\(CurrentSectorResources\.LoadCatalog\(\), sector, actual, source\)/,
  );
  assert.match(read(runtime + 'NativeApp.cs'), /CurrentSectorResources\.LoadClouds\(catalog, sector\)/);
  assert.doesNotMatch(read(runtime + 'SectorSky.cs'), /root\["sectors"\]\?\["rim"\]/);
});
test('current player catalog source fields cover all eleven sectors and scoped sky imports', () => {
  const T = require('three');
  const S = require(path.join(root, 'shared.js'))(T);
  assert.equal(catalog.format, 'QUB3-current-sectors-v325');
  assert.deepEqual(Object.keys(catalog.sectors), Object.keys(S.SECTORS));
  for (const [name, cfg] of Object.entries(S.SECTORS)) {
    assert.equal(catalog.sectors[name].pvp, !!cfg.pvp, name);
    assert.equal(catalog.sectors[name].cloudCount, S.genGasClouds(name).length, name);
    assert.deepEqual(
      catalog.sectors[name].gates.map(g => g.red),
      cfg.gates.map(g => !!S.SECTORS[g.to].pvp),
    );
  }
  assert.equal(catalog.sectors.rim.pvp, false);
  assert.equal(catalog.sectors.crucible.pvp, true);
  assert.equal(catalog.sectors.crucible.cloudCount, 16);
  assert.equal(catalog.sectors.strike.cloudCount, 16);
  assert.equal(catalog.sectors.gravlab.cloudCount, 0);
  const importer = read('native/Unity/Assets/QUB3/Editor/SectorSkyImport.cs');
  for (const look of Object.values(catalog.sectors)) {
    assert.ok(importer.includes('"Assets/Resources/CurrentSectorsV325/' + look.panoramaFile + '"'));
    assert.ok(
      importer.includes('"Assets/Resources/OriginalSectors/' + look.panoramaFile + '"'),
      'historical imports preserved',
    );
  }
});
test('actual native consumer checks reject runtime mapping, path and cloud-validation mutations', () => {
  const project = path.join(root, 'native/tests/CurrentSectorResourceChecks');
  function run(csproj) {
    const child = spawnSync('dotnet', ['run', '--project', csproj, '--', root], { encoding: 'utf8', timeout: 120000 });
    assert.ifError(child.error);
    return child;
  }
  const clean = run(path.join(project, 'CurrentSectorResourceChecks.csproj'));
  assert.equal(clean.status, 0, clean.stdout + clean.stderr);
  assert.match(clean.stdout, /PASS 128 actual current/);
  const temp = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-current-sector-consumer-mutants-'));
  try {
    fs.writeFileSync(
      path.join(temp, 'Checks.csproj'),
      '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><ImplicitUsings>disable</ImplicitUsings></PropertyGroup><ItemGroup><PackageReference Include="Newtonsoft.Json" Version="13.0.3" /></ItemGroup></Project>',
    );
    fs.copyFileSync(path.join(project, 'Program.cs'), path.join(temp, 'Program.cs'));
    const original = read(runtime + 'CurrentSectorResources.cs');
    for (const [before, after, diagnostic] of [
      ['"CurrentSectorsV325/"', '"OriginalSectors/"', 'Missing current sector resource'],
      [
        '(bool)Sector(catalog, destination)["pvp"]',
        'destination == "rim"',
        'Current gate destination PvP receipt mismatch',
      ],
      [
        'distance2 > .001 * .001 || Math.Abs(Number(wire["r"]) - Number(art["radius"])) > .001',
        'false',
        'accepted haven relocated cloud',
      ],
    ]) {
      assert.ok(original.includes(before), 'mutation target exists');
      fs.writeFileSync(path.join(temp, 'CurrentSectorResources.cs'), original.replace(before, after));
      const result = run(path.join(temp, 'Checks.csproj'));
      assert.notEqual(result.status, 0, 'actual native mutation must fail');
      assert.doesNotMatch(result.stdout + result.stderr, /error CS\d+/, 'mutation must compile before failing');
      assert.match(result.stdout + result.stderr, new RegExp(diagnostic));
    }
  } finally {
    fs.rmSync(temp, { recursive: true, force: true });
  }
});
