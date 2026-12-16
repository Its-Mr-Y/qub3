'use strict';
// Executes the *checked out browser functions*, not a translated expectation table.
const fs = require('node:fs'),
  path = require('node:path'),
  vm = require('node:vm'),
  crypto = require('node:crypto'),
  assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../..');
if (!root) throw Error('usage: node generate-oracle.cjs CHECKOUT');
const historicalHashes = Object.freeze({
  'public/_partB.js': 'dd6c110fd2f79f1bdf31c054ef5260d6e5fb17d4d4954b068d0505d6c0cbda31',
  'public/_cockpit.js': '86ad2d7574895371d79aba7656c9045b4bf4cc7dcc9bf9c447c5e2b62ee63aec',
  'shared.js': '0fd147a7c933166d288da229da20e8e6a5711a8fdfb0612052fcc338f4e416fd',
});
// Separate current receipt; it does not replace the frozen browser/native oracle.
const preGuidanceHashes = Object.freeze({
  'public/_partB.js': '25b1f94a0534529bb46ac2b29f4b95db37f978df6f3ce693dec71e9bbbee7f70',
  'public/_cockpit.js': '86ad2d7574895371d79aba7656c9045b4bf4cc7dcc9bf9c447c5e2b62ee63aec',
  'shared.js': 'f779c7cb406b4773a6249f18236194cf286914eb8918e3254ac8ff3f7e2a2f18',
});
const currentHashes = Object.freeze({
  ...preGuidanceHashes,
  'public/_partB.js': '5e3a8016efef0ffc92f69a08c73450951aed0c07f0aadf42f8b3b2337d965d2c',
});
const sha = bytes => crypto.createHash('sha256').update(bytes).digest('hex');
const target = path.join(root, 'native/fixtures/cockpit-readouts.json');
const frozenBytes = fs.readFileSync(target, 'utf8');
if (sha(frozenBytes) !== 'd6cbb339019d3edbdbe6601c6ec3ad39248e978d6a03db56b986e82e6193ff08')
  throw Error('Immutable cockpit readout fixture drift');
const frozen = JSON.parse(frozenBytes);
const source = Object.fromEntries(
  Object.entries(currentHashes).map(([f, h]) => {
    const text = fs.readFileSync(path.join(root, f), 'utf8');
    const got = crypto.createHash('sha256').update(text).digest('hex');
    if (got !== h && got !== historicalHashes[f] && got !== preGuidanceHashes[f])
      throw Error(`source drift ${f}: ${got}`);
    return [f, text];
  }),
);
// Preserve historical source admission as a complete receipt, not a per-file mix.
if (
  ![historicalHashes, preGuidanceHashes, currentHashes].some(receipt =>
    Object.entries(receipt).every(([file, hash]) => sha(source[file]) === hash),
  )
)
  throw Error('No reviewed cockpit source receipt');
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

const nextOuting =
  'Mine in Haven or start in Solara Belt (Lv 1–10). The Drift has pirates. Black Rim has Hunters (Lv 50–60 PvE). You keep your cargo on death.';
