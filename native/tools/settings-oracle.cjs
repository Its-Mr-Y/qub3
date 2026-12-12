'use strict';
// Read only reviewed handwritten fragments; do not run the browser, build or access services.
const fs = require('node:fs');
const vm = require('node:vm');
const crypto = require('node:crypto');
const assert = require('node:assert/strict');
const root = process.argv[2] || require('node:path').join(__dirname, '../..');
if (!root) throw new Error('Pass repository root (read only)');
const files = ['_partA.js', '_partB.js', '_partC.js', '_visuals.js', '_head.html'];
const src = Object.fromEntries(files.map(f => [f, fs.readFileSync(root + '/public/' + f, 'utf8')]));
for (const f of files) console.log(f + ' sha256 ' + crypto.createHash('sha256').update(src[f]).digest('hex'));
const start = src['_partA.js'].indexOf('me.set = Object.assign(');
const end = src['_partA.js'].indexOf('\n  me.set || {},', start);
assert(start > 0 && end > start);
const fragment = src['_partA.js'].slice(start, end);
const object = fragment.slice(fragment.indexOf('{'), fragment.lastIndexOf('},') + 1);
const defaults = vm.runInNewContext('(' + object + ')', { me: { set: null } }, { timeout: 1000 });
const settings = src['_partC.js'];
const getRange = key => {
  const match = settings.match(new RegExp("range\\('" + key + "', '[^']+', ([\\d.]+), ([\\d.]+), ([\\d.]+),"));
  assert(match, 'missing browser range ' + key);
  return match.slice(1).map(Number);
};
const cap = settings.match(/\[0, 'Unlimited'\][\s\S]*?\[240, '240'\]/);
assert(cap);
const caps = [...cap[0].matchAll(/\[(\d+), '/g)].map(x => Number(x[1]));
const model = fs.readFileSync(root + '/native/Unity/Assets/QUB3/Runtime/NativeSettings.cs', 'utf8');
function check(browser, match, explanation) {
  assert(match, explanation + ' native model declaration missing');
  assert.equal(Number(match[1]), browser, explanation);
}
check(defaults.fov, model.match(/Fov = (\d+)/), 'FOV default');
check(defaults.fpsCap, model.match(/FrameCap = (\d+)/), 'frame cap default');
check(defaults.master, model.match(/Master = (\.[\d]+)f/), 'music master default');
check(defaults.music, model.match(/Music = (\.[\d]+)f/), 'music volume default');
check(defaults.eng, model.match(/Engine = (\d+)f/), 'engine volume default');
assert.equal(defaults.bgMute, true);
assert.equal(defaults.cockpit, false);
assert.equal(defaults.visuals, true); // Not a Unity enhanced-graphics guarantee.
assert.deepEqual(getRange('fov'), [60, 100, 1]);
assert.deepEqual(getRange('master'), [0, 1, 0.05]);
assert.deepEqual(getRange('music'), [0, 1, 0.05]);
assert.deepEqual(getRange('eng'), [0, 1, 0.05]);
assert.deepEqual(getRange('padDead'), [0.05, 0.35, 0.01]);
assert.deepEqual(getRange('padSens'), [0.4, 2, 0.1]);
assert.deepEqual(caps, [0, 30, 60, 120, 144, 165, 240]);
const nativeCaps = [...model.match(/FrameCaps = \{ ([^}]+) \}/)[1].matchAll(/\d+/g)].map(x => Number(x[0]));
assert.deepEqual(nativeCaps, caps);
assert(settings.includes("${check('cockpit', 'Cockpit view"));
assert(src['_partB.js'].includes('me.set.master * me.set.music'));
assert(src['_partB.js'].includes('BUS.gain.value = muted ? 0 : me.set.master;'));
assert(src['_partB.js'].includes('ENGB.gain.value = me.set.eng;'));
assert(src['_visuals.js'].includes('Enhanced graphics'));
assert(src['_head.html'].includes('id="setov"'));
// Deliberately mutate only the extracted controls and verify the same contract rejects them.
const equalFov = ([lo, hi, step]) => assert.deepEqual([lo, hi, step], [60, 100, 1]);
const equalMusic = value => assert.equal(value, Number(model.match(/Music = (\.[\d]+)f/)[1]));
const equalCaps = values => assert.deepEqual(values, nativeCaps);
assert.throws(() => equalFov([60, 90, 1]));
assert.throws(() => equalMusic(0.5));
assert.throws(() => assert.equal(0.5, Number(model.match(/Engine = (\d+)f/)[1])));
assert.throws(() => assert.deepEqual([0, 2, 0.05], getRange('eng')));
assert.throws(() => equalCaps([0, 30, 60, 120]));
console.log('browser settings source oracle PASS (engine/default/range/frame cap/negative controls)');
