'use strict';
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const repo = path.resolve(__dirname, '../../..');
const browser = fs.readFileSync(path.join(repo, 'public/_partB.js'), 'utf8');
const spawn = fs.readFileSync(path.join(repo, 'public/_partA.js'), 'utf8');
const policy = fs.readFileSync(path.join(repo, 'native/Unity/Assets/QUB3/Core/SourceStatusParticlePolicy.cs'), 'utf8');
const render = fs.readFileSync(path.join(repo, 'native/Unity/Assets/QUB3/Runtime/NativeStatusParticles.cs'), 'utf8');
const ships = browser.slice(
  browser.indexOf('if (s.sgT > 0 && Math.random() < dt * 10)'),
  browser.indexOf('const gear = s.mesh.userData.gear;'),
);
for (const [label, text, rx] of [
  [
    'browser severe/moderate smoke low factor',
    ships,
    /s\.stage === 3 \? 28 : 12\) \* \(me\.set\.quality === 'low' \? 0\.4 : 1\)/,
  ],
  ['browser siege orange', ships, /dt \* 10[\s\S]*?0xff9a3d, 1\)/],
  [
    'browser smoke r/velocity and lifetime',
    ships,
    /s\.r \* 0\.5[\s\S]*?\.multiplyScalar\(0\.2\)[\s\S]*?rnd\(0\.8, 1\.5\)/,
  ],
  ['browser repair/bulwark low rates', ships, /me\.set\.quality === 'low' \? 6 : 16/],
  [
    'browser repairing color and velocity',
    ships,
    /s\.vel\)\.multiplyScalar\(0\.95\)[\s\S]*?s\.bwT > 0 \? 0x5fb4ff : 0x6dffa0/,
  ],
  ['browser exponential drag', browser, /Math\.exp\(-p\.drag \* dt\)/],
  ['browser cap', spawn, /const PMAX = 1600/],
  [
    'native scope+retirement',
    policy,
    /owner\.Epoch != worldEpoch[\s\S]*?owner\.Geometry != geometryKey \|\| owner\.Stage != stage/,
  ],
  [
    'renderer grouped opaque cubes',
    render,
    /Resources\.Load<Shader>\("Shaders\/FishingBasic"\)[\s\S]*?mesh\.SetTriangles\(triangles\[g\]/,
  ],
]) {
  assert.match(text, rx, label);
  console.log('PASS ' + label);
}
