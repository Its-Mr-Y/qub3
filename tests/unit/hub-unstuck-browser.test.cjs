const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');

const html = fs.readFileSync('public/_head.html', 'utf8');
const flight = fs.readFileSync('public/_partB.js', 'utf8');
const clicks = fs.readFileSync('public/_partC.js', 'utf8');
assert.match(html, /id="unstuck-menu"[^>]*disabled/, 'Flight Deck footer offers Unstuck');
assert.match(html, /id="unstuck-pause"[^>]*disabled/, 'pause Flight Deck offers Unstuck');
assert.match(
  clicks,
  /id === 'unstuck-menu' \|\| id === 'unstuck-pause'[\s\S]*?requestUnstuck\(\)/,
  'both Flight Deck buttons dispatch the same action',
);
assert.match(
  flight,
  /if \(m\.unstuck\) \{[\s\S]*?G\.unstuckPending = false;/,
  'server-tagged recovery notes complete the pending request',
);

const begin = flight.indexOf('const UNSTUCK_SECTORS =');
const end = flight.indexOf('\n// ---------- match flow', begin);
assert.ok(begin >= 0 && end > begin);
const buttons = { '#unstuck-menu': {}, '#unstuck-pause': {} };
const status = { textContent: '' };
const sent = [];
const timers = [];
const G = { state: 'match', sector: 'hub', mid: 42, unstuckPending: false };
const N = { ok: true, ws: { readyState: 1 }, queued: false };
const P = { alive: true };
const S = { SECTORS: { hub: { pvp: false }, rim: { pvp: true } } };
let menuNotice = '';
const api = vm.runInNewContext(
  flight.slice(begin, end) + '\n({ unstuckAvailable, refreshUnstuckButtons, requestUnstuck });',
  {
    G,
    N,
    P,
    S,
    $: id => (id === '#pause-unstuck-status' ? status : buttons[id]),
    notice: text => {
      menuNotice = text;
    },
    send: message => sent.push(message),
    performance: { now: () => 100 },
    setTimeout: callback => {
      timers.push(callback);
    },
    Number,
  },
);

for (const blocked of [
  () => {
    N.queued = true;
  },
  () => {
    N.queued = false;
    G.sector = 'rim';
  },
  () => {
    G.sector = 'strike';
  },
  () => {
    G.sector = 'crucible';
  },
  () => {
    G.sector = 'tut';
  },
  () => {
    G.sector = 'hub';
    P.alive = false;
  },
  () => {
    P.alive = true;
    N.ws.readyState = 3;
  },
  () => {
    N.ws.readyState = 1;
    G.mid = 0;
  },
]) {
  blocked();
  api.refreshUnstuckButtons();
  assert.ok(buttons['#unstuck-menu'].disabled && buttons['#unstuck-pause'].disabled);
  api.requestUnstuck();
  assert.equal(sent.length, 0, 'blocked contexts never send a recovery action');
}
N.ws.readyState = 1;
G.mid = 42;
api.refreshUnstuckButtons();
assert.ok(!buttons['#unstuck-menu'].disabled && !buttons['#unstuck-pause'].disabled);
api.requestUnstuck();
assert.deepEqual(JSON.parse(JSON.stringify(sent)), [{ t: 'unstuck', mid: 42 }]);
assert.equal(G.unstuckPending, true);
assert.equal(menuNotice, 'Checking a safe recovery point…');
assert.equal(status.textContent, menuNotice);
assert.ok(buttons['#unstuck-menu'].disabled && buttons['#unstuck-pause'].disabled);
api.requestUnstuck();
assert.equal(sent.length, 1, 'a pending request cannot be submitted twice');
timers[0]();
assert.equal(G.unstuckPending, false, 'a lost server response releases the controls');
assert.match(status.textContent, /No response/);
console.log('PASS browser Unstuck buttons enforce free-flight scope and send a match-scoped request');
