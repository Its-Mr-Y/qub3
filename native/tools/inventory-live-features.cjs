const fs = require('node:fs'),
  path = require('node:path'),
  crypto = require('node:crypto');
const root = path.resolve(__dirname, '../..'),
  S = require('../../shared.js')(require('three'));
const source = f => fs.readFileSync(path.join(root, f), 'utf8');
const server = source('server.js'),
  head = source('public/_head.html');
const operations = [...new Set([...server.matchAll(/m\.t\s*===\s*'([^']+)'/g)].map(m => m[1]))].sort();
const screens = [...head.matchAll(/<[^>]+>/g)]
  .map(m => {
    const id = m[0].match(/\bid=["']([^"']+)["']/),
      cl = m[0].match(/\bclass=["']([^"']+)["']/);
    return id && cl && /screen|modal|overlay|panel/.test(cl[1]) ? id[1] : null;
  })
  .filter(Boolean);
const assetFiles = [];
function visit(dir) {
  for (const entry of fs.readdirSync(path.join(root, dir), { withFileTypes: true })) {
    const f = dir + '/' + entry.name;
    if (entry.isDirectory()) visit(f);
    else
      assetFiles.push({
        file: f,
        sha256: crypto
          .createHash('sha256')
          .update(fs.readFileSync(path.join(root, f)))
          .digest('hex'),
      });
  }
}
for (const p of ['public/assets', 'public/media', 'public/music']) visit(p);
const nativeOps = new Set(['ping', 'hello', 'sector', 'in', 'leave']);
const inventory = {
  baseline: '2b67c77bc6be24b82cf0e39433f7974e25cbb277',
  warning:
    'A source inventory is not completion. Missing/partial native paths must be implemented AND acceptance-tested before full parity is claimed.',
  operations: operations.map(name => ({
    name,
    status: nativeOps.has(name) ? 'implemented-slice' : 'missing-native-ui-or-runtime',
  })),
  screens: screens.map(name => ({ name, status: 'needs-native-parity-review' })),
  catalogs: {},
  assets: assetFiles,
  technicalGates: {
    transport:
      'Native ClientWebSocket dedicated to existing authoritative Node protocol; not Unity legacy networking. Fusion/FishNet require a backend integration decision, not a drop-in replacement.',
    prediction:
      'Fixed-step custom double-precision flight; ack rewind/replay tested. Skills/docking/other sectors not yet at parity.',
    lagCompensation:
      'Existing Node server bounded history and hit rewind retained; native combat input/effects not ported yet.',
    ranked: 'Existing Node MMR/parties/leaderboard preserved; native flows missing.',
    hosting: 'Existing authoritative dedicated Node service retained; no peer hosting.',
    antiCheat: 'Server validation preserved. EAC/BattlEye product access, integration and validation not available.',
    floatingOrigin: 'Renderer-only rebasing at 4 km added; actual far-sector acceptance still required.',
    pooling:
      'Original meshes/materials cached, ship visuals retained until appearance changes. Projectile/missile/flare pools missing with combat.',
  },
};
for (const [key, value] of Object.entries(S))
  if (value && typeof value === 'object')
    try {
      const json = JSON.stringify(value);
      inventory.catalogs[key] = {
        entries: Object.keys(value).length,
        sha256: crypto.createHash('sha256').update(json).digest('hex'),
      };
    } catch {}
const dir = path.join(root, 'native/parity');
fs.mkdirSync(dir, { recursive: true });
fs.writeFileSync(path.join(dir, 'live-feature-inventory.json'), JSON.stringify(inventory, null, 2));
console.log(
  'Inventoried ' +
    operations.length +
    ' server operations, ' +
    screens.length +
    ' screen/panel IDs, ' +
    assetFiles.length +
    ' art/audio files; missing native paths remain explicit.',
);
