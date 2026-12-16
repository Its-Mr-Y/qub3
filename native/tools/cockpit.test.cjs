const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const crypto = require('node:crypto');
const path = require('node:path');
const { exportModel, verifyExport } = require('./export-cockpit.cjs');
const root = path.resolve(__dirname, '../..');
const bytes = fs.readFileSync(path.join(root, 'native/Unity/Assets/Resources/OriginalCockpit/cockpit.json'), 'utf8');
const model = JSON.parse(bytes);
test('cockpit frozen original constructor/export parity and full canopy coverage', () => {
  assert.equal(
    crypto.createHash('sha256').update(bytes).digest('hex'),
    'bdd81ea8b8f17a86ac39b762843b24bd272ef5eae075f5a38948cfabbdc39302',
  );
  // Cross-realm arrays from the offline VM are normalized through the actual JSON format.
  assert.equal(bytes, JSON.stringify(exportModel()));
  assert.equal(model.meshes.length, 124);
  assert.equal(
    model.meshes.reduce((n, m) => n + m.indices.length / 3, 0),
    1417,
  );
  assert.equal(model.coverage.length, 25);
  assert.ok(model.coverage.every(c => c.rays === 393 && c.missed === 0));
  assert.deepEqual(
    model.screens.map(s => [s.id, s.width, s.height]),
    [
      ['quest', 768, 351],
      ['nav', 768, 351],
      ['flight', 768, 479],
      ['cargo', 768, 351],
      ['abilities', 768, 351],
    ],
  );
  assert.ok(model.meshes.every(m => m.material.depthTest === false));
});
test('export verifier rejects altered geometry, colors, winding, screen dimensions and source provenance', () => {
  const mutations = [
    m => (m.meshes[0].positions[0] += 0.1),
    m => (m.meshes[0].material.color[0] += 0.1),
    m => m.meshes[1].indices.reverse(),
    m => m.screens[0].height++,
    m => (m.sourceHashes['public/_cockpit.js'] = 'bad'),
  ];
  for (const mutate of mutations) {
    const altered = JSON.parse(bytes);
    mutate(altered);
    assert.throws(() => verifyExport(JSON.stringify(altered)), /source\/export mismatch/);
  }
});

test('audio current receipt verifies real bytes and rejects source, route and native asset drift', () => {
  const os = require('node:os');
  const { spawnSync } = require('node:child_process');
  const temp = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-audio-receipt-'));
  const tool = path.join(__dirname, 'export-original-audio.cjs');
  const run = (...args) => {
    const child = spawnSync(process.execPath, [tool, '--verify', '--current', ...args], {
      encoding: 'utf8',
      timeout: 30000,
    });
    assert.ifError(child.error);
    return child;
  };
  const reject = (args, diagnostic) => {
    const child = run(...args);
    assert.equal(child.status, 1, child.stdout + child.stderr);
    assert.match(child.stderr, diagnostic);
  };
  try {
    const clean = run();
    assert.equal(clean.status, 0, clean.stdout + clean.stderr);
    fs.mkdirSync(path.join(temp, 'public'));
    for (const name of ['shared.js', 'public/_partA.js', 'public/_partB.js', 'public/_partC.js', 'server.js'])
      fs.copyFileSync(path.join(root, name), path.join(temp, name));
    for (const name of ['shared.js', 'public/_partA.js', 'public/_partB.js', 'public/_partC.js', 'server.js']) {
      const file = path.join(temp, name),
        original = fs.readFileSync(file);
      fs.appendFileSync(file, '\n// unreviewed source\n');
      // The route receipt intentionally scopes server.js to its routing segment.
      if (name === 'server.js') {
        fs.writeFileSync(file, original.toString().replace("wav: 'audio/wav'", "wav: 'text/plain'"));
        reject(['--source', temp], /Reviewed server music routing drift/);
      } else reject(['--source', temp], /Reviewed source drift/);
      fs.writeFileSync(file, original);
    }
    const output = path.join(temp, 'audio');
    fs.mkdirSync(output);
    const base = path.join(root, 'native/Unity/Assets/Resources/OriginalAudio');
    const catalog = JSON.parse(fs.readFileSync(path.join(base, 'catalog-current-v325.json'), 'utf8'));
    for (const name of ['catalog-current-v325.json', ...catalog.tracks.map(t => path.posix.basename(t.route))])
      fs.copyFileSync(path.join(base, name), path.join(output, name));
    const file = path.join(output, 'catalog-current-v325.json'),
      original = fs.readFileSync(file);
    fs.writeFileSync(file, original.toString().replace('Enigma', 'Forged'));
    reject(['--output', output], /Native catalog missing or changed/);
    fs.writeFileSync(file, original);
    const audio = path.join(output, 'fling.mp3');
    const fd = fs.openSync(audio, 'r+');
    try {
      const byte = Buffer.alloc(1);
      fs.readSync(fd, byte, 0, 1, 0);
      byte[0] ^= 1;
      fs.writeSync(fd, byte, 0, 1, 0);
    } finally {
      fs.closeSync(fd);
    }
    reject(['--output', output], /Missing or changed audio bytes/);
  } finally {
    fs.rmSync(temp, { recursive: true, force: true });
  }
});

test('versioned current cockpit preserves the historical oracle and rejects semantic drift', () => {
  const { verifyCurrent } = require('./cockpit-readouts.cjs');
  const read = rel => JSON.parse(fs.readFileSync(path.join(root, rel), 'utf8'));
  const current = read('native/fixtures/cockpit-readouts-current-v325.json');
  const catalog = read('native/Unity/Assets/Resources/cockpit-catalog-current-v325.json');
  const review = read('native/fixtures/cockpit-readouts-review-current-v325.json');
  verifyCurrent(current, catalog, review);
  const controls = [
    ([fixture]) => {
      fixture.cases.find(c => c.name === 'build').expected.questText = 'old build guidance';
    },
    ([fixture]) => {
      fixture.cases.find(c => c.name === 'fish-next').expected.questText = 'Black Rim has open PvP.';
    },
    ([fixture]) => {
      fixture.cases.find(c => c.name === 'current-exotics-cargo').expected.cargo.reverse();
    },
    ([, resource]) => {
      resource.catalog.CRAFT.scoop1.cost.plate++;
    },
    ([, resource]) => {
      resource.catalog.VAULT_KEYS.pop();
    },
    ([, , receipt]) => {
      receipt.catalogDiff.pop();
    },
    ([fixture]) => {
      fixture.sourceHashes['shared.js'] = 'unreviewed';
    },
  ];
  for (const mutate of controls) {
    const values = JSON.parse(JSON.stringify([current, catalog, review]));
    mutate(values);
    assert.throws(() => verifyCurrent(...values), /Current|Explicit/);
  }
  assert.equal(
    crypto
      .createHash('sha256')
      .update(fs.readFileSync(path.join(root, 'native/fixtures/cockpit-readouts.json')))
      .digest('hex'),
    'd6cbb339019d3edbdbe6601c6ec3ad39248e978d6a03db56b986e82e6193ff08',
  );
});
