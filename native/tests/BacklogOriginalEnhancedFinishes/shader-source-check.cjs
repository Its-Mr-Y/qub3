// Static shader contract only: no claim that ShaderLab was compiled/imported.
const fs = require('fs');
const path = require('path');
const root = path.resolve(__dirname, '../../..');
const browser = fs.readFileSync(path.join(root, 'public/_visualfx.js'), 'utf8');
const shader = fs.readFileSync(
  path.join(root, 'native/Unity/Assets/Resources/Shaders/OriginalEnhancedFinish.shader'),
  'utf8',
);
const checks = [
  [browser.includes('vVisualCavity*.32'), shader.includes('i.cavityDepth.x*.32'), 'cavity multiplier .32'],
  [
    browser.includes('235.+vVisualPosition.y*13.+vVisualPosition.z*17.'),
    shader.includes('dot(i.source,float3(235,13,17))'),
    'source-space grain axes',
  ],
  [
    browser.includes('sin(grainPhase)/(1.+fwidth(grainPhase))'),
    shader.includes('sin(phase)/(1+fwidth(phase))'),
    'derivative-filtered grain',
  ],
  [
    browser.includes("i === 1 ? '.045' : '.018'"),
    shader.includes('_GrainScale'),
    'per-material roughness perturbation',
  ],
  [browser.includes('.08,1.);'), shader.includes('.08,1)'), 'roughness clamp'],
  [
    shader.includes('v.vertex.x,v.vertex.y,-v.vertex.z'),
    shader.includes('v.uv2.x') && shader.includes('samplerCUBE _Environment'),
    'private source axes and AO/environment',
  ],
];
for (const [source, compiledText, note] of checks)
  if (!source || !compiledText) throw Error('shader SOURCE-TEXT check failed: ' + note);
console.log(
  'PASS source-text shader constants/axes check ' + checks.length + ' (NOT ShaderLab compilation or GPU/pixel proof)',
);
