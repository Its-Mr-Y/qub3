'use strict';
// Executes the *checked out browser functions*, not a translated expectation table.
const fs = require('node:fs'),
  path = require('node:path'),
  vm = require('node:vm'),
  crypto = require('node:crypto');
const root = path.resolve(__dirname, '../..');
if (!root) throw Error('usage: node generate-oracle.cjs CHECKOUT');
const hashes = {
  'public/_partB.js': 'dd6c110fd2f79f1bdf31c054ef5260d6e5fb17d4d4954b068d0505d6c0cbda31',
  'public/_cockpit.js': '86ad2d7574895371d79aba7656c9045b4bf4cc7dcc9bf9c447c5e2b62ee63aec',
  'shared.js': '0fd147a7c933166d288da229da20e8e6a5711a8fdfb0612052fcc338f4e416fd',
};
const source = Object.fromEntries(
  Object.entries(hashes).map(([f, h]) => {
    const text = fs.readFileSync(path.join(root, f), 'utf8');
    const got = crypto.createHash('sha256').update(text).digest('hex');
    if (got !== h) throw Error(`source drift ${f}: ${got}`);
    return [f, text];
  }),
);
const S = require(path.join(root, 'shared.js'))(require(path.join(root, 'node_modules/three')));
function extract(file, start, end) {
  const text = source[file],
    a = text.indexOf(start),
    b = text.indexOf(end, a);
  if (a < 0 || b < 0) throw Error(`function boundaries missing ${file}`);
  return text.slice(a, b);
}
const functions =
  extract('public/_partB.js', 'const nmItem =', '\n') +
  '\n' +
  extract('public/_partB.js', 'function myRig() {', 'const RARNAME =') +
  '\n' +
  extract('public/_partB.js', 'function firstOuting() {', 'function renderJourney() {') +
  '\n' +
  extract('public/_cockpit.js', 'function cockpitReadouts() {', 'function cockpitInstruments() {');
const catalog = Object.fromEntries(
  ['FISH_KEYS', 'VAULT_KEYS', 'CRAFT', 'NAMES2', 'PROJECTS', 'XP_AT', 'SKILL_MAX'].map(k => [k, S[k]]),
);
const cases = [];
function add(name, overrides = {}, fl = {}) {
  const profile = { vault: {}, cargo: {}, fit: {}, skills: { mining: 0, fishing: 0 }, flog: {}, ...overrides };
  const flight = {
    playing: true,
    hub: true,
    speed: 0,
    throttle: 0,
    altitude: 30,
    energy: 0.6,
    cooldown: 0,
    cap: 20,
    toolBinding: 'F',
    ...fl,
  };
  profile.used = S.VAULT_KEYS.reduce((n, k) => n + (profile.cargo[k] || 0), 0);
  profile.cap = flight.cap;
  const sector = flight.hub ? 'hub' : 'haven';
  const ctx = {
    S,
    me: profile,
    G: { sector, mode: 'flight', cap: flight.cap, tool: false, gearDown: false, engineOff: false },
    P: {
      vel: { length: () => flight.speed },
      thr: flight.throttle,
      hp: 80,
      sh: 50,
      st: { hp: 100, sh: 100 },
      boostE: flight.energy,
      boostCooldown: flight.cooldown,
      park: false,
      lo: { wep: 'x', wep2: 'x' },
      cd: [],
    },
    BK: { thrUp: 'W', boost: 'Shift', mode: 'F', gear: 'N', engine: 'Y', pov: 'V', brake: 'X' },
    BP: {},
    PAD: { active: false },
    SKB: [],
    SKILLS: {},
    WEAPONS: { x: { name: 'test' } },
    N: { ping: 0 },
    keyName: k => k,
    padName: k => k,
    dockingGuidance: () => null,
    havenGuidance: () => null,
    dockedAtHub: () => false,
    orderGoalText: () => '',
    $: () => ({ textContent: '' }),
  };
  const got = vm.runInNewContext(functions + '\n cockpitReadouts()', ctx, {
    timeout: 3000,
    filename: 'browser-readouts.js',
  });
  const expected = {
    questTitle: got.quest.title,
    questText: got.quest.text,
    speed: String(got.speed),
    throttle: String(got.throttle) + '%',
    boost: got.hubBoost
      ? '∞'
      : got.boostCooldown > 0
        ? got.boostCooldown.toFixed(1) + 's'
        : String(Math.round(got.boost * 100)) + '%',
    skill: got.skill,
    cargo: Array.from(got.cargo),
    hold: String(got.used) + ' / ' + String(got.cap),
  };
  cases.push({ name, profile, flight, expected });
}
add('hub-new');
add('haven-mining', { cargo: { ferrite: 3 } }, { hub: false, speed: 12.5, throttle: 0.125, energy: 0.125 });
add('negative-half-speed-and-throttle', {}, { hub: false, speed: -0.5, throttle: -0.125, energy: 0.125 });
add('hub-ore-home', { cargo: { ferrite: 10 } }, { speed: 0.5, throttle: -0.005 });
add('haven-ore-home', { cargo: { ferrite: 9 }, vault: { plate: 1 } }, { hub: false });
add('refine-two', { vault: { ferrite: 10 } });
add('refine-one', { vault: { plate: 1, ferrite: 5 } });
add('build', { vault: { plate: 2 } });
add('own-rig', { vault: { rig1: 1 } });
add(
  'fitted-rig-hub',
  { fit: { tool: 'rig1' }, skills: { mining: 0, fishing: S.XP_AT[3] + 17 } },
  { speed: 6, throttle: 0.485 },
);
add(
  'fitted-rig-haven',
  { fit: { tool: 'rig2' }, skills: { mining: S.XP_AT[5], fishing: S.XP_AT[4] - 1 } },
  { hub: false, cooldown: 1.25 },
);
add('fish-license', { flog: { [S.FISH_KEYS[0]]: 1 }, project: { selected: null, done: false } });
add('fish-next', { flog: { [S.FISH_KEYS[0]]: 1 }, project: { done: true } });
add('project-multineed', {
  project: { selected: 'collector', done: false, count: { crafted: 1, fitted: 0, fish: 2 } },
});
add('project-cap-count', { project: { selected: 'salvager', done: false, count: { hacks: 9, salvage: 1 } } });
add(
  'cargo-order-three',
  { cargo: { ferrite: 2, lumen: 4, pyrene: 1, qubite: 2 }, skills: { mining: S.XP_AT[60] + 999, fishing: 0 } },
  { hub: false, energy: 0.005 },
);
const out = { sourceHashes: hashes, catalog, cases };
const target = path.join(root, 'native/fixtures/cockpit-readouts.json');
const bytes = JSON.stringify(out, null, 2) + '\n';
if (process.argv.includes('--write')) fs.writeFileSync(target, bytes);
else if (fs.readFileSync(target, 'utf8') !== bytes) throw Error('Cockpit readout oracle/source drift');
console.log(`Executed firstOuting(), cockpitReadouts(), shared.js for ${cases.length} synthetic cases`);
