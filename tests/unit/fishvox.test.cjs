const test = require('node:test'),
  assert = require('node:assert/strict'),
  A = require('./fishvox'),
  S = require('./shared')(require('three'));
test('all 36 creatures and nine junk entries have finite, culled, cached geometry', () => {
  assert.deepEqual(Object.keys(A.MODELS).sort(), Object.keys(S.FISH).sort());
  assert.equal(S.FISH_KEYS.length, 36);
  for (const k of Object.keys(S.FISH)) {
    const m = A.model(k),
      p = A.palette(k, S.FISH[k]);
    assert.equal(A.model(k), m, k + ' cache');
    assert.ok(m.list.length > 0 && m.list.length <= 1800, k + ' voxel budget');
    let vertices = 0;
    for (const [s, g] of Object.entries(m.groups)) {
      assert.match(p[s], /^#[0-9a-f]{6}$/i, k + ' palette ' + s);
      assert.equal(g.positions.length, g.normals.length);
      assert.ok(g.positions.every(Number.isFinite));
      vertices += g.positions.length / 3;
      for (let i = 0; i < g.positions.length; i += 9) {
        const v = g.positions,
          n = g.normals,
          a = [v[i + 3] - v[i], v[i + 4] - v[i + 1], v[i + 5] - v[i + 2]],
          b = [v[i + 6] - v[i], v[i + 7] - v[i + 1], v[i + 8] - v[i + 2]];
        assert.ok(
          (a[1] * b[2] - a[2] * b[1]) * n[i] +
            (a[2] * b[0] - a[0] * b[2]) * n[i + 1] +
            (a[0] * b[1] - a[1] * b[0]) * n[i + 2] >
            0,
          k + ' outward faces',
        );
      }
    }
    assert.ok(vertices < m.list.length * 36, k + ' hidden faces culled');
  }
});
test('Rim creatures have pin eyes and no pupils; junk has no eyes', () => {
  for (const k of Object.keys(S.FISH)) {
    const l = A.model(k).list;
    if (k.startsWith('rim_'))
      assert.equal(
        l.some(v => v[3] === 'p'),
        false,
        k,
      );
    if (k.startsWith('junk_'))
      assert.equal(
        l.some(v => 'epw'.includes(v[3])),
        false,
        k,
      );
  }
});
