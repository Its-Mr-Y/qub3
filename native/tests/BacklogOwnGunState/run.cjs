'use strict';
const fs = require('node:fs'),
  path = require('node:path'),
  cp = require('node:child_process');
const dir = __dirname,
  out = process.env.QUB3_TEST_OUTPUT || path.join(require('node:os').tmpdir(), 'qub3-own-gun-b56');
fs.mkdirSync(out, { recursive: true });
const file = path.join(out, 'original-gun-oracle.json');
const env = { ...process.env, QUB3_THREE_PATH: process.env.QUB3_THREE_PATH };
if (!env.QUB3_THREE_PATH) throw new Error('Set QUB3_THREE_PATH to the original pinned Three module');
let p = cp.spawnSync(process.execPath, [path.join(dir, 'oracle.cjs')], {
  env,
  encoding: 'utf8',
  maxBuffer: 32 << 20,
  timeout: 60000,
});
if (p.status !== 0) {
  console.error(p.stderr);
  process.exit(p.status || 1);
}
fs.writeFileSync(file, p.stdout);
const dotnet = process.env.QUB3_DOTNET || 'dotnet';
const limiter = process.env.QUB3_COMPILER_LIMITER;
if (!limiter) throw new Error('Set QUB3_COMPILER_LIMITER to lead-owned run-limited.py (max4)');
let args = [
  limiter,
  dotnet,
  'run',
  '--project',
  path.join(dir, 'OwnGunProbe.csproj'),
  '--configuration',
  'Release',
  '--',
  file,
];
let run = cp.spawnSync('python3', args, {
  env: { ...env, DOTNET_CLI_TELEMETRY_OPTOUT: '1' },
  stdio: 'inherit',
  timeout: 120000,
});
process.exit(run.status ?? 1);
