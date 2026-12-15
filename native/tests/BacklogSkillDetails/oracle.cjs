'use strict';
// Execute the ORIGINAL browser SKINFO + skillProgress bodies and shared XP/hackSpec
// in memory. No browser, network, profile writes, or imitation formulas here.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../../..');
const T = require(process.env.QUB3_THREE_PATH || path.join(root, 'node_modules/three'));
const S = require(path.join(root, 'shared.js'))(T);
const packed = JSON.parse(
  fs.readFileSync(path.join(root, 'native/Unity/Assets/Resources/service-catalog.json'), 'utf8'),
);
assert.deepEqual(packed.XP_AT, S.XP_AT, 'Unity resource thresholds must match original shared XP curve');
assert.equal(packed.SKILL_MAX, S.SKILL_MAX, 'Unity resource maximum must match original shared skill max');
const text = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
const begin = text.indexOf('const SKINFO = {');
const end = text.indexOf('// Each map is centred in a 16x16 pixel canvas', begin);
if (begin < 0 || end < 0) throw Error('Original SKINFO unavailable');
const definitions = vm.runInNewContext(`${text.slice(begin, end)}\nSKINFO`, {});
const progressBegin = text.indexOf('function skillProgress(k) {', end);
const progressEnd = text.indexOf('function applySkills(sk, quiet) {', progressBegin);
if (progressBegin < 0 || progressEnd < 0) throw Error('Original skillProgress unavailable');
const context = { S, SKINFO: definitions, me: { skills: {} }, clamp: (n, a, b) => Math.min(b, Math.max(a, n)) };
const progress = vm.runInNewContext(`${text.slice(progressBegin, progressEnd)}\nskillProgress`, context);
const levels = [
  ...new Set([0, 82, 83, 83.75, 174, S.XP_AT[60] + 1, ...S.XP_AT.flatMap(x => [Math.max(0, x - 0.25), x, x + 0.25])]),
];
const cases = [];
for (const key of Object.keys(definitions))
  for (const xp of levels) {
    context.me.skills = { [key]: xp };
    cases.push({ key, xp, progress: progress(key) });
  }
const hackHints = [];
for (const level of Array.from({ length: S.SKILL_MAX }, (_, i) => i + 1)) {
  const wreck = S.hackSpec(0, level),
    cont = S.hackSpec(1, level);
  hackHints.push({
    level,
    text: `At your level: about ${Math.round(wreck.frac * 25)} scrambled tiles and ${Math.round(wreck.time)} s on a wreck, ${Math.round(cont.frac * 36)} and ${Math.round(cont.time)} s on a container`,
  });
}
process.stdout.write(
  JSON.stringify({
    source: 'public/_partB.js SKINFO/skillProgress, shared.js XP_AT/hackSpec',
    max: S.SKILL_MAX,
    xpAt: S.XP_AT,
    definitions,
    cases,
    hackHints,
  }) + '\n',
);
