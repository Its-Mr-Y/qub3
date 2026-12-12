'use strict';
// Execute the original server.js handler bodies, not a handwritten chat/party model.
const fs = require('node:fs'),
  path = require('node:path'),
  vm = require('node:vm'),
  assert = require('node:assert/strict');
const src = fs.readFileSync(path.join(__dirname, '../../../server.js'), 'utf8');
const part = (a, b) => {
  const start = src.indexOf(a),
    end = src.indexOf(b, start);
  assert(start >= 0 && end > start);
  return src.slice(start, end);
};
const received = [];
const a = {
  prof: { callsign: 'Alpha', rating: 1000, lo: { hull: 'fighter' } },
  tok: 'alpha',
  ws: { readyState: 1 },
  ship: { id: 11 },
  match: null,
};
const b = {
  prof: { callsign: 'Beta', rating: 1200, lo: { hull: 'fighter' } },
  tok: 'beta',
  ws: { readyState: 1 },
  ship: { id: 12 },
  match: null,
};
const M = {
  sector: 'hub',
  cfg: { name: 'Hub' },
  ships: [
    { id: 11, human: a },
    { id: 12, human: b },
  ],
};
a.match = b.match = M;
const context = {
  c: a,
  m: null,
  parties: new Map(),
  PARTY_MAX: 10,
  Date: { now: () => context.time },
  time: 2000,
  send: (to, msg) => received.push({ to: to.prof.callsign, message: structuredClone(msg) }),
  chatAllowed: c => !c.denied,
  CHAT_MAX: 140,
  log() {},
  pidOf: tok => tok,
  S: { cleanLo: x => x },
  pilotLivery: () => '',
  lobby: { conns: new Set() },
  unqueue() {},
};
vm.createContext(context);
vm.runInContext(
  part('function partyCode() {', 'const partyDirty = new Set();') +
    '\n' +
    part('function partyLeave(c) {', '// who a party action applies to'),
  context,
  { filename: 'original server.js partyCode/partyState/partyLeave' },
);
// Existing branch is still server-owned: only the direct original chat/pinvite/party command cases are run.
const cases = part("  if (m.t === 'pcreate') {", "  if ((m.t === 'practice' || m.t === 'tutorial') && inDrift(c))");
vm.runInContext('function original(c,m) { const p=c.prof; ' + cases + ' }', context, {
  filename: 'original server.js handle social cases',
});
const run = (who, message, at) => {
  context.time = at;
  context.original(who, message);
};
run(a, { t: 'pcreate' }, 2000);
const code = a.party.code;
run(a, { t: 'pinvite', id: 12 }, 5100);
run(b, { t: 'pjoin', code }, 5200);
run(a, { t: 'chat', msg: ' <ship>&    hello\u200b\n  pilot  ' }, 5500);
run(a, { t: 'chat', msg: 'rate-limited' }, 5600);
run(b, { t: 'chat', msg: 'x'.repeat(160) }, 7000);
a.denied = true;
run(a, { t: 'chat', msg: 'blocked' }, 8000);
run(b, { t: 'pleave' }, 8200);
// Also execute the original browser chatAdd DOM path: textContent/text nodes, order, eight-line cap.
const uiSource = fs.readFileSync(path.join(__dirname, '../../../public/_partB.js'), 'utf8');
const uiStart = uiSource.indexOf('function chatAdd(from, msg, bot) {'),
  uiEnd = uiSource.indexOf('function chatOpen()', uiStart);
assert(uiStart >= 0 && uiEnd > uiStart);
const chatLog = {
  children: [],
  append(child) {
    this.children.push(child);
  },
  get firstChild() {
    return this.children[0];
  },
};
function element() {
  return {
    content: '',
    classList: { add() {} },
    append(...parts) {
      this.content += parts.map(p => p.content).join('');
    },
    set textContent(v) {
      this.content = v;
    },
    get textContent() {
      return this.content;
    },
    remove() {
      const i = chatLog.children.indexOf(this);
      if (i >= 0) chatLog.children.splice(i, 1);
    },
  };
}
const ui = {
  G: { chatDisabled: false },
  $: () => chatLog,
  document: { createElement: element, createTextNode: content => ({ content }) },
  setTimeout() {},
};
vm.createContext(ui);
vm.runInContext(uiSource.slice(uiStart, uiEnd), ui, { filename: 'original public/_partB.js chatAdd' });
for (let i = 0; i < 12; i++) ui.chatAdd('Pilot', i === 0 ? '<pilot>&' : 'x' + i, i % 2);
assert.equal(chatLog.children.length, 8);
ui.chatAdd('<pilot>&', ' literal <b>& </b>', false);
assert.equal(chatLog.children.at(-1).textContent, '<pilot>&:  literal <b>& </b>');
const out = {
  source: 'executed server.js partyCode/partyState/handle social',
  code,
  received,
  browserPlainLines: chatLog.children.map(x => x.textContent),
};
assert(received.some(x => x.message.t === 'chat' && x.message.msg === '<ship>& hello pilot'));
assert.equal(received.filter(x => x.message.t === 'chat' && x.message.msg === 'rate-limited').length, 0);
assert.equal(received.filter(x => x.message.t === 'chat' && x.message.msg.length === 140).length, 2);
assert(received.some(x => x.message.t === 'party' && x.message.code === null));
const dest = process.argv[2];
if (!dest) throw Error('Expected output path in isolated temp directory');
fs.writeFileSync(dest, JSON.stringify(out));
console.log('source-executed original social cases: ' + received.length + ' deliveries');
