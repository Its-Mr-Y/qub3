'use strict';
const fs = require('node:fs'),
  path = require('node:path'),
  os = require('node:os');
const { spawnSync } = require('node:child_process');
const { createHash } = require('node:crypto');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../..');
const read = file => fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime', file), 'utf8');
function between(text, a, b) {
  const i = text.indexOf(a),
    j = text.indexOf(b, i + a.length);
  assert(i >= 0 && j > i, a);
  return text.slice(i, j);
}
const flight = read('NativeApp.FlightDeck.cs'),
  station = read('StationUIDeck.cs'),
  app = read('NativeApp.cs');
const draw = between(flight, '        void DrawMenuNav(float width)', '        static string FormatSectorName(');
const deck = between(station, '        void Deck()', '        GUIStyle deckNavStyle;');
const close = between(app, '        void CloseMenu()', '        static bool ComputePointerCaptureAllowed(');
const toggle = between(
  app,
  '                if (!menu)\n                {\n                    menu = true;\n                    menuOpenedThisFrame = true;',
  '            if (\n                menu\n',
)
  .trim()
  .replace(/\}\s*$/, '');
const resume = flight.split('\n').find(x => x.includes('MenuRowButton("resume", "Resume flying (Esc)"'));
assert(resume);
assert(app.includes('(k?.escapeKey.wasPressedThisFrame ?? false) // reserved physical safety exit'));
// Independently measured from the complete bio_state arm (UTF-8 bytes, including
// indentation and trailing newline, excluding the next healing case) in retained
// v32.4 4fadd40bd52ce15eeb4f60dd75a695a61dbef94f Game.cs: 1413 bytes.
// Compile current source only if byte-identical to that retained arm. Normal CI
// needs no historical/private Git object; any receiver drift must fail closed.
const retainedBioSha256 = 'f120997a1a2a687f5fee98cb090173cf3d5c780c96abc6b0058bf955f9375dc6';
const currentGame = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Core/Game.cs'), 'utf8');
const retainedBio = between(currentGame, '                case "bio_state":', '                case "healing":');
assert.equal(
  createHash('sha256').update(retainedBio, 'utf8').digest('hex'),
  retainedBioSha256,
  'bio_state receiver drift from retained v32.4 4fadd40b; do not refresh this pin to pass',
);
assert(retainedBio.includes('BioState = (JObject)m.DeepClone();'));
const code =
  'using System; using Newtonsoft.Json.Linq;\npartial class MenuProbe {\n' +
  draw +
  close +
  'public void Escape(){' +
  toggle +
  '}\npublic void DrawResume(){' +
  resume +
  '}\n}\npartial class StationProbe {\n' +
  deck +
  '\n}\npartial class RetainedGameProbe { public void Receive(JObject m, double now) { switch ((string)m["t"]) {\n' +
  retainedBio +
  '\n} } }';
const BIO = require(path.join(root, 'mmo/bio.js')),
  N = require(path.join(root, 'native-protocol.cjs'));
const protocol = N.negotiate({ name: N.NAME, major: 1, minor: 13 }, true).protocol,
  now = Date.now(),
  rows = [];
for (const name of ['missing', 'inactive', 'expired', 'active']) {
  const p = { bio: { seeded: true }, vault: {}, skills: {} };
  if (name === 'inactive') p.bio.buff = null;
  if (name === 'expired' || name === 'active')
    p.bio.buff = {
      id: 'food_cryo_broth',
      name: 'Cryomoss Bastion Broth',
      stat: 'def',
      mult: 1.12,
      label: '+12%',
      expiresAt: now + (name === 'active' ? 60000 : -1),
    };
  const snapshot = BIO.buildBioSnapshot(p, { FISH_KEYS: [], levelOf: () => 1 }, now);
  rows.push({ name, snapshot, wire: N.bioPublication(protocol, snapshot), active: name === 'active' });
}
rows.push(
  { name: 'no snapshot', snapshot: null, active: false },
  { name: 'absent buff', snapshot: { t: 'bio_state' }, active: false },
  { name: 'malformed scalar buff', snapshot: { buff: false }, active: false },
);
const out = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-ration-menu-'));
const extracted = path.join(out, 'Host.cs'),
  fixtures = path.join(out, 'cases.json');
fs.writeFileSync(extracted, code);
fs.writeFileSync(fixtures, JSON.stringify(rows));
const dotnet = process.env.DOTNET || 'dotnet',
  project = path.join(__dirname, 'RationMenuChecks.csproj');
function build() {
  const p = spawnSync(
    dotnet,
    [
      'build',
      project,
      '--nologo',
      '-v:q',
      '-p:ExtractedHost=' + extracted,
      '-p:BaseIntermediateOutputPath=' + path.join(out, 'obj') + path.sep,
      '-o',
      path.join(out, 'bin'),
    ],
    { encoding: 'utf8', timeout: 120000 },
  );
  if (p.status !== 0) throw Error(p.stdout + p.stderr);
}
function run() {
  return spawnSync(dotnet, [path.join(out, 'bin/RationMenuChecks.dll'), fixtures], {
    encoding: 'utf8',
    timeout: 30000,
  });
}
try {
  build();
  const result = run();
  process.stdout.write(result.stdout);
  assert.equal(result.status, 0, result.stderr);
  // A merge receiver would leave an old ration behind when the server omits buff.
  fs.writeFileSync(
    extracted,
    code.replace(
      'BioState = (JObject)m.DeepClone();',
      'if (BioState == null) BioState = new JObject(); BioState.Merge(m);',
    ),
  );
  build();
  const mergeMutant = run();
  assert.notEqual(mergeMutant.status, 0);
  assert.match(mergeMutant.stderr, /retained receiver replaces snapshot/);
  console.log('PASS rejected retained snapshot merge mutant');
  for (const name of ['activeBuffName', 'activeBuff']) {
    const original = 'string ' + name + ' = (string)(game.BioState?["buff"] as JObject)?["name"];';
    assert(code.includes(original));
    fs.writeFileSync(
      extracted,
      code.replace(original, 'string ' + name + ' = (string)game.BioState?["buff"]?["name"];'),
    );
    build();
    const mutant = run();
    assert.notEqual(mutant.status, 0);
    assert.match(mutant.stderr, /JValue/);
    console.log('PASS rejected old unguarded ' + name + ' read');
  }
} finally {
  fs.rmSync(out, { recursive: true, force: true });
}
