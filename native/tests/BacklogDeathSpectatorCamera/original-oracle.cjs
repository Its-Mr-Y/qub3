'use strict';
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const root = path.resolve(__dirname, '../../..');
const src = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
const input = fs.readFileSync(path.join(root, 'public/_partC.js'), 'utf8');
const policy = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Core/DeathSpectatorCameraPolicy.cs'), 'utf8');
function section(start, end) {
  const i = src.indexOf(start),
    j = src.indexOf(end, i + start.length);
  assert(i >= 0 && j > i, `${start} .. ${end}`);
  return src.slice(i, j);
}
const original = section('function specTarget() {', 'function camUpdate(dt) {');
const G = { deathT: 0, specI: 0, myTeam: 1, killer: null, ships: [] };
const P = { id: 9, alive: false, team: 1, name: 'Same name' };
const sandbox = { G, P };
vm.createContext(sandbox);
vm.runInContext(original, sandbox);
const [mate1, enemy, mate2] = [
  { id: 6, alive: true, team: 1, name: 'Same name' },
  { id: 5, alive: true, team: 0, name: 'Same name' },
  { id: 7, alive: true, team: 1, name: 'Same name' },
];
G.killer = enemy;
G.ships = [mate1, enemy, P, mate2];
assert.equal(sandbox.specTarget().id, 5, 'living killer preferred before 4.5');
G.deathT = 4.5;
assert.equal(sandbox.specTarget().id, 6, '4.5 boundary chooses insertion-order mate');
G.specI = 1;
assert.equal(sandbox.specTarget().id, 7, 'click cycles by index, not same callsign');
G.specI = 2;
assert.equal(sandbox.specTarget().id, 6, 'index wraps');
mate1.alive = false;
assert.equal(sandbox.specTarget().id, 7, 'dead teammate removed');
mate2.alive = false;
assert.equal(sandbox.specTarget(), null, 'no teammates');
G.deathT = 0;
enemy.alive = false;
assert.equal(sandbox.specTarget(), null, 'dead killer no target');
const cam = section('function camUpdate(dt) {', '// ---------- HUD');
const chase = section('function chase(s, q, dt) {', 'function specTarget() {');
assert.match(cam, /G\.deathT < 1\.2 \|\| !specTarget\(\)/);
assert.match(cam, /const a = G\.t \* 0\.3;/);
assert.match(cam, /Math\.cos\(a\) \* 45, G\.deathPos\.y \+ 16, G\.deathPos\.z \+ Math\.sin\(a\) \* 45/);
assert.match(chase, /1 - Math\.exp\(-dt \* 6\)/);
assert.match(chase, /s\.r \+ 1\.7, s\.r \* 3\.1 \+ 7\.5/);
assert.match(chase, /1 - Math\.exp\(-dt \* 8\)/);
assert.match(input, /G\.specI\+\+;\s*if \(G\.deathT < 4\.5\) G\.deathT = 4\.5;/);
assert.match(policy, /if \(deathSeconds < 1\.2 \|\| !target\.HasValue\)/);
assert.match(policy, /if \(deathSeconds < 4\.5 && killer\.HasValue\) return killer;/);
assert.match(policy, /Math\.Cos\(a\) \* 45, 16, Math\.Sin\(a\) \* 45/);
// Execute the untouched original dead camUpdate branch and chase with synthetic
// vectors at an identity orientation. No DOM, renderer, fixture or server.
class Vec {
  constructor(x = 0, y = 0, z = 0) {
    this.set(x, y, z);
  }
  set(x, y, z) {
    this.x = x;
    this.y = y;
    this.z = z;
    return this;
  }
  applyQuaternion() {
    return this;
  } // identity quaternion; rotation easing recorded separately
  add(p) {
    this.x += p.x;
    this.y += p.y;
    this.z += p.z;
    return this;
  }
  lerp(p, t) {
    this.x += (p.x - this.x) * t;
    this.y += (p.y - this.y) * t;
    this.z += (p.z - this.z) * t;
    return this;
  }
  clone() {
    return new Vec(this.x, this.y, this.z);
  }
}
const originalCamera = {
  position: new Vec(),
  quaternion: {
    copy(q) {
      this.latest = q;
    },
  },
  lookAt(p) {
    this.look = p;
  },
};
const specLabel = { textContent: '' };
let slerpAlpha = 0;
const q = {
  slerp(_toward, alpha) {
    slerpAlpha = alpha;
  },
};
Object.assign(sandbox, {
  cam: originalCamera,
  _v: new Vec(),
  HULLS: { scout: { name: 'Scout' } },
  S: {
    wepOf(_loadout, slot) {
      return { name: slot ? 'Secondary' : 'Laser' };
    },
  },
  sp: specLabel,
});
G.deathPos = new Vec(10, 20, 30);
G.t = 2;
G.killSlot = 0;
G.specQ = q;
enemy.alive = mate1.alive = mate2.alive = true;
for (const ship of [enemy, mate1, mate2])
  Object.assign(ship, {
    pos: new Vec(100, 5, -25),
    r: 10,
    q: {},
    lo: { hull: 'scout' },
  });
const branch = cam.match(
  /} else if \(G\.deathT < 1\.2 \|\| !specTarget\(\)\) \{([\s\S]*?)\n  } else \{([\s\S]*?)\n  }\n  if \(G\.shake/,
);
assert(branch, 'exact original camUpdate death branch');
assert.match(cam, /if \(P\.alive\) \{[\s\S]*?cam\.fov = lerp/);
assert.doesNotMatch(branch[0], /cam\.fov/, 'dead branch retains last alive FOV');
vm.runInContext(
  chase +
    `function originalDeathFrame(dt) {
  if (G.deathT < 1.2 || !specTarget()) {${branch[1]}
  } else {${branch[2]}
  }
}`,
  sandbox,
);
G.deathT = 1.199;
sandbox.originalDeathFrame(0.05);
const orbit = originalCamera.position.clone();
assert(Math.abs(orbit.x - (10 + Math.cos(0.6) * 45)) < 1e-9);
assert.equal(orbit.y, 36);
assert(Math.abs(orbit.z - (30 + Math.sin(0.6) * 45)) < 1e-9);
assert.equal(specLabel.textContent, 'Killed by Same name · Scout · Laser');
assert.equal(originalCamera.look, G.deathPos);
G.deathT = 1.2;
sandbox.originalDeathFrame(0.05);
const eased = 1 - Math.exp(-0.05 * 8);
assert(Math.abs(originalCamera.position.x - (orbit.x + (100 - orbit.x) * eased)) < 1e-9);
assert(Math.abs(originalCamera.position.y - (orbit.y + (5 + 11.7 - orbit.y) * eased)) < 1e-9);
assert(Math.abs(originalCamera.position.z - (orbit.z + (-25 + 38.5 - orbit.z) * eased)) < 1e-9);
assert(Math.abs(slerpAlpha - (1 - Math.exp(-0.05 * 6))) < 1e-9);
G.deathT = 4.5;
G.specI = 0;
sandbox.originalDeathFrame(0.05);
assert.equal(specLabel.textContent, 'Spectating Same name · click to switch');

console.log('PASS original browser specTarget/camUpdate/chase execution and spectator-click controls');
