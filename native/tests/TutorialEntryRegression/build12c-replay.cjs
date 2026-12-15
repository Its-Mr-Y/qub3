'use strict';
// Frozen actual build12c observations + exact old/current observer source. This
// does not run Unity, a fixture, browser input, accounts or network commands.
const assert = require('node:assert/strict');
const { execFileSync } = require('node:child_process');
const { readFileSync } = require('node:fs');
const { join, resolve } = require('node:path');
const root = resolve(__dirname, '../../..');
const evidence = require('./build12c-redacted-hub.json');
const observer = readFileSync(join(root, 'native/Unity/Assets/QUB3/Runtime/NativeTutorialSmoke.cs'), 'utf8');
const world = readFileSync(join(root, 'native/Unity/Assets/QUB3/Core/World.cs'), 'utf8');
const shared = readFileSync(join(root, 'shared.js'), 'utf8');
const browser = readFileSync(join(root, 'public/_partB.js'), 'utf8');
const old = execFileSync(
  'git',
  ['-C', root, 'show', `${evidence.source_build_commit}:native/Unity/Assets/QUB3/Runtime/NativeTutorialSmoke.cs`],
  { encoding: 'utf8' },
);
const predicate = code => {
  const start = code.indexOf('bool WorldReady(Game g) =>');
  assert(start !== -1, 'real tutorial observer must retain its admission predicate');
  return code.slice(start, code.indexOf(';', start));
};
assert.match(
  predicate(old),
  /g\.World\.Edits\.FieldCount > 0/,
  'actual frozen observer refused original zero-field Hub/lesson',
);
assert.doesNotMatch(
  predicate(observer),
  /FieldCount\s*>\s*0/,
  'the already-committed b82d070 correction must remain in the real observer',
);
for (const guard of [
  'g.Session.RequestedMinor == 12',
  'g.Session.Connected',
  'g.Playing',
  'g.LocalAlive',
  'app.FlightControlsReady',
  'g.World.Ready',
  'g.World.StrictSector',
  'g.World.DeclaredBodyCount == g.World.Bodies.Count',
  'app.View.VisualReady',
  'app.View.InitialGeometryCompleted == app.View.InitialGeometryTotal',
  'Own(g)',
])
  assert(predicate(observer).includes(guard), `source admission guard lost: ${guard}`);
assert.match(shared, /hub: \{[\s\S]*?n: 0,/);
assert.match(shared, /function genField\(seed, cfg\) \{[\s\S]*?if \(!cfg\.n\) return \[\];/);
assert.match(world, /if \(body\.SourceKind == "asteroid"\)[\s\S]*?body\.Field = body\.RegisterField/);
assert.match(browser, /\/\/ Enter the Hub automatically; the optional tutorial never blocks flight\./);
const rows = evidence.sampled_actual_player_rows;
assert.equal(evidence.recorded_observation_count, 127);
assert.equal(evidence.recorded_reason, 'original-hub-self-world-ack-unavailable');
assert.deepEqual(evidence.recorded_checks, [
  'awake-admitted-without-session',
  'post-start-exact-loopback-protocol12-ordinary-fixture-sign-in',
]);
const settled = rows.slice(2);
assert.equal(settled.length, 2);
for (const frame of settled) {
  assert.equal(frame.phase, 'Hub');
  assert.equal(frame.generation, frame.sessionGeneration);
  assert.equal(frame.requestedMinor, 12);
  assert.equal(frame.sector, 'hub');
  assert.equal(frame.welcomed, true);
  assert.equal(frame.strictWorld, true);
  assert.equal(frame.worldReady, true);
  assert.equal(frame.selfCurrent, true);
  assert.equal(frame.visualReady, true);
  assert(frame.ack > 0 && frame.ack <= frame.sequence);
  assert.equal(frame.lessonStep, -1, 'no lesson ever accepted in historical run');
}
assert.equal(evidence.recorded_menu_start_pointer_attempted, false);
assert.equal(evidence.recorded_start_coordinate_supplied, false);
assert.match(
  observer,
  /Need\(clickX > 0 && clickY > 0/,
  'subsequent menu click still requires manually reviewed coordinates',
);
assert.match(observer, /Need\(finishX > 0 && finishY > 0/, 'no fabricated lesson finish or player replay');
console.log(
  'PASS recorded build12c ACK/current Hub failed old zero-field gate; ' +
    'existing b82d070 guard retains all scope/readiness checks; no player replay claimed',
);
