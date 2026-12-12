'use strict';
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const assert = require('node:assert/strict');
const { spawnSync } = require('node:child_process');
const root = path.resolve(__dirname, '../..');
const read = p => fs.readFileSync(path.join(root, p), 'utf8');
const browser = read('public/_partC.js');
console.log('original _partC sha256 ' + crypto.createHash('sha256').update(browser).digest('hex'));
assert(
  browser.includes("addEventListener('keydown', e => {") &&
    browser.includes("addEventListener('keyup', e => {\n  K[e.code] = false;"),
);
assert(
  browser.includes("if (capture && capture.dev === 'k')") &&
    browser.includes("if (e.code === 'Escape' && overlayOn())"),
);
const flight = read('native/Unity/Assets/QUB3/Runtime/NativeFlightInput.cs');
const gate = read('native/Unity/Assets/QUB3/Core/PhysicalReleaseGate.cs');
const host = read('native/Unity/Assets/QUB3/Runtime/NativeApp.cs');
assert(!flight.includes('awaitRelease') && !flight.includes('anyKey.isPressed'), 'no global keyboard release latch');
assert(
  flight.includes('CapturePhysicalRelease();') &&
    flight.includes('ObservePhysicalRelease(k, Mouse.current, Gamepad.current)'),
);
assert(
  flight.includes('releaseGate.KeyAllowed(code, ReadKey(code, keyboard, mouse))'),
  'mode/menu/gear bind individual physical key',
);
assert(
  flight.includes('var flightButtons = FlightPadButtons(p)') && flight.includes('releaseGate.StickAllowed(0, left.x)'),
  'pad axes/buttons filtered before mapper',
);
assert(
  flight.includes('!padAwaitRelease && p != null') &&
    !flight.includes('padAwaitRelease = false;\n            map.Reset()'),
  'hotplug guard independent',
);
assert(
  host.includes('flightInput.ObserveActionFrame(pad, Time.frameCount);') &&
    host.indexOf('flightInput.ObserveActionFrame(pad, Time.frameCount);') < host.indexOf('flightInput.Pressed("mode"'),
  'release observed before command dispatch',
);
const dotnet = process.env.QUB3_DOTNET || '/home/freehand/.local/tools/dotnet8/dotnet';
const project = path.join(root, 'native/tests/PhysicalReleaseChecks/PhysicalReleaseChecks.csproj');
const run = () =>
  spawnSync(dotnet, ['run', '--project', project], {
    encoding: 'utf8',
    timeout: 60000,
    env: { ...process.env, DOTNET_CLI_TELEMETRY_OPTOUT: '1' },
  });
let result = run();
assert.equal(result.status, 0, result.stdout + result.stderr);
process.stdout.write(result.stdout);
// Compile the *same* C# checks against three semantic wrong variants of the
// installed gate (not text-only assertions). Restore source in finally.
const file = path.join(root, 'native/Unity/Assets/QUB3/Core/PhysicalReleaseGate.cs');
const variants = [
  ['global-key-wait', 'return !keys.Contains(code);', 'return keys.Count == 0;'],
  ['miss-held-reset', 'if (down) keys.Add(code); else keys.Remove(code);', 'if (!down) keys.Remove(code);'],
  ['never-retire-release', 'if (!down) keys.Remove(code);', 'if (false) keys.Remove(code);'],
  ['pad-retained-waived', 'return !pad[index];', 'return true;'],
  ['stick-retained-waived', 'return !sticks[axis];', 'return true;'],
];
try {
  for (const [name, from, to] of variants) {
    assert(gate.includes(from), name + ' mutation anchor');
    fs.writeFileSync(file, gate.replace(from, to));
    result = run();
    assert.notEqual(result.status, 0, name + ' escaped real C# checks');
    console.log('REJECTED ' + name + ': ' + (result.stderr + result.stdout).match(/System.Exception: ([^\r\n]+)/)?.[1]);
  }
} finally {
  fs.writeFileSync(file, gate);
}
console.log('PASS source physical-boundary oracle and 5 compiled semantic negative controls');