const buildRig = 'Dock at the Hub and open Workshop → Craft. Use 2 Ferrite plates to make your Fishing Rig.';
const reviewedCases = JSON.parse(JSON.stringify(frozen.cases));
reviewedCases.find(c => c.name === 'fish-next').expected.questText = nextOuting;
reviewedCases.find(c => c.name === 'build').expected.questText = buildRig;
// Explicitly admit only two presentation changes among all original cases.
assert.deepEqual(cases, reviewedCases, 'Only the two owner-reviewed guidance strings may change');
add('current-exotics-cargo', { cargo: { aetherium: 2, solarium: 3, voidstone: 4 } }, { hub: false });
add('current-scoop-not-fishing', { fit: { tool: 'scoop1' }, cargo: { gas_ion: 2 } }, { hub: false });
const current = { format: 'QUB3-cockpit-readouts-current-v325', sourceHashes: currentHashes, catalog, cases };
const currentCatalog = { format: 'QUB3-cockpit-catalog-current-v325', sourceHashes: currentHashes, catalog };
function semanticDiff(before, after, prefix = '') {
  if (JSON.stringify(before) === JSON.stringify(after)) return [];
  if (
    before &&
    after &&
    !Array.isArray(before) &&
    !Array.isArray(after) &&
    typeof before === 'object' &&
    typeof after === 'object'
  )
    return [...new Set([...Object.keys(before), ...Object.keys(after)])].flatMap(k =>
      semanticDiff(before[k], after[k], prefix + '/' + k),
    );
  return [{ path: prefix, ...(before === undefined ? {} : { before }), ...(after === undefined ? {} : { after }) }];
}
const review = {
  format: 'QUB3-cockpit-review-current-v325',
  historicalFixtureSha256: sha(frozenBytes),
  sourceHashes: currentHashes,
  catalogDiff: semanticDiff(frozen.catalog, catalog),
  guidanceDiff: semanticDiff(frozen.cases, reviewedCases).length
    ? ['build', 'fish-next'].map(name => ({
        case: name,
        before: frozen.cases.find(c => c.name === name).expected.questText,
        after: reviewedCases.find(c => c.name === name).expected.questText,
      }))
    : [],
  addedCases: ['current-exotics-cargo', 'current-scoop-not-fishing'],
};
// These source-derived catalogs are independently cross-checked against the
// separately verified service resource, not just another copy of this oracle.
const service = JSON.parse(fs.readFileSync(path.join(root, 'native/Unity/Assets/Resources/service-catalog.json')));
assert.equal(service.hash, currentHashes['shared.js']);
for (const key of Object.keys(catalog)) assert.deepEqual(catalog[key], service[key], 'Current service catalog ' + key);
function verifyCurrent(received, receivedCatalog, receivedReview) {
  assert.deepEqual(received, JSON.parse(JSON.stringify(current)), 'Current executed browser readouts');
  assert.deepEqual(receivedCatalog, JSON.parse(JSON.stringify(currentCatalog)), 'Current cockpit catalog');
  assert.deepEqual(receivedReview, review, 'Explicit current semantic review');
  assert.equal(sha(JSON.stringify(receivedReview, null, 2) + '\n'), REVIEW_SHA, 'Immutable reviewed semantic diff');
}
const REVIEW_SHA = 'e2e869893ead3e26c1f5772986ad01c98eebc4db3f2f9e04380dfff4c266f6ea';
const files = [
  [path.join(root, 'native/fixtures/cockpit-readouts-current-v325.json'), current],
  [path.join(root, 'native/Unity/Assets/Resources/cockpit-catalog-current-v325.json'), currentCatalog],
  [path.join(root, 'native/fixtures/cockpit-readouts-review-current-v325.json'), review],
];
function nativeSelfTest() {
  const { spawnSync } = require('node:child_process');
  const os = require('node:os');
  function run(args, expected = 0, diagnostic = '') {
    const child = spawnSync('dotnet', args, { cwd: root, encoding: 'utf8', timeout: 120000 });
    assert.ifError(child.error);
    assert.equal(child.status, expected, child.stdout + child.stderr);
    if (diagnostic) assert.ok((child.stdout + child.stderr).includes(diagnostic), child.stdout + child.stderr);
    return child;
  }
  const build = run(['build', 'native/tests/NativeChecks.csproj', '-t:Rebuild']);
  process.stdout.write(build.stdout);
  const dll = 'native/tests/bin/Debug/net8.0/NativeChecks.dll';
  const clean = run([dll, '--cockpit-readouts', files[0][0]]);
  process.stdout.write(clean.stdout);
  const temp = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-current-cockpit-native-'));
  try {
    const controls = [
      [
        v => {
          v.cases.find(c => c.name === 'build').expected.questText = frozen.cases.find(
            c => c.name === 'build',
          ).expected.questText;
        },
        'build text:',
      ],
      [
        v => {
          v.cases.find(c => c.name === 'fish-next').expected.questText = frozen.cases.find(
            c => c.name === 'fish-next',
          ).expected.questText;
        },
        'fish-next text:',
      ],
      [
        v => {
          v.catalog.NAMES2.aetherium = 'Forged';
        },
        'current-exotics-cargo cargo:',
      ],
      [
        v => {
          v.catalog.CRAFT.rig1.fam = 'scoop';
        },
        'fitted-rig-hub',
      ],
      [
        v => {
          v.cases[0].expected.speed = '999';
        },
        'hub-new speed:',
      ],
    ];
    for (const [mutate, diagnostic] of controls) {
      const fixture = JSON.parse(JSON.stringify(current));
      mutate(fixture);
      const file = path.join(temp, 'mutant.json');
      fs.writeFileSync(file, JSON.stringify(fixture));
      run([dll, '--cockpit-readouts', file], 1, diagnostic);
    }
    console.log('PASS 5 actual-native current cockpit negative controls');
  } finally {
    fs.rmSync(temp, { recursive: true, force: true });
  }
  assert.equal(sha(fs.readFileSync(target)), 'd6cbb339019d3edbdbe6601c6ec3ad39248e978d6a03db56b986e82e6193ff08');
}
if (require.main === module) {
  assert.ok(process.argv.includes('--current'), 'Use --current: historical cockpit fixture is immutable');
  if (process.argv.includes('--write')) {
    // Generation never touches the historical fixture. The independent native
    // comparison is a separate mandatory gate, not performed by this writer.
    verifyCurrent(current, currentCatalog, review);
    for (const [file, data] of files) fs.writeFileSync(file, JSON.stringify(data, null, 2) + '\n');
  }
  verifyCurrent(...files.map(([file]) => JSON.parse(fs.readFileSync(file, 'utf8'))));
  if (process.argv.includes('--native-self-test')) nativeSelfTest();
  console.log(
    `PASS ${cases.length} current source-executed cockpit cases, two reviewed guidance changes, ${review.catalogDiff.length} explicit catalog differences; historical fixture unchanged`,
  );
}
module.exports = { verifyCurrent };
