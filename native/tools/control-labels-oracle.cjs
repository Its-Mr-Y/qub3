'use strict';
// Execute the actual browser ACTIONS and label functions; compare to compiled Core.
const fs = require('node:fs'),
  path = require('node:path'),
  vm = require('node:vm'),
  assert = require('node:assert/strict');
const { spawnSync } = require('node:child_process');
const root = path.resolve(__dirname, '../..');
const c = fs.readFileSync(path.join(root, 'public/_partC.js'), 'utf8');
const b = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
function cut(s, start, end) {
  const i = s.indexOf(start),
    j = s.indexOf(end, i + start.length);
  assert(i >= 0 && j > i, start);
  return s.slice(i, j);
}
const source = cut(c, 'const ACTIONS = [', 'const PAD = {');
const context = vm.createContext({ me: { set: { binds: {}, padSwap: false } } });
// refreshBinds is in the extracted original; it is the source of effective defaults.
vm.runInContext(source + cut(c, 'const moveStick =', 'function controlHeld(a) {'), context, { timeout: 1000 });
const code = cut(b, '  const name = a =>\n', '  const device = PAD.active');
// Use the actual HUD name function too, with the source's PAD.active variable.
function matrix(scenario) {
  const reset = `me.set.binds = {}; me.set.padSwap = ${scenario === 'swap'}; refreshBinds();`;
  vm.runInContext(reset, context, { timeout: 1000 });
  if (scenario === 'remap') {
    // Native SetKey/SetPad clears the old owner on collision (presentation reads effective bindings).
    vm.runInContext(
      `BK.fire1='Mouse2'; BK.fire2=''; BK.down='Digit8'; BK.boost='ControlRight';
      BP.engine=[4,12]; BP.thrUp=12; BP.fire2=null; BP.gear=[10,15]; BP.strafeL=14; BP.repair=null; BP.skill=null;`,
      context,
    );
  }
  if (scenario === 'unbound') vm.runInContext(`BK.fire1=''; BP.engine=null; BP.thrUp=null;`, context);
  if (scenario === 'physical' || scenario === 'physical2') {
    const physical = (
      scenario === 'physical'
        ? 'Mouse0 Mouse1 Mouse2 Mouse3 Mouse4 KeyZ Digit0 Digit1 Digit2 Digit3 Digit4 Digit5 Digit6 Digit7 Digit8 Digit9 Space ShiftLeft ShiftRight ControlLeft ControlRight AltLeft AltRight ArrowUp Tab Backquote'
        : 'ArrowDown ArrowLeft ArrowRight Enter Escape KeyJ KeyK KeyL KeyM KeyN KeyO KeyP KeyR KeyT KeyU KeyV KeyX KeyY KeyA KeyB KeyC KeyD KeyE KeyF KeyG KeyH'
    ).split(' ');
    context.physical = physical;
    vm.runInContext(
      `physical.forEach((code,i) => {
      const owner = ACTIONS[i][0]; for (const [a] of ACTIONS) if (a !== owner && BK[a] === code) BK[a] = '';
      BK[owner] = code;
    });`,
      context,
    );
  }
  // The native chord uses sorted indices, while source uses arrays.
  const rows = vm.runInContext(
    `(() => { const PAD = { active: false }; ${code}
    return ACTIONS.map(([a,l]) => [l, BK[a], BP[a] == null ? '' : Array.isArray(BP[a]) ? BP[a].join('+') : String(BP[a]),
      keyName(BK[a]), padName(BP[a]), padActionName(a), padActionName(a,true), name(a)]);
  })()`,
    context,
    { timeout: 1000 },
  );
  return rows;
}
const dotnet = process.env.QUB3_DOTNET || '/home/freehand/.local/tools/dotnet8/dotnet';
const project = path.join(root, 'native/tests/ControlLabelsChecks/ControlLabelsChecks.csproj');
if (require.main === module)
  for (const scenario of ['default', 'swap', 'remap', 'unbound', 'physical', 'physical2']) {
    const rows = matrix(scenario);
    assert.equal(rows.length, 26);
    assert.deepEqual(rows.map(r => r[0]).length, 26);
    const compact = rows.map(r => r.map(String).join('~')).join('|');
    const result = spawnSync(dotnet, ['run', '--project', project, '--', scenario, compact], {
      encoding: 'utf8',
      timeout: 60000,
    });
    assert.equal(result.status, 0, scenario + ': ' + result.stdout + result.stderr);
    console.log(result.stdout.trim());
    if (scenario === 'default') {
      assert.equal(rows[1][3], 'Right mouse');
      assert.equal(rows[20][4], 'View + D-pad up');
      assert.equal(rows[2][5], 'Left stick ↑');
    }
    if (scenario === 'remap') {
      assert.equal(rows[0][3], 'Right mouse');
      assert.equal(rows[7][3], '8');
      assert.equal(rows[17][7], 'G');
    }
  }

module.exports = { matrix };
