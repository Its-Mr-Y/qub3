'use strict';
// Explicit wrong-variant controls execute scratch module copies only.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const path = require('node:path');
const root = path.join(__dirname, '../..');
const source = fs.readFileSync(path.join(root, 'native-protocol.cjs'), 'utf8');
const request = { name: 'qub3-native', major: 1, minor: 6 };
function load(from) {
  const module = { exports: {} };
  vm.runInNewContext(from, { require, __dirname: root, module, exports: module.exports, Set, Number, Math });
  return module.exports;
}
const variants = [
  [source.replace('MINOR = 7;', 'MINOR = 5;'), n => n.negotiate(request, true).protocol.minor !== 6, 'minor downgrade'],
  [
    source.replace("...(request.minor >= 5 ? ['skill-requests'] : []),", '...(request.minor >= 5 ? [] : []),'),
    n => !n.negotiate(request, true).protocol.features.includes('skill-requests'),
    'missing original skill capability',
  ],
  [
    source.replace(
      'return rig && sector && (flags & 3) === 1 ? flags : flags & ~(32 | 1 | 2);',
      'return rig && sector ? flags : flags & ~(32 | 1 | 2);',
    ),
    n => n.fishingFlags(n.negotiate(request, true).protocol, 34, {}, 'haven') === 34,
    'malformed secondary tool could mine',
  ],
  [
    source.replace(/message.mid === match.id &&\s+message.sp === ship.spawnN/, 'message.mid === match.id'),
    n => n.fishingAction(n.negotiate(request, true).protocol, { mid: 1, sp: 8 }, { id: 1 }, { spawnN: 7 }),
    'stale spawn accepted',
  ],
  [
    source.replace('(fishing(protocol) ? 32 : 0)', '(fishing(protocol) ? 0 : 0)'),
    n => !(n.inputMask(n.negotiate(request, true).protocol) & 32),
    'no fishing bit',
  ],
];
for (const [variant, diverges, reason] of variants) {
  assert.notEqual(variant, source, `mutation applied: ${reason}`);
  assert.ok(diverges(load(variant)), `wrong variant detected: ${reason}`);
}
console.log('PASS', variants.length, 'wrong-variant semantic controls');
