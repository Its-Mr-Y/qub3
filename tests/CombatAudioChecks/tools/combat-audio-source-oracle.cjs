// Default verification never regenerates fixtures. --write is deliberate and offline.
const fs = require('node:fs');
const vm = require('node:vm');
const path = require('node:path');
const crypto = require('node:crypto');
const sourcePath = path.join(process.env.QUB3_SOURCE || path.resolve(__dirname, '../../..'), 'public/_partB.js');
const { current, admit } = require('../../../native/tools/source-admission.cjs');
const historicalSource = 'dd6c110fd2f79f1bdf31c054ef5260d6e5fb17d4d4954b068d0505d6c0cbda31';
const src = admit(path.dirname(path.dirname(sourcePath)), 'public/_partB.js', historicalSource).toString();
const start = src.indexOf('const SFX = {'),
  end = src.indexOf('const nearbyEngines =', start);
if (start < 0 || end < 0) throw Error('original synthesis section missing');
let parts = [];
const ctx = {
  voice: (wave, f0, f1, dur, vol, opts = {}) => parts.push({ wave, f0, f1, dur, vol, opts }),
  noise: (dur, vol, filter, f0, f1, opts = {}) => parts.push({ wave: 'noise', filter, f0, f1, dur, vol, opts }),
  AC: { currentTime: 2 },
  lastS: {},
  cam: { position: {} },
  clamp: (v, a, b) => Math.max(a, Math.min(b, v)),
};
vm.createContext(ctx);
vm.runInContext(src.slice(start, end) + '\nthis.sfx=sfx;', ctx);
const sounds = {};
for (let key of ['laser', 'kinetic', 'rocket', 'mag', 'oh']) {
  parts = [];
  ctx.sfx(key);
  sounds[key] = JSON.parse(JSON.stringify(parts));
  parts = [];
  ctx.sfx(key); // browser 35ms key debounce, at same AudioContext time
  if (parts.length) throw Error('source debounce failed: ' + key);
}
// Execute the original sfx distance gate and per-key 35ms rate limit.
const distance = {};
for (const metres of [0, 350, 687, 700]) {
  ctx.AC.currentTime += 0.1;
  parts = [];
  ctx.sfx('laser', { distanceTo: () => metres });
  distance[metres] = JSON.parse(JSON.stringify(parts));
}
if (distance[0].length !== 2 || distance[350][0].vol !== 0.025 || distance[687].length || distance[700].length)
  throw Error('source distance gate drift');
// Independent dry-sine mathematical reference for source-executed oscillator parts;
// not rendered WebAudio AudioContext PCM, filter, convolution, compressor, or speaker output.
const pcm = [];
for (let key of ['laser', 'kinetic', 'rocket']) {
  const part = sounds[key].find(p => p.wave === 'sine');
  for (let rate of [22050, 44100, 48000, 96000]) {
    let phase = 0,
      values = [],
      indices = [
        0,
        1,
        Math.floor(rate * 0.004),
        Math.floor(rate * 0.013),
        Math.floor(rate * 0.049),
        Math.floor(rate * 0.075),
      ];
    for (let i = 0; i <= indices[indices.length - 1]; i++) {
      let t = i / rate,
        freq = part.f0 * Math.pow(Math.max(20, part.f1) / part.f0, t / part.dur);
      let gain =
        t < 0.004
          ? 0.0001 * Math.pow(Math.max(0.0002, part.vol) / 0.0001, t / 0.004)
          : Math.max(0.0002, part.vol) *
            Math.pow(0.0001 / Math.max(0.0002, part.vol), (t - 0.004) / (part.dur - 0.004));
      if (indices.includes(i)) values.push(Math.fround(Math.sin(phase) * gain));
      phase = (phase + (2 * Math.PI * freq) / rate) % (2 * Math.PI);
    }
    pcm.push({ key, rate, part, indices, values });
  }
}
const result = { sourceSha256: crypto.createHash('sha256').update(src).digest('hex'), sounds, distance, pcm };
const file = path.join(__dirname, '../../../native/fixtures/combat-audio-source.json');
if (process.argv.includes('--write')) {
  fs.writeFileSync(file, JSON.stringify(result, null, 2) + '\n');
  console.log('Wrote source oracle fixture');
} else {
  const expected = JSON.parse(fs.readFileSync(file));
  // The frozen receipt still identifies historical bytes, not the admitted current file.
  if (expected.sourceSha256 !== historicalSource) throw Error('historical audio receipt changed');
  if (current) {
    const { sourceSha256, ...frozenOutputs } = expected;
    const { sourceSha256: currentSha256, ...currentOutputs } = result;
    if (JSON.stringify(frozenOutputs) !== JSON.stringify(currentOutputs))
      throw Error('current audio differs from frozen outputs');
  } else if (JSON.stringify(expected) !== JSON.stringify(result)) {
    throw Error('source oracle drift; inspect source and regenerate deliberately');
  }
  console.log('Source-executed sound calls, debounce, 12 dry sine-rate oracles verified');
}
