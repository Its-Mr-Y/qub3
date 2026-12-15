'use strict';
// BUILD-TIME ONLY: extract the unchanged browser fishing geometry expressions and
// freeze Three's Float32 BufferGeometry for Unity. Never execute JS in the player.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const crypto = require('node:crypto');
const T = require('three');
const root = path.resolve(__dirname, '..', '..');
const source = fs.readFileSync(path.join(root, 'public/_partA.js'), 'utf8');
const output = path.join(root, 'native/Unity/Assets/QUB3/Runtime/FishingGearGeometry.g.cs');
const expression = (from, to) => {
  const a = source.indexOf(from);
  if (a < 0 || source.indexOf(from, a + 1) >= 0) throw Error('unique fishing expression missing: ' + from);
  const b = source.indexOf(to, a);
  if (b <= a) throw Error('fishing geometry expression end missing');
  return source
    .slice(a + from.length, b)
    .trim()
    .replace(/,$/, '');
};
const recipes = [
  ['Hook', expression('  HOOK_GEO = ', '\n  HOOK_TIP =')],
  ['Tip', expression('  HOOK_TIP = ', '\n  HOOK_LIGHT =')],
  ['Drum', expression('  DRUM_GEO = ', '\n  HOOK_GEO =')],
];
const sourceSha = crypto.createHash('sha256').update(source).digest('hex');
const float = n => {
  if (!Number.isFinite(n)) throw Error('nonfinite geometry');
  const value = Math.fround(n);
  return Object.is(value, -0)
    ? '-0f'
    : value.toString().includes('e')
      ? value.toString() + 'f'
      : value.toString() + 'f';
};
const floats = xs => Array.from(xs, float).join(', ');
const ints = xs => Array.from(xs, n => n.toString()).join(', ');
const methods = recipes.map(([name, expr]) => {
  const g = vm.runInNewContext('(' + expr + ')', { T });
  if (!g.isBufferGeometry) throw Error('not THREE BufferGeometry');
  const p = g.getAttribute('position').array;
  const normal = g.getAttribute('normal').array;
  const uv = g.getAttribute('uv').array;
  if (!g.index || p.length !== normal.length || uv.length * 3 !== p.length * 2)
    throw Error('incomplete mesh attributes');
  const index = g.index.array;
  console.log(name, 'Three Float32 vertices', p.length / 3, 'triangles', index.length / 3);
  g.dispose();
  return `        public static Mesh ${name}() => Build("Original fishing ${name}",\n            new float[] { ${floats(p)} },\n            new float[] { ${floats(normal)} },\n            new float[] { ${floats(uv)} },\n            new int[] { ${ints(index)} });`;
});
const text = `// GENERATED BUILD-TIME from public/_partA.js SHA256 ${sourceSha}.
// TubeGeometry/ConeGeometry/CylinderGeometry Float32 positions/normals/UV and indices.
// No Three, WebView, JS runtime or texture generator in the Unity player.
using UnityEngine;
namespace Qub3.UnityClient
{
    public static class FishingGearGeometry
    {
        static Mesh Build(string name, float[] p, float[] n, float[] uv, int[] triangles)
        {
            var mesh = new Mesh { name = name };
            var vertices = new Vector3[p.Length / 3]; var normals = new Vector3[vertices.Length];
            var coords = new Vector2[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i] = new Vector3(p[i * 3], p[i * 3 + 1], -p[i * 3 + 2]);
                normals[i] = new Vector3(n[i * 3], n[i * 3 + 1], -n[i * 3 + 2]);
                coords[i] = new Vector2(uv[i * 2], uv[i * 2 + 1]);
            }
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int swap = triangles[i + 1]; triangles[i + 1] = triangles[i + 2]; triangles[i + 2] = swap;
            }
            mesh.vertices = vertices; mesh.normals = normals; mesh.uv = coords; mesh.triangles = triangles;
            return mesh;
        }
${methods.join('\n')}
    }
}
`;
if (process.argv.includes('--check')) {
  if (fs.readFileSync(output, 'utf8') !== text)
    throw Error('installed Unity fishing geometry differs from ORIGINAL source');
  console.log('PASS frozen original fishing gear Float32 geometry');
} else fs.writeFileSync(output, text);
