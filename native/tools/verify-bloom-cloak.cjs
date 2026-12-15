#!/usr/bin/env node
'use strict';
// Source-extract actual Unity kind1/prune methods into offline C#8+ harness;
// real Unity references are compiled separately by verify-sector-build.cjs.
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const vm = require('node:vm');
const root = path.resolve(__dirname, '../..');
const output = process.argv[2];
if (!output) throw Error('supply owned worker output directory for generated C# tests');
const out = path.resolve(output);
if (!out.includes('/workers/video-pipeline/')) throw Error('test output must stay in own worker evidence directory');
const load = p => fs.readFileSync(path.join(root, p), 'utf8');
const sha256 = s => crypto.createHash('sha256').update(s).digest('hex');
const candidate = load('native/Unity/Assets/QUB3/Runtime/SelectiveBloomCandidate.cs');
const browser = load('public/_visuals.js');
const ship = load('public/_partB.js');
const nativeShip = load('native/Unity/Assets/QUB3/Runtime/ShipSurfaceView.cs');
const nativeWorld = load('native/Unity/Assets/QUB3/Runtime/WorldView.cs');
function between(s, a, b, context) {
  const first = s.indexOf(a);
  const last = s.indexOf(b, first + a.length);
  if (first < 0 || last < first) throw Error(`source-extraction anchor changed: ${context}`);
  return s.slice(first, last).trim();
}
const originalGlow = between(
  candidate,
  'static bool OriginalGlow(MeshRenderer renderer)',
  '// Only WorldView-owned original world/actor/gate roots',
  'exact installed OriginalGlow method',
);
const prune = between(candidate, 'sources.Prune(renderer =>', 'PruneTintMaterials();', 'exact installed prune lambda');
if (
  !originalGlow.includes('material.shader != OriginalArt.Glow.shader') ||
  !originalGlow.includes('renderer.GetComponentInParent<CockpitView>()') ||
  !prune.includes('OriginalGlow(mesh)') ||
  !prune.includes('mesh.gameObject.activeInHierarchy')
)
  throw Error('material-kind1/cockpit/active filter drifted');
if (
  !candidate.includes('if (OriginalGlow(renderer)) Register(renderer, renderer.sharedMaterial.color);') ||
  !ship.includes('ch[1].material = ck ? MAT_CLOAK : MAT_GLOW;') ||
  !nativeShip.includes('body.sharedMaterial = glow.sharedMaterial = cloak;') ||
  !(nativeWorld.indexOf('shipSurface?.Draw(') < nativeWorld.indexOf('selectiveBloom.PruneSources();'))
)
  throw Error('original or installed cloak/register/restore sequence changed');
const jsSelector = between(
  browser,
  'function visualBloomSource(o, m) {',
  'function visualRender() {',
  'actual browser material-selection function',
);
const env = { MAT_GLOW: { userData: {} }, MAT_CLOAK: { userData: {} }, GLOW: {}, bolts: {}, o: { isSprite: false } };
vm.runInNewContext(jsSelector, env);
const browserResults = [
  vm.runInNewContext('visualBloomSource(o,MAT_GLOW)', env),
  vm.runInNewContext('visualBloomSource(o,MAT_CLOAK)', env),
  vm.runInNewContext('visualBloomSource(o,{userData:{visualGas:true,visualBloom:true}})', env),
];
if (browserResults[0] !== true || browserResults[1] !== false || browserResults[2] !== false)
  throw Error('actual browser original glow/cloak/gas eligibility drift');
