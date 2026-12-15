const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { spawnSync, execFileSync } = require('node:child_process');
const root = path.resolve(__dirname, '../..');
const core = path.join(root, 'native/Unity/Assets/QUB3/Core');
const dotnet = process.env.DOTNET || 'dotnet';
const bridge = fs.readFileSync(path.join(core, 'ProposedMiningWorldBridge.cs'), 'utf8');
const adapter = fs.readFileSync(path.join(core, 'ProposedMiningFrameAdapter.cs'), 'utf8');
const original = name =>
  execFileSync(
    'git',
    ['-C', root, 'show', 'd7992d1ac6bb2bb026396bdd2795885ef6ebd03b:native/Unity/Assets/QUB3/Core/' + name],
    { encoding: 'utf8' },
  );
function mutation(source, oldText, newText) {
  assert.ok(source.includes(oldText), 'source changed; update the compiled mutation: ' + oldText);
  return source.replace(oldText, newText);
}
function instrument(text) {
  return mutation(
    mutation(
      text,
      'public sealed class MiningWorldCapture\n    {',
      'public sealed class MiningWorldCapture\n    {\n        public static long FullValidations;',
    ),
    'internal bool Validate(out string reason)\n        {',
    'internal bool Validate(out string reason)\n        {\n            FullValidations++;',
  );
}
test('original Haven actual Game/Core warm mining hotpath and compiled wrong variants', { timeout: 180000 }, () => {
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-mining-runtime-'));
  try {
    const S = require(path.join(root, 'shared.js'))(require('three'));
    const field = S.genField(S.SECTORS.haven.seed, S.SECTORS.haven);
    assert.equal(field.length, 100);
    const fixture = path.join(tmp, 'haven.json');
    fs.writeFileSync(
      fixture,
      JSON.stringify({
        start: S.sectorSpot('haven', 'hub').p,
        rocks: field.map(a => ({ id: a.id, p: a.c.toArray(), r: a.r, tint: a.tint, vox: Array.from(a.vox) })),
      }),
    );
    const parentSha = 'd7992d1ac6bb2bb026396bdd2795885ef6ebd03b';
    const oldCore = path.join(tmp, 'parent-core');
    fs.mkdirSync(oldCore);
    for (const file of execFileSync(
      'git',
      ['-C', root, 'ls-tree', '-r', '--name-only', parentSha, 'native/Unity/Assets/QUB3/Core/'],
      { encoding: 'utf8' },
    )
      .trim()
      .split('\n')
      .map(p => path.basename(p))
      .filter(p => p.endsWith('.cs'))) {
      fs.writeFileSync(
        path.join(oldCore, file),
        execFileSync('git', ['-C', root, 'show', `${parentSha}:native/Unity/Assets/QUB3/Core/${file}`]),
      );
    }
    function run(label, world, frame, baseline = false, worldModel, editsModel) {
      const dir = path.join(tmp, label);
      fs.mkdirSync(dir);
      fs.writeFileSync(path.join(dir, 'WorldBridge.cs'), instrument(world));
      fs.writeFileSync(path.join(dir, 'FrameAdapter.cs'), frame);
      const chosenCore = baseline ? oldCore : core;
      const files = fs
        .readdirSync(chosenCore)
        .filter(
          p =>
            p.endsWith('.cs') &&
            p !== 'ProposedMiningWorldBridge.cs' &&
            p !== 'ProposedMiningFrameAdapter.cs' &&
            p !== 'World.cs' &&
            p !== 'SectorVoxelEdits.cs',
        )
        .map(p => `<Compile Include="${path.join(chosenCore, p)}"/>`)
        .join('');
      fs.writeFileSync(
        path.join(dir, 'World.cs'),
        worldModel || fs.readFileSync(path.join(chosenCore, 'World.cs'), 'utf8'),
      );
      fs.writeFileSync(
        path.join(dir, 'Edits.cs'),
        editsModel || fs.readFileSync(path.join(chosenCore, 'SectorVoxelEdits.cs'), 'utf8'),
      );
      fs.writeFileSync(
        path.join(dir, 'Checks.csproj'),
        `<Project Sdk="Microsoft.NET.Sdk">
        <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><LangVersion>9.0</LangVersion>
        <Nullable>disable</Nullable><DefineConstants>DEVELOPMENT_BUILD;HOTPATH_PROFILE${baseline ? ';BASELINE' : ';WORLD_OWNED'}</DefineConstants>
        <EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup>
        <ItemGroup>${files}<Compile Include="WorldBridge.cs"/><Compile Include="FrameAdapter.cs"/><Compile Include="World.cs"/><Compile Include="Edits.cs"/>
        <Compile Include="${path.join(root, 'native/tests/MiningRuntimeHotpathChecks.cs')}"/>
        <PackageReference Include="Newtonsoft.Json" Version="13.0.3"/></ItemGroup></Project>`,
      );
      return spawnSync(dotnet, ['run', '--project', path.join(dir, 'Checks.csproj'), '-c', 'Release', '--', fixture], {
        cwd: dir,
        encoding: 'utf8',
        timeout: 35000,
      });
    }
    // Baseline shims model its actual Draw and HUD getter sequence; all Core files
    // under test are the exact parent versions, not a copied guessed algorithm.
    const oldFrame = mutation(
      mutation(
        original('ProposedMiningFrameAdapter.cs'),
        '        public MiningWhaleKnowledge WhaleKnowledge;',
        '        public MiningWhaleKnowledge WhaleKnowledge = MiningWhaleKnowledge.KnownNoActualView;',
      ),
      '        public int QueryCount { get; }',
      `
        public bool TryPresentationSnapshot(out MiningFrameStatus s,out MiningPresentationResult p)
        { s=MiningFrameStatus.Invalidated;p=null;
          if(!IsCurrent || Status==MiningFrameStatus.Invalidated || Status==MiningFrameStatus.Unknown) return false;
          s=Status;p=Presentation;return true; }
        public bool TryKnownReadout(out string text,out string color)
        { text=color=null;
          if(!IsCurrent || Status!=MiningFrameStatus.Known) return false;
          text=Presentation?.Readout;
          if(!IsCurrent || Status!=MiningFrameStatus.Known) return false;
          color=Presentation?.ReadoutColor;return true; }
        public int QueryCount { get; }`,
    );
    const old = run('parent', original('ProposedMiningWorldBridge.cs'), oldFrame, true);
    assert.equal(old.status, 0, old.stdout + old.stderr);
    assert.match(old.stdout, /PASS source\/Core mining runtime hotpath checks=/);
    const good = run('optimized', bridge, adapter);
    assert.equal(good.status, 0, good.stdout + good.stderr);
    assert.match(good.stdout, /PASS source\/Core mining runtime hotpath checks=77/);
    const stages = name => [...good.stdout.matchAll(new RegExp(name + ' fullScans=(\\d+)', 'g'))].map(m => +m[1]);
    assert.deepEqual(stages('Owned.frame'), [0, 0, 0]);
    assert.match(good.stdout, /Owned.liveBounds54k ms=[0-9.]+ alloc=\d+/);
    assert.deepEqual(stages('Frame.TryCapture'), [1, 1, 1, 1]);
    assert.deepEqual(stages('Observer.SameHaven.TryTake'), [1]);
    assert.deepEqual(stages('Observer.lease.IsCurrent'), [1]);
    assert.deepEqual(stages('Observer.Sample.TryTake'), [1]);
    assert.deepEqual(stages('Draw.snapshot'), [1, 1, 1, 1]);
    assert.deepEqual(stages('HUD.paired'), [1, 1, 1, 1]);
    assert.deepEqual(stages('Frame.Evaluate'), [3, 3, 3, 3]);
    assert.match(old.stdout, /HUD.paired fullScans=6/);
    assert.match(old.stdout, /Frame.Evaluate fullScans=3/);
    assert.match(old.stdout, /Core.ray\+map fullScans=2/);
    assert.match(good.stdout, /Core.ray\+map fullScans=1/);
    const wrong = [
      [
        'drop-strict-ABA-revision',
        mutation(
          bridge,
          'if (!ReferenceEquals(worldWitness, World.ChangeWitness)\n                || !ReferenceEquals(editWitness, World.Edits.ChangeWitness))',
          'if (false)',
        ),
      ],
      [
        'drop-owned-edit-witness',
        mutation(bridge, '|| !ReferenceEquals(editWitness, World.Edits.ChangeWitness)', '|| false'),
      ],
    ];
    const immutableBody = fs.readFileSync(path.join(core, 'World.cs'), 'utf8');
    const voxelEdits = fs.readFileSync(path.join(core, 'SectorVoxelEdits.cs'), 'utf8');
    const wrongModels = [
      [
        'drop-collision-view',
        mutation(
          immutableBody,
          'public bool Contains((int, int, int) cell) => values.Contains(cell);',
          'public bool Contains((int, int, int) cell) => false;',
        ),
        null,
      ],
      [
        'ignore-accepted-radius-edit',
        null,
        mutation(voxelEdits, 'if (mined.Contains(vi)) continue;', 'if (false) continue;'),
      ],
    ];
    for (const [label, worldModel, editsModel] of wrongModels) {
      const rejected = run(label, bridge, adapter, false, worldModel, editsModel);
      assert.equal(rejected.signal, null, label + ': timeout');
      assert.notEqual(rejected.status, 0, label + ': compiled wrong variant falsely accepted');
      assert.match(
        rejected.stdout + rejected.stderr,
        /Unhandled exception|System.Exception/,
        label + ': must compile then fail semantic check',
      );
    }
    for (const [label, variant] of wrong) {
      const rejected = run(label, variant, adapter);
      assert.equal(rejected.signal, null, label + ': timeout');
      assert.notEqual(rejected.status, 0, label + ': compiled wrong variant falsely accepted');
      assert.match(
        rejected.stdout + rejected.stderr,
        /Unhandled exception|System.Exception/,
        label + ': must compile then fail semantic check',
      );
    }
    const noSnapshotGuard = mutation(
      adapter,
      '            if (!IsCurrent) return false;',
      '            if (false) return false;',
    );
    const rejected = run('drop-frame-current', bridge, noSnapshotGuard);
    assert.notEqual(rejected.status, 0, 'wrong frame snapshot must fail');
    assert.match(rejected.stdout + rejected.stderr, /Unhandled exception|System.Exception/);
    console.log(
      'Owned production warm-frame/54k bounds results:\n' +
        good.stdout.match(/Owned\.(?:frame\.capture\+evaluate\+draw|frame fullScans|liveBounds54k)[^\n]*/g).join('\n'),
    );
    console.log(
      'Original full validation counts:\n' +
        old.stdout
          .match(/(?:Frame|Draw|HUD)[^\n]*fullScans=\d+/g)
          .slice(0, 5)
          .join('\n'),
    );
    console.log(
      'Optimized full validation counts:\n' +
        good.stdout
          .match(/(?:Frame|Draw|HUD)[^\n]*fullScans=\d+/g)
          .slice(0, 5)
          .join('\n'),
    );
    for (const [name, value] of [
      ['parent', old.stdout],
      ['optimized', good.stdout],
    ])
      console.log(
        name +
          ' warm third sample:\n' +
          value
            .match(/(?:Frame|Draw|HUD)\.[^\n]*(?:ms=|fullScans=)[^\n]*/g)
            .slice(-12)
            .join('\n'),
      );
  } finally {
    fs.rmSync(tmp, { recursive: true, force: true });
  }
});
