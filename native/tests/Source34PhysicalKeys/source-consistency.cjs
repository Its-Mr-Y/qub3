'use strict';
// Source-bound proof, not a Unity runtime/player device test.
const fs = require('node:fs');
const vm = require('node:vm');
const path = require('node:path');
const assert = require('node:assert/strict');
const crypto = require('node:crypto');
const root = path.resolve(__dirname, '../../..');
const read = p => fs.readFileSync(path.join(root, p), 'utf8');
const browser = read('public/_partC.js');
const core = read('native/Unity/Assets/QUB3/Core/NativeInputOptions.cs');
const flight = read('native/Unity/Assets/QUB3/Runtime/NativeFlightInput.cs');
const panel = read('native/Unity/Assets/QUB3/Runtime/NativeSettingsPanel.cs');
console.log('original _partC sha256 ' + crypto.createHash('sha256').update(browser).digest('hex'));
assert(browser.includes("setBind(capture.a, 'k', e.code);"), 'browser persists actual physical code');
let actionText = browser.slice(browser.indexOf('const ACTIONS = ['), browser.indexOf('const PADNAMES = ['));
const actions = vm.runInNewContext(actionText + '\nACTIONS');
assert.equal(actions.length, 26);
const setBindText = browser.slice(
  browser.indexOf('function setBind(a, dev, val) {'),
  browser.indexOf('function captureTick() {'),
);
assert(setBindText.startsWith('function setBind('));
for (const code of ['NumpadEnter', 'Backspace', 'Home', 'F1']) {
  let saved = 0,
    context = {
      ACTIONS: actions,
      BK: { fire1: code, mode: 'KeyT' },
      BP: {},
      me: { set: { binds: { fire1: { k: code }, mode: { k: 'KeyT' } } } },
      saveMe: () => {
        saved++;
      },
      refreshBinds: () => {},
      renderSettings: () => {},
      samePadBind: () => false,
      capture: {},
    };
  vm.runInNewContext(setBindText + `\nsetBind('mode', 'k', '${code}')`, context, { timeout: 500 });
  assert.equal(context.me.set.binds.fire1.k, '', 'original browser duplicate clear ' + code);
  assert.equal(context.me.set.binds.mode.k, code, 'original browser physical code ' + code);
  assert.equal(saved, 1);
}
function invariant(f, c, p) {
  const valid =
    c.includes('foreach (string supported in physicalCodes)') &&
    c.includes('if (code == supported) return true;') &&
    c.includes('return codes.AsReadOnly();') &&
    f.includes('PhysicalCodes = NativeInputOptions.PhysicalCodes;') &&
    f.includes('foreach (var entry in NativeInputOptions.KeyboardCodes)') &&
    f.includes('keys.Add(entry.Code, key);') &&
    f.includes('if (KeyboardKeys[entry.Code] == key) return entry.Code;') &&
    f.includes('if (k == null || !KeyboardKeys.TryGetValue(code, out var key)) return false;') &&
    f.includes("code[5] >= '0' && code[5] <= '4'") &&
    f.includes(
      'foreach (string code in PhysicalCodes)\n                releaseGate.CaptureKey(code, ReadKey(code, k, m));',
    ) &&
    f.includes(
      'foreach (string code in PhysicalCodes)\n                releaseGate.KeyAllowed(code, ReadKey(code, k, m));',
    ) &&
    p.includes('string code = NativeFlightInput.CaptureCode(key.keyCode);') &&
    p.includes('if (code == null) continue;') &&
    p.includes('keyboard?.escapeKey.wasPressedThisFrame == true') &&
    p.includes('pad?.selectButton.isPressed == true && pad?.buttonEast.wasPressedThisFrame == true');
  return valid;
}
assert(invariant(flight, core, panel), 'actual validation/capture/read/release source consistency');
assert.equal(
  invariant(flight.replace('!KeyboardKeys.TryGetValue(code, out var key)', 'code != "ArrowRight"'), core, panel),
  false,
  'wrong/unknown key alias mutant must fail',
);
assert.equal(
  invariant(flight.replace("code[5] <= '4'", "code[5] <= '9'"), core, panel),
  false,
  'bad mouse index mutant must fail',
);
assert.equal(
  invariant(
    flight.replace('PhysicalCodes = NativeInputOptions.PhysicalCodes;', 'PhysicalCodes = new[] { "KeyA" };'),
    core,
    panel,
  ),
  false,
  'missing release-set mutant must fail',
);
assert.equal(
  invariant(
    flight,
    core,
    panel.replace('string code = NativeFlightInput.CaptureCode(key.keyCode);', 'string code = "";'),
  ),
  false,
  'capture mismatch mutant must fail',
);
assert.equal(
  invariant(
    flight,
    core.replace('if (code == supported) return true;', 'if (code == "ArrowRight") return true;'),
    panel,
  ),
  false,
  'validator mismatch mutant must fail',
);
console.log(
  'source34 original browser setBind e.code examples / exact source consistency / 5 source mutants PASS (Unity device guards authored, UNRUN)',
);
