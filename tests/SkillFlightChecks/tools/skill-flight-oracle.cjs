// Runs the immutable browser/server shared.js directly; no physics recoding here.
const fs = require('fs');
const vm = require('vm');
const path = require('node:path');
const assert = require('node:assert/strict');
const C = process.env.C || path.resolve(__dirname, '../../..');
const { admit } = require('../../../native/tools/source-admission.cjs');
for (const [name, sha] of Object.entries({
  'shared.js': '5226c7ee24f0055999e4fc8ecaf188d3974025b475e134e772d730df615c05aa',
  'public/_client.js': 'be66a7f0329675db58060c17a810684ff9f2b1ea7f36320dee4f9257648e11e5',
}))
  admit(C, name, sha);
const T = require(C + '/node_modules/three');
const S = require(C + '/shared.js')(T);
// Compile the original browser function verbatim; replay=true skips VFX but runs
// applyCmd -> fly -> collide -> gunCool -> skillTick in the real browser order.
const browser = fs.readFileSync(C + '/public/_client.js', 'utf8');
const begin = browser.indexOf('function applyCmd(s, c, replay) {');
const end = browser.indexOf('// authoritative state from the server:', begin);
if (begin < 0 || end < 0) throw Error('applyCmd preimage unavailable');
const applyCmd = vm.runInNewContext('(' + browser.slice(begin, end).trim() + ')', {
  S,
  STEP: S.STEP,
  rocks: [],
  G: { sector: null, bound: S.ARENA },
  ARENA: S.ARENA,
});
const hulls = Object.keys(S.SHIPSKILL);
let rows = [];
function run(hull, scenario, options = {}) {
  let s = S.newShip({
    lo: { ...S.DEFLO, hull },
    up: {},
    human: {},
    alive: true,
    hub: !!options.hub,
    free: options.free || 0,
  });
  // Do not use any random state or server-authoritative effects in fixtures.
  s.pos.set(...(options.pos || [0, 50, 0]));
  s.vel.set(...(options.vel || [6, -2, 3]));
  s.av.set(0.08, -0.05, 0.02);
  s.boostE = options.energy ?? 0.8;
  s.boostCooldown = options.cooldown ?? 0;
  s.thr = 0.2;
  s.gearDown = false;
  s.engineOff = false;
  S.skillReset(s);
  if (options.sk) S.setSkillState(s, options.sk);
  if (options.owner) {
    s.thBy = { id: 27, pos: new T.Vector3(...options.owner) };
    s.thById = 27;
  }
  const initial = {
    hull,
    hub: s.hub,
    free: s.free,
    p: s.pos.toArray(),
    v: s.vel.toArray(),
    av: s.av.toArray(),
    q: s.q.toArray(),
    speed: s.st.spd,
    turn: s.st.turn,
    radius: s.r,
    landing: S.landingHeight(s.lo),
    thr: s.thr,
    be: s.boostE,
    bcd: s.boostCooldown,
    sk: options.sk || S.skillState(s),
    owner: options.owner || null,
    park: 0,
  };
  let commands = [];
  for (let n = 0; n < (options.steps || 5); n++) {
    let c = {
      mask: n === 0 ? (options.mask ?? 16) : 0,
      throttle: options.throttle ?? 0.6,
      yaw: n % 2 ? -0.65 : 0.7,
      pitch: 0.25,
      roll: -0.45,
      strafe: 0.37,
      lift: -0.28,
      boost: options.boost ?? n % 2 === 1,
      brake: options.brake ?? false,
      engineOff: options.engineOff ?? false,
      gearDown: options.gearDown ?? false,
      stop: options.stop ?? false,
    };
    let before = { ...c };
    const flags = c.mask | (c.brake ? 64 : 0) | (c.engineOff ? 128 : 0) | (c.gearDown ? 256 : 0) | (c.stop ? 512 : 0);
    applyCmd(s, [n + 1, c.yaw, c.pitch, c.roll, c.strafe, c.lift, c.throttle, c.boost, flags], true);
    commands.push({
      in: before,
      out: {
        p: s.pos.toArray(),
        v: s.vel.toArray(),
        av: s.av.toArray(),
        q: s.q.toArray(),
        thr: s.thr,
        be: s.boostE,
        bcd: s.boostCooldown,
        boosting: !!s.boosting,
        eo: !!s.engineOff,
        gd: !!s.gearDown,
        park: !!s.park,
        sk: S.skillState(s),
      },
    });
  }
  rows.push({ id: hull + '-' + scenario, initial, commands });
}
for (const h of hulls) {
  run(h, 'activation');
  run(h, 'brake', { brake: true, boost: true });
}
for (const h of ['interceptor', 'lancer', 'harpoon', 'breacher', 'anchor']) {
  run(h, 'active-replay', {
    sk: [
      0,
      0,
      4,
      0,
      0,
      h === 'interceptor' ? 0.7 : 0,
      0,
      0,
      0,
      h === 'lancer' ? 4 : 0,
      0,
      h === 'harpoon' ? 2 : 0,
      h === 'harpoon' ? 2 : 0,
      h === 'breacher' ? 1 : 0,
      h === 'anchor' ? 2 : 0,
      0,
    ],
    mask: 0,
    steps: 12,
    stop: true,
    throttle: 0,
  });
}
run('interceptor', 'expiring-dash', { sk: [0, 0, 3, 0, 0, 0.005, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0], mask: 0, steps: 2 });
run('breacher', 'expiring-ram', { sk: [0, 0, 3, 0, 0, 0, 0, 0, 0, 0, 0, 0.005, 0, 0.005, 0, 0], mask: 0, steps: 2 });
run('lancer', 'expiring-siege', { sk: [0, 0, 3, 0, 0, 0, 0, 0, 0, 0.005, 0, 0, 0, 0, 0, 0], mask: 0, steps: 2 });
run('interceptor', 'dash-brake', { brake: true, steps: 30, energy: 0.01 });
run('breacher', 'ram-brake', { brake: true, steps: 100 });
run('lancer', 'siege-coast', { boost: true, steps: 45 });
run('harpoon', 'owner-pull', {
  sk: [0, 0, 4, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2, 0, 0, 27],
  owner: [48, 60, -100],
  mask: 0,
  steps: 6,
});
run('harpoon', 'missing-owner', { sk: [0, 0, 4, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2, 0, 0, 27], mask: 0, steps: 6 }); // explicitly only compare timers, not approximate pull
run('anchor', 'recall-repeat', { sk: [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 5, 0, 0, 5, 0], mask: 16, steps: 3 });
run('fighter', 'no-skill-reverse', { mask: 0, throttle: -0.8, stop: true, steps: 7 });
run('fighter', 'no-skill-free', { mask: 0, free: 4, boost: true, steps: 7 });
run('fighter', 'no-skill-engine', { mask: 0, engineOff: true, steps: 7 });
run('fighter', 'no-skill-dock', { mask: 0, hub: true, gearDown: true, pos: [520, 3, 0], vel: [0, 0, 0], steps: 7 });
// Explicit ignored cooldown & multiple slot ordering
run('interceptor', 'all-slots', { mask: 28, steps: 4 });
const fixture = path.join(C, 'native/fixtures/skill-flight.json');
if (process.argv.includes('--write')) fs.writeFileSync(fixture, JSON.stringify(rows) + '\n');
else {
  const expected = JSON.parse(fs.readFileSync(fixture, 'utf8'));
  // Report the first concrete difference without replacing or re-recording goldens.
  function firstDifference(a, b, key = '') {
    if (typeof a !== typeof b || a === null || b === null || typeof a !== 'object')
      return Object.is(a, b) ? null : { key, historical: a, current: b };
    for (const k of new Set([...Object.keys(a), ...Object.keys(b)])) {
      const d = firstDifference(a[k], b[k], key + '/' + k);
      if (d) return d;
    }
    return null;
  }
  const delta = firstDifference(expected, rows);
  const changedScenarios = rows
    .filter((row, i) => JSON.stringify(row) !== JSON.stringify(expected[i]))
    .map(row => row.id);
  assert.equal(
    delta,
    null,
    'frozen skill-flight drift; changed scenarios ' + JSON.stringify(changedScenarios) + ': ' + JSON.stringify(delta),
  );
  assert.deepEqual(
    JSON.parse(fs.readFileSync(fixture, 'utf8')),
    rows,
    'Original skill-flight oracle changed; do not auto-refresh',
  );
}
console.log(
  `${rows.length} original-source golden scenarios; ${rows.reduce((a, r) => a + r.commands.length, 0)} frames`,
);
