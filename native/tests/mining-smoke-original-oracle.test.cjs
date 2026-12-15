const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const root = path.resolve(__dirname, '../..');
const S = require(path.join(root, 'shared.js'))(require('three'));
const server = fs.readFileSync(path.join(root, 'server.js'), 'utf8');
const smoke = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeMiningSmoke.cs'), 'utf8');
const host = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeApp.cs'), 'utf8');
const gate = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Core/MiningSmokeAdmission.cs'), 'utf8');
const planner = fs.readFileSync(
  path.join(root, 'native/Unity/Assets/QUB3/Core/NativeMiningApproachPlanner.cs'),
  'utf8',
);
function contract(o = smoke, h = host, a = gate, p = planner) {
  assert.match(o, /^#if DEVELOPMENT_BUILD \|\| UNITY_EDITOR/);
  assert.match(h, /mining \|= Flag\("--native-mining-smoke"\);[\s\S]*?nativeMiningRequested = launch\.Mining;/);
  assert.match(h, /if \(miningSmoke && enabled\)\s*cmd = miningSmoke\.Drive\(cmd\);/);
  assert.match(h, /public void ReconnectForMiningSmoke\(\)[\s\S]*?Reconnect\(\);/);
  assert.match(o, /InputSystem\.QueueStateEvent\(mouse, pointer\);/);
  assert.match(o, /return NativeSectorSmoke\.Steer\(command, g\.Predictor\.State, route\[waypoint\]\);/);
  assert.match(o, /NativeMiningApproachPlanner\.TryStart\(g\.World/);
  assert.match(p, /b\.SourceKind == "asteroid" \? LiveRadius\(b\.Field\) : b\.Radius/);
  assert.doesNotMatch(o, /\b(?:game|g|app\.CurrentGame|subscribed)\.(?:Step|Flush|Pump|Receive|Send|Mine)\(/);
  assert.match(o, /if \(phase == Phase\.Hold && subscribed == app\.CurrentGame/);
  assert.match(o, /if \(removed\) edited = true;/);
  assert.match(o, /edited = false; vrSeen = true;/);
  assert.match(o, /!edited \|\| !inventory \|\| g\.Predictor\.LastAck < firingSequence/);
  assert.match(o, /ray\.Hit\.SourceOrdinal == ordinal && ray\.Hit\.Ore == 0/);
  assert.match(o, /Time\.frameCount > captureFrame/);
  assert.match(o, /g\.PilotId == pilot && g\.Generation == g\.Session\.Generation/);
  assert.match(a, /g\.Session\.RequestedMinor != 7[\s\S]*?!g\.MiningInputAllowed/);
  assert.doesNotMatch(a, /FishingScopeCurrent\(/, 'Hub mining must NOT inherit fishing scope');
  assert.match(o, /"physicalInputTested"\] = false/);
}
test('execute original JS catalog and server mining authority before observer safety checks', () => {
  assert.equal(S.AST_V, 1.5);
  assert.equal(S.ORES[0], 'ferrite');
  assert.equal(S.ORE_LVL[0], 1);
  assert.equal(S.MINE_RANGE, 170);
  assert.equal(S.levelOf(S.XP_AT[S.ORE_LVL[0]]), 1);
  assert.match(
    server,
    /mine\(s, dir\)\s*\{[\s\S]*?const h = S\.rayVoxel\(this\.field, this\.mined, s\.pos, dir, S\.MINE_RANGE\);/,
  );
  assert.match(server, /this\.ev\.push\(\['vx', h\.a\.id, h\.vi, s\.id\]\);[\s\S]*?this\.cargo\(s\);/);
  contract();
});
test('execute unchanged original Haven generation and ray toward a source ferrite cell from safe natural stand-off', () => {
  const T = require('three');
  const field = S.genField(S.SECTORS.haven.seed, S.SECTORS.haven);
  const start = new T.Vector3(...S.sectorSpot('haven', 'hub').p);
  assert.equal(field.length, S.SECTORS.haven.n, 'actual original Haven field');
  // The observer sorts only prospective navigation choices, never changes original S.rayVoxel order.
  const nearby = [...field].sort((a, b) => start.distanceTo(a.c) - start.distanceTo(b.c));
  let checked = 0,
    found = false;
  for (const rock of nearby) {
    let probes = 0;
    for (let vi = 0; vi < rock.n && probes < 24; vi++) {
      if (rock.vox[vi * 4 + 3] !== 0) continue;
      probes++;
      checked++;
      const stand = rock.c
        .clone()
        .addScaledVector(start.clone().sub(rock.c).normalize(), Math.max(rock.r + 3.8 + 28, 55));
      const cell = rock.c.clone().add(new T.Vector3(...rock.vox.slice(vi * 4, vi * 4 + 3)).multiplyScalar(S.AST_V));
      const direction = cell.clone().sub(stand).normalize();
      const hit = S.rayVoxel(field, null, stand, direction, S.MINE_RANGE);
      if (hit?.a === rock && hit.vi === vi && hit.ore === 0) {
        found = true;
        break;
      }
    }
    if (found || checked >= 240) break;
  }
  assert.ok(found, 'source ray from at least one natural Haven ferrite cell in bounded search');
  assert.ok(checked <= 240, 'finite candidate search budget');
});
test('observer wrong variants cannot replace server receipt/ACK with sent beam or predictive ore', () => {
  assert.throws(
    () =>
      contract(
        smoke.replace('!edited || !inventory || g.Predictor.LastAck < firingSequence', '!beam || !candidate'),
        host,
        gate,
      ),
    /firingSequence/,
  );
  assert.throws(
    () =>
      contract(smoke.replace('ray.Hit.SourceOrdinal == ordinal && ray.Hit.Ore == 0', 'ray.Hit.Ore == 0'), host, gate),
    /SourceOrdinal/,
  );
  assert.throws(() => contract(smoke, host, gate, planner.replace('LiveRadius(b.Field)', 'b.Radius')), /LiveRadius/);
  assert.throws(
    () => contract(smoke.replace('Time.frameCount > captureFrame', 'Time.frameCount >= captureFrame'), host, gate),
    /captureFrame/,
  );
  assert.throws(
    () =>
      contract(
        smoke.replace(
          'g.PilotId == pilot && g.Generation == g.Session.Generation',
          'g.PilotId != pilot && g.Generation == g.Session.Generation',
        ),
        host,
        gate,
      ),
    /PilotId/,
  );
  assert.throws(
    () => contract(smoke.replace('else { edited = false; vrSeen = true; }', 'else { vrSeen = true; }'), host, gate),
    /edited/,
  );
  assert.throws(
    () =>
      contract(
        smoke.replace('Queue(true); Change(Phase.Hold)', 'g.Step(new Command {MiningTool=true}); Change(Phase.Hold)'),
        host,
        gate,
      ),
    /Step/,
  );
});
test('Hub7 admits source mining but cannot silently become fishing scope or unspecified fit', () => {
  assert.throws(
    () => contract(smoke, host, gate.replace('|| !g.MiningInputAllowed', '|| g.FishingScopeCurrent()')),
    /FishingScopeCurrent/,
  );
  assert.throws(
    () => contract(smoke, host, gate.replace('|| !g.MiningInputAllowed', '|| false')),
    /MiningInputAllowed/,
  );
});
