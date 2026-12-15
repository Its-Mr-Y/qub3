'use strict';
// Focused original-browser policy execution + exact current host negative controls.
// Source text guards are not runtime shader/GPU acceptance.
const fs = require('node:fs');
const vm = require('node:vm');
const path = require('node:path');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../../..');
const read = p => fs.readFileSync(path.join(root, p), 'utf8');
const browser = read('public/_visuals.js'),
  extras = read('public/_visualfx.js'),
  rocks = read('public/_partA.js');
const pref = read('native/Unity/Assets/QUB3/Runtime/NativeSettings.cs');
const panel = read('native/Unity/Assets/QUB3/Runtime/NativeSettingsPanel.cs');
const world = read('native/Unity/Assets/QUB3/Runtime/WorldView.cs');
const sector = read('native/Unity/Assets/QUB3/Runtime/SectorView.cs');
const finish = read('native/Unity/Assets/QUB3/Runtime/NativeOriginalFinishSurface.cs');
const smoke = read('native/Unity/Assets/QUB3/Runtime/NativeSettingsSmoke.cs');
const between = (text, first, last) => {
  const a = text.indexOf(first);
  const b = text.indexOf(last, a + first.length);
  assert(a >= 0 && b > a, 'source snippet anchors remain present: ' + first);
  return text.slice(a, b);
};
const init = between(browser, 'const VIS_FEATURES = {', 'const VIS_BASE = {');
const sync = between(browser, 'function visualSync() {', 'visualExtrasSync();');
const detail = between(extras, 'VIS_DETAIL.value = VIS.features.detail ? 1 : 0;', 'visualAtmosphereSync();');
const sourceRocks = between(rocks, 'const RSTAT = { chunks:', 'const chKey = ');
function browserPolicies(features, quality, active) {
  const context = vm.createContext({
    me: { set: { visualFeatures: features, quality } },
    Map,
    visualSupported() {
      return true;
    },
    R: {},
  });
  vm.runInContext(init + '\nthis.visual=VIS; this.defaults=VIS_FEATURES;', context);
  vm.runInContext(
    (sync + '\nreturn finishes;\n}') // wrap the unclosed original function body
      .replace('function visualSync() {', 'function visualFinishEnabled() {') +
      '\nthis.finishEnabled=visualFinishEnabled;',
    context,
  );
  context.visual.active = active;
  vm.runInContext('const VIS_DETAIL={value:-1};' + detail + 'this.detailEnabled=VIS_DETAIL.value;', context);
  const distance = vm.runInContext(sourceRocks + 'rockLod();', context);
  return { context, enabled: context.finishEnabled(), detail: context.detailEnabled, distance };
}
for (const q of [
  ['low', 320],
  ['medium', 560],
  ['high', 820],
  ['bad', 820],
]) {
  const actual = browserPolicies({}, q[0], true);
  assert.equal(actual.distance, q[1], 'executed original rock quality ' + q[0]);
}
for (const active of [false, true])
  for (const materials of [false, true])
    for (const detailEnabled of [false, true]) {
      const f = { materials, detail: detailEnabled };
      const actual = browserPolicies(f, 'high', active);
      assert.equal(actual.enabled, active && materials, 'browser VIS.active x independent materials');
      assert.equal(actual.detail, detailEnabled ? 1 : 0, 'browser detail independent of active/materials');
    }
