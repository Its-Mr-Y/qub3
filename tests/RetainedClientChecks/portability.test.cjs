'use strict';
const { test } = require('node:test');
const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const assert = require('node:assert/strict');
const { spawnSync } = require('node:child_process');

test(
  'retained full-Core compatibility works without Git and fails closed on source or delta drift',
  { timeout: 120000 },
  t => {
    const root = path.resolve(__dirname, '../..');
    const copy = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-retained-portable-'));
    t.after(() => fs.rmSync(copy, { recursive: true, force: true }));
    const files = [
      'server.js',
      'progression.js',
      'native/Unity/Assets/Resources/service-catalog.json',
      'native/fixtures/fit-profile.json',
      'tests/FitChecks/tools/fit-profile-oracle.cjs',
      'native-protocol.cjs',
      'shared.js',
      'public/_partB.js',
      'mmo/bio.js',
      'mmo/loot.js',
      'mmo/progression.js',
      'native/tests/CurrentParityChecks.cs',
      'native/tests/CurrentFixtureReceipt.cs',
      'native/tests/SectorMovementChecks.cs',
      'native/tests/SectorCollisionChecks.cs',
      'native/tests/StationChecks.cs',
      'native/tests/AdversarialChecks.cs',
      'tests/SkillFlightChecks/Program.cs',
    ];
    for (const file of files) {
      const dest = path.join(copy, file);
      fs.mkdirSync(path.dirname(dest), { recursive: true });
      fs.copyFileSync(path.join(root, file), dest);
    }
    fs.cpSync(path.join(root, 'tests/RetainedClientChecks'), path.join(copy, 'tests/RetainedClientChecks'), {
      recursive: true,
    });
    const core = 'native/Unity/Assets/QUB3/Core';
    fs.cpSync(path.join(root, core), path.join(copy, core), {
      recursive: true,
      filter: file => fs.statSync(file).isDirectory() || file.endsWith('.cs'),
    });
    const fixtures = path.join(copy, 'native/fixtures');
    fs.mkdirSync(fixtures, { recursive: true });
    for (const name of fs.readdirSync(path.join(root, 'native/fixtures')).filter(name => name.endsWith('-v325.json')))
      fs.copyFileSync(path.join(root, 'native/fixtures', name), path.join(fixtures, name));
    fs.symlinkSync(
      path.join(root, 'node_modules'),
      path.join(copy, 'node_modules'),
      process.platform === 'win32' ? 'junction' : 'dir',
    );
    for (let p = copy; ; p = path.dirname(p)) {
      assert.equal(fs.existsSync(path.join(p, '.git')), false, 'no Git ancestor allowed');
      if (p === path.dirname(p)) break;
    }
    const run = spawnSync(process.execPath, ['tests/RetainedClientChecks/run.cjs'], {
      cwd: copy,
      encoding: 'utf8',
      timeout: 100000,
      maxBuffer: 8 * 1024 * 1024,
    });
    assert.equal(run.status, 0, run.stdout + run.stderr);
    assert.match(run.stdout, /PASS v32\.4 actual Session hello -> current hello gate: 12 admitted/);
    assert.match(run.stdout, /PASS v32\.5 actual Session hello -> current hello gate: 12 admitted/);
    assert.equal((run.stdout.match(/717 assertions/g) || []).length, 2, 'both actual Core versions exercised');
    assert.match(
      run.stdout,
      /159 baseline-identical files \+ 5 original reverse deltas \+ separate integrated label delta; no Git object dependency/,
    );
    assert.match(run.stdout, /PASS 80 current compiled CRAFT labels and slots/);
    assert.equal(
      (run.stdout.match(/25 label outcomes \/ 25 wrong-slot controls/g) || []).length,
      2,
      'both current and retained require every reviewed wrong-slot control',
    );
    const { stage, manifest, integrated, sha } = require(path.join(copy, 'tests/RetainedClientChecks/source.cjs'));
    const probe = path.join(copy, core, 'Flight.cs'),
      source = fs.readFileSync(probe);
    fs.writeFileSync(probe, Buffer.concat([source, Buffer.from('\n// changed physics\n')]));
    assert.throws(() => stage(copy, path.join(copy, 'rejected-physics')), /Flight.cs current preimage drift/);
    fs.writeFileSync(probe, source);
    const changed = path.join(copy, core, 'Session.cs'),
      session = fs.readFileSync(changed);
    fs.writeFileSync(changed, Buffer.concat([session, Buffer.from('\n// changed transport\n')]));
    assert.throws(() => stage(copy, path.join(copy, 'rejected-transport')), /Session.cs current preimage drift/);
    fs.writeFileSync(changed, session);
    const historicalManifest = fs.readFileSync(path.join(copy, 'tests/RetainedClientChecks/source-manifest.json'));
    assert.equal(
      sha(historicalManifest),
      'fb810403a4130fbebe35bb4c750c8086de41d286aeb76991067be9d6c5a0e013',
      'original manifest stays byte-identical',
    );
    const originalLabels = manifest.core.find(row => row.name === 'VerifiedFitCatalog.cs');
    const released = path.join(copy, 'verified-released-Core');
    stage(copy, released);
    for (const row of manifest.core)
      assert.equal(
        sha(fs.readFileSync(path.join(released, row.name))),
        row.retainedSha256,
        'unchanged complete released identity: ' + row.name,
      );
    const releasedLabels = fs.readFileSync(path.join(released, 'VerifiedFitCatalog.cs'), 'utf8');
    assert.equal(sha(releasedLabels), originalLabels.retainedSha256, 'full released label file, not a partial table');
    for (const label of integrated.preimages[0].addedDisplayLabels)
      assert.equal(
        releasedLabels.includes('"' + label.id + '"'),
        false,
        'released table must not acquire integrated labels',
      );
    const table = path.join(copy, core, 'VerifiedFitCatalog.cs'),
      tableBytes = fs.readFileSync(table),
      tableText = tableBytes.toString('utf8');
    for (const mutated of [
      tableText.replace('"Scatter Flak Mk I"', '"Unreviewed Label"'),
      tableText.replace('CraftLabel("Scatter Flak Mk I", "gun")', 'CraftLabel("Scatter Flak Mk I", "tool")'),
      tableText.replace('Hash records the historical snapshot', 'Unreviewed comment records the historical snapshot'),
      tableText.replace(/^.*"pmort5".*\n/m, ''),
    ]) {
      assert.notEqual(mutated, tableText, 'negative control seam exists');
      fs.writeFileSync(table, mutated);
      assert.throws(
        () => stage(copy, path.join(copy, 'rejected-integrated-table')),
        /VerifiedFitCatalog.cs integrated current preimage drift/,
      );
      fs.writeFileSync(table, tableBytes);
    }
    const extra = path.join(copy, core, 'Unreviewed.cs');
    fs.writeFileSync(extra, '// extra Core file');
    assert.throws(() => stage(copy, path.join(copy, 'rejected-inventory')), /complete reviewed Core inventory/);
    fs.unlinkSync(extra);
    const deltaName = integrated.preimages[0].reverseDeltaSha256 + '.json';
    const integratedDelta = path.join(copy, 'tests/RetainedClientChecks/integrated-patches', deltaName),
      deltaBytes = fs.readFileSync(integratedDelta);
    fs.appendFileSync(integratedDelta, ' ');
    assert.throws(
      () => stage(copy, path.join(copy, 'rejected-integrated-delta')),
      /integrated reverse-delta content address/,
    );
    fs.writeFileSync(integratedDelta, deltaBytes);
    const entry = manifest.core.find(row => row.patchSha256);
    const delta = path.join(copy, 'tests/RetainedClientChecks/patches', entry.patchSha256 + '.json');
    fs.appendFileSync(delta, ' ');
    assert.throws(() => stage(copy, path.join(copy, 'rejected-delta')), /reverse-delta content address/);
  },
);