const csproj = `<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><LangVersion>9.0</LangVersion><UseSharedCompilation>false</UseSharedCompilation><MaxDegreeOfParallelism>1</MaxDegreeOfParallelism></PropertyGroup><ItemGroup><Compile Include="${path.join(root, 'native/Unity/Assets/QUB3/Runtime/SelectiveBloomRegistry.cs')}" Link="InstalledSelectiveBloomRegistry.cs" /></ItemGroup></Project>\n`;
const test = (original, pruning) => `using System;
using UnityEngine;
using Qub3.UnityClient;
// Offline test doubles ONLY. The method and prune lambda below are unedited
// actual installed source except for the explicitly named wrong-source variants.
namespace UnityEngine {
  public class EngineObject { public static implicit operator bool(EngineObject value) => value != null; }
  public class Shader : EngineObject { }
  public class Material : EngineObject { public Shader shader; public string color; }
  public class Mesh : EngineObject { }
  public class MeshFilter : EngineObject { public Mesh sharedMesh; }
  public class GameObject { public bool activeInHierarchy = true; }
  public class Renderer : EngineObject { public bool enabled = true; public GameObject gameObject = new GameObject(); }
  public class MeshRenderer : Renderer {
    public Material sharedMaterial;
    public MeshFilter filter = new MeshFilter { sharedMesh = new Mesh() };
    public bool cockpit;
    public T GetComponentInParent<T>() where T : class, new() => cockpit ? new T() : null;
    public T GetComponent<T>() where T : class => filter as T;
  }
}
namespace Qub3.UnityClient {
  public class CockpitView : EngineObject { }
  public static class OriginalArt { public static Material Glow = new Material { shader = new Shader() }; }
  public sealed class ActualCloakPath {
    readonly SelectiveBloomRegistry<Renderer, string> sources = new SelectiveBloomRegistry<Renderer, string>();
    public int Count => sources.Count;
    public bool ContainsTint(string tint) => sources.ActiveTints().Contains(tint);
    public void RegisterOriginalGlowTree(MeshRenderer renderer) {
      if (OriginalGlow(renderer)) sources.Register(renderer, renderer.sharedMaterial.color, 0);
    }
    public void PruneSources() { ${pruning} }
    public void RegisterForeign(Renderer r) => sources.Register(r, "foreign", 0);
    ${original}
  }
}
static class Proof {
  static void Yes(bool state, string label) { if (!state) throw new Exception(label); }
  static void Main() {
    var source = new ActualCloakPath();
    var glow = new Material { shader = OriginalArt.Glow.shader, color = "original tint" };
    var cloak = new Material { shader = new Shader(), color = "cloak tint" };
    var r = new MeshRenderer { sharedMaterial = glow };
    source.RegisterOriginalGlowTree(r); source.PruneSources();
    Yes(source.Count == 1 && source.ContainsTint("original tint"), "initial original MAT_GLOW admitted");
    r.sharedMaterial = cloak; // exact ShipSurfaceView material swap, enabled remains true.
    Yes(r.enabled && r.gameObject.activeInHierarchy, "cloak must not disable renderer");
    source.RegisterOriginalGlowTree(r); source.PruneSources();
    Yes(source.Count == 0 && !source.ContainsTint("original tint"), "CLOAK GHOST: stale original glow/tint retained");
    r.sharedMaterial = glow; // ShipSurfaceView.Hide restores original glow.
    source.RegisterOriginalGlowTree(r); source.PruneSources();
    Yes(source.Count == 1 && source.ContainsTint("original tint"), "restored MAT_GLOW must re-register");
    r.sharedMaterial = cloak;
    source.PruneSources();
    Yes(source.Count == 0, "re-cloak ghost");
    r.sharedMaterial = glow; r.cockpit = true;
    source.RegisterOriginalGlowTree(r); source.PruneSources();
    Yes(source.Count == 0, "cockpit cannot become glow");
    r.cockpit = false; r.sharedMaterial = new Material { shader = new Shader(), color = "gas" };
    source.RegisterOriginalGlowTree(r); source.PruneSources();
    Yes(source.Count == 0, "gas and bright non-glow cannot become glow");
    r.sharedMaterial = glow; source.RegisterOriginalGlowTree(r);
    r.gameObject.activeInHierarchy = false; source.PruneSources();
    Yes(source.Count == 0, "inactive original renderers retired");
    r.gameObject.activeInHierarchy = true; source.RegisterOriginalGlowTree(r);
    r.enabled = false; source.PruneSources();
    Yes(source.Count == 0, "disabled original renderers retired");
    r.enabled = true; r.filter.sharedMesh = null; source.RegisterOriginalGlowTree(r); source.PruneSources();
    Yes(source.Count == 0, "missing original mesh retired");
    source.RegisterForeign(new Renderer()); source.PruneSources();
    Yes(source.Count == 0, "foreign non-mesh renderer retired");
    Console.WriteLine("PASS actual extracted installed MAT_GLOW/PruneSources cloak on/off 11 semantic cases");
  }
}\n`;
const variants = [
  ['correct', originalGlow, prune],
  ['wrong-old-enabled-only', originalGlow, prune.replace('OriginalGlow(mesh)', 'mesh.enabled')],
  [
    'wrong-invert-shader-class',
    originalGlow.replace('material.shader != OriginalArt.Glow.shader', 'material.shader == OriginalArt.Glow.shader'),
    prune,
  ],
  ['wrong-ignore-active', originalGlow, prune.replace('mesh.gameObject.activeInHierarchy', 'true')],
];
const manifest = {
  browserOriginal: sha256(browser),
  originalShip: sha256(ship),
  nativeCandidate: sha256(candidate),
  nativeShip: sha256(nativeShip),
  nativeWorld: sha256(nativeWorld),
  browserResults,
  originalGlowSha: sha256(originalGlow),
  pruneSha: sha256(prune),
  projects: {},
};
for (const [label, original, pruning] of variants) {
  if (label !== 'correct' && original === originalGlow && pruning === prune)
    throw Error('wrong-source mutant did not modify compiled bytes');
  const dir = path.join(out, label);
  fs.mkdirSync(dir, { recursive: true });
  const code = test(original, pruning);
  fs.writeFileSync(path.join(dir, 'Proof.cs'), code);
  fs.writeFileSync(path.join(dir, 'Proof.csproj'), csproj);
  manifest.projects[label] = sha256(code);
}
fs.writeFileSync(path.join(out, 'manifest.json'), JSON.stringify(manifest, null, 2) + '\n');
console.log(
  'PASS original browser source-executed MAT_GLOW true, MAT_CLOAK false, gas false; generated exact installed method/lambda and 3 compiled wrong-source projects:',
  out,
);
