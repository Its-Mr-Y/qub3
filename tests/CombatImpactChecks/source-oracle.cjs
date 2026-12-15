'use strict';
// Execute the pinned original browser SFX and finite event routes. No fixture
// replacement in ordinary verification, no browser WebAudio PCM assertion.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const crypto = require('node:crypto');
const root = path.resolve(__dirname, '../..');
const source = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
const sha = crypto.createHash('sha256').update(source).digest('hex');
const sound = source.slice(source.indexOf('const SFX = {'), source.indexOf('const nearbyEngines ='));
const math = Object.create(Math);
math.random = () => 0.5; // sample original random-delay range at its midpoint
let parts = [];
const ctx = {
  voice: (wave, f0, f1, dur, vol, opts = {}) => parts.push({ wave, f0, f1, dur, vol, opts }),
  noise: (dur, vol, filter, f0, f1, opts = {}) => parts.push({ wave: 'noise', filter, f0, f1, dur, vol, opts }),
  Math: math,
  AC: { currentTime: 4 },
  lastS: {},
  cam: { position: {} },
  clamp: (v, a, b) => Math.max(a, Math.min(b, v)),
};
vm.createContext(ctx);
vm.runInContext(sound + '\nthis.originalSfx=sfx;', ctx);
const sounds = {};
for (const name of ['pop', 'boom', 'kill']) {
  parts = [];
  ctx.originalSfx(name);
  sounds[name] = JSON.parse(JSON.stringify(parts));
  parts = [];
  ctx.originalSfx(name);
  if (parts.length) throw Error(name + ' original debounce unexpectedly absent');
}
const calls = [];
let victim = {
  alive: true,
  name: 'Remote',
  pos: { set() {} },
  vel: { set() {} },
  mesh: { visible: true },
  shimmer: { visible: true },
  trail: { l: { visible: true } },
};
let own = {
  alive: true,
  name: 'Own',
  pos: { set() {} },
  vel: { set() {} },
  mesh: { visible: true },
  shimmer: { visible: true },
  trail: { l: { visible: true } },
};
const game = {
  byId: new Map([
    [7, own],
    [8, victim],
  ]),
  ships: [own, victim],
  myId: 7,
  t: 0,
  confirmedDock: false,
};
const fx = {
  G: game,
  P: own,
  sfx: k => calls.push(k),
  explode: () => calls.push('boom'),
  addFeed: () => {},
  feedText: () => {},
  centerMsg: () => {},
  rumble: () => {},
  killLocal: null,
};
vm.createContext(fx);
const kill = source.slice(
  source.indexOf('function killLocal('),
  source.indexOf('function onEnd(', source.indexOf('function killLocal(')),
);
vm.runInContext(kill + '\nthis.originalKill=killLocal;', fx);
fx.originalKill(victim, own, 0, false);
if (JSON.stringify(calls) !== '["boom","kill"]') throw Error('original remote killed by own route');
calls.length = 0;
victim.alive = true;
fx.originalKill(victim, own, 0, true);
if (JSON.stringify(calls) !== '["kill"]') throw Error('original swallowed route');
calls.length = 0;
victim.alive = true;
fx.originalKill(victim, null, 0, false);
if (JSON.stringify(calls) !== '["boom"]') throw Error('original uncredited death route');
calls.length = 0;
const chain = {
  set() {
    return this;
  },
  normalize() {
    return this;
  },
  multiplyScalar() {
    return this;
  },
};
Object.assign(fx, {
  T: {
    Vector3: class {
      constructor(x, y, z) {
        this.x = x;
        this.y = y;
        this.z = z;
      }
    },
  },
  _d: chain,
  flash: () => {},
  spawnP: () => {},
  rnd: () => 0.5,
  pick: a => a[0],
});
const onEvent = source.slice(source.indexOf('function onEvent('), source.indexOf('function killLocal('));
vm.runInContext(onEvent + '\nthis.originalEvent=onEvent;', fx);
fx.originalEvent(['b', 0, 1, 2, 3, 4]);
if (JSON.stringify(calls) !== '["pop"]') throw Error('original projectile burst route: ' + JSON.stringify(calls));
calls.length = 0;
victim.alive = true;
fx.originalEvent(['k', 7, 8, 1, 2, 3, 0, 0, 0, 0]);
if (JSON.stringify(calls) !== '["boom","kill"]') throw Error('original credited kill event route');
calls.length = 0;
// Independent ideal-oscillator arithmetic from executed source parameters; not
// actual WebAudio filter/convolution/compressor PCM or output to speakers.
const pcm = [];
for (const name of ['pop', 'boom', 'kill']) {
  const part = sounds[name].find(p => p.wave === 'sine' || p.wave === 'triangle');
  for (const rate of [22050, 44100, 48000, 96000]) {
    const indices = [
      0,
      1,
      Math.floor(rate * 0.004),
      Math.floor(rate * 0.013),
      Math.floor(rate * 0.049),
      Math.floor(rate * 0.075),
    ];
    const values = [];
    let phase = 0;
    for (let i = 0; i <= indices[indices.length - 1]; i++) {
      const t = i / rate;
      const freq = part.f0 * Math.pow(Math.max(20, part.f1) / part.f0, t / part.dur);
      const gain =
        t < 0.004
          ? 0.0001 * Math.pow(Math.max(0.0002, part.vol) / 0.0001, t / 0.004)
          : Math.max(0.0002, part.vol) *
            Math.pow(0.0001 / Math.max(0.0002, part.vol), (t - 0.004) / (part.dur - 0.004));
      const waveform = part.wave === 'triangle' ? (2 / Math.PI) * Math.asin(Math.sin(phase)) : Math.sin(phase);
      if (indices.includes(i)) values.push(Math.fround(waveform * gain));
      phase = (phase + (2 * Math.PI * freq) / rate) % (2 * Math.PI);
    }
    pcm.push({ name, rate, part, indices, values });
  }
}
const fixture = {
  sourceSha256: sha,
  sounds,
  eventRoutes: { burst: ['pop'], creditedDeath: ['boom', 'kill'] },
  pcm,
  deathRoutes: { ownKill: ['boom', 'kill'], swallowed: ['kill'], uncredited: ['boom'] },
};
const location = path.join(root, 'native/fixtures/combat-impact-source.json');
if (process.argv.includes('--write')) {
  fs.writeFileSync(location, JSON.stringify(fixture, null, 2) + '\n');
  console.log('Wrote reviewed new impact fixture');
} else {
  if (JSON.stringify(JSON.parse(fs.readFileSync(location))) !== JSON.stringify(fixture))
    throw Error('immutable original impact oracle or reviewed fixture drift');
  console.log('PASS original pop/boom/kill synthesis, debounce, event bursts, credited/whale/uncredited death');
}
