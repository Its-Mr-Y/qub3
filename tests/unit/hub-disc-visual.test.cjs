const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const T = require('three');
const S = require('./shared')(T);

const source = fs.readFileSync('public/_world.js', 'utf8');
const flightSource = fs.readFileSync('public/_partB.js', 'utf8');
const worldSource = fs.readFileSync('public/_partA.js', 'utf8');
const begin = source.indexOf('function updateHubDiscInstances(');
const end = source.indexOf('\nfunction livingFrame(', begin);
assert.ok(begin >= 0 && end > begin, 'Hub disc visual updater is present');
assert.match(source, /hubMotion\.push\(discMotion\)/, 'Hub build registers the moving instances');
assert.match(source, /updateHubDiscInstances\(m\.discs, t, m\.transform\)/, 'Hub frame moves the instances');
assert.match(
  source,
  /new T\.InstancedMesh\(hubPartGeometry\(key, box\)/,
  'Hub build selects deck geometry for its instance bucket',
);
assert.match(source, /part\.style === 'pylon' \? 'pylon' : ''/, 'pylons use their own circular geometry bucket');
const update = vm.runInNewContext(source.slice(begin, end) + '\nupdateHubDiscInstances;', { S });

const shapeBegin = source.indexOf('function hubPartGeometry(');
const shapeEnd = source.indexOf('\nfunction updateHubDiscInstances(', shapeBegin);
assert.ok(shapeBegin >= 0 && shapeEnd > shapeBegin);
const hubPartGeometry = vm.runInNewContext(source.slice(shapeBegin, shapeEnd) + '\nhubPartGeometry;', { T });
const unitBox = new T.BoxGeometry(1, 1, 1);
const discCylinder = hubPartGeometry('deckstatic', unitBox);
const pylonCylinder = hubPartGeometry('darkstaticpylon', unitBox);
assert.equal(hubPartGeometry('hullstatic', unitBox), unitBox, 'fixed Hub structures remain boxes');
assert.equal(hubPartGeometry('goldstatic', unitBox), unitBox, 'communications spires remain boxes');
assert.equal(discCylinder.type, 'CylinderGeometry', 'moving decks render as cylinders');
assert.equal(pylonCylinder.type, 'CylinderGeometry', 'moving underside pylons render as cylinders');
for (const cylinder of [discCylinder, pylonCylinder]) {
  const vertices = cylinder.attributes.position;
  for (let i = 0; i < vertices.count; i++)
    assert.ok(
      Math.hypot(vertices.getX(i), vertices.getZ(i)) <= 0.500001,
      'the rendered structure has no corner outside its circular collision proxy',
    );
}
discCylinder.dispose();
pylonCylinder.dispose();
unitBox.dispose();

const geometry = new T.BoxGeometry(1, 1, 1);
const material = new T.MeshBasicMaterial();
const meshes = Array.from({ length: 3 }, () => new T.InstancedMesh(geometry, material, S.HUB_DISCS.length));
const parts = [];
const discPartBase = S.HUB_PARTS.length - S.HUB_DISCS.length * 3;
for (let i = 0; i < S.HUB_DISCS.length; i++) {
  for (let component = 0; component < 3; component++) {
    const part = S.HUB_PARTS[discPartBase + i * 3 + component];
    assert.equal(part.style, ['disc', 'spire', 'pylon'][component]);
    parts.push({
      discIndex: i,
      yOffset: part.p[1] - S.HUB_DISCS[i].y,
      size: part.size,
      bucket: { mesh: meshes[component] },
      index: i,
    });
  }
}

const transform = new T.Object3D();
const actual = new T.Matrix4();
const position = new T.Vector3();
const rotation = new T.Quaternion();
const scale = new T.Vector3();
const first = [];
for (const seconds of [1797465599.95, 1797465600.05]) {
  update(parts, seconds, transform);
  for (let i = 0; i < S.HUB_DISCS.length; i++) {
    const expected = S.hubDiscPos(i, seconds);
    for (let component = 0; component < 3; component++) {
      const part = parts[i * 3 + component];
      meshes[component].getMatrixAt(i, actual);
      actual.decompose(position, rotation, scale);
      assert.ok(
        position.distanceTo(new T.Vector3(expected.x, expected.y + part.yOffset, expected.z)) < 1e-3,
        `disc ${i} ${part.style || component} follows the authoritative orbit`,
      );
      assert.ok(
        scale.distanceTo(new T.Vector3(...part.size)) < 1e-6,
        `disc ${i} component ${component} keeps its collision-sized visual`,
      );
    }
    if (first.length < S.HUB_DISCS.length) first.push(expected);
    else
      assert.ok(
        Math.hypot(expected.x - first[i].x, expected.y - first[i].y, expected.z - first[i].z) > 0.01,
        `disc ${i} advances instead of remaining at its initial transform`,
      );
  }
}
assert.ok(
  meshes.every(mesh => mesh.instanceMatrix.version >= 2),
  'each instance buffer is uploaded after each frame',
);

const syncBegin = worldSource.indexOf('function syncLocalHubRocks()');
const syncEnd = worldSource.indexOf('\n// ranked arena:', syncBegin);
assert.ok(syncBegin >= 0 && syncEnd > syncBegin, 'local Hub collision synchronizer is present');
assert.match(
  worldSource,
  /rocks = G\.field\.concat\(G\.hulks, cfg\.station \? S\.hubBodies\(\) : \[\]\);\s*syncLocalHubRocks\(\)/,
  'Hub bodies are moved at initial sector build',
);
assert.match(
  worldSource,
  /function beamTrace\([^)]*\) \{\s*syncLocalHubRocks\(\)/,
  'beam traces use current disc colliders',
);
assert.match(
  flightSource,
  /function applyCmd\([^)]*\) \{\s*syncLocalHubRocks\(\)/,
  'prediction refreshes colliders before each flight step',
);
assert.match(
  flightSource,
  /\{ sector: G\.sector, rocks, mined: G\.mined, hubSeconds: G\.hubSeconds \}/,
  'predicted docking uses the same server clock as collision',
);
assert.match(
  flightSource,
  /function update\(dt\) \{\s*G\.t \+= dt;\s*syncLocalHubRocks\(\)/,
  'projectile checks receive current colliders each frame',
);
const localRocks = S.hubBodies();
const localG = { sector: 'hub' };
const localMilliseconds = 1797465600250;
const clockOffset = 45000;
const serverSeconds = (localMilliseconds + clockOffset) / 1000;
const clockBegin = flightSource.indexOf('function srvNow()');
const clockEnd = flightSource.indexOf('\nfunction onTur(', clockBegin);
assert.ok(clockBegin >= 0 && clockEnd > clockBegin);
const correctedNow = vm.runInNewContext(flightSource.slice(clockBegin, clockEnd) + '\nsrvNow;', {
  Date: { now: () => localMilliseconds },
  N: { off: clockOffset },
});
const sync = vm.runInNewContext(worldSource.slice(syncBegin, syncEnd) + '\nsyncLocalHubRocks;', {
  G: localG,
  S,
  rocks: localRocks,
  srvNow: correctedNow,
});
sync();
assert.equal(localG.hubSeconds, serverSeconds);
const currentDisc = S.hubDiscPos(0, serverSeconds);
assert.ok(
  localRocks[12].c.distanceTo(new T.Vector3(currentDisc.x, currentDisc.y - 13, currentDisc.z)) < 1e-7,
  'client collision deck follows server time even when local clock differs',
);
assert.ok(
  localRocks[12].c.distanceTo(new T.Vector3(...S.HUB_PARTS[12].p)) > 100,
  'the stale t=0 collision body is replaced',
);
localG.sector = 'rim';
sync();
assert.equal(localG.hubSeconds, null, 'non-Hub flight does not retain a Hub clock override');

const realNow = Date.now;
Date.now = () => localMilliseconds;
try {
  const disc = S.hubDiscPos(0, serverSeconds);
  const velocity = S.hubDiscVel(0, serverSeconds);
  const pilot = S.newShip({ lo: S.DEFLO, hub: true });
  S.spawnAt(pilot, () => 0.5, S.sectorSpot('hub', 'menu'));
  pilot.pos.set(disc.x + 100, disc.y + 25, disc.z);
  pilot.vel.set(velocity.x, velocity.y, velocity.z);
  pilot.q.identity();
  const control = {
    yaw: 0,
    pitch: 0,
    roll: 0,
    strafe: 0,
    lift: 0,
    boost: false,
    brake: false,
    engineOff: false,
    gearDown: true,
  };
  S.fly(pilot, S.STEP, control, { sector: 'hub', rocks: localRocks, hubSeconds: serverSeconds });
  assert.equal(pilot.park, 1, 'predicted ship docks on the server-time disc despite a skewed local clock');
  const later = S.hubDiscPos(0, serverSeconds + 1);
  S.fly(pilot, S.STEP, control, { sector: 'hub', rocks: localRocks, hubSeconds: serverSeconds + 1 });
  assert.ok(
    Math.abs(pilot.pos.x - later.x - 100) < 1e-6 && Math.abs(pilot.pos.z - later.z) < 1e-6,
    'the parked ship follows the server-time deck phase',
  );
} finally {
  Date.now = realNow;
}
geometry.dispose();
material.dispose();
console.log('PASS browser Hub deck, spire and pylon instances follow server-synchronized disc positions');
