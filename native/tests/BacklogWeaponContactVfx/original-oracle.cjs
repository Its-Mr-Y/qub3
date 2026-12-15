// Executes the original beamFx and original 'b' branch (not a manually rewritten port).
const fs = require('fs'),
  path = require('path'),
  vm = require('vm');
const root = path.resolve(__dirname, '../../..');
const a = fs.readFileSync(path.join(root, 'public/_partA.js'), 'utf8');
const b = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
const beam = a.slice(
  a.indexOf('function beamFx(e, w) {'),
  a.indexOf('// draws every live beam', a.indexOf('function beamFx(e, w) {')),
);
const blast =
  b
    .slice(
      b.indexOf("} else if (k === 'b') {"),
      b.indexOf("} else if (k === 'vx') {", b.indexOf("} else if (k === 'b') {")),
    )
    .replace(/^\} else if \(k === 'b'\) \{/, '{') + '}';
if (!beam.includes('spawnP(_bmE') || !blast.includes('for (let i = 0; i < 18; i++)'))
  throw Error('oracle source changed');
const flashes = [],
  sparks = [];
class Vec {
  constructor(x = 0, y = 0, z = 0) {
    this.x = x;
    this.y = y;
    this.z = z;
  }
  set(x, y, z) {
    this.x = x;
    this.y = y;
    this.z = z;
    return this;
  }
  copy(o) {
    return this.set(o.x, o.y, o.z);
  }
  multiplyScalar(s) {
    return this.set(this.x * s, this.y * s, this.z * s);
  }
  normalize() {
    let n = Math.hypot(this.x, this.y, this.z);
    return this.multiplyScalar(n ? 1 / n : 0);
  }
}
const sc = {
  T: { Vector3: Vec },
  _bmE: new Vec(),
  _bmL: new Vec(),
  _d: new Vec(),
  S: { srange: (s, slot) => s.range },
  beamEnds: e => sc._bmE.copy(e.end),
  rnd: (a, b) => a + 0.25 * (b - a),
  pick: a => a[0],
  sfx: () => {},
  flash: (p, size, col, life) => flashes.push({ size, col, life }),
  spawnP: (p, v, life, size, col, drag) => sparks.push({ velocity: [v.x, v.y, v.z], life, size, col, drag }),
  Math,
};
vm.createContext(sc);
vm.runInContext(beam, sc);
let cases = [];
for (let [name, hit, length, range] of [
  ['beam-hit', true, 99, 100],
  ['beam-miss-short', false, 98.999, 100],
  ['beam-miss-edge', false, 99, 100],
]) {
  flashes.length = sparks.length = 0;
  sc.beamFx({ hit, len: length, s: { range }, slot: 0, end: new Vec(3, 4, 5) }, { col: 0x9ff4ff });
  cases.push({ name, flashes: [...flashes], sparks: [...sparks] });
}
flashes.length = sparks.length = 0;
sc.e = ['b', 0, 3, 4, 5, 7];
vm.runInContext(blast, sc);
cases.push({ name: 'blast7', flashes: [...flashes], sparks: [...sparks] });
fs.writeFileSync(path.join(__dirname, 'oracle.json'), JSON.stringify(cases, null, 2) + '\n');
console.log(
  'EXEC original beamFx and b branch: ' +
    cases.map(x => `${x.name}:${x.flashes.length} flashes/${x.sparks.length} sparks`).join(', '),
);
