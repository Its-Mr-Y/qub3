'use strict';
// Compile scratch variants against actual installed Core; never edit shipping files.
const fs = require('node:fs'),
  path = require('node:path'),
  assert = require('node:assert/strict'),
  { spawnSync } = require('node:child_process');
const root = path.resolve(__dirname, '../../..'),
  out = path.resolve(process.argv[2]);
const rule = fs.readFileSync(root + '/native/Unity/Assets/QUB3/Runtime/ShipSurfacePolicy.cs', 'utf8');
const proj = fs.readFileSync(__dirname + '/ShipSurfaceSourceChecks.csproj', 'utf8');
for (const [id, a, b] of [
  ['wrong-bit', '(remoteFlags.Value & 128) != 0', '(remoteFlags.Value & 64) != 0'],
  ['own-zero', 'ownCloakSeconds > 0', 'ownCloakSeconds >= 0'],
  ['hidden-reveal', 'visible && (isLocal ?', '(isLocal ?'],
  ['missing-flags', 'remoteFlags.HasValue && (remoteFlags.Value & 128) != 0', '(remoteFlags ?? 128) != 0'],
]) {
  assert(rule.includes(a), id);
  const dir = out + '/scratch-' + id;
  fs.mkdirSync(dir, { recursive: true });
  fs.writeFileSync(dir + '/ShipSurfacePolicy.cs', rule.replace(a, b));
  fs.writeFileSync(dir + '/ShipSurfaceSourceChecks.cs', fs.readFileSync(__dirname + '/ShipSurfaceSourceChecks.cs'));
  fs.writeFileSync(
    dir + '/ShipSurfaceSourceChecks.csproj',
    proj
      .replace('../../Unity/Assets/QUB3/Runtime/ShipSurfacePolicy.cs', 'ShipSurfacePolicy.cs')
      .replace('../../Unity/Assets/QUB3/Core/*.cs', root + '/native/Unity/Assets/QUB3/Core/*.cs'),
  );
  const r = spawnSync(
    process.env.DOTNET,
    ['run', '--project', dir + '/ShipSurfaceSourceChecks.csproj', '--', out + '/source.json'],
    { encoding: 'utf8', timeout: 70000 },
  );
  assert(
    r.status !== 0 && /Exception:/.test(r.stderr + r.stdout),
    id + ' did not fail semantically ' + r.stderr + r.stdout,
  );
  fs.writeFileSync(dir + '/result.log', r.stdout + r.stderr);
  console.log('PASS rejected ' + id);
}
