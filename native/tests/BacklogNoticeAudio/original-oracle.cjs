'use strict';
const fs = require('node:fs'),
  path = require('node:path'),
  vm = require('node:vm'),
  assert = require('node:assert/strict');
const source = fs.readFileSync(path.resolve(__dirname, '../../../public/_partB.js'), 'utf8');
const start = source.indexOf('const SFX = {'),
  end = source.indexOf('function sfx(k,', start);
assert(start > 0 && end > start);
let parts = [];
const context = vm.createContext({
  voice: (type, from, to, duration, volume, opts = {}) =>
    parts.push({
      wave: type,
      filter: opts.ff ? 'lowpass' : 'none',
      from,
      to,
      seconds: duration,
      volume,
      delay: opts.at || 0,
      cutoff: opts.ff || 0,
      q: 0.8,
      send: opts.rev === undefined ? 0.25 : opts.rev,
    }),
  noise: (duration, volume, filter, from, to, opts = {}) =>
    parts.push({
      wave: 'noise',
      filter,
      from,
      to,
      seconds: duration,
      volume,
      delay: opts.at || 0,
      cutoff: 0,
      q: opts.q || 0.8,
      send: opts.rev === undefined ? 0.3 : opts.rev,
    }),
});
vm.runInContext(source.slice(start, end) + '\nglobalThis.playOriginal=SFX;', context, { timeout: 1000 });
const sounds = ['hit', 'weak', 'hurt', 'ui', 'step', 'cap', 'lost', 'ready', 'locked', 'lockw'];
const rows = sounds.map(name => {
  parts = [];
  assert.equal(typeof context.playOriginal[name], 'function');
  context.playOriginal[name](1);
  return { name, parts: JSON.parse(JSON.stringify(parts)) };
});
assert.deepEqual(
  rows.map(x => x.parts.length),
  [1, 1, 1, 1, 2, 3, 3, 1, 2, 1],
);
fs.writeFileSync(
  path.join(__dirname, 'oracle.json'),
  JSON.stringify({ source: 'public/_partB.js SFX original voice/noise call expressions', rows }, null, 2) + '\n',
);
console.log('source-executed original notice SFX', rows.map(x => x.name + ':' + x.parts.length).join(' '));
