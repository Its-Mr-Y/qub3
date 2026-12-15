'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const root = path.resolve(__dirname, '../../..');
const read = name => fs.readFileSync(path.join(root, name), 'utf8');
const observer = read('native/Unity/Assets/QUB3/Runtime/NativeTutorialSmoke.cs');
const game = read('native/Unity/Assets/QUB3/Core/Game.cs');
const world = read('native/Unity/Assets/QUB3/Core/World.cs');
const source = read('server.js');
const shared = read('shared.js');
const native = read('native-protocol.cjs');
test('original Hub has zero asteroid fields but still exports real bodies and voxels', () => {
  assert.match(shared, /hub: \{[\s\S]*?n: 0,/);
  assert.match(shared, /function genField\(seed, cfg\) \{[\s\S]*?if \(!cfg\.n\) return \[\];/);
  assert.match(
    source,
    /this\.field = S\.genField\(cfg\.seed, cfg\);[\s\S]*?this\.rocks = this\.field\.concat\(this\.hulks, cfg\.station \? S\.hubBodies\(\) : \[\]\);/,
  );
  assert.match(native, /bodyCount: M\.rocks\.length/);
  assert.match(world, /if \(body\.SourceKind == "asteroid"\)/);
});
test('strict world readiness never treats nonempty asteroid fields as a Hub/lesson admission token', () => {
  const gate = observer.match(/bool WorldReady\(Game g\) =>([\s\S]*?);\s*\/\/ Passive diagnostics only;/)?.[1];
  assert.ok(gate, 'actual runtime readiness predicate must remain testable');
  assert.doesNotMatch(gate, /FieldCount\s*>\s*0/);
  for (const fragment of [
    'g.Session.RequestedMinor == 12',
    'g.Session.Connected',
    'g.Playing',
    'g.LocalAlive',
    'app.FlightControlsReady',
    'g.World.Ready',
    'g.World.StrictSector',
    'g.World.DeclaredBodyCount == g.World.Bodies.Count',
    'app.View.InitialGeometryCompleted == app.View.InitialGeometryTotal',
    'Own(g)',
  ])
    assert.ok(gate.includes(fragment), `missing scope/readiness guard: ${fragment}`);
  assert.match(observer, /bool Hub\(Game g\) => WorldReady\(g\) && g\.Sector == "hub" && !g\.World\.AllowTutorial/);
  assert.match(observer, /bool Tut\(Game g\) => WorldReady\(g\) && g\.Sector == "tut" && g\.World\.AllowTutorial/);
  assert.match(observer, /\["editFields"\] = g\.World\.Edits\.FieldCount/);
  assert.match(observer, /\["hubReadinessIssue"\] = HubReadinessIssue\(g\)/);
  assert.match(observer, /"original-hub-self-world-ack-unavailable:" \+ HubReadinessIssue\(g\)/);
  assert.match(game, /\(Sector != "hub" && World\.Edits\.FieldCount == 0\)/);
});
test('observer retains ordinary UI click, fresh profile and no fake completion', () => {
  assert.doesNotMatch(
    observer,
    /\b(?:app|g|game|session)\.(?:StartTutorial|FinishTutorial|SkipTutorial|Send|Step|Pump)\s*\(/,
  );
  assert.match(observer, /Need\(clickX > 0 && clickY > 0/);
  assert.match(observer, /Need\(finishX > 0 && finishY > 0/);
  assert.match(observer, /guide\["tutDone"\]/);
  assert.match(observer, /g\.Tutorial\.AcceptedDone/);
});
