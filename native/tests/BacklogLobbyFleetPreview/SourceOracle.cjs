'use strict';
const fs = require('fs'),
  vm = require('vm'),
  assert = require('assert');
const source = fs.readFileSync('public/_partB.js', 'utf8');
const lo = JSON.parse(fs.readFileSync(process.argv[2], 'utf8'));
const S = require('../../../shared.js')(require('three'));
const code = source.slice(source.indexOf('function rebuildPreview() {'), source.indexOf('// ---------- cockpit view'));
const camSrc =
  source.slice(
    source.indexOf('function camUpdate(dt) {'),
    source.indexOf("  const sp = $('#spec');", source.indexOf('function camUpdate(dt) {')),
  ) + '}\n';
assert(code.includes('function rebuildPreview()') && camSrc.includes('function camUpdate(dt)'));
let checked = 0;
for (const result of lo) {
  const ships = [],
    preview = {
      add(x) {
        ships.push(x);
      },
      remove(x) {
        ships.splice(ships.indexOf(x), 1);
      },
      position: { copy() {} },
    };
  const hulls = S.HULLS;
  function member(i) {
    const hull = ['fighter', 'frigate', 'recon', 'breacher', 'aegis', 'prism', 'sapper', 'anchor', 'oracle', 'furnace'][
      i
    ];
    return {
      pid: i === 0 ? 'own' : 'peer' + i,
      name: i === 0 ? 'Owner' : 'Peer',
      lo: S.cleanLo({ hull }),
      livery: i === 0 ? 'skill-mining' : null,
    };
  }
  const members = Array.from({ length: result.count }, (_, i) => member(i));
  let G = { state: 'menu', prevSpan: 0, t: 0, freecam: false };
  let prevShips = [],
    prevKey = '';
  const context = {
    me: { lo: members[0].lo, equippedLivery: 'skill-mining', mounts: {} },
    N: { pid: 'own', party: { members } },
    S,
    HULLS: hulls,
    ALLYC: 0,
    G,
    preview,
    prevShips,
    prevKey,
    PREV: { x: 0, y: 380, z: 1250 },
    nameTag(text) {
      return {
        name: text,
        position: {
          set(x, y, z) {
            this.x = x;
            this.y = y;
            this.z = z;
          },
        },
        material: { map: { dispose() {} }, dispose() {} },
      };
    },
    updateHullMounts() {},
    buildShip(loadout, color, stage, livery) {
      return {
        lo: loadout,
        livery,
        position: {
          set(x, y, z) {
            this.x = x;
            this.y = y;
            this.z = z;
          },
        },
        rotation: { x: 0, y: 0 },
        userData: { eng: { scale: { setScalar() {} }, material: { dispose() {} } } },
      };
    },
    cam: null,
    COCK: { visible: false },
    P: null,
    freecamUpdate() {
      throw Error('unexpected freecam');
    },
    W: 1280,
    Math,
  };
  vm.createContext(context);
  vm.runInContext(code + '\n' + camSrc, context);
  context.rebuildPreview();
  const n = result.count;
  const actual = context.prevShips;
  assert.equal(actual.length, n);
  for (let i = 0; i < n; i++) {
    const m = actual[i],
      v = result.ships[i];
    assert.equal(m.lo.hull, v.hull);
    assert.equal(m.position.x, v.x);
    assert.equal(m.position.z, v.z);
    assert(Math.abs(m.rotation.y - v.yaw) < 1e-9);
    assert.equal(m.userData.tag?.name || '', v.name);
    if (v.name) assert(Math.abs(m.userData.tag.position.y - v.tagY) < 1e-9);
    checked += 5;
  }
  assert(Math.abs(context.G.prevSpan - result.span) < 1e-9);
  for (const spec of result.cameras) {
    context.W = spec.width;
    const cam = (context.cam = {
      fov: 60,
      aspect: spec.width / 720,
      position: {
        set(x, y, z) {
          this.x = x;
          this.y = y;
          this.z = z;
        },
      },
      lookAt(x, y, z) {
        this.target = { x, y, z };
      },
    });
    context.camUpdate(0);
    for (const [actual, expected] of [
      [cam.position.y, spec.y],
      [cam.position.z, spec.z],
      [cam.target.x, spec.targetX],
      [cam.target.y, spec.targetY],
      [cam.target.z, spec.targetZ],
    ])
      assert(Math.abs(actual - expected) < 1e-8, `party ${n} width ${spec.width}: ${actual} != ${expected}`);
    checked += 5;
  }
}
console.log(
  `BROWSER SOURCE DYNAMIC ORACLE PASS ${checked} row/camera assertions across parties 1..10, 16-hull catalog, widths 320/760/761/1280`,
);
