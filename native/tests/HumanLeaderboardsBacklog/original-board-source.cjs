'use strict';
// Execute original renderBoard against synthetic DOM objects, no browser/network/player.
const fs = require('node:fs');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const path = require('node:path');
const root = path.resolve(__dirname, '../../..');
const source = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
const shared = fs.readFileSync(path.join(root, 'shared.js'), 'utf8');
const skillPart = source.slice(
  source.indexOf('const SKINFO = {'),
  source.indexOf('// ---------- skill', source.indexOf('const SKINFO = {') + 20),
);
const kinds = ['mining', 'salvage', 'engineering', 'hacking', 'hauling', 'fishing', 'piloting'];
for (const key of kinds) assert.match(skillPart, new RegExp(`^  ${key}: \\{`, 'm'));
const palette = shared.slice(shared.indexOf('  const TIERS = ['), shared.indexOf('  const NAMES = ['));
const body = source.slice(
  source.indexOf('function renderBoard() {'),
  source.indexOf('// the team to-do board', source.indexOf('function renderBoard() {')),
);
const elements = Object.fromEntries(
  ['board', 'boardtitle', 'boardchoices', 'ladderhead', 'ladder', 'boardnote'].map(k => [
    k,
    { innerHTML: '', textContent: '', children: [], classList: { contains: () => true } },
  ]),
);
const SKINFO = Object.fromEntries(kinds.map(k => [k, { n: k[0].toUpperCase() + k.slice(1) }]));
const ctx = {
  SKINFO,
  G: { boardKind: 'team' },
  N: { pid: 'human0' },
  ladder: null,
  ladderError: false,
  esc: x => x,
  $: s => elements[s.slice(1)],
};
vm.runInNewContext(palette + '\n' + body, ctx);
const draw = (kind, ladder, error = false) => {
  ctx.G.boardKind = kind;
  ctx.ladder = ladder;
  ctx.ladderError = error;
  vm.runInNewContext('renderBoard()', ctx);
  return {
    head: elements.ladderhead.innerHTML,
    body: elements.ladder.innerHTML,
    note: elements.boardnote.textContent,
    title: elements.boardtitle.textContent,
  };
};
const empty = draw('team', null);
assert.match(empty.body, /Loading leaderboards/);
assert.match(empty.note, /Loading leaderboards/);
const rec = { pid: 'human0', name: 'Pilot0', rating: 1700.5, w: 4, l: 3, draws: 2, k: 5, d: 0 };
const ladder = {
  players: [rec],
  solo: [rec],
  skills: Object.fromEntries(kinds.map(k => [k, [{ pid: 'human0', name: 'Pilot0', xp: 1234.567, level: 4 }]])),
  online: 2,
};
for (const k of ['team', 'solo', ...kinds]) {
  const x = draw(k, ladder);
  assert.match(x.body, /class="me"/);
  assert.match(x.body, /You/);
  if (k === 'team' || k === 'solo') {
    assert.match(x.body, /Qubite/);
    assert.match(x.body, /1701/);
    assert.match(x.body, k === 'solo' ? /4–3–2/ : /4–3<\/td>/);
    assert.match(x.body, />5<\/td>/);
  } else {
    assert.match(x.head, /Level/);
    assert.match(x.body, /1,234\.57/);
  }
  assert.match(x.note, /Players only · 1 ranked · 2 online/);
}
const stale = draw('team', ladder, true);
assert.match(stale.note, /Showing the last update/);
const noRows = draw('solo', { ...ladder, solo: [] });
assert.match(noRows.body, /No pilots have completed a ranked match/);
const top = draw('team', { ...ladder, players: Array(300).fill(rec) });
assert.match(top.note, /Top 300/);
console.log('ORIGINAL HUMAN BOARD: 9 tabs, empty, stale, top300, zero deaths, solo draw, fractional XP PASS');
