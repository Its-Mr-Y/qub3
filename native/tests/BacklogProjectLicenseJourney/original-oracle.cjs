'use strict';
const fs = require('node:fs'),
  vm = require('node:vm'),
  assert = require('node:assert/strict');
const path = require('node:path'),
  crypto = require('node:crypto');
const root = path.resolve(__dirname, '../../..');
const browser = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
const actions = fs.readFileSync(path.join(root, 'public/_partC.js'), 'utf8');
const start = browser.indexOf('function renderProjects() {'),
  end = browser.indexOf('\nfunction renderDuels()', start);
assert(
  start >= 0 &&
    end > start &&
    actions.includes('me.project.selected === proj.dataset.project ? null : proj.dataset.project'),
);
const program = browser.slice(start, end) + '\nrenderProjects()';
const catalog = JSON.parse(fs.readFileSync(path.join(root, 'native/Unity/Assets/Resources/service-catalog.json')));
const cases = [
  { id: 'empty', p: { selected: null, count: {}, complete: [], done: false, claim: null }, owned: [], rewards: null },
  {
    id: 'selected',
    p: {
      selected: 'collector',
      count: { fish: 99, crafted: 1, fitted: 0, hacks: 3 },
      complete: [],
      done: false,
      claim: null,
    },
    owned: [],
    rewards: true,
  },
  {
    id: 'complete',
    p: {
      selected: 'collector',
      count: { fish: 3, crafted: 1, fitted: 1 },
      complete: ['collector'],
      done: false,
      claim: null,
    },
    owned: ['interceptor'],
    rewards: null,
  },
  {
    id: 'unavailable',
    p: {
      selected: 'collector',
      count: { fish: 3, crafted: 1, fitted: 1 },
      complete: ['collector'],
      done: false,
      claim: null,
    },
    owned: [],
    rewards: false,
  },
  {
    id: 'claimed',
    p: { selected: 'collector', count: { fish: 3 }, complete: ['collector'], done: true, claim: 'frigate' },
    owned: ['frigate'],
    rewards: true,
  },
  {
    id: 'both',
    p: { selected: 'collector', count: { fish: 3 }, complete: ['collector'], done: true, claim: null },
    owned: ['interceptor', 'frigate'],
    rewards: false,
  },
];
const html = [];
for (const c of cases) {
  const box = { innerHTML: '' };
  vm.runInNewContext(
    program,
    {
      me: { project: c.p, projectRewards: c.rewards, owned: { hull: c.owned } },
      S: { PROJECTS: catalog.PROJECTS },
      HULLS: catalog.HULLS,
      $: id => {
        assert.equal(id, '#projectpanel');
        return box;
      },
      esc: s => String(s).replace(/&/g, '&amp;').replace(/</g, '&lt;'),
      owns: (kind, h) => {
        assert.equal(kind, 'hull');
        return c.owned.includes(h);
      },
    },
    { timeout: 250 },
  );
  const actual = box.innerHTML;
  const cardButtons = [
    ...actual.matchAll(/<button class="btn" data-project="([^"]+)" aria-pressed="([^"]+)">([^<]+)<\/button>/g),
  ].map(m => ({ key: m[1], selected: m[2] === 'true', caption: m[3] }));
  const licenses = [
    ...actual.matchAll(/<button class="btn pri" data-license="([^"]+)" (disabled)?>Choose ([^<]+)<\/button>/g),
  ].map(m => ({ hull: m[1], enabled: !m[2], name: m[3] }));
  html.push({
    id: c.id,
    sourceHash: crypto.createHash('sha256').update(actual).digest('hex'),
    cardButtons,
    licenses,
    doneMessage: c.p.done ? actual.replace(/<[^>]+>/g, '').trim() : null,
    unavailable: actual.includes('Rewards temporarily unavailable. Your progress is saved.'),
    counterFish: /Fish brought home: ([0-9]+)\/3/.exec(actual)?.[1] ?? null,
  });
}
assert.equal(html[1].counterFish, '3');
assert.equal(html[2].licenses.length, 1);
assert.equal(html[3].licenses.length, 2);
assert(html[3].licenses.every(x => !x.enabled));
assert.deepEqual(html[4].cardButtons, []);
assert.deepEqual(html[5].licenses, []);
process.stdout.write(JSON.stringify({ sourceFile: 'public/_partB.js', cases: html }, null, 2) + '\n');
