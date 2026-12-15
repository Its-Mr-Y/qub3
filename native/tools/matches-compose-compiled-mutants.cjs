#!/usr/bin/env node
// Compile ACTUAL all-Core C#9/net8 reference against four strictly isolated
// temporary source variants. Every compile must succeed and each behavioural
// run must fail a fixed, source-backed negative test. No Unity/player involved.
'use strict';
const { execFileSync, spawnSync } = require('node:child_process');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../..');
const receipt = process.argv[2];
assert(receipt && fs.existsSync(receipt), 'pass a fresh disposable match9 source receipt');
const original = JSON.parse(fs.readFileSync(receipt, 'utf8'));
assert(original.syntheticDisposable && original.welcome?.protocol?.minor === 9);
const checks = path.join(root, 'native/tests/MatchChecks/Checks.cs');
const cs = path.join(root, 'native/Unity/Assets/QUB3/Core');
const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-composed9-compiled-mutants-'));
const variants = [
  [
    'missing inherited social8 feature',
    'Session.cs',
    '"mining-intent", "sector-social", "competitive-match" })',
    '"mining-intent", "competitive-match" })',
    'missing exact9 host feature sector-social',
  ],
  [
    'numeric nine does not activate social host',
    'Game.cs',
    'Social.Negotiate(Session.RequestedMinor >= 8',
    'Social.Negotiate(Session.RequestedMinor == 8',
    'Missing competitive-match capability',
  ],
  [
    'unnegotiated arena world bypass',
    'World.cs',
    'CompetitiveArena && CompetitiveMatchState.Arena(Sector)',
    'CompetitiveMatchState.Arena(Sector)',
    'arena accepted without capability',
  ],
  [
    'arena note impersonates sector death center',
    'Game.cs',
    'if (!(CompetitiveSupported && CompetitiveMatchState.Arena(Sector))',
    'if (!(false && CompetitiveMatchState.Arena(Sector))',
    'arena notes never pretend sector death-center state is known',
  ],
  [
    'missing human field becomes invented AI',
    'CompetitiveMatchState.cs',
    'Human = RequiredBoolean(row["human"]);',
    'Human = row["human"]?.Type == JTokenType.Boolean && (bool)row["human"];',
    'missing human flag must not invent AI',
  ],
  [
    'missing practice field becomes invented ranked result',
    'CompetitiveMatchState.cs',
    'Practice = RequiredBoolean(m["practice"]);',
    'Practice = Boolean(m["practice"]);',
    'missing practice cannot invent ranked result',
  ],
];
try {
  for (const [name, filename, find, replace, expected] of variants) {
    const stage = fs.mkdtempSync(path.join(tmp, 'variant-'));
    const core = path.join(stage, 'Core');
    fs.cpSync(cs, core, {
      recursive: true,
      filter: file => !file.includes('/.git') && !file.includes('/obj/') && !file.includes('/bin/'),
    });
    fs.copyFileSync(checks, path.join(stage, 'Checks.cs'));
    const target = path.join(core, filename);
    const source = fs.readFileSync(target, 'utf8');
    assert.equal(source.split(find).length, 2, `expected one reviewed mutation site: ${name}`);
    fs.writeFileSync(target, source.replace(find, replace));
    const project = path.join(stage, 'Mutant.csproj');
    fs.writeFileSync(
      project,
      `<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><LangVersion>9.0</LangVersion><ImplicitUsings>disable</ImplicitUsings><Nullable>disable</Nullable><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup><ItemGroup><Compile Include="Core/*.cs"/><Compile Include="Checks.cs"/><PackageReference Include="Newtonsoft.Json" Version="13.0.3"/></ItemGroup></Project>`,
    );
    const compile = spawnSync(process.env.DOTNET, ['build', project, '-p:NuGetAudit=false', '-v:q'], {
      cwd: stage,
      encoding: 'utf8',
      timeout: 80000,
    });
    assert.equal(compile.status, 0, `mutant must compile: ${name}\n${compile.stdout}${compile.stderr}`);
    const outcome = spawnSync(process.env.DOTNET, ['run', '--no-build', '--project', project, '--', receipt], {
      cwd: stage,
      encoding: 'utf8',
      timeout: 25000,
    });
    assert.notEqual(outcome.status, 0, `compiled mutant escaped unchanged tests: ${name}`);
    assert.match(
      outcome.stdout + outcome.stderr,
      new RegExp(expected),
      `compiled mutant failed for unrelated reason: ${name}`,
    );
    console.log('caught compiled wrong variant: ' + name);
  }
  console.log('PASS compiled source-backed wrong variants=' + variants.length);
} finally {
  fs.rmSync(tmp, { recursive: true, force: true });
}
