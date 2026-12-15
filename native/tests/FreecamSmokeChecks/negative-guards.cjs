// Compile *mutated actual Core* with the same tests; each changed seam must fail.
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const cp = require('node:child_process');
const root = path.resolve(__dirname, '../..');
const source = fs.readFileSync(path.join(root, 'Unity/Assets/QUB3/Core/NativeFreecamSmokeGuard.cs'), 'utf8');
const project = path.join(__dirname, 'FreecamSmokeChecks.csproj');
const temp = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-freecam-smoke-negative-'));
const dotnet = process.env.DOTNET || 'dotnet';
try {
  const mutations = [
    ['allow-default-endpoint', '&& number != 18080', '&& number != 18081'],
    ['allow-prior-authentication', '|| priorAuth)', ')'],
    ['allow-stale-world-epoch', '&& epoch == editsEpoch', '&& epoch == epoch'],
    ['allow-missing-positive-ack', '&& ack > 0', '&& ack >= 0'],
    ['allow-fire-command', '&& !c.FirePrimary', '&& c.FirePrimary == c.FirePrimary'],
    ['allow-dispatch-before-step', '&& afterSeq > beforeSeq', '&& afterSeq >= beforeSeq'],
  ];
  for (const [name, from, to] of mutations) {
    if (!source.includes(from)) throw Error(`missing actual Core seam ${name}`);
    const mutant = source.replace(from, to);
    const file = path.join(temp, name + '.cs');
    fs.writeFileSync(file, mutant);
    const result = cp.spawnSync(
      dotnet,
      [
        'run',
        '--project',
        project,
        `-p:SmokeGuardSource=${file}`,
        '--no-restore',
        '-p:UseSharedCompilation=false',
        '-p:NoIncremental=true',
      ],
      { encoding: 'utf8', timeout: 60000 },
    );
    if (result.error || result.status === 0)
      throw Error(`mutation not rejected: ${name}\n${result.stderr}\n${result.stdout}`);
    if (!/Unhandled exception|System.Exception/.test(result.stdout + result.stderr))
      throw Error(`not a compiled semantic test rejection: ${name}\n${result.stderr}\n${result.stdout}`);
    console.log('REJECT ' + name);
  }
} finally {
  fs.rmSync(temp, { recursive: true, force: true });
}
