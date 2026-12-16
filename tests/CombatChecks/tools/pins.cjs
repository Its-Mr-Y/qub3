'use strict';
// Immutable input pins. Mutable server/protocol whole files are NOT blessed by a hash refresh.
// Extract only reviewed unaffected fragments and fail closed if they change.
const fs = require('node:fs'),
  path = require('node:path'),
  crypto = require('node:crypto'),
  assert = require('node:assert/strict');
const root = process.env.QUB3_SOURCE || path.resolve(__dirname, '../../..');
const hash = s => crypto.createHash('sha256').update(s).digest('hex');
const extract = (file, start, end) => {
  const src = fs.readFileSync(path.join(root, file), 'utf8'),
    a = src.indexOf(start);
  assert(a >= 0, file + ': ' + start);
  const b = src.indexOf(end, a + start.length);
  assert(b > a, file + ': ' + end);
  return src.slice(a, b);
};
const fragments = {
  'server respawn': extract('server.js', 's.respawn = s.human ? S.RESPAWN', ';'),
  'server ticking': extract('server.js', 's.respawn -= dt;', ';'),
  'server frame order': extract('server.js', "this.bcast({ t: 'e', e: this.ev });", 'this.snap()'),
  'protocol authorization': extract(
    'native-protocol.cjs',
    'function allows(protocol, operation) {',
    'function negotiate(',
  ),
  'protocol negotiation': extract(
    'native-protocol.cjs',
    'function negotiate(request, enabled) {',
    'function inputMask(',
  ),
  'protocol mask': extract('native-protocol.cjs', 'function inputMask(protocol) {', 'module.exports'),
};
const full = [
  'shared.js',
  'public/_partA.js',
  'public/_partB.js',
  ...fs
    .readdirSync(path.join(root, 'native/Unity/Assets/QUB3/Core'))
    .filter(x => x.endsWith('.cs'))
    .sort()
    .map(x => 'native/Unity/Assets/QUB3/Core/' + x),
  ...[
    'CombatView.cs',
    'WorldView.cs',
    'CockpitReadoutModel.cs',
    'NativeRaceAudioBridge.cs',
    'Resources/CombatAdditive.shader',
  ].map(x => 'native/Unity/Assets/QUB3/Runtime/' + x),
  'native/Unity/Assets/QUB3/Editor/Build.cs',
];
const pins = {};
for (const f of full) pins[f] = hash(fs.readFileSync(path.join(root, f)));
for (const [name, value] of Object.entries(fragments)) pins['fragment: ' + name] = hash(value);
const file = path.join(__dirname, 'pins.json');
if (process.argv.includes('--write')) {
  fs.writeFileSync(file, JSON.stringify(pins, null, 2) + '\n');
  console.log('WROTE explicit pins');
} else {
  if (process.argv.includes('--diagnose')) {
    const frozen = JSON.parse(fs.readFileSync(file, 'utf8'));
    const changed = [...new Set([...Object.keys(frozen), ...Object.keys(pins)])].filter(
      name => frozen[name] !== pins[name],
    );
    console.log(
      JSON.stringify({ guard: 'unchanged historical combat pins; no current-source waiver', changed }, null, 2),
    );
    assert.equal(
      changed.length,
      0,
      'historical combat source guard remains blocked: ' + changed.length + ' changed inputs',
    );
  }
  assert.deepStrictEqual(
    pins,
    JSON.parse(fs.readFileSync(file, 'utf8')),
    'read-only source pin mismatch; re-review, do not refresh blindly',
  );
  console.log('PASS ' + Object.keys(pins).length + ' exact source pins (server/protocol fragments)');
}
