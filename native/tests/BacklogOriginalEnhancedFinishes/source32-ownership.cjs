'use strict';
// Source/API model and semantic mutants only. Actual Unity components and
// full mesh comparator are exercised by the new Editor integration (unrun).
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const root = path.resolve(__dirname, '../../..');
const read = p => fs.readFileSync(path.join(root, p), 'utf8');
const checker = read('native/Unity/Assets/QUB3/Editor/OriginalFinishIntegratedChecks.cs');
const integrated = read('native/Unity/Assets/QUB3/Editor/SectorActorIntegratedChecks.cs');
const game = read('native/Unity/Assets/QUB3/Core/Game.cs');
assert.match(game, /foreach \(JArray e in \(JArray\)m\["e"\]\)/, 'source Game accepts a JArray of JArray rows');
const envelope = integrated.slice(
  integrated.indexOf('static JObject EventEnvelope('),
  integrated.indexOf('public static void Run('),
);
assert.match(envelope, /\["e"\] = new JArray \{ row \}/, 'actual Editor helper uses nested collection initializer');
assert.throws(
  () => assert.match(envelope.replace('new JArray { row }', 'new JArray(row)'), /\["e"\] = new JArray \{ row \}/),
  /AssertionError/,
  'old copy-constructor mutant must not pass envelope source check',
);
assert.doesNotMatch(integrated, /new JArray\(new JArray\(/, 'none of the three flat copy constructors remains');
for (const kind of ['lo', 'livery', 'add'])
  assert.match(
    integrated,
    new RegExp(`game\\.Accept\\(EventEnvelope\\(game, new JArray\\("${kind}"`),
    'actual Editor fixture routes ' + kind + ' through the nested envelope',
  );
const owner = checker.slice(
  checker.indexOf('internal static OwnedOriginalFinishMesh CurrentOwner('),
  checker.indexOf('public static void OwnershipNegatives('),
);
function guards(src) {
  assert.match(src, /GetComponents<OwnedOriginalFinishMesh>\(\)/, 'enumerates all live and cleared components');
  assert.match(src, /if \(!owner\.Mesh\) continue/, 'retired/null marker ignored');
  assert.match(src, /Require\(owner\.Mesh == bodyMesh, "foreign live finish owner mesh"\)/);
  assert.match(src, /Require\(match == null, "duplicate live finish owner claims"\)/);
  assert.match(src, /Require\(match, "missing live finish owner"\)/);
}
guards(owner);
for (const altered of [
  owner.replace('GetComponents<OwnedOriginalFinishMesh>()', 'GetComponent<OwnedOriginalFinishMesh>()'),
  owner.replace('if (!owner.Mesh) continue;', 'if (owner.Mesh) continue;'),
  owner.replace('Require(owner.Mesh == bodyMesh, "foreign live finish owner mesh");', ''),
  owner.replace('Require(match == null, "duplicate live finish owner claims");', ''),
  owner.replace('Require(match, "missing live finish owner");', ''),
])
  assert.throws(() => guards(altered), /AssertionError/, 'owner-guard mutant refused');
assert.doesNotMatch(
  checker + integrated,
  /GetComponent<OwnedOriginalFinishMesh>\(\)/,
  'no first-retained-marker lookup remains',
);
assert.match(
  checker,
  /CurrentOwner\(actor\.Model, body\.sharedMesh\);[\s\S]*?Compare\(body\.sharedMesh, original, loadout, stage\)/,
  'marker cannot skip full source mesh comparator',
);
assert.match(
  integrated,
  /OriginalFinishIntegratedChecks\.CurrentOwner\(actors\[42\]\.Model/,
  'cloaked lifetime checks the same live owner helper',
);
assert.match(checker, /Reject\(\(\) => Check\(actor, expected, 0, true\), "missing live finish owner"\)/);
assert.match(checker, /Reject\(\(\) => Check\(actor, expected, 0, true\), "duplicate live finish owner claims"\)/);
assert.match(checker, /Reject\(\(\) => Check\(actor, expected, 0, true\), "foreign live finish owner mesh"\)/);
const bodyMesh = {},
  cleared = { Mesh: null },
  live = { Mesh: bodyMesh };
function resolve(owners, mesh) {
  let found = null;
  for (const candidate of owners) {
    if (!candidate.Mesh) continue;
    if (candidate.Mesh !== mesh) throw Error('foreign live finish owner mesh');
    if (found) throw Error('duplicate live finish owner claims');
    found = candidate;
  }
  if (!found) throw Error('missing live finish owner');
  return found;
}
assert.equal(resolve([cleared, live], bodyMesh), live, 'detail rebuild keeps old cleared marker');
assert.equal(resolve([cleared, cleared, live], bodyMesh), live, 'multiple retired markers not admitted');
assert.throws(() => resolve([cleared], bodyMesh), /missing live/);
assert.throws(() => resolve([live, { Mesh: bodyMesh }], bodyMesh), /duplicate live/);
assert.throws(() => resolve([cleared, live, { Mesh: {} }], bodyMesh), /foreign live/);
assert.notEqual([cleared, live][0], live, 'GetComponent(first) would pick the wrong marker');
console.log(
  'PASS source32 ownership counterexample: cleared-first/live-later resolves; zero/duplicate/foreign rejected, five source-guard mutants refused; Unity Editor unrun.',
);
