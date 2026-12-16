// Executed by Node24 OUTSIDE the player. Run the frozen browser engineUpd function
// against fake WebAudio nodes and compare the output with the C# core's targets.
const fs = require('fs');
const vm = require('vm');
const crypto = require('crypto');
const path = require('node:path');
const { current, admit, unchanged, files } = require('./source-admission.cjs');
const source =
  process.argv[2] && process.argv[2] !== '--current'
    ? fs.readFileSync(process.argv[2])
    : admit(
        path.resolve(__dirname, '../..'),
        'public/_partB.js',
        'dd6c110fd2f79f1bdf31c054ef5260d6e5fb17d4d4954b068d0505d6c0cbda31',
      );
const hash = crypto.createHash('sha256').update(source).digest('hex');
if (hash !== (current ? files['public/_partB.js'] : 'dd6c110fd2f79f1bdf31c054ef5260d6e5fb17d4d4954b068d0505d6c0cbda31'))
  throw Error('source changed: ' + hash);
const text = source.toString();
const fn = text.match(/function engineUpd\(\) \{[\s\S]*?\n\}/);
if (!fn) throw Error('engineUpd source missing');
unchanged('engine targets', fn[0]);
const rows = [];
for (const [speed, alive, off, match, boost] of [
  [0, true, false, true, false],
  [12, true, false, true, false],
  [87, true, false, true, true],
  [345, true, true, true, true],
  [200, false, false, true, false],
  [5, true, false, false, true],
  [125, true, false, true, false],
]) {
  const calls = {};
  const param = key => ({
    setTargetAtTime: (v, t, tau) => {
      calls[key] = [v, tau];
    },
  });
  const context = {
    nearbyEngineUpd: () => {},
    ENG: {
      a: { frequency: param('a') },
      b: { frequency: param('b') },
      f: { frequency: param('f') },
      g: { gain: param('g') },
    },
    AC: { currentTime: 1 },
    P: { alive, engineOff: off, boosting: boost, vel: { length: () => speed } },
    G: { state: match ? 'match' : 'menu' },
  };
  vm.runInNewContext(fn[0] + ';engineUpd()', context);
  rows.push([
    speed,
    alive ? 1 : 0,
    off ? 1 : 0,
    match ? 1 : 0,
    boost ? 1 : 0,
    calls.a[0],
    calls.b[0],
    calls.f[0],
    calls.g[0],
    calls.a[1],
    calls.g[1],
  ]);
}
process.stdout.write(rows.map(row => row.join(',')).join('\n') + '\n');
