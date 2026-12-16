'use strict';
// Execute current shared rules and browser applyCmd verbatim with an explicit clock.
// No history objects, copied physics, native output or live data form this oracle.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const crypto = require('node:crypto');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../..');
const sha = bytes => crypto.createHash('sha256').update(bytes).digest('hex');
const read = name => fs.readFileSync(path.join(root, name), 'utf8');
function create() {
  let milliseconds = 0;
  const T = require('three');
  const module = { exports: {} };
  class Clock extends Date {
    static now() {
      return milliseconds;
    }
  }
  vm.runInNewContext(read('shared.js'), { module, Date: Clock }, { filename: 'shared.js' });
  const S = module.exports(T);
  const browser = read('public/_partB.js');
  const start = browser.indexOf('function applyCmd(s, c, replay) {');
  const end = browser.indexOf('// authoritative state from the server:', start);
  assert(start >= 0 && end > start);
  const source = browser.slice(start, end);
  const N = require('../../native-protocol.cjs');
  const receipts = {
    'shared.js': sha(read('shared.js')),
    'native-protocol.cjs': sha(read('native-protocol.cjs')),
    'browser applyCmd': sha(source),
  };
  return {
    S,
    T,
    N,
    receipts,
    setClock(ms) {
      milliseconds = ms;
      return (ms % 86400000) / 1000;
    },
    apply(rocks, sector = 'hub', bound = S.SECTORS[sector]?.size || S.ARENA) {
      const context = { S, STEP: S.STEP, rocks, G: { sector, bound, mined: new Map() }, ARENA: S.ARENA };
      return { context, run: vm.runInNewContext('(' + source.trim() + ')', context) };
    },
  };
}
function save(file, value, verify) {
  const bytes = JSON.stringify(value) + '\n';
  const dest = path.join(root, 'native/fixtures', file);
  if (verify) assert.equal(fs.readFileSync(dest, 'utf8'), bytes, file + ': current source execution drift');
  else fs.writeFileSync(dest, bytes);
}
module.exports = { create, save, root, sha, read };
