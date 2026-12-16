'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { spawnSync } = require('node:child_process');

test(
  'ration/menu harness needs no Git history and rejects receiver drift before compilation',
  { timeout: 120000 },
  t => {
    const root = path.resolve(__dirname, '../..');
    const copy = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-ration-portability-'));
    t.after(() => fs.rmSync(copy, { recursive: true, force: true }));
    const game = 'native/Unity/Assets/QUB3/Core/Game.cs';
    for (const file of [
      game,
      'native/Unity/Assets/QUB3/Runtime/NativeApp.FlightDeck.cs',
      'native/Unity/Assets/QUB3/Runtime/StationUIDeck.cs',
      'native/Unity/Assets/QUB3/Runtime/NativeApp.cs',
      'mmo/bio.js',
      'mmo/loot.js',
      'mmo/progression.js',
      'native-protocol.cjs',
      'shared.js',
      'tests/RationMenuChecks/run.cjs',
      'tests/RationMenuChecks/Program.cs',
      'tests/RationMenuChecks/RationMenuChecks.csproj',
    ]) {
      const dest = path.join(copy, file);
      fs.mkdirSync(path.dirname(dest), { recursive: true });
      fs.copyFileSync(path.join(root, file), dest);
    }
    // Share dependencies only; do not copy or expose a Git directory/object store.
    fs.symlinkSync(path.join(root, 'node_modules'), path.join(copy, 'node_modules'), 'junction');
    for (let p = copy; ; p = path.dirname(p)) {
      assert.equal(fs.existsSync(path.join(p, '.git')), false, 'fixture must have no Git ancestor');
      if (p === path.dirname(p)) break;
    }
    const run = env =>
      spawnSync(process.execPath, ['tests/RationMenuChecks/run.cjs'], {
        cwd: copy,
        encoding: 'utf8',
        timeout: 110000,
        env: { ...process.env, ...env },
      });
    const result = run({});
    assert.equal(result.status, 0, result.stdout + result.stderr);
    assert.match(result.stdout, /PASS 232 ration\/menu host checks/);
    assert.equal((result.stdout.match(/PASS rejected/g) || []).length, 3, result.stdout);
    const source = fs.readFileSync(path.join(copy, game), 'utf8');
    assert(source.includes('BioNoticeUntil = now + 4.5;'));
    fs.writeFileSync(
      path.join(copy, game),
      source.replace('BioNoticeUntil = now + 4.5;', 'BioNoticeUntil = now + 4.6;'),
    );
    const drift = run({ DOTNET: path.join(copy, 'must-not-compile') });
    assert.notEqual(drift.status, 0);
    assert.match(drift.stderr, /bio_state receiver drift from retained v32.4 4fadd40b/);
    assert.equal(drift.stdout.includes('PASS'), false);
  },
);
