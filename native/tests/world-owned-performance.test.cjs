'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { spawnSync } = require('node:child_process');
const crypto = require('node:crypto');
const root = path.resolve(__dirname, '../..');
const dotnet = process.env.DOTNET || 'dotnet';
test('original Haven authored bytes and source astRadius at all 20032 accepted edits', { timeout: 180000 }, () => {
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-owned-edits-'));
  try {
    const T = require('three');
    const S = require(path.join(root, 'shared.js'))(T);
    const N = require(path.join(root, 'native-protocol.cjs'));
    const cfg = { ...S.SECTORS.haven, n: 1, hulks: 0 };
    const [a] = S.genField(cfg.seed, cfg);
    assert.ok(a.n > 100 && a.id === 0);
    const match = {
      id: 77,
      mode: 'haven',
      sector: 'haven',
      bound: cfg.size,
      rocks: [a],
      clouds: [],
      gates: cfg.gates.map(g => ({ p: new T.Vector3(...g.p), to: g.to })),
    };
    const frames = [...N.world(S, match, { name: N.NAME, major: 1, minor: 5, features: ['sector-travel'] })];
    const authoredCellHash = crypto.createHash('sha256').update(Buffer.from(a.vox)).digest('hex');
    const mined = new Set();
    const edits = [];
    const outer = Array.from({ length: a.n }, (_, i) => i)
      .sort((i, j) => {
        const squared = k => a.vox[k * 4] ** 2 + a.vox[k * 4 + 1] ** 2 + a.vox[k * 4 + 2] ** 2;
        return squared(j) - squared(i) || i - j;
      })
      .slice(0, 48);
    for (let i = 0; i < 20032; i++) {
      const ordinal = i < 96 ? outer[i % outer.length] : (i * 37 + 17) % a.n;
      const removed = !mined.has(ordinal);
      if (removed) mined.add(ordinal);
      else mined.delete(ordinal);
      S.astRadius(a, mined); // execute unchanged ORIGINAL browser/server shared method
      let live = 0,
        min = [0, 0, 0],
        max = [0, 0, 0];
      for (let vi = 0; vi < a.n; vi++) {
        if (mined.has(vi)) continue;
        const coords = [a.vox[vi * 4], a.vox[vi * 4 + 1], a.vox[vi * 4 + 2]];
        if (live++ === 0) min = max = coords;
        else {
          min = min.map((v, k) => Math.min(v, coords[k]));
          max = max.map((v, k) => Math.max(v, coords[k]));
        }
      }
      const bytes = Buffer.alloc(36);
      bytes.writeInt32LE(live, 0);
      bytes.writeDoubleLE(a.r, 4);
      [...min, ...max].forEach((n, j) => bytes.writeInt32LE(n, 12 + 4 * j));
      edits.push({ ordinal, removed, boundsHash: crypto.createHash('sha256').update(bytes).digest('hex') });
    }
    const file = path.join(tmp, 'original-haven-one-field.json');
    fs.writeFileSync(file, JSON.stringify({ frames, authoredCellHash, edits }));
    const run = spawnSync(
      dotnet,
      [
        'run',
        '--project',
        path.join(root, 'native/tests/WorldOwnedPerformanceChecks/WorldOwnedPerformanceChecks.csproj'),
        '-c',
        'Release',
        '--',
        file,
      ],
      { cwd: tmp, encoding: 'utf8', timeout: 110000 },
    );
    assert.equal(run.status, 0, run.stdout + run.stderr);
    assert.match(run.stdout, /PASS original source 20032 accepted edits, exact packed cell hash/);
    console.log(`original source field cells=${a.n}, edits=${edits.length}; ${run.stdout.trim()}`);
  } finally {
    fs.rmSync(tmp, { recursive: true, force: true });
  }
});
