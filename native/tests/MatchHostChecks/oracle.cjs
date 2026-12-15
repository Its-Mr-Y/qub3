'use strict';
// Executes exact baseline browser onEvent('dc'/'add'/'gh'/'bot') and renderSB.
// Only graphics/feed helpers are stubbed; no Node server, rewards or account.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const browser = fs.readFileSync(path.resolve(__dirname, '../../../public/_partB.js'), 'utf8');
const extract = (start, end) => {
  const i = browser.indexOf(start);
  const j = browser.indexOf(end, i + start.length);
  if (i < 0 || j < 0) throw Error('original browser source changed');
  return browser.slice(i, j);
};
const actor = (id, name, team, human) => ({
  id,
  name,
  team,
  human,
  alive: true,
  kills: 0,
  assists: 0,
  deaths: 0,
  caps: 0,
  lo: { hull: 'scout', wep: 'laser', wep2: 'laser', shd: 'basic' },
});
const own = actor(5, 'Me', 1, true);
const G = { myTeam: 1, mode: 'duel', sector: null, score: [0, 0], ships: [own], byId: new Map([[5, own]]) };
const el = { sbp: { innerHTML: '' } };
const c = {
  G,
  COUNTDOWN: 3,
  P: own,
  el,
  S: { SECTORS: {}, setLoadout() {} },
  HULLS: { scout: { name: 'Scout' } },
  WEAPONS: { laser: { type: 'laser' } },
  SHIELDS: { basic: { type: 'basic' } },
  esc: text => text,
  ALLYC: '#3ee8d2',
  ENEMYC: '#ff5a4c',
  feedText() {},
  addShip: info => {
    G.ships.push(info);
    G.byId.set(info.id, info);
  },
  removeShip: ship => {
    G.ships.splice(G.ships.indexOf(ship), 1);
    G.byId.delete(ship.id);
  },
};
vm.createContext(c);
vm.runInContext(extract('function onEvent(e) {', '\nfunction killLocal('), c);
vm.runInContext(extract('function renderSB() {', '\n// ---------- menus'), c);
const render = () => {
  vm.runInContext('renderSB()', c);
  return el.sbp.innerHTML;
};
const newcomer = actor(88088, 'Synthetic rival', 0, true);
c.frame = ['dc', [88088]];
vm.runInContext('onEvent(frame)', c);
if (!G.ghIds || !G.ghIds.has(88088)) throw Error('source dc receipt not accepted');
c.frame = ['add', newcomer];
vm.runInContext('onEvent(frame)', c);
const afterDcHidden = !render().includes(newcomer.name);
c.frame = ['gh', 88088, 1];
vm.runInContext('onEvent(frame)', c);
const afterGhStillHidden = !render().includes(newcomer.name);
c.frame = ['bot', 88088, 'Synthetic Bot'];
vm.runInContext('onEvent(frame)', c);
const afterBotStillHidden = !render().includes('Synthetic Bot') && newcomer.human === false;
if (!afterDcHidden || !afterGhStillHidden || !afterBotStillHidden)
  throw Error('browser decoy scoreboard contract changed');
if (process.argv.length !== 3) throw Error('output JSON path required');
fs.writeFileSync(
  process.argv[2],
  JSON.stringify({ sourceExecuted: true, afterDcHidden, afterGhStillHidden, afterBotStillHidden, synthetic: true }) +
    '\n',
);
console.log('PASS browser source dc/add/gh/bot + renderSB');
