'use strict';
// Executes the baseline browser's HUD and the original server's snap(), not a
// copied scoreboard formula or manually authored snapshot fixture. Offline only.
const fs = require('node:fs');
const vm = require('node:vm');
const path = require('node:path');
const root = path.resolve(__dirname, '../../..');
const browser = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
const server = fs.readFileSync(path.join(root, 'server.js'), 'utf8');
const shared = fs.readFileSync(path.join(root, 'shared.js'), 'utf8');
function slice(text, begin, end) {
  const a = text.indexOf(begin);
  if (a < 0) throw Error('missing source entry ' + begin);
  const b = text.indexOf(end, a + begin.length);
  if (b < 0) throw Error('missing source exit ' + end);
  return text.slice(a, b);
}
const ship = (id, team, human, alive, k, a, d, c) => ({
  id,
  team,
  name: id === 5 ? 'Me' : 'Bot',
  human,
  alive,
  kills: k,
  assists: a,
  deaths: d,
  caps: c,
  hp: 100,
  sh: 50,
  pos: [0, 0, 0],
  q: [0, 0, 0, 1],
  vel: [0, 0, 0],
  thr: 0,
  boosting: false,
  prot: 0,
  flareT: 0,
  bwT: 0,
  ocT: 0,
  repT: 0,
  ckT: 0,
  sgT: 0,
  scT: 0,
  rmT: 0,
  thT: 0,
  engineOff: false,
  gearDown: false,
  alive: alive,
  respawn: 0,
  tgt: null,
  carry: null,
  lo: { hull: 'scout', wep: 'laser', wep2: 'laser', shd: 'basic' },
});
const ships = [ship(5, 1, true, true, 2, 1, 0, 3), ship(6, 0, false, false, 4, 1, 2, 1)];
const G = {
  myTeam: 1,
  myId: 5,
  mode: 'dom',
  sector: null,
  score: [2, 3],
  ships,
  goal: 250,
  trial: null,
  practice: true,
  skirmish: true,
};
const goal = { textContent: '' },
  el = { sbp: { innerHTML: '' } };
const context = {
  G,
  P: ships[0],
  el,
  $: id => {
    if (id !== '#goal') throw Error(id);
    return goal;
  },
  S: { SECTORS: {} },
  ALLYC: '#3ee8d2',
  ENEMYC: '#ff5a4c',
  HULLS: { scout: { name: 'Scout' } },
  WEAPONS: { laser: { type: 'laser' } },
  SHIELDS: { basic: { type: 'basic' } },
  esc: s => s,
};
vm.createContext(context);
const goalSource = slice(browser, "  $('#goal').textContent =", '\n  G.locked =');
vm.runInContext(goalSource, context);
vm.runInContext(slice(browser, 'function renderSB() {', '\n// ---------- menus'), context);
vm.runInContext('renderSB()', context);
if (
  !el.sbp.innerHTML.includes('Your wing') ||
  !el.sbp.innerHTML.includes('Enemy wing') ||
  !el.sbp.innerHTML.includes('Caps') ||
  !el.sbp.innerHTML.includes('down')
)
  throw Error('original browser scoreboard did not execute');