const d = browserPolicies({}, 'high', true);
assert.equal(d.context.visual.features.materials, true, 'missing browser materials default true');
assert.equal(d.context.visual.features.detail, true, 'missing browser detail default true');
assert.equal(
  browserPolicies({ materials: 0, detail: 'no' }, 'medium', true).enabled,
  true,
  'browser disables on literal false only',
);
function check(w = world, p = panel, n = pref, v = sector, f = finish, s = smoke) {
  const rows = [...p.matchAll(/\bRow\((\d+),\s*"/g)].map(m => Number(m[1]));
  const coreRows = rows.filter(index => index < 18);
  const input = [...p.matchAll(/\bInputRow\((\d+),\s*"/g)].map(m => Number(m[1]));
  return (
    rows.length === 22 &&
    // Settings rows are grouped into sections; require each id 0..17 plus 86/89/90/95 exactly once.
    new Set(rows).size === 22 &&
    coreRows.length === 18 &&
    coreRows.every(index => index >= 0 && index < 18) &&
    rows.includes(86) &&
    rows.includes(89) &&
    rows.includes(90) &&
    rows.includes(95) &&
    input.length === 7 &&
    input.every((index, i) => index === 20 + i) &&
    p.includes('int count = 22 + 7 + Bindable.Length * 2 + 3;') &&
    p.includes('if (selected < 18)') &&
    p.includes('selected == 18)') &&
    p.includes('selected == 19) ClosePanel();') &&
    p.includes('int kIndex = 27 + row * 2') &&
    p.includes('int resetInputIndex = 27 + Bindable.Length * 2') &&
    p.includes('view.VisualMaterials = Model.VisualMaterials;') &&
    p.includes('view.VisualDetail = Model.VisualDetail;') &&
    p.includes('Model.VisualMaterials = fresh.VisualMaterials;') &&
    p.includes('Model.VisualDetail = fresh.VisualDetail;') &&
    n.includes('VisualMaterials = ReadBool(store, VisualPrefix + "materials", true)') &&
    n.includes('VisualDetail = ReadBool(store, VisualPrefix + "detail", true)') &&
    n.includes('store.Write(VisualPrefix + "materials", VisualMaterials ? "1" : "0");') &&
    n.includes('store.Write(VisualPrefix + "detail", VisualDetail ? "1" : "0");') &&
    n.includes('VisualMaterials = defaults.VisualMaterials;') &&
    n.includes('VisualDetail = defaults.VisualDetail;') &&
    w.includes('if (!value) RetireFinishes();') &&
    w.includes('if (!enhancedGraphics || !visualMaterials || finishUnavailable)') &&
    w.includes('if (cloaked) return;') &&
    w.includes('finishSurface.Apply(id, actor.Model, loadout, stage, true, visualDetail);') &&
    w.includes('shipSurface?.Hide(pair.Key);\n                    finishSurface?.Retire(pair.Key);') &&
    w.includes('if (previousModel && previousModel != actor.Model)') &&
    w.includes('finishSurface?.Retire(item.Key);') &&
    w.includes('if (sectorView != null) sectorView.VisualQuality = visualQuality;') &&
    w.includes('sectorView.VisualQuality = visualQuality;') &&
    f.includes('renderer.sharedMaterial.shader!=OriginalArt.Lit.shader') &&
    f.includes('prior.Detail!=detail') &&
    f.includes('!shader.isSupported') &&
    f.includes('if(registered)Retire(actorId);') &&
    f.includes('OwnedUnityResources.Release(derived);') &&
    f.includes('if(binding.Owner)binding.Owner.Mesh=null;') &&
    v.includes('visualQuality == NativeVisualQuality.Low ? 320') &&
    v.includes('visualQuality == NativeVisualQuality.Medium ? 560 : 820') &&
    v.includes('bool showFine = distance < lod && rock.FineRevision == revision;') &&
    v.includes('if (distance > lod * 1.5)') &&
    s.includes('static int Actions => Plan.Length;') &&
    s.includes('new StepSpec(StepKind.MoveDown, 2, 18, "Reset selected")') &&
    s.includes('new StepSpec(StepKind.MoveDown, 2, 19, "Close selected")') &&
    s.includes('new StepSpec(StepKind.PadEast, 0, -1, "pad East closed settings without resuming flight")') &&
    s.includes('NativeSettings.VisualPrefix + "materials"') &&
    s.includes('NativeSettings.VisualPrefix + "detail"')
  );
}
assert(check(), 'current actual source routing/settings/visibility/quality contract');
let wrong = 0;
for (const [label, index, before, after] of [
  [
    'finish gate AND',
    0,
    'if (!enhancedGraphics || !visualMaterials || finishUnavailable)',
    'if (!enhancedGraphics && !visualMaterials || finishUnavailable)',
  ],
  ['cloak overwritten', 0, 'if (cloaked) return;', 'if (false) return;'],
  ['stale actor clone', 0, 'finishSurface?.Retire(item.Key);', '// stale actor clone'],
  ['detail not consumed', 0, 'stage, true, visualDetail);', 'stage, true, true);'],
  ['detail row not routed', 1, 'view.VisualDetail = Model.VisualDetail;', '// detail not routed'],
  ['material pref default off', 2, 'VisualPrefix + "materials", true', 'VisualPrefix + "materials", false'],
  ['input row overlap', 1, 'int kIndex = 27 + row * 2', 'int kIndex = 26 + row * 2'],
  [
    'hardcoded high LOD',
    3,
    'visualQuality == NativeVisualQuality.Low ? 320',
    'visualQuality == NativeVisualQuality.Low ? 820',
  ],
  [
    'far cached fine shown',
    3,
    'bool showFine = distance < lod && rock.FineRevision == revision;',
    'bool showFine = rock.FineRevision == revision;',
  ],
  ['broken error rollback', 4, 'if(registered)Retire(actorId);', '// forget private mesh'],
  ['stale detail binding', 4, 'prior.Detail!=detail', 'false'],
  ['unsupported shader exposed', 4, '!shader.isSupported', 'false'],
  ['reset missing key', 2, 'VisualMaterials = defaults.VisualMaterials;', '// materials remain stale'],
  [
    'source smoke stale row',
    5,
    'new StepSpec(StepKind.MoveDown, 2, 18, "Reset selected")',
    'new StepSpec(StepKind.MoveDown, 2, 17, "Reset selected")',
  ],
]) {
  const v = [world, panel, pref, sector, finish, smoke];
  assert(v[index].includes(before), label + ' production source');
  v[index] = v[index].replace(before, after);
  assert(!check(...v), 'wrong production variant escaped ' + label);
  wrong++;
}
console.log(
  'PASS original feature defaults/gates/detail + quality executed; current source UI/actor/livery/shader rollback/LOD contract; ' +
    wrong +
    ' production mutants rejected (no player/GPU claim)',
);
