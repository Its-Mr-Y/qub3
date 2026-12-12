// Reviewed peer contribution; executes only extracted spawn with synthetic stubs.
'use strict';
// Executes the extracted, unmodified Match.spawn method only, with synthetic in-memory stubs.
// Does not load server.js as a module or start a service.
const fs = require('fs');
const vm = require('vm');
const assert = require('assert');
const source = require('node:path').resolve(__dirname, '../..');
const text = fs.readFileSync(`${source}/server.js`, 'utf8');
const start = text.indexOf('  spawn(s, first) {');
const end = text.indexOf('  inLoadout() {', start);
assert(start >= 0 && end > start, 'Match.spawn method found');
let method = text.slice(start, end);
if (process.argv.includes('--historical')) {
  const fix = '    if (s.human && s.human.native) {\n      s.inLast = 0;\n      s.ack = 0;\n    }\n';
  assert(method.includes(fix), 'expected current native-only fix to remove in historical reproduction');
  method = method.replace(fix, '');
}
const context = {
  S: {
    spawnAt: s => {
      s.spawnN++;
    },
    sectorSpot: () => null,
  },
  histPush: () => {},
  v3: () => [0, 0, 0],
  r4: x => x,
  T: {
    Vector3: class {
      copy() {
        return this;
      }
    },
  },
  Math,
  Date,
};
const match = vm.runInNewContext(`({ ${method} })`, context);
match.sector = 'hub';
match.ev = [];
match.cd = 0;
match.cfg = { pve: false };
const ship = {
  human: { native: { minor: 1 } },
  pos: {},
  q: { x: 0, y: 0, z: 0, w: 1 },
  vel: {},
  spawnN: 1,
  inLast: 712,
  ack: 710,
  inQ: [[712]],
  hist: null,
};
match.spawn(ship, false);
assert.equal(ship.spawnN, 2, 'epoch advanced');
assert.equal(ship.inQ.length, 0, 'old pending commands cleared');
assert.equal(ship.inLast, 0, 'new spawn must accept seq=1 rather than retaining old inLast');
assert.equal(ship.ack, 0, 'first new-spawn m must have ack=0 so Core resumes play');
const browser = {
  ...ship,
  human: { native: null },
  spawnN: 2,
  inLast: 819,
  ack: 817,
  inQ: [[819]],
  hist: null,
  pp: null,
};
match.spawn(browser, false);
assert.equal(browser.inLast, 819, 'browser sequence semantics retained');
assert.equal(browser.ack, 817, 'browser ack semantics retained');
console.log('PASS extracted server spawn resets only native counters; browser counters retained (synthetic ships)');
