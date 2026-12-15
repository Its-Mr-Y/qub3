'use strict';
// Execute unmodified original Match.enter/sendStart/info/bcast writers in an offline VM.
// Fake only IO, world transfer and ship construction; do not change their ordering/guards.
const fs = require('fs');
const vm = require('vm');
const assert = require('assert');
const path = require('path');
const server = fs.readFileSync(path.resolve(__dirname, '../../server.js'), 'utf8');
function method(start, end) {
  const from = server.indexOf(start),
    to = server.indexOf(end, from);
  assert(from >= 0 && to > from, `original source method ${start}`);
  return server.slice(from, to);
}
const methods = [
  method('  info(s) {', '  sendStart(c) {'),
  method('  sendStart(c) {', '  bc() {'),
  method('  bcast(o, team) {', '  // a cloaked ship'),
  method('  enter(c, via, at) {', '  note(s, msg) {'),
]
  .map(m => m.trimEnd())
  .join(',\n');
const messages = [];
const context = {
  flightBlock: () => null,
  S: {},
  send: (_c, m) => messages.push(JSON.parse(JSON.stringify(m))),
  partyPing: () => {},
  pilotLivery: () => 'standard',
  whaleSnapshot: () => null,
  save: () => {},
  log: () => {},
  NATIVE: {
    flight: () => ({
      speed: 120,
      turn: 1.8,
      radius: 3,
      hub: true,
      free: 0,
      boosting: false,
      handling: { turn: 1, brake: 1 },
    }),
    world: () => [
      {
        t: 'nw',
        begin: true,
        mid: 8,
        mode: 'hub',
        sector: 'hub',
        bodyCount: 0,
        voxelIntegers: 0,
        bound: 3300,
        voxelSize: 1.5,
        torus: { R: 81, r: 13 },
        gates: [],
        clouds: [],
      },
      { t: 'nw', end: true, mid: 8 },
    ],
    // Current original bcast queries the actual pure salvage feature predicate.
    // This fixture is legacy native7; no omission can bypass a newer source branch.
    salvage: require('../../native-protocol.cjs').salvage,
    actorSnapshot: m => m,
  },
  wsSend: (_ws, text) => messages.push(JSON.parse(text)),
  JSON,
};
const match = vm.runInNewContext(`({${methods}})`, context);
Object.assign(match, {
  sector: 'hub',
  mode: 'hub',
  id: 8,
  ships: [],
  ev: [],
  ffa: false,
  practice: false,
  trial: null,
  skirmish: false,
  seed: 1,
  time: 60,
  cd: 0,
  score: [0, 0],
  def: { score: 100 },
  beacons: [],
  wrecks: [],
  mined: new Map(),
  track: false,
  bc: () => [],
  humans() {
    return this.ships.filter(s => s.human);
  },
  addHuman(c) {
    const ship = {
      id: 1,
      name: 'Offline identity fixture',
      team: 0,
      npcKind: null,
      livery: 'standard',
      lo: { hull: 'interceptor', wep: 'laser', wep2: 'rocket' },
      up: {},
      mount: null,
      rating: 0,
      alive: false,
      kills: 0,
      assists: 0,
      deaths: 0,
      caps: 0,
      dmgDone: 0,
      spawnN: 0,
      engineOff: false,
      gearDown: false,
      park: 0,
      prot: 0,
      thr: 0,
      vel: { x: 0, y: 0, z: 0 },
      pos: { x: 0, y: 0, z: 1000 },
      q: { x: 0, y: 0, z: 0, w: 1 },
      human: c,
    };
    this.ships.push(ship);
    c.ship = ship;
    c.match = this;
    return ship;
  },
  refit: () => {},
  spawn(s) {
    s.spawnN = 1;
    s.alive = true;
  },
  cargo: () => {},
  note: () => {},
});
context.v3 = v => [v.x, v.y, v.z];
context.r4 = x => x;
const client = {
  prof: { lo: { hull: 'interceptor' }, up: {} },
  native: { minor: 7, features: ['sector-travel'] },
  ws: {},
};
match.enter(client, 'gate', null);
assert.strictEqual(messages[0].t, 'match');
assert.strictEqual(messages[0].ships[0].id, messages[0].you);
assert.strictEqual(match.ev[0][0], 'add');
assert.strictEqual(match.ev[0][1].id, messages[0].you);
match.bcast({ t: 'e', e: match.ev });
assert.deepStrictEqual(
  messages.map(x => x.t),
  ['match', 'nw', 'nw', 'e'],
);
assert.strictEqual(messages[0].ships[0].sp, messages[3].e[0][1].sp);
assert.strictEqual(messages[0].ships[0].alive, messages[3].e[0][1].alive);
// Browser onEvent's original add guard: a repeated own id is a no-op, not a new browser P.
const browser = fs.readFileSync(path.resolve(__dirname, '../../public/_partB.js'), 'utf8');
const guard = browser.indexOf("  } else if (k === 'add') {");
const next = browser.indexOf("  } else if (k === 'gh') {", guard);
assert(guard >= 0 && next > guard);
const addBranch = browser.slice(guard, next).replace(/^  } else if /, '  if ');
const ships = new Map([[messages[0].you, messages[0].ships[0]]]);
let additions = 0;
const browserContext = {
  G: { byId: ships, ships: [messages[0].ships[0]], cd: 0 },
  COUNTDOWN: 1,
  addShip: () => {
    additions++;
  },
  renderLoadout: () => {},
  feedText: () => {},
  P: messages[0].ships[0],
  S: { SECTORS: { hub: { name: 'The Hub' } } },
};
vm.runInNewContext(
  `((e,k) => { ${addBranch}
  } })`,
  browserContext,
)(messages[3].e[0], 'add');
assert.strictEqual(additions, 0, 'original browser preserves existing own actor');
assert.strictEqual(ships.get(1), messages[0].ships[0]);
const output = process.argv[2];
assert(output, 'pass output JSON path');
fs.writeFileSync(output, JSON.stringify({ messages, browserExistingOwnAddIgnored: true }, null, 2));
console.log(
  'PASS original enter/sendStart/info/bcast: match -> nw begin/end -> same-life own e:add; browser ignores existing id',
);
