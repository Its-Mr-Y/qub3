'use strict';
// Executes ONLY exact original function bodies, never the assembled game/browser/server.
const fs = require('node:fs'),
  vm = require('node:vm'),
  path = require('node:path'),
  crypto = require('node:crypto'),
  assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../../..');
const sourcePins = {
  'public/_partB.js': 'dd6c110fd2f79f1bdf31c054ef5260d6e5fb17d4d4954b068d0505d6c0cbda31',
  'shared.js': '5226c7ee24f0055999e4fc8ecaf188d3974025b475e134e772d730df615c05aa',
  'node_modules/three/package.json': '87f2c99a8718e5fdd6f5e51427fde52c6075f2f698ddf8f7b4e162882df93940',
};
for (const [name, expected] of Object.entries(sourcePins))
  assert.equal(
    crypto
      .createHash('sha256')
      .update(fs.readFileSync(path.join(root, name)))
      .digest('hex'),
    expected,
    'Review changed original source: ' + name,
  );
const original = fs.readFileSync(root + '/public/_partB.js', 'utf8');
function exact(name) {
  const start = original.indexOf('function ' + name + '(');
  assert(start >= 0);
  let depth = 0,
    quote = null;
  for (let i = original.indexOf('{', start); i < original.length; i++) {
    const c = original[i],
      n = original[i + 1];
    if (quote) {
      if (c === '\\') {
        i++;
        continue;
      }
      if (c === quote) quote = null;
      continue;
    }
    if (c === '"' || c === "'" || c === '`') {
      quote = c;
      continue;
    }
    if (c === '/' && n === '/') {
      i = original.indexOf('\n', i);
      continue;
    }
    if (c === '/' && n === '*') {
      i = original.indexOf('*/', i + 2) + 1;
      continue;
    }
    if (c === '{') depth++;
    if (c === '}' && --depth === 0) {
      const s = original.slice(start, i + 1);
      new vm.Script(s);
      return s;
    }
  }
  throw Error(name);
}
const T = require(root + '/node_modules/three/build/three.cjs');
const S = require(root + '/shared.js')(T);
const funcs = Object.fromEntries(['addShip', 'reconcile', 'onEvent', 'onSnap'].map(n => [n, exact(n)]));

