'use strict';
// Execute ORIGINAL server Match dispatch, Match.mine and hub-whale contact with
// source shared rules. Disposable in-memory actors; no account/save/socket here.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const root = path.join(__dirname, '../..');
const T = require(path.join(root, 'node_modules/three/build/three.cjs'));
const S = require(path.join(root, 'shared.js'))(T);
const N = require(path.join(root, 'native-protocol.cjs'));
const { whaleContact, whaleHitDistance } = require(path.join(root, 'hub-whale.js'));
const src = fs.readFileSync(path.join(root, 'server.js'), 'utf8');
const browser = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
const start = src.indexOf(
  '          if (this.sector) {\n            if (s.mineT > 0)',
  src.indexOf('S.skillTick(s, STEP)'),
);
const end = src.indexOf('\n          } else if (c[8] & 3 && s.alive)', start) + 12;
assert(start > 0 && end > start, 'exact original sector dispatch identified');
const branch = vm.runInNewContext('(function(s,c,S){' + src.slice(start, end) + '\n})', {
  STEP: 1 / 60,
  _aim: {},
});
const methodStart = src.indexOf('  mine(s, dir) {');
const methodEnd = src.indexOf('\n  }', methodStart);
assert(methodStart > 0 && methodEnd > methodStart, 'exact original mine method identified');
const DB = { players: {} };
const mine = vm.runInNewContext('({ ' + src.slice(methodStart, methodEnd + 4) + '\n})', {
  S,
  whaleContact,
  _x1: new T.Vector3(),
  process: { env: {} },
  DB,
}).mine;
let checks = 0;
const check = (ok, label) => {
  assert.ok(ok, label);
  checks++;
};
const protocol = minor => N.negotiate({ name: 'qub3-native', major: 1, minor }, true).protocol;
const ready = (minor, fit, sector = 'hub') => {
  const s = {
    pos: new T.Vector3(0, 0, 600),
    alive: true,
    human: { native: protocol(minor), prof: { fit } },
    spawnN: 9,
    mineT: 0,
    hack: null,
    fb: null,
  };
  const w = { p: new T.Vector3(), dir: new T.Vector3(0, 0, 1), phase: 'cruise', age: 0 };
  const m = {
    sector,
    cfg: { pve: false },
    whale: w,
    rocks: [],
    mined: new Map(),
    field: S.genField(S.SECTORS.hub.seed, S.SECTORS.hub),
    ships: [s],
    mine(ship, dir) {
      return mine.call(this, ship, dir);
    },
    fishIn() {
      throw Error('original rig branch cannot mine');
    },
  };
  return { s, m, w };
};
const aim = new T.Vector3(0, 0, -1);
const command = flags => [1, 0, 0, 0, 0, 0, 0.8, false, flags, 0, 0, 0, -1, 0, 0, -1];
const dispatch = (caseInput, bits) => {
  const flags = N.miningFlags(
    caseInput.s.human.native,
    bits,
    caseInput.s.fb?.fish,
    caseInput.m.sector,
    caseInput.s.human.prof.fit,
    S.CRAFT,
  );
  branch.call(caseInput.m, caseInput.s, command(flags), { cmdAim: () => aim });
  return flags;
};
check(
  browser.includes("if (G.state !== 'match' || !G.sector || !P) return;") && browser.includes('G.tool = !G.tool;'),
  'original browser T toggles in current Hub match',
);
check(S.SECTORS.hub.n === 0 && S.SECTORS.hub.hulks > 0, 'source Hub permits no asteroids but has salvage hulks');
const permitted = ready(7, { tool: null });
check(
  Number.isFinite(
    whaleHitDistance(permitted.m, permitted.s.pos, permitted.s.pos.clone().addScaledVector(aim, S.MINE_RANGE)),
  ),
  'original whale hull intersects this beam',
);
check(dispatch(permitted, 33) === 33, '7 Hub no-rig tool intent retained by backend guard');
check(
  permitted.w.phase === 'chase' && permitted.w.provokedBy === permitted.s && permitted.w.spawnN === 9,
  'unchanged ORIGINAL mine and real whaleContact pursue eligible human Hub tool beam',
);
check(permitted.s.mineT > 0, 'original mine executed even without guaranteed ore/hulk hit');
const six = ready(6, { tool: null });
check(
  dispatch(six, 33) === 0 && six.w.phase === 'cruise' && six.s.mineT === 0,
  'fishing-only 6 cannot route Hub mining or provoke whale',
);
const absent = ready(7, {});
check(dispatch(absent, 33) === 0 && absent.w.phase === 'cruise', 'absent tool slot is unknown, not standard laser');
const invalid = ready(7, { tool: 'unknown' });
check(
  dispatch(invalid, 33) === 0 && invalid.w.phase === 'cruise' && invalid.s.mineT === 0,
  'unknown fit never mines or fires gun in Hub',
);
const missing = ready(7, { tool: null }, null);
check(dispatch(missing, 33) === 0 && missing.w.phase === 'cruise', 'missing sector cannot mine or contact whale');
const secondary = ready(7, { tool: 'mlaser3' });
check(
  dispatch(secondary, 34) === 34 && secondary.w.phase === 'chase',
  'known upgraded laser secondary reaches Hub whale',
);
const noFire = ready(7, { tool: null });
check(dispatch(noFire, 32) === 0 && noFire.w.phase === 'cruise', 'tool with no fire cannot contact whale');
check(Object.keys(DB.players).length === 0, 'no profile cargo/outcome claims from source dispatch control');
console.log('PASS original browser/Match.mine/real whaleContact Hub controls=' + checks);
