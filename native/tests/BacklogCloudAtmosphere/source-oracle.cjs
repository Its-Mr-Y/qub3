'use strict';
// Original shader fragment and source coefficients; no GPU, browser, Unity or fixture runtime.
const fs = require('node:fs'),
  path = require('node:path'),
  assert = require('node:assert/strict');
const root = path.resolve(process.argv[2]);
const shader = fs.readFileSync(
  path.join(root, 'native/Unity/Assets/Resources/Shaders/SectorCloudAtmosphere.shader'),
  'utf8',
);
const base = fs.readFileSync(path.join(root, 'native/Unity/Assets/Resources/Shaders/SectorCloud.shader'), 'utf8');
const original = fs.readFileSync(path.join(root, 'public/_visualfx.js'), 'utf8');
const noise = original.split('const VIS_NOISE = `')[1]?.split('`;')[0];
assert.ok(noise, 'actual original VIS_NOISE string required');
const functionBody = (text, name) => {
  const from = text.indexOf('float ' + name + '(');
  assert.ok(from >= 0, name + ' missing');
  const start = text.indexOf('{', from);
  let depth = 1,
    end = start + 1;
  while (depth && end < text.length) {
    if (text[end] === '{') depth++;
    if (text[end] === '}') depth--;
    end++;
  }
  assert.equal(depth, 0, name + ' unbalanced');
  return text.slice(from, end);
};
const normalize = text =>
  text
    .replace(/\[unroll\]/g, '')
    .replace(/float3/g, 'vec3')
    .replace(/frac\(/g, 'fract(')
    .replace(/lerp\(/g, 'mix(')
    .replace(/\bj\b/g, 'i')
    .replace(/\s+/g, '');
assert.match(original, /float cloud=visualFbm\(vec3\(vMapUv\*5\.,visualTime\*\.035\)\);/);
assert.match(
  original,
  /smoothstep\(\.24,\.77,cloud\);diffuseColor\.a\*=\.35\+wisps\*1\.9;diffuseColor\.rgb\*=\.8\+wisps\*\.55;/,
);
const expected = [
  'float3(i.uv * 5., _VisualTime * .035)',
  'smoothstep(.24, .77, cloud)',
  'glow.a * _Color.a * (.35 + wisps * 1.9)',
  '_Color.rgb * glow.rgb * (.8 + wisps * .55)',
];
function validate(candidate) {
  for (const name of ['visualHash', 'visualNoise', 'visualFbm'])
    assert.equal(
      normalize(functionBody(candidate, name)),
      normalize(functionBody(noise, name)),
      name + ' shader differs from original GLSL after HLSL token translation',
    );
  for (const term of expected) assert.ok(candidate.includes(term), 'missing original gas parameter ' + term);
  assert.match(candidate, /Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha/);
  assert.match(candidate, /ZWrite Off/);
  assert.match(candidate, /ZTest LEqual/);
  assert.match(candidate, /Cull Off/);
}
validate(shader);
assert.match(base, /Shader "QUB3\/SectorCloud"/);
for (const [old, mutant] of [
  ['.1031', '.1032'],
  ['2.03', '2.04'],
  ['_VisualTime * .035', '_VisualTime * .036'],
  ['wisps * 1.9', 'wisps * 1.8'],
  ['wisps * .55', 'wisps * .54'],
]) {
  const wrong = shader.replace(old, mutant);
  assert.notEqual(wrong, shader);
  assert.throws(() => validate(wrong), 'source drift must reject ' + old);
}
console.log(
  'PASS source exact hash/noise/fbm GLSL-to-HLSL tokens and original UV/time/wisp/color/alpha factors; GPU unrun',
);
