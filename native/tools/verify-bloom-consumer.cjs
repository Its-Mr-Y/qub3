#!/usr/bin/env node
'use strict';
// Original independent VIS.features.bloom toggle and installed WorldView forwarder.
// Settings owner 729's persistence/UI is a separate, not-yet-committed dependency.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const root = path.resolve(__dirname, '../..');
const read = p => fs.readFileSync(path.join(root, p), 'utf8');
const browser = read('public/_visuals.js');
const world = read('native/Unity/Assets/QUB3/Runtime/WorldView.cs');
const candidate = read('native/Unity/Assets/QUB3/Runtime/SelectiveBloomCandidate.cs');
let checks = 0;
function check(ok, label) {
  checks++;
  if (!ok) throw Error(label);
}
const begin = browser.indexOf('function setVisualFeature('),
  end = browser.indexOf('function visualSettingsHTML(', begin);
check(begin >= 0 && end > begin, 'original VIS feature setter missing');
const source = browser.slice(begin, end);
const visual = {
  active: true,
  features: { bloom: true, materials: true, shadows: true, combat: true, atmosphere: true, detail: true },
  stats: {},
  times: [],
  cpu: [],
  skipUntil: 0,
};
const me = { set: {} };
let saved = 0,
  synced = 0;
const sandbox = {
  VIS: visual,
  VIS_FEATURES: { bloom: 'Selective bloom', materials: 'Ship finishes' },
  VIS_SHADOW: { last: 0 },
  me,
  saveMe: () => saved++,
  visualSync: () => synced++,
  performance: { now: () => 12 },
  scene: { traverse: callback => callback({}) },
};
vm.createContext(sandbox);
vm.runInContext(source, sandbox);
vm.runInContext('setVisualFeature("bloom", false)', sandbox);
check(
  visual.features.bloom === false && visual.active === true,
  'original bloom off must not disable enhanced graphics',
);
check(
  visual.features.materials &&
    visual.features.shadows &&
    visual.features.combat &&
    visual.features.atmosphere &&
    visual.features.detail,
  'other original enhanced feature intentions unchanged',
);
check(
  me.set.visualFeatures.bloom === false && saved === 1 && synced === 1,
  'original bloom off preference saved without inventing effects',
);
vm.runInContext('setVisualFeature("bloom", true)', sandbox);
check(
  visual.features.bloom === true && visual.active && me.set.visualFeatures.bloom === true && saved === 2,
  'original bloom re-enable does not touch materials or enhanced toggle',
);
function forwarder(src) {
  const a = src.indexOf('public bool VisualBloom'),
    b = src.indexOf('public bool EnhancedGraphics', a);
  if (a < 0 || b < a) return false;
  const prop = src.slice(a, b);
  return (
    src.includes('bool visualBloom = true;') &&
    prop.includes('get => visualBloom;') &&
    prop.includes('if (visualBloom == value) return;') &&
    prop.includes('visualBloom = value;') &&
    prop.includes('if (selectiveBloom) selectiveBloom.BloomFeature = value;') &&
    !prop.includes('enhancedGraphics = value;') &&
    !prop.includes('shipShield?.ModeChanged()') &&
    !prop.includes('selectiveBloom.ClearSources()') &&
    src.includes('selectiveBloom.BloomFeature = visualBloom;') &&
    src.includes('if (!value) selectiveBloom.ClearSources();')
  ); // retained in separate EnhancedGraphics setter
}
check(forwarder(world), 'native bloom leaf must forward only to BloomFeature and preserve existing enhanced on/off');
check(
  candidate.includes('public bool BloomFeature { get; set; } = true;') &&
    candidate.includes('SelectiveBloomPolicy.NeedsSceneDepth(EnhancedGraphics,') &&
    candidate.includes('BloomFeature, Supported(), sources.Count') &&
    candidate.includes('SelectiveBloomPolicy.Active(EnhancedGraphics, BloomFeature, supported)'),
  'native finish/depth/cockpit gate must read both independent toggles',
);
for (const [name, from, to] of [
  ['default off', 'bool visualBloom = true;', 'bool visualBloom = false;'],
  ['wrong enhanced target', 'selectiveBloom.BloomFeature = value;', 'selectiveBloom.EnhancedGraphics = value;'],
  ['missing live forward', 'if (selectiveBloom) selectiveBloom.BloomFeature = value;', '/* no bloom effect forward */'],
  ['missing awake state', 'selectiveBloom.BloomFeature = visualBloom;', '/* lost prior user setting */'],
  ['accidentally disables enhancements', 'visualBloom = value;', 'visualBloom = value; enhancedGraphics = value;'],
  ['resets shield state', 'visualBloom = value;', 'visualBloom = value; shipShield?.ModeChanged();'],
  ['retires all sources', 'visualBloom = value;', 'visualBloom = value; selectiveBloom.ClearSources();'],
]) {
  check(world.includes(from), `mutation target missing: ${name}`);
  check(!forwarder(world.replace(from, to)), `live wrong-target source variant survived: ${name}`);
}
console.log(
  `PASS original browser independent Bloom/installed forwarder ${checks} checks, 7 wrong-target source variants; property only, settings/GPU unrun`,
);
