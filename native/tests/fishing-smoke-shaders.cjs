// Source-backed build/material witnesses; NOT GPU, shader import, or player acceptance.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const root = path.resolve(__dirname, '../..');
const read = file => fs.readFileSync(path.join(root, file), 'utf8');
const browser = read('public/_partA.js');
const build = read('native/Unity/Assets/QUB3/Editor/Build.cs');
const view = read('native/Unity/Assets/QUB3/Runtime/NativeFishingView.cs');
const dir = 'native/Unity/Assets/Resources/Shaders/';
const lit = read(dir + 'FishingLit.shader');
const line = read(dir + 'FishingLine.shader');
const basic = read(dir + 'FishingBasic.shader');
assert.match(browser, /LineBasicMaterial\(\{ color: 0x819da8, transparent: true, opacity: 0\.7 \}\)/);
assert.match(browser, /MeshStandardMaterial\(\{ color: 0xb5c6cf, metalness: 0\.65, roughness: 0\.38 \}\)/);
assert.match(browser, /MeshLambertMaterial\(\{ color: 0x344551 \}\)/);
assert.match(browser, /MeshBasicMaterial\(\{ color: 0xffc56a \}\)/);
function check(a, b, c, d, host) {
  for (const [name, shader] of [
    ['FishingLit', a],
    ['FishingLine', b],
    ['FishingBasic', c],
  ]) {
    assert.match(shader, new RegExp('Shader "QUB3/' + name + '"'));
    assert.equal(
      host.split('"QUB3/' + name + '",').length - 1,
      2,
      name + ' must be preflighted AND included in player build',
    );
  }
  assert.match(a, /#pragma multi_compile_instancing/);
  assert.match(a, /UNITY_SETUP_INSTANCE_ID\(v\)/);
  assert.match(a, /_Standard>\.5/);
  assert.match(a, /_Metalness/);
  assert.match(a, /_Roughness/);
  assert.match(b, /Pass \{ ZWrite Off Cull Off Blend SrcAlpha OneMinusSrcAlpha/);
  assert.match(b, /return float4\(lerp\(_Color\.rgb,_Qub3Fog\.rgb,saturate\(fog\)\),_Color\.a\);/);
  assert.doesNotMatch(c, /ShadeSH9|_Qub3SunDirection/);
  assert.match(d, /Material\("QUB3\/FishingLit", KnownRopePresentation\.ChainColor, true\)/);
  assert.match(d, /Material\("QUB3\/FishingLine", KnownRopePresentation\.LineColor\)/);
  assert.match(d, /Material\("QUB3\/FishingBasic", KnownRopePresentation\.HookLightColor\)/);
  assert.match(d, /KnownRopePresentation\.LineOpacity/);
  assert.match(d, /KnownRopePresentation\.ChainMetalness/);
  assert.match(d, /KnownRopePresentation\.ChainRoughness/);
  assert.doesNotMatch(d, /Shader\.Find\("Standard"\)/);
}
check(lit, line, basic, view, build);
assert.throws(() => check(lit, line.replace('),_Color.a);', '),1);'), basic, view, build), /_Color\\.a/);
assert.throws(
  () => check(lit, line.replace('Blend SrcAlpha OneMinusSrcAlpha', 'Blend One Zero'), basic, view, build),
  /Blend SrcAlpha/,
);
assert.throws(
  () => check(lit, line, basic, view, build.replace('"QUB3/FishingLine",', '"QUB3/NotFishingLine",')),
  /included in player build/,
);
assert.throws(
  () => check(lit.replace('#pragma multi_compile_instancing', ''), line, basic, view, build),
  /multi_compile_instancing/,
);
console.log(
  'PASS original fishing material source and dedicated player shader witnesses; 4 wrong variants detected; no GPU or Unity build claimed',
);
