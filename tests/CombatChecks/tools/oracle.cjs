'use strict';
// Executes reviewed shared weapon catalog AND the browser newProj/beamSet functions, not handwritten copies.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const { createRequire } = require('node:module');
const assert = require('node:assert/strict');
const repo = process.env.QUB3_SOURCE || path.resolve(__dirname, '../../..');
const T = createRequire(path.join(repo, 'server.js'))('three');
const S = require(path.join(repo, 'shared.js'))(T);
const native = require(path.join(repo, 'native-protocol.cjs'));
for (const minor of [2, 3]) {
  const protocol = native.negotiate({ name: native.NAME, major: native.MAJOR, minor }, true).protocol;
  assert.equal(native.inputMask(protocol) & 3, 0, 'native weapon input remains masked');
  assert.equal(native.allows(protocol, 'fire'), false, 'no combat operation capability');
}
const browser = fs.readFileSync(path.join(repo, 'public/_partA.js'), 'utf8');
const extract = (start, end) => browser.slice(browser.indexOf(start), browser.indexOf(end, browser.indexOf(start)));
const code =
  extract('function newProj(', '// Pulse Laser beams:') + '\n' + extract('function beamSet(', '// your own held beam');
assert(code.includes('b.life = w.life') && code.includes('e.ttl = BEAM_TTL'));
const context = { T, S, PFREE: [], projs: [], BEAM_TTL: 0.18, BEAMS: new Map(), _bmQ: new T.Quaternion() };
vm.createContext(context);
vm.runInContext(code, context, { filename: 'reviewed browser effect functions' });
const names = ['laser', 'kinetic', 'rocket', 'mag'];
const weapons = names.map(name => {
  const w = S.WEAPONS[name];
  assert(w, name);
  if (w.beam) {
    const ship = { id: 9, q: new T.Quaternion(), lo: { wep: name } };
    context.beamSet(ship, 0, new T.Vector3(0, 0, -1), 850, 0);
    const e = context.BEAMS.get(18);
    return { name, color: w.col, size: w.size, life: e.ttl, beam: true };
  }
  const b = context.newProj(new T.Vector3(1e9, 2, 3), new T.Vector3(0, 0, -w.spd), w, 0, false, 0, name);
  return { name, color: b.col.getHex(), size: b.size, life: b.life, length: b.len, rocket: b.rocket };
});
const shared = fs.readFileSync(path.join(repo, 'shared.js'), 'utf8');
const homingCode = shared.slice(
  shared.indexOf('  function homeStep('),
  shared.indexOf('  // ---------- Haven', shared.indexOf('  function homeStep(')),
);
const hc = {
  _d: new T.Vector3(),
  _v: new T.Vector3(),
  HOME_TURN: 1.6,
  clamp: (x, a, b) => Math.max(a, Math.min(b, x)),
};
vm.createContext(hc);
vm.runInContext(homingCode, hc, { filename: 'reviewed shared homeStep' });
const h = { p: new T.Vector3(), v: new T.Vector3(0, 0, -280) };
assert(hc.homeStep(h, new T.Vector3(100, 0, -200), 0.2));
assert(
  hc.homeStep({ p: new T.Vector3(), v: new T.Vector3(0, 0, -280) }, new T.Vector3(), 0.2),
  'source zero-distance rocket retains lock',
);
assert(
  hc.homeStep({ p: new T.Vector3(), v: new T.Vector3(0, 0, -280) }, new T.Vector3(0.0005, 0, 0), 0.2),
  'source sub-millimeter rocket retains lock',
);
const rocketHome = { target: [100, 0, -200], dt: 0.2, velocity: h.v.toArray() };
// Run the actual browser event-branch source with a remote ship (not hand-serialized values).
const eventsSource = fs.readFileSync(path.join(repo, 'public/_partB.js'), 'utf8');
const eventStart = eventsSource.indexOf("  if (k === 'f') {", eventsSource.indexOf("  if (k === 'tf') {"));
const eventEnd = eventsSource.indexOf("  } else if (k === 'sp') {", eventStart);
assert(eventStart > 0 && eventEnd > eventStart);
const eventBranch = eventsSource.slice(eventStart, eventEnd) + '\n  }';
const remote = {
  id: 9,
  alive: true,
  q: new T.Quaternion(),
  team: 1,
  lo: { wep: 'rocket', wep2: 'laser', hull: 'fighter' },
};
Object.assign(context, {
  G: { byId: new Map([[42, { id: 42 }]]) },
  _o2: new T.Vector3(),
  _v2: new T.Vector3(),
  P: null,
  wsfx: () => 'rocket',
  sfx: () => {},
  flash: () => {},
  beamFx: () => {},
});
vm.runInContext('function dispatch(e,s){const k=e[0];' + eventBranch + '}', context, {
  filename: 'reviewed browser onEvent f/bz branches',
});
context.dispatch(['f', 9, [1000000000, 2, 3], [[0, 0, -280]], 0, 42], remote);
const pb = context.projs[context.projs.length - 1];
assert.equal(pb.hm.id, 42);
const fEvent = {
  origin: pb.p.toArray(),
  velocity: pb.v.toArray(),
  target: pb.hm.id,
  life: pb.life,
  color: pb.col.getHex(),
};
remote.lo.wep = 'laser';
context.dispatch(['bz', 9, 0, 0, 0, -1, 123, 0], remote);
const be = context.BEAMS.get(18);
const bzEvent = { length: be.len, directionLocal: be.loc.toArray(), life: be.ttl };
const fixture = {
  fEvent,
  bzEvent,
  rocketHome,
  source: 'shared.js WEAPONS/homeStep + browser newProj/beamSet/f/bz executed',
  weapons,
};
const fixturePath = path.join(__dirname, '../combat-oracle.json');
if (process.argv.includes('--write')) fs.writeFileSync(fixturePath, JSON.stringify(fixture, null, 2) + '\n');
else assert.deepStrictEqual(fixture, JSON.parse(fs.readFileSync(fixturePath, 'utf8')), 'immutable combat oracle drift');
console.log('Browser source-executed oracle:', weapons.map(x => x.name).join(', '));
