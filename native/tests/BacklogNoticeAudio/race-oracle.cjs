'use strict';
const fs = require('node:fs'),
  path = require('node:path'),
  vm = require('node:vm'),
  assert = require('node:assert/strict');
const b = fs.readFileSync(path.resolve(__dirname, '../../../public/_partB.js'), 'utf8');
const start = b.indexOf('const fmtRace = t => {'),
  end = b.indexOf('function raceHud(', start);
assert(start > 0 && end > start);
const cues = [];
const state = {
  G: { sector: 'haven', state: 'match', race: null },
  N: { ping: 0 },
  S: { RACES: { haven: { name: 'Haven', par: [10, 20, 30] } }, RACE_MEDALS: ['gold', 'silver', 'bronze'] },
  performance: { now: () => 2000 },
  sfx: name => cues.push(name),
  centerMsg() {},
};
vm.runInNewContext(b.slice(start, end) + '\nglobalThis.acceptedRace=raceMsg;', state, { timeout: 1000 });
state.acceptedRace({ k: 'go', next: 1, n: 8 });
state.acceptedRace({ k: 'gate', next: 2, at: 3 });
state.acceptedRace({ k: 'end', time: 12, best: 13, medal: 1, pb: true, cr: 0, rank: 0 });
state.acceptedRace({ k: 'go', next: 1, n: 8 });
state.acceptedRace({ k: 'off', why: 'Stopped' });
assert.deepEqual(cues, ['step', 'ui', 'cap', 'step', 'lost']);
fs.writeFileSync(
  path.join(__dirname, 'race-oracle.json'),
  JSON.stringify({ originalRaceMessageSoundKeys: cues }, null, 2) + '\n',
);
console.log('original raceMsg executed go/gate/end/off sounds', cues.join(','));