const noop = () => {};
const log = [];
function context() {
  const G = { sector: 'hub', ships: [], byId: new Map(), state: 'match', myTeam: 0, t: 10, confirmedDock: 0, cd: 0 };
  const N = { pend: [], out: [], acc: 0, err: { sum: 0, n: 0, max: 0 }, off: null };
  const c = {
    S,
    T: {
      ...T,
      Sprite: class {
        constructor() {
          this.visible = false;
        }
      },
      SpriteMaterial: class {},
    },
    G,
    N,
    P: null,
    ALLYC: 0,
    ENEMYC: 1,
  };
  Object.assign(c, {
    teamCol: s => (s.team === G.myTeam ? 0 : 1),
    scene: { add: noop },
    buildShip: () => ({}),
    buildCapital: () => ({}),
    updateHullMounts: noop,
    makeTrail: () => ({ l: {} }),
    updateTrailColors: noop,
    resetTrail: noop,
    GLOW: {},
    _s: new T.Vector3(),
    setConfirmedDock: x => (G.confirmedDock = x),
    refreshDockServices: noop,
    renderJourney: noop,
    $: () => ({ textContent: '', classList: { remove: noop } }),
    syncWhaleView: noop,
    onTur: noop,
    onObj: noop,
    COUNTDOWN: 3,
    topOverlay: () => null,
    sfx: noop,
    rumble: noop,
    clamp: (x, a, b) => Math.min(b, Math.max(a, x)),
    killLocal: s => (s.alive = false),
    Math,
    Set,
  });
  // Fail explicitly if an untested gameplay/replay path would be needed.
  c.applyCmd = () => {
    throw Error('Original replay not in this oracle scope');
  };
  vm.createContext(c);
  vm.runInContext(Object.values(funcs).join('\n'), c, { timeout: 1000 });
  return c;
}
function info(sp = 3, id = 7) {
  return {
    id,
    team: 0,
    name: 'offline',
    lo: { hull: 'interceptor' },
    alive: true,
    sp,
    p: [20, 100, 20],
    q: [0, 0, 0, 1],
    v: [0, 0, 0],
    thr: 0,
  };
}
function own(c, sp = 3) {
  c.P = c.addShip(info(sp));
  return c.P;
}
function state(sp = 3, ack = 0, x = 60) {
  return {
    sp,
    ack,
    p: [x, 100, 20],
    q: [0, 0, 0, 1],
    v: [0, 0, 0],
    av: [0, 0, 0],
    be: 1,
    bcd: 0,
    thr: 0,
    eo: false,
    park: 0,
  };
}
function event(sp = 4) {
  return ['sp', 7, 80, 100, 20, 0, 0, 0, 1, sp, 0];
}
function test(name, fn) {
  fn();
  log.push('PASS ' + name);
}
test('exact original addShip uses info.sp (shared.newShip and real Three math)', () => {
  const c = context(),
    p = own(c);
  assert.equal(p.spawnN, 3);
  assert.equal(p.pos.x, 20);
  assert.equal('ScopeSpawn' in p, false);
});
test('original addShip missing sp defaults 0, not invented native provenance', () => {
  const c = context(),
    j = info();
  delete j.sp;
  assert.equal(c.addShip(j).spawnN, 0);
});
test('original higher-sp m is rejected until sp sets P.spawnN', () => {
  const c = context(),
    p = own(c);
  c.reconcile(state(4));
  assert.equal(p.pos.x, 20);
  assert.equal(p.spawnN, 3);
  assert.equal(c.N.err.n, 0);
  c.onEvent(event(4));
  assert.equal(p.spawnN, 4);
  c.reconcile(state(4));
  assert.equal(p.pos.x, 60);
  assert.equal(c.N.err.n, 1);
});
test('original same-sp m accepted; dead or non-match m rejected', () => {
  const c = context(),
    p = own(c);
  c.reconcile(state());
  assert.equal(p.pos.x, 60);
  p.alive = false;
  c.reconcile(state(3, 0, 99));
  assert.equal(p.pos.x, 60);
  p.alive = true;
  c.G.state = 'menu';
  c.reconcile(state(3, 0, 99));
  assert.equal(p.pos.x, 60);
});
test('original stale and duplicate own sp unconditionally resets pending/out and regresses spawn', () => {
  const c = context(),
    p = own(c);
  c.N.pend = [[10]];
  c.N.out = [[10]];
  c.onEvent(event(2));
  assert.equal(p.spawnN, 2);
  assert.equal(c.N.pend.length, 0);
  assert.equal(c.N.out.length, 0);
  c.N.pend = [[11]];
  c.onEvent(event(2));
  assert.equal(c.N.pend.length, 0);
});
test('original matching-sp negative ACK still applies pose (native guard intentionally differs)', () => {
  const c = context(),
    p = own(c);
  c.reconcile(state(3, -1, 90));
  assert.equal(p.pos.x, 90);
});
test('original onSnap no spawn field; own row leaves spawn and pose unchanged', () => {
  const c = context(),
    p = own(c);
  c.onSnap({ ts: 1000, cd: 0, s: [[7, 555, 100, 20, 0, 0, 0, 1, 0, 0, 0, 100, 50, 1, 0, 0, 0, 0, 0, 0, 0, 0]] });
  assert.equal(p.spawnN, 3);
  assert.equal(p.pos.x, 20);
  assert.equal(p.hp, 100);
});
// Require native-protocol ONLY: pure flight/world/actor snapshot functions. Never require server.js.
const native = require(root + '/native-protocol.cjs');
test('current native protocol 1.3 flight includes free; actorSnapshot appends maxima not spawn', () => {
  const protocol = { minor: 3, features: ['sector-travel'] };
  const c = context(),
    p = own(c);
  p.r = 2;
  p.free = 0;
  const meta = native.flight(S, p, protocol);
  assert.equal(meta.free, 0);
  const row = [7, 20, 100, 20, 0, 0, 0, 1, 0, 0, 0, 100, 50, 1, 0, 0, 0, 0, 0, 0, 0, 0],
    sn = { t: 's', s: [row] };
  const snap = native.actorSnapshot(sn, [p], protocol, S);
  assert.equal(row.length, 22);
  assert.equal(snap.s[0].length, 23);
  assert.equal(typeof snap.s[0][22].hp, 'number');
  assert.equal('sp' in snap.s[0][22], false);
});
console.log(
  log.join('\n') +
    '\nSUMMARY ' +
    log.length +
    ' original-source tests passed; art/DOM noops, no browser, replay not exercised',
);
