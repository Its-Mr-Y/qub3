'use strict';
// Offline, original browser onEvent + renderSB; no generated client or host.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const browser = fs.readFileSync(path.resolve(__dirname, '../../../public/_partB.js'), 'utf8');
function extract(start, end) {
  const a = browser.indexOf(start);
  const b = browser.indexOf(end, a + start.length);
  if (a < 0 || b < 0) throw Error('original browser source changed');
  return browser.slice(a, b);
}
const G = { myTeam: 1, mode: 'tdm', sector: null, cd: 0, score: [0, 0], byId: new Map(), ships: [] };
const el = { sbp: { innerHTML: '' } };
const c = {
  G,
  el,
  P: null,
  ALLYC: '#3ee8d2',
  ENEMYC: '#ff5a4c',
  COUNTDOWN: 3,
  esc: s => s,
  S: { SECTORS: {}, setLoadout() {} },
  HULLS: { scout: { name: 'Scout' } },
  WEAPONS: { laser: { type: 'laser' } },
  SHIELDS: { basic: { type: 'basic' } },
  feedText() {},
  addShip(info) {
    G.ships.push(info);
    G.byId.set(info.id, info);
  },
  removeShip(ship) {
    G.ships.splice(G.ships.indexOf(ship), 1);
    G.byId.delete(ship.id);
  },
};
vm.createContext(c);
vm.runInContext(extract('function onEvent(e) {', '\nfunction killLocal('), c);
vm.runInContext(extract('function renderSB() {', '\n// ---------- menus'), c);
const actor = (id, name, team, kills, human = true) => ({
  id,
  name,
  team,
  kills,
  human,
  alive: true,
  assists: 0,
  deaths: 0,
  caps: 0,
  lo: { hull: 'scout', wep: 'laser', wep2: 'laser', shd: 'basic' },
});
const own = actor(5, 'Own', 1, 0);
const cases = [
  { label: 'decoy-first', actors: [actor(8, 'Mirror', 0, 1), actor(9, 'Mirror', 0, 99)], dc: [8] },
  { label: 'real-first', actors: [actor(9, 'Mirror', 0, 99), actor(8, 'Mirror', 0, 1)], dc: [8] },
  { label: 'no-dc-dupes', actors: [actor(8, 'Mirror', 0, 1, false), actor(9, 'Mirror', 0, 99)], dc: [] },
  { label: 'human-dupes', actors: [actor(8, 'Mirror', 0, 1), actor(9, 'Mirror', 0, 99)], dc: [] },
  { label: 'opposite-wing', actors: [actor(8, 'Mirror', 1, 1), actor(9, 'Mirror', 0, 99)], dc: [] },
  {
    label: 'bot-renamed-first',
    actors: [actor(8, 'First', 0, 1), actor(9, 'Mirror', 0, 99)],
    dc: [],
    bot: [8, 'Mirror'],
  },
];
const results = cases.map(test => {
  const beforeActors = test.actors.map(a => ({ id: a.id, team: a.team, name: a.name, k: a.kills, human: a.human }));
  G.ships = [own];
  G.byId = new Map([[5, own]]);
  G.ghIds = new Set();
  c.P = own;
  for (const a of test.actors) {
    c.input = ['add', a];
    vm.runInContext('onEvent(input)', c);
  }
  if (test.bot) {
    c.input = ['bot', ...test.bot];
    vm.runInContext('onEvent(input)', c);
  }
  if (test.dc.length) {
    c.input = ['dc', test.dc];
    vm.runInContext('onEvent(input)', c);
  }
  vm.runInContext('renderSB()', c);
  const html = el.sbp.innerHTML;
  const nameCount = (html.match(/<td>Mirror<span/g) || []).length;
  const killOne = html.includes('<td class="n">1</td>');
  const kill99 = html.includes('<td class="n">99</td>');
  return {
    label: test.label,
    actors: test.actors.map(a => ({ id: a.id, team: a.team, name: a.name, k: a.kills, human: a.human })),
    dc: test.dc,
    bot: test.bot,
    nameCount,
    killOne,
    kill99,
  };
});
const expected = [
  [0, false, false],
  [1, false, true],
  [1, true, false],
  [1, true, false],
  [2, true, true],
  [1, true, false],
];
for (let i = 0; i < results.length; i++)
  if (
    results[i].nameCount !== expected[i][0] ||
    results[i].killOne !== expected[i][1] ||
    results[i].kill99 !== expected[i][2]
  )
    throw Error('original browser order case drift: ' + results[i].label);
if (process.argv.length !== 3) throw Error('output JSON path required');
fs.writeFileSync(process.argv[2], JSON.stringify({ sourceExecuted: true, synthetic: true, cases: results }) + '\n');
console.log('PASS original renderSB six same-name/dc/team/bot order cases');
