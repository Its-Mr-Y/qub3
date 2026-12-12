'use strict';
// Execute only the current, unmodified browser menu/naming functions in a VM.
// Browser CSS is read from the current source; CSS layout/pixels are not emulated.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const root = path.resolve(__dirname, '../../..');
const js = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
const html = fs.readFileSync(path.join(root, 'public/_head.html'), 'utf8');
function section(start, end) {
  assert.equal(js.split(start).length, 2, 'one original function ' + start);
  const at = js.indexOf(start);
  const last = js.indexOf(end, at + start.length);
  assert(last > at, 'original source end marker ' + end);
  return js.slice(at, last);
}
// Source responsive CSS explicitly scrolls the browser menu on a small viewport.
assert.ok(/#menu \.menu\{[^}]*max-height:calc\(100dvh - 48px\)/.test(html), 'original desktop menu height bound');
const narrow = html.slice(html.indexOf('@media(max-width:760px){\n #menu,#pause'));
assert.ok(
  narrow.length > 0 && /#menu \.menu\{[^}]*max-height:calc\(100dvh - 24px\)/.test(narrow),
  'original narrow menu height bound',
);
const c = {
  me: { named: false, callsign: '' },
  N: { acct: { named: false }, stale: null },
  R: false,
  G: { state: 'menu' },
  sent: [],
  events: [],
  $: key => {
    if (key === '#pnin') return c.input;
    if (key === '#pnerr') return c.error;
    return {
      classList: { add: value => c.events.push(key + '+' + value), remove: value => c.events.push(key + '-' + value) },
    };
  },
  input: {
    value: '',
    focus() {
      c.events.push('focus');
    },
    select() {
      c.events.push('select');
    },
  },
  error: { textContent: 'old error' },
  setTimeout: fn => fn(),
  unlockPointer: () => c.events.push('unlock'),
  show: panel => c.events.push('show:' + panel),
  goHub: () => c.events.push('hub'),
};
vm.createContext(c);
vm.runInContext(section('function pilotNamed() {', "$('#pnform').addEventListener"), c);
vm.runInContext(section('function toMenu() {', '// Enter the Hub automatically;'), c);
assert.equal(c.pilotNamed(), false, 'unknown pilot name cannot be inferred');
c.me.named = true;
assert.equal(c.pilotNamed(), false, 'account naming remains server-owned');
c.N.acct.named = true;
assert.equal(c.pilotNamed(), true, 'both accepted named facts required');
c.me.callsign = 'Pilot One';
c.askPilotName();
assert.equal(c.input.value, 'Pilot One');
assert.deepEqual(c.events.slice(-3), ['#pname+on', 'focus', 'select']);
c.toMenu();
assert.deepEqual(c.events.slice(-5), ['unlock', '#pause-on', '#hud-on', 'show:menu', 'hub']);
console.log('PASS original browser menu/naming function execution and narrow CSS bounds (not pixel parity)');
