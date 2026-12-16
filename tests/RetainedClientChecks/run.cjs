'use strict';
// Public game source only. No Git access, account server, socket or Unity/player.
const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const { spawnSync } = require('node:child_process');
const assert = require('node:assert/strict');
const { manifest, stage, sha } = require('./source.cjs');
const root = path.resolve(__dirname, '../..');
const N = require(path.join(root, 'native-protocol.cjs'));
const BIO = require(path.join(root, 'mmo/bio.js'));
const out = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-retained-client-'));
const xml = s => s.replaceAll('&', '&amp;').replaceAll('<', '&lt;').replaceAll('"', '&quot;');
function run(command, args, options = {}) {
  const p = spawnSync(command, args, {
    cwd: out,
    encoding: 'utf8',
    timeout: 120000,
    maxBuffer: 8 * 1024 * 1024,
    ...options,
  });
  if (p.status !== 0) throw Error(command + ' ' + args.join(' ') + '\n' + p.stdout + '\n' + p.stderr);
  return p.stdout;
}
function admissionFunction() {
  const source = fs.readFileSync(path.join(root, 'server.js'), 'utf8');
  const start = source.indexOf('async function hello(c, m) {'),
    end = source.indexOf('  let sid = null,', start);
  assert(start >= 0 && end > start);
  return new Function(
    'NATIVE',
    'fs',
    'process',
    'refuse',
    source.slice(start, end) + '\nreturn "accepted";\n}\nreturn hello;',
  );
}
async function admission(hello, options = {}) {
  const { windows = 'v32.5', mac = 'v32.4', override = '', auth = true } = options;
  const readFileSync = file => {
    const value = file.endsWith('/mac-latest.yml') ? mac : windows;
    if (value === null) throw Error('synthetic feed absent');
    return 'version: ' + value + '\n';
  };
  const call = admissionFunction()(
    N,
    { readFileSync },
    { env: { QUB3_NATIVE: '1', QUB3_MIN_CLIENT_VERSION: override } },
    (_c, _m, _ban, kind) => kind,
  );
  const c = { acct: auth };
  const result = await call(c, hello);
  return { result, protocol: c.native };
}
function build(version) {
  const dir = path.join(out, version),
    core = path.join(dir, 'Core');
  fs.mkdirSync(dir, { recursive: true });
  stage(root, core, version === 'current');
  const session = fs.readFileSync(path.join(core, 'Session.cs'), 'utf8');
  const start = session.indexOf('                    var hello = new JObject'),
    end = session.indexOf('                    await SteamHello.WaitReady', start);
  assert(start >= 0 && end > start, 'actual Session hello initializer');
  fs.writeFileSync(
    path.join(dir, 'HelloBuilder.cs'),
    'using Newtonsoft.Json.Linq; using Qub3.Native; static class HelloBuilder { public static JObject Build(Session session) { int HelloMinor=session.HelloMinor; bool OfferCorrelation=session.OfferCorrelation;\n' +
      session.slice(start, end) +
      '\nreturn hello; } }',
  );
  const menu = manifest.menuLookups
    .map((entry, i) => {
      assert.equal(sha(entry.statement), entry.statementSha256, 'retained menu statement receipt');
      return (
        'public static string ' +
        (i === 0 ? 'Flight' : 'Deck') +
        '(Game game) { ' +
        entry.statement +
        ' return ' +
        entry.variable +
        '; }'
      );
    })
    .join('\n');
  fs.writeFileSync(
    path.join(dir, 'RetainedMenuLookup.cs'),
    'using Qub3.Native; static class RetainedMenuLookup { ' + menu + ' }',
  );
  const sources = [
    'native/tests/CurrentParityChecks.cs',
    'native/tests/CurrentFixtureReceipt.cs',
    'native/tests/SectorMovementChecks.cs',
    'native/tests/SectorCollisionChecks.cs',
    'native/tests/StationChecks.cs',
    'native/tests/AdversarialChecks.cs',
    'tests/SkillFlightChecks/Program.cs',
    'tests/RetainedClientChecks/RetainedProbe.cs',
  ];
  const project =
    '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><LangVersion>9.0</LangVersion><EnableDefaultCompileItems>false</EnableDefaultCompileItems><StartupObject>RetainedProbe</StartupObject><DefineConstants>SECTOR_COLLISION_WORLD_MINE</DefineConstants></PropertyGroup><ItemGroup><Compile Include="Core/*.cs"/><Compile Include="HelloBuilder.cs"/><Compile Include="RetainedMenuLookup.cs"/>' +
    sources.map(file => '<Compile Include="' + xml(path.join(root, file)) + '"/>').join('') +
    '<PackageReference Include="Newtonsoft.Json" Version="13.0.3"/></ItemGroup></Project>';
  const file = path.join(dir, 'Checks.csproj');
  fs.writeFileSync(file, project);
  process.stdout.write(run('dotnet', ['build', file, '--nologo', '-v:q']));
  const dll = path.join(dir, 'bin/Debug/net8.0/Checks.dll'),
    hellos = path.join(dir, 'hello.json');
  run('dotnet', [dll, 'hello', hellos]);
  return { dir, dll, hellos: JSON.parse(fs.readFileSync(hellos, 'utf8')) };
}
async function validate(version) {
  const compiled = build(version),
    welcomes = [];
  const presentation = JSON.parse(run('dotnet', [compiled.dll, 'presentation']));
  console.log('OBSERVED ' + version + ' gravlab label: ' + JSON.stringify(presentation));
  const expectedVersion = version === 'retained' ? 'v32.4' : 'v32.5';
  let admissions = 0,
    negative = 0;
  for (const row of compiled.hellos) {
    assert.equal(row.hello.clientVersion, expectedVersion, 'exact emitted patch version');
    assert.equal(row.hello.protocol.minor, row.trial ? 13 : row.minor, 'actual Session minor');
    const accepted = await admission(row.hello);
    assert.equal(accepted.result, 'accepted', version + ' ordinary connection admission');
    admissions++;
    assert.equal(accepted.protocol.minor, row.trial ? 13 : row.minor);
    assert.equal(accepted.protocol.features.includes('station-correlation'), row.minor === 12);
    welcomes.push({
      minor: row.minor,
      trial: row.trial,
      welcome: {
        t: 'welcome',
        pid: 'synthetic-retained-compatibility',
        protocol: accepted.protocol,
        chatDisabled: false,
        prof: {
          callsign: 'Synthetic Compatibility',
          cargo: {},
          vault: {},
          credits: 0,
          tradeSeq: 0,
          lo: { hull: 'fighter' },
        },
      },
    });
    for (const [options, kind] of [
      [{ auth: false }, 'signin'],
      [{ override: 'v32.6' }, 'update'],
    ]) {
      assert.equal((await admission(row.hello, options)).result, kind);
      negative++;
    }
    assert.equal((await admission({ ...row.hello, protocol: { ...row.hello.protocol, major: 2 } })).result, 'protocol');
    negative++;
    if (version === 'retained')
      for (const mac of [null, '', 'v32.3', 'v32.5', 'v32.4-dev']) {
        assert.equal((await admission(row.hello, { mac })).result, 'update');
        negative++;
      }
  }
  for (const bad of ['', undefined, 324, 'v32.3', 'v32.40', 'v32.6', 'v32.4-dev']) {
    assert.equal((await admission({ ...compiled.hellos[0].hello, clientVersion: bad })).result, 'update');
    negative++;
  }
  assert.equal((await admission(compiled.hellos[0].hello, { windows: null, mac: null })).result, 'accepted');
  const now = Date.now(),
    protocol = N.negotiate({ name: N.NAME, major: 1, minor: 13 }, true).protocol;
  function bio(kind) {
    const p = { bio: { seeded: true }, vault: {}, skills: {} };
    if (kind === 'inactive') p.bio.buff = null;
    if (kind === 'active' || kind === 'expired')
      p.bio.buff = {
        id: 'food_cryo_broth',
        name: 'Cryomoss Bastion Broth',
        stat: 'def',
        mult: 1.12,
        label: '+12%',
        expiresAt: now + (kind === 'active' ? 60000 : -1),
      };
    const source = BIO.buildBioSnapshot(p, { FISH_KEYS: [], levelOf: () => 1 }, now),
      wire = N.bioPublication(protocol, source);
    if (kind !== 'active') {
      assert.equal(source.buff, null);
      assert.equal(Object.hasOwn(wire, 'buff'), false);
    } else assert.equal(wire.buff.name, 'Cryomoss Bastion Broth');
    if (kind !== 'active') assert.notEqual(source, wire, 'native null adaptation detached');
    else assert.equal(source, wire, 'active publication stays exact');
    return wire;
  }
  const fixture = path.join(compiled.dir, 'protocol.json');
  fs.writeFileSync(
    fixture,
    JSON.stringify({ welcomes, bio: { active: bio('active'), inactive: ['missing', 'inactive', 'expired'].map(bio) } }),
  );
  console.log(
    `PASS ${expectedVersion} actual Session hello -> current hello gate: ${admissions} admitted / ${negative} negative controls; synthetic feeds/account-presence only`,
  );
  const result = run('dotnet', [compiled.dll, 'all', root, fixture, version]);
  // Keep per-case results readable without hiding nonzero failures above.
  process.stdout.write(
    result
      .split('\n')
      .filter(line => !/^PASS (deterministic replay|future ack)/.test(line))
      .join('\n'),
  );
  console.log(
    `PASS ${expectedVersion} full Core compiled and executed from ${version === 'retained' ? manifest.retainedPublicSource : 'current checked-out source'}; no socket/player/Unity claim`,
  );
}
(async () => {
  try {
    const fitOracle = run(process.execPath, [path.join(root, 'tests/FitChecks/tools/fit-profile-oracle.cjs')], {
      cwd: root,
      env: { ...process.env, C: root },
    });
    assert.match(
      fitOracle,
      /PASS 80 current compiled CRAFT labels and slots/,
      'current fitted-label source oracle is mandatory',
    );
    process.stdout.write(fitOracle);
    await validate('retained');
    await validate('current');
    console.log(
      `PASS portable retained compatibility: ${manifest.core.length} complete retained source receipts; 159 baseline-identical files + 5 original reverse deltas + separate integrated label delta; no Git object dependency`,
    );
  } finally {
    fs.rmSync(out, { recursive: true, force: true });
  }
})().catch(error => {
  console.error(error.stack);
  process.exitCode = 1;
});
