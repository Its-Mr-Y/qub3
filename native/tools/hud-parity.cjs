'use strict';
// Reads only checked-out browser sources; synthetic values, no live account/hardware/server.
const fs = require('node:fs');
const assert = require('node:assert/strict');
const { spawnSync } = require('node:child_process');
const path = require('node:path');
const root = path.resolve(__dirname, '../..');
const dotnet = process.env.QUB3_DOTNET || process.env.DOTNET || 'dotnet';
const js = fs.readFileSync(root + '/public/_partB.js', 'utf8');
const css = fs.readFileSync(root + '/public/_head.html', 'utf8');
function expression(pattern, description) {
  const m = pattern.exec(js);
  assert.ok(m, 'Source contract changed: ' + description);
  return m[1];
}
const speed = expression(/setT\(el\.vsp, (Math\.round\(P\.vel\.length\(\)\))\);/, 'speed');
const throttle = expression(/setT\(el\.vth, (`throttle \$\{Math\.round\(P\.thr \* 100\)\}%`)\);/, 'throttle');
const hullFill = expression(/setW\(el\.bhp, (clamp\(\(P\.hp \/ P\.st\.hp\) \* 100, 0, 100\))\);/, 'hull gauge');
const shieldFill = expression(/setW\(el\.bsh, (clamp\(\(P\.sh \/ P\.st\.sh\) \* 100, 0, 100\))\);/, 'shield gauge');
const boostFill = expression(/setW\(el\.bbo, (P\.boostE \* 100)\);/, 'boost gauge');
const boost = expression(
  /setT\(\s*el\.vbo,\s*(G\.sector === 'hub'[\s\S]*?Math\.round\(P\.boostE \* 100\) \+ '%'),\s*\);/,
  'boost text',
);
assert.match(css, /\.status\{position:absolute;left:20px;bottom:20px;width:min\(300px,42vw\)/);
assert.match(css, /\.hb\{display:grid;grid-template-columns:4em 1fr 3\.2em/);
assert.match(css, /\.abil\{position:absolute;right:20px;bottom:20px/);
assert.match(css, /#hud\.safe \.wrow\{display:none\}/);
assert.match(js, /ctx\.arc\(rx, ry, 15, 0, Math\.PI \* 2\)/);
assert.match(js, /const R0 = Math\.min\(78, W \* 0\.09\)/);
const p = spawnSync(
  dotnet,
  ['run', '--project', path.join(root, 'native/tests/NativeChecks.csproj'), '--', '--hud-snapshot'],
  {
    encoding: 'utf8',
  },
);
if (p.status !== 0) throw Error(p.stdout + '\n' + p.stderr);
const actual = JSON.parse(p.stdout.trim());
const P = {
  vel: { length: () => 5 },
  thr: -0.45,
  hp: 29,
  sh: 13,
  st: { hp: 100, sh: 50 },
  boostE: 1,
  boostCooldown: 0,
};
const G = { sector: 'hub' };
const clamp = (v, a, b) => Math.max(a, Math.min(b, v));
const source = e => Function('P', 'G', 'clamp', 'return (' + e + ');')(P, G, clamp);
assert.equal(actual.speed, String(source(speed)));
assert.equal(actual.throttle, source(throttle));
assert.equal(actual.boost, source(boost));
assert.equal(actual.hullFill * 100, source(hullFill));
assert.equal(actual.shieldFill * 100, source(shieldFill));
assert.equal(actual.boostFill * 100, source(boostFill));
assert.equal(actual.headingNorth, 0);
assert.equal(actual.headingEast, 90);
console.log('Actual browser JS readout formulas/CSS/reticle contract match synthetic native snapshot.');
