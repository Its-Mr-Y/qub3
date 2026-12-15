'use strict';
// Read-only source checks for the opt-in gate and clear order. NOT shader GPU/pixel proof.
const fs = require('node:fs'),
  path = require('node:path'),
  assert = require('node:assert/strict');
const root = path.resolve(process.argv[2]),
  patch = fs.readFileSync(path.resolve(process.argv[3]), 'utf8');
const impl = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/SectorCloudAtmosphere.cs'), 'utf8');
const base = fs.readFileSync(path.join(root, 'native/Unity/Assets/Resources/Shaders/SectorCloud.shader'), 'utf8');
const optional = fs.readFileSync(
  path.join(root, 'native/Unity/Assets/Resources/Shaders/SectorCloudAtmosphere.shader'),
  'utf8',
);
assert.match(impl, /!visualActive \|\| !atmosphereFeature/);
assert.doesNotMatch(impl.replace(/\/\/[^\n]*/g, ''), /EnhancedGraphics|Bloom/);
assert.match(impl, /double\.IsNaN\(visualSeconds\) \|\| double\.IsInfinity\(visualSeconds\)/);
assert.match(impl, /!ReferenceEquals\(source, baseSource\)/);
assert.match(impl, /overlay\.SetFloat\("_VisualTime", \(float\)visualSeconds\)/);
assert.match(impl, /if \(forwarded && target != null\) target\.ForwardAtmosphereMaterial\(null\);/);
assert.match(impl, /if \(overlay\) OwnedUnityResources\.Release\(overlay\)/);
assert.match(impl, /public void Dispose\(\) => Clear\(\)/);
assert.match(
  patch,
  /\+            optionalAtmosphere\?\.Clear\(\); \/\/ Restore original GLOW before owner destroys cloud resources\./,
);
assert.match(patch, /            cloudView\?\.Clear\(\);/);
assert.match(patch, /\+        public void ForwardAtmosphereMaterial\(Material optional\)/);
assert.match(patch, /\+            Material selected = optional \? optional : resources\.Material;/);
assert.match(patch, /\+        public bool VisualAtmosphereActive \{ get; set; \}/);
assert.match(patch, /\+        public bool VisualAtmosphereFeature \{ get; set; \}/);
assert.match(patch, /\+                    "QUB3\/SectorCloudAtmosphere",/);
assert.match(base, /Shader "QUB3\/SectorCloud"/);
assert.match(optional, /Shader "QUB3\/SectorCloudAtmosphere"/);
console.log(
  'PASS source-only both-bit gate, original material restore before owner clear, bounded clone and shader package proposal',
);
