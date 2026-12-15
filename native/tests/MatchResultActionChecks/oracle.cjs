'use strict';
// Offline execution of the original browser's showResults(), goHub(),
// toMenu(), again/play and data-go dispatch. No browser, server or fixture.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const nativeProtocol = require(path.resolve(__dirname, '../../../native-protocol.cjs'));
const root = path.resolve(__dirname, '../../..');
const b = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
const c = fs.readFileSync(path.join(root, 'public/_partC.js'), 'utf8');
const slice = (text, a, z) => {
  const i = text.indexOf(a),
    j = text.indexOf(z, i + a.length);
  assert(i >= 0 && j > i, 'original browser dispatch pins missing ' + a);
  return text.slice(i, j);
};
const render = slice(b, 'function showResults(m) {', '\nfunction lockPointer()');
const hub = slice(b, 'function toMenu() {', '\nfunction launchTutorial()');
const play = slice(c, "  if (id === 'play' || id === 'again') {", "  if (id === 'practice') {");
const menu = slice(c, "  const g = e.target.closest('[data-go]');", "  const md = e.target.closest('[data-mode]');");
assert(
  render.includes("m.mode === 'duel' ? 'Return to Hub'") &&
    play.includes('G.againTrial') &&
    menu.includes("if (g.dataset.go === 'menu') goHub()"),
  'original result/button source altered',
);
const cases = [
  { name: 'duel', mode: 'duel', practice: true, skirmish: false, trial: null, selected: 'any' },
  { name: 'trial', mode: 'tdm', practice: true, skirmish: false, trial: 'interceptor', selected: 'dom' },
  { name: 'solo', mode: 'solo', practice: false, skirmish: false, trial: null, selected: 'any' },
  { name: 'practice', mode: 'dom', practice: true, skirmish: false, trial: null, selected: 'tdm' },
  { name: 'skirmish', mode: 'tdm', practice: true, skirmish: true, trial: null, selected: 'dom' },
  { name: 'ranked', mode: 'dom', practice: false, skirmish: false, trial: null, selected: 'any' },
];
const record = JSON.parse(fs.readFileSync(process.argv[3], 'utf8'));
assert(
  record.syntheticDisposable && record.welcome.protocol.minor === 9,
  'read-only original negotiated native9 match record required',
);
const result = [];
for (const item of cases) {
  const elements = {
    '#resp': { innerHTML: '' },
    '#results': { classList: { add() {} } },
    '#pause': { classList: { remove() {} } },
    '#hud': { classList: { remove() {} } },
  };
  const sent = [],
    shown = [];
  const context = {
    G: { myTeam: 0, myId: 1, state: 'results' },
    me: { solo: { rating: 1120 }, rating: 1150, credits: 200, set: { mode: item.selected }, picked: true },
    N: { ok: true, queued: false, stale: null },
    R: true,
    el: {},
    $: key => {
      assert(elements[key], 'element ' + key);
      return elements[key];
    },
    tier: _ => [0, 'Bronze'],
    esc: text => text,
    ALLYC: '#fff',
    ENEMYC: '#f00',
    send: wire => sent.push(wire),
    show: view => shown.push(view),
    pilotNamed: () => true,
    audioOn() {},
    unlockPointer() {},
    location: {
      reload() {
        throw Error('unexpected reload');
      },
    },
    sessionStorage: {},
    lobbyStatus() {},
  };
  vm.createContext(context);
  vm.runInContext(hub + '\n' + render, context);
  const m = {
    res: 1,
    d: 0,
    cr: 0,
    rows: [{ id: 1, name: 'Pilot', team: 0, k: 0, a: 0, d: 0, c: 0, dmg: 0, human: true }],
    sc: [1, 0],
    ...item,
  };
  vm.runInContext('showResults(m)', vm.createContext({ ...context, m }));
  // The above context copy shares G but not declarations; callbacks below run
  // in the original context and use the same G, N and me references.
  const primary = elements['#resp'].innerHTML.match(/id="again">([^<]+)<\/button>/)?.[1];
  assert(primary, 'missing rendered original result action');
  vm.runInContext(`(function () { const id = 'again'; ${play} })()`, context);
  const again = JSON.parse(JSON.stringify(sent));
  sent.length = 0;
  vm.runInContext(
    `(function () { const e = { target: { closest: name => name === '[data-go]' ? { dataset: { go: 'menu' } } : null } }; ${menu} })()`,
    context,
  );
  const menuWire = JSON.parse(JSON.stringify(sent));
  result.push({
    name: item.name,
    mode: item.mode,
    practice: item.practice,
    skirmish: item.skirmish,
    trial: item.trial,
    selected: item.selected,
    primary,
    again,
    menu: menuWire,
    nativeAllowsAgain: again.every(request => nativeProtocol.allows(record.welcome.protocol, request.t)),
    nativeAllowsMenu: menuWire.every(request => nativeProtocol.allows(record.welcome.protocol, request.t)),
  });
}
assert(result.find(x => x.name === 'trial').nativeAllowsAgain === false);
assert(result.filter(x => x.name !== 'trial').every(x => x.nativeAllowsAgain && x.nativeAllowsMenu));
const output = { sourceExecuted: true, nativeAllowsExecuted: true, cases: result };
if (process.argv[2]) fs.writeFileSync(process.argv[2], JSON.stringify(output, null, 2) + '\n');
console.log('PASS original browser result showResults/again/menu actions ' + result.length);
