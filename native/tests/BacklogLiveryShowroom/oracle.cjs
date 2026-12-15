'use strict';
// Execute exact original renderCosmetics JS with controlled synthetic DOM/facts; no browser/game/player.
const fs = require('node:fs'),
  path = require('node:path'),
  vm = require('node:vm'),
  assert = require('node:assert/strict');
const root = path.resolve(process.argv[2]),
  destination = path.resolve(process.argv[3]);
const source = fs.readFileSync(path.join(root, 'public/_liveries.js'), 'utf8');
const accounts = fs.readFileSync(path.join(root, 'accounts.js'), 'utf8');
const slice = (text, start, end) => {
  const a = text.indexOf(start),
    b = text.indexOf(end, a);
  if (a < 0 || b <= a) throw Error('Missing original ' + start);
  return text.slice(a, b);
};
const definitions =
  slice(accounts, 'const TESTER_LIVERIES =', 'function grantTesterLiveries(') +
  '\nthis.items=[...TESTER_LIVERIES,...SKILL_LIVERIES];';
const catalog = vm.runInNewContext(definitions + '\nitems', {});
assert.equal(catalog.length, 12);
const S = require(require.resolve('three', { paths: [root] }));
const shared = require(path.join(root, 'shared.js'))(S);
const original = slice(source, 'function renderCosmetics() {', "$('#livery-choice').addEventListener");
const cases = [
  {
    name: 'empty-profile',
    hull: 'fighter',
    equipped: '',
    chosen: null,
    skill: [],
    tester: [],
    online: true,
    docked: true,
    pending: false,
    turn: 0,
  },
  {
    name: 'locked-tester',
    hull: 'recon',
    equipped: '',
    chosen: 'event-horizon',
    skill: [],
    tester: [],
    online: true,
    docked: true,
    pending: false,
    turn: 2,
  },
  {
    name: 'owned-tester',
    hull: 'frigate',
    equipped: 'flight-recorder',
    chosen: 'redshift',
    skill: [],
    tester: ['flight-recorder', 'redshift'],
    online: true,
    docked: true,
    pending: false,
    turn: 7,
  },
  {
    name: 'owned-skill',
    hull: 'fighter',
    equipped: '',
    chosen: 'skill-fishing',
    skill: ['skill-fishing'],
    tester: [],
    online: true,
    docked: true,
    pending: false,
    turn: 5,
  },
  {
    name: 'locked-skill',
    hull: 'mirage',
    equipped: '',
    chosen: 'skill-piloting',
    skill: [],
    tester: [],
    online: true,
    docked: true,
    pending: false,
    turn: 1,
  },
  {
    name: 'restore-default',
    hull: 'furnace',
    equipped: 'sounding-line',
    chosen: '',
    skill: [],
    tester: ['sounding-line'],
    online: true,
    docked: true,
    pending: false,
    turn: 4,
  },
  {
    name: 'pending',
    hull: 'anchor',
    equipped: '',
    chosen: 'night-survey',
    skill: [],
    tester: ['night-survey'],
    online: true,
    docked: true,
    pending: true,
    turn: 3,
  },
  {
    name: 'not-docked',
    hull: 'harpoon',
    equipped: '',
    chosen: 'redshift',
    skill: [],
    tester: ['redshift'],
    online: true,
    docked: false,
    pending: false,
    turn: 6,
  },
  {
    name: 'offline',
    hull: 'prism',
    equipped: '',
    chosen: 'skill-mining',
    skill: ['skill-mining'],
    tester: [],
    online: false,
    docked: true,
    pending: false,
    turn: 0,
  },
  {
    name: 'already-equipped',
    hull: 'aegis',
    equipped: 'event-horizon',
    chosen: null,
    skill: [],
    tester: ['event-horizon'],
    online: true,
    docked: true,
    pending: false,
    turn: 1,
  },
];
for (const c of cases) {
  const elements = Object.fromEntries(
    ['livery-choice', 'livery-apply', 'livery-detail', 'livery-hull', 'livery-preview'].map(k => [
      k,
      {
        textContent: '',
        value: '',
        setAttribute(k, v) {
          this[k] = v;
        },
        replaceChildren(...options) {
          this.options = options;
        },
      },
    ]),
  );
  const box = {
    N: { liveryCatalog: catalog, ok: c.online, acct: { testerLiveries: c.tester.map(id => ({ id })) } },
    me: { lo: { hull: c.hull, paint: 0, trim: 6 }, equippedLivery: c.equipped, skillLiveries: c.skill },
    G: { previewLivery: c.chosen === null ? undefined : c.chosen, liveryTurn: c.turn, liveryPending: c.pending },
    HULLS: shared.HULLS,
    $: id => elements[id.slice(1)],
    dockedAtHub: () => c.docked,
    drawLiveryPreview(id) {
      box.lastPreview = id;
    },
    Option: function (name, value) {
      this.name = name;
      this.value = value;
    },
  };
  vm.runInNewContext(original + '\nrenderCosmetics();', box);
  c.expected = {
    options: elements['livery-choice'].options.map(o => ({ name: o.name, value: o.value })),
    selected: elements['livery-choice'].value,
    preview: box.lastPreview,
    detail: elements['livery-detail'].textContent,
    hull: elements['livery-hull'].textContent,
    previewLabel: elements['livery-preview']['aria-label'],
    applyCaption: elements['livery-apply'].textContent,
    canApply: !elements['livery-apply'].disabled,
  };
}
const fixture = { source: 'unmodified original renderCosmetics + server accounts catalog', catalog, cases };
fs.writeFileSync(destination, JSON.stringify(fixture, null, 2) + '\n');
console.log(
  'PASS source-executed 12 original catalog options, ' +
    cases.length +
    ' synthetic ownership/requirement/rotation cases',
);