const match = {
  id: 77,
  mode: 'dom',
  sector: null,
  ships,
  time: 90,
  cd: 0,
  score: [3, 4],
  tur: null,
  bc: () => [
    [0, 0, 0],
    [-1, 0, 0],
    [1, 1, 2],
  ],
};
ships[0].kills = 9;
ships[1].kills = 10;
const snapSource = slice(server, '  snap() {', '\n  finish() {');
const source = { match, r2: x => Math.round(x * 100) / 100, v3: x => x, r4: x => x, S: { carryValue: () => 0 }, Date };
vm.createContext(source);
const snapshot = vm.runInContext('({' + snapSource + '}).snap.call(match)', source);
const begin = {
  mode: 'dom',
  sc: [2, 3],
  time: 95,
  cd: 0,
  goal: 250,
  practice: true,
  skirmish: true,
  ships: ships.map((s, i) => ({
    id: s.id,
    team: s.team,
    name: s.name,
    human: s.human,
    alive: s.alive,
    k: i ? 4 : 2,
    a: s.assists,
    d: s.deaths,
    c: s.caps,
  })),
  bc: match.bc(),
};
const output = {
  mid: match.id,
  you: 5,
  match: begin,
  objective: goal.textContent,
  browserScoreboard: el.sbp.innerHTML,
  snapshot: { ...snapshot, mid: match.id },
  kills: ships[0].kills,
};
// Source renderSB de-duplicates same-name actors within a wing before kill
// ordering; identical names on opposing wings and distinct-case names remain.
const duplicate = ship(7, 1, false, true, 99, 0, 0, 0);
duplicate.name = 'Me';
const opposite = ship(8, 0, false, true, 1, 0, 0, 0);
opposite.name = 'Me';
const distinctCase = ship(9, 1, false, true, 1, 0, 0, 0);
distinctCase.name = 'me';
G.ships.push(duplicate, opposite, distinctCase);
vm.runInContext('renderSB()', context);
const after = el.sbp.innerHTML;
const matches = (text, pattern) => (text.match(pattern) || []).length;
if (
  matches(after, /<td>Me<span/g) !== 2 ||
  matches(after, /<td>me<span/g) !== 1 ||
  after.includes('<td class="n">99</td>')
)
  throw Error('source per-wing first-name scoreboard behavior changed');
G.ships.splice(2);
output.browserDedup = { firstPerWing: true, caseSensitive: true };
// Run the original browser showResults() for three explicit synthetic received
// cases. These are UI contract probes, NOT claims about a natural Node finish.
vm.runInContext(slice(shared, '  const TIERS = [', '  const NAMES = ['), context);
const resp = { innerHTML: '' };
const results = {
  classList: {
    add: name => {
      if (name !== 'on') throw Error(name);
    },
  },
};
context.$ = id =>
  id === '#resp'
    ? resp
    : id === '#results'
      ? results
      : (() => {
          throw Error(id);
        })();
context.me = { rating: 1300, solo: { rating: 1300 }, credits: 75 };
vm.runInContext(slice(browser, 'function showResults(m) {', '\nfunction lockPointer() {'), context);
const baseResult = {
  mid: 77,
  mode: 'dom',
  res: 1,
  d: 10,
  cr: 15,
  practice: false,
  skirmish: false,
  forfeit: false,
  sc: [4, 5],
  prof: { rating: 1300, credits: 75 },
  rows: [
    { id: 5, team: 1, name: 'Me', human: true, k: 9, a: 2, d: 1, c: 5, dmg: 800 },
    { id: 6, team: 0, name: 'Bot', human: false, k: 10, a: 0, d: 2, c: 1, dmg: 900 },
  ],
};
const cases = [
  { ...baseResult },
  { ...baseResult, res: 0, forfeit: true, d: -8, cr: 0, prof: { rating: 1292, credits: 75 } },
  { ...baseResult, res: 0.5, practice: true, skirmish: true, d: 0, cr: 0 },
];
output.resultCases = cases.map(result => {
  context.me.rating = result.prof.rating;
  vm.runInContext('showResults(input)', Object.assign(context, { input: result }));
  const html = resp.innerHTML;
  const title = result.res === 1 ? 'Victory' : result.res === 0 ? 'Defeat' : 'Draw';
  if (
    !html.includes(title) ||
    !html.includes(`${result.prof.credits} total`) ||
    !html.includes(`+${result.cr} credits`) ||
    !html.includes('Your wing') ||
    !html.includes('Enemy wing')
  )
    throw Error('original result rendering drift');
  return { result, title, html };
});
if (process.argv.length !== 3) throw Error('output JSON path required');
fs.writeFileSync(process.argv[2], JSON.stringify(output) + '\n');
console.log('PASS source-executed browser renderSB/goal and original server snap');
