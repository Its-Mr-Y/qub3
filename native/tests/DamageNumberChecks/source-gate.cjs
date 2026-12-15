'use strict';
const fs = require('node:fs'),
  path = require('node:path'),
  assert = require('node:assert/strict'),
  crypto = require('node:crypto');
const { execFileSync } = require('node:child_process');
const root = path.resolve(__dirname, '../../..');
const oracle = JSON.parse(fs.readFileSync(process.argv[2], 'utf8'));
const browser = fs.readFileSync(path.join(root, 'public/_partB.js'));
const shared = fs.readFileSync(path.join(root, 'shared.js'));
const sha = x => crypto.createHash('sha256').update(x).digest('hex');
assert.equal(oracle.hashes.browser, sha(browser), 'source browser oracle differs from actual source');
assert.equal(oracle.hashes.shared, sha(shared), 'source damage mix differs from actual shared rules');
const game = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Core/Game.cs'), 'utf8');
const leaf = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Core/DamageNumberPresentation.cs'), 'utf8');
const view = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeDamageNumbers.cs'), 'utf8');
const base = execFileSync(
  'git',
  ['show', '52422bbbb0a5849dd49ef1432881311d70024721:native/Unity/Assets/QUB3/Core/Game.cs'],
  { cwd: root, encoding: 'utf8' },
);
assert(!base.includes('DamageNumbers'), 'parent must lack this shipping presentation (no stale pass)');
assert(game.includes('DamageNumbers.Accept(this, m, e, now)'));
assert(game.includes('DamageNumbers.Prune(this, now)'));
for (const key of ['ResetConnection(int generation)', 'case "match":', 'case "left":', 'case "end":'])
  assert(game.includes(key));
for (const key of [
  'Alpha(double age)',
  'CoalesceSeconds = .3',
  'LifeSeconds = 1.2',
  'FloatPixelsPerSecond = 40',
  'JitterMeters = 3',
  'WeakColor = 0x93a1ad',
  'wireMid != game.MatchMid',
  'g.IsAdmittedOwnActor(owner)',
  'n.TargetSpawn == n.Target.ScopeSpawn && ScopeCurrent(g, n.Owner, n.Target)',
  'target.SnapshotFlags.HasValue && (target.SnapshotFlags.Value & 1) != 0',
])
  assert(leaf.includes(key));
assert(view.includes('RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)'));
assert(view.includes('app.View.TryHudFrame(game, out _)'));
assert(!/\b(?:game|g)\.(?:Step|Send|SelectTarget|Fire)\s*\(/.test(leaf + view), 'no gameplay action from credited UI');
console.log(
  'PASS exact original browser/shared hashes, missing parent UI negative, admitted Game seam and bounded read-only Runtime leaf; no player',
);
