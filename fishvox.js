// Shared original creature catalogue, based on the six approved references.
(function (root, factory) {
  const api = factory();
  if (typeof module === 'object' && module.exports) module.exports = api;
  else root.QUB3_FISHVOX = api;
})(globalThis, function () {
  // Voxel creature models for the QUB3 fishing art mock-up.
  // Axes: x across (symmetric around 0), y up, z forward (the head end).
  // Shades: a body c0, b accent c1, g glow, k dark recess, e eye white, p pupil, w glowing eye, r blush.
  function V() {
    const m = new Map(),
      K = (x, y, z) => x + ',' + y + ',' + z;
    const o = {
      m,
      set(x, y, z, s) {
        m.set(K(x, y, z), s);
        return o;
      },
      ms(x, y, z, s) {
        o.set(x, y, z, s);
        o.set(-x, y, z, s);
        return o;
      },
      get: (x, y, z) => m.get(K(x, y, z)),
      del(x, y, z) {
        m.delete(K(x, y, z));
        return o;
      },
      box(x0, x1, y0, y1, z0, z1, s) {
        for (let x = x0; x <= x1; x++) for (let y = y0; y <= y1; y++) for (let z = z0; z <= z1; z++) o.set(x, y, z, s);
        return o;
      },
      mbox(x0, x1, y0, y1, z0, z1, s) {
        o.box(x0, x1, y0, y1, z0, z1, s);
        o.box(-x1, -x0, y0, y1, z0, z1, s);
        return o;
      },
      ell(cx, cy, cz, rx, ry, rz, s, keep) {
        const X = Math.ceil(rx + 1),
          Y = Math.ceil(ry + 1),
          Z = Math.ceil(rz + 1);
        for (let x = Math.floor(cx - X); x <= cx + X; x++)
          for (let y = Math.floor(cy - Y); y <= cy + Y; y++)
            for (let z = Math.floor(cz - Z); z <= cz + Z; z++) {
              const d = ((x - cx) / rx) ** 2 + ((y - cy) / ry) ** 2 + ((z - cz) / rz) ** 2;
              if (d <= 1 && (!keep || keep(x, y, z, d))) o.set(x, y, z, s);
            }
        return o;
      },
      fn(b, f) {
        for (let x = b[0]; x <= b[1]; x++)
          for (let y = b[2]; y <= b[3]; y++)
            for (let z = b[4]; z <= b[5]; z++) {
              const s = f(x, y, z);
              if (s) o.set(x, y, z, s);
            }
        return o;
      },
      // repaint existing voxels that pass a test
      paint(test, s) {
        for (const [k, v] of m) {
          const [x, y, z] = k.split(',').map(Number);
          const r = test(x, y, z, v);
          if (r) m.set(k, typeof r === 'string' ? r : s);
        }
        return o;
      },
      front(x, y) {
        let best = -1e9;
        for (const k of m.keys()) {
          const [a, b, c] = k.split(',').map(Number);
          if (a === x && b === y && c > best) best = c;
        }
        return best;
      },
      top(x, z) {
        let best = -1e9;
        for (const k of m.keys()) {
          const [a, b, c] = k.split(',').map(Number);
          if (a === x && c === z && b > best) best = b;
        }
        return best;
      },
      list() {
        return [...m].map(([k, s]) => {
          const [x, y, z] = k.split(',').map(Number);
          return [x, y, z, s];
        });
      },
    };
    return o;
  }

  const MODELS = {
    // HAVEN: chunky, rounded, symmetric, big button eyes, soft warm colours
    haven_crumbpod() {
      const M = V();
      M.ell(0, 0, 0, 3.7, 2.7, 4.4, 'a', (x, y) => y >= -2);
      M.set(0, 1, -5, 'a').set(0, 2, -4, 'a').set(0, 3, -3, 'b'); // pointed seed tip
      M.paint((x, y, z) => x === 0 && y === M.top(0, z) && z < 2, 'b'); // seam down the back
      for (const s of [1, -1])
        for (const x of [1, 2])
          for (const y of [0, 1]) M.set(s * x, y, M.front(s * x, y) + 1, x === 1 && y === 0 ? 'p' : 'e');
      M.ms(3, -1, 3, 'r');
      M.mbox(4, 5, -1, -1, 1, 2, 'b').mbox(4, 5, -1, -1, -3, -2, 'b'); // four paddle fins
      M.ms(5, -2, 2, 'b').ms(5, -2, -3, 'b');
      return M;
    },
    haven_porchback() {
      const M = V();
      M.box(-8, 8, 3, 4, -10, 10, 'a').box(-6, 6, 5, 5, -8, 8, 'a');
      M.paint((x, y, z) => Math.abs(x) === 8 && Math.abs(z) === 10, 'k');
      for (const x of [8, -8]) for (const z of [10, -10]) M.del(x, 3, z).del(x, 4, z);
      M.paint((x, y, z) => y === 3 && (Math.abs(x) === 8 || Math.abs(z) === 10), 'b');
      for (const [x, z] of [
        [-4, -6],
        [2, -5],
        [-5, 1],
        [4, 2],
        [-1, 5],
        [0, -1],
        [5, -1],
      ])
        M.box(x, x + 1, 5, 5, z, z + 1, 'g');
      M.ell(0, 1, 0, 6.5, 2.5, 8.5, 'b', (x, y) => y <= 2);
      M.box(-3, 3, 0, 3, 8, 11, 'a').box(-2, 2, 4, 4, 8, 10, 'a').ell(0, 1, 11, 3, 2.2, 1.5, 'a');
      for (const s of [1, -1]) {
        M.box(s > 0 ? 1 : -2, s > 0 ? 2 : -1, 2, 3, 12, 12, 'e');
        M.set(s * 1, 2, 13, 'p')
          .set(s * 2, 2, 13, 'e')
          .set(s * 1, 3, 13, 'e')
          .set(s * 2, 3, 13, 'e');
      }
      M.ms(3, 1, 11, 'r');
      M.box(-1, 1, 0, 0, 12, 12, 'b');
      for (const z of [-6, 0, 6]) M.mbox(5, 6, -3, 0, z - 1, z, 'b').mbox(5, 7, -3, -3, z - 1, z + 1, 'k');
      M.box(-1, 1, 1, 3, -11, -11, 'b').box(-2, 2, 0, 4, -12, -12, 'a').box(-3, 3, 0, 5, -13, -13, 'b');
      M.paint((x, y, z) => z === -13 && Math.abs(x) % 2 === 1, 'a');
      return M;
    },

    // THE DRIFT: same build language, but lopsided, one eye wrong, worn
    drift_crookmantle() {
      const M = V();
      M.fn([-7, 7, -2, 6, -7, 8], (x, y, z) => {
        const u = x - 0.35 * y,
          w = z - 0.45 * y;
        const o = (u / 4.4) ** 2 + ((y - 1) / 4.4) ** 2 + (w / 4.6) ** 2,
          i = (u / 3.2) ** 2 + ((y - 0.4) / 3.6) ** 2 + (w / 3.4) ** 2;
        if (y < -1 || o > 1) return null;
        if (i < 1) return y <= -1 ? null : null;
        return y <= -1 ? 'g' : 'a';
      });
      M.paint((x, y, z, v) => v === 'a' && y === 0 && M.get(x, -1, z) === undefined, 'g');
      M.box(-1, 1, -1, 1, -1, 1, 'k');
      [
        [-1, -1],
        [1, -1],
        [-1, 1],
        [1, 1],
      ].forEach(([ax, az], i) => {
        let x = ax,
          z = az;
        for (let y = -2; y >= -8; y--) {
          M.set(x, y, z, y === -8 ? 'b' : 'a');
          if (y % 2 === 0) {
            x += Math.sign(ax);
            if (i === 2) z += 1;
            M.set(x, y, z, 'a');
          }
        }
      });
      const ey = 2,
        ex = 2,
        fz = M.front(ex, ey);
      M.set(ex, ey, fz + 1, 'e')
        .set(ex + 1, ey, fz + 1, 'e')
        .set(ex, ey + 1, fz + 1, 'e')
        .set(ex + 1, ey + 1, fz + 1, 'p');
      M.del(-3, 4, 1).del(2, 5, -1);
      return M;
    },
    drift_keelwander() {
      const M = V();
      M.fn([-3, 3, -3, 9, -13, 13], (x, y, z) => {
        const r = Math.hypot(y - 11, z);
        const thick = y < 1 ? 2 : y < 5 ? 1 : 1;
        if (r <= 12.4 && r >= 9.2 && y <= 8 && Math.abs(x) <= thick) return r > 11.5 ? 'b' : 'a';
        return null;
      });
      const ribs = [-58, -44, -30, -16, -2, 12, 26, 40, 54];
      ribs.forEach((d, i) => {
        const t = (d * Math.PI) / 180,
          cy = 11 - 12.4 * Math.cos(t),
          cz = 12.4 * Math.sin(t),
          ny = -Math.cos(t),
          nz = Math.sin(t);
        const len = i === 5 ? 1 : 2;
        for (let k = 1; k <= len + 1; k++) {
          const y = Math.round(cy + ny * k),
            z = Math.round(cz + nz * k);
          M.set(0, y, z, k === len + 1 ? 'g' : 'k');
        }
      });
      M.mbox(2, 4, 6, 6, -11, -9, 'b')
        .mbox(2, 3, 4, 4, -12, -10, 'b')
        .mbox(4, 5, 6, 6, -12, -11, 'b')
        .mbox(3, 4, 4, 4, -13, -12, 'b');
      M.set(2, 7, 10, 'e').set(2, 7, 11, 'e').set(2, 8, 10, 'e').set(2, 8, 11, 'p').set(2, 6, 10, 'e');
      M.set(2, 7, -10, 'p').set(-2, 7, -10, 'e');
      return M;
    }, // BLACK RIM: dark bodies, glowing tips, pin-light eyes with no pupils
    rim_hushkite() {
      const M = V();
      const line = (x0, z0, x1, z1, s) => {
        const n = Math.max(Math.abs(x1 - x0), Math.abs(z1 - z0));
        for (let i = 0; i <= n; i++) {
          const x = Math.round(x0 + ((x1 - x0) * i) / n),
            z = Math.round(z0 + ((z1 - z0) * i) / n);
          M.set(x, 0, z, s).set(x, 1, z, s);
        }
      };
      line(0, 9, 6, -5, 'a');
      line(0, 9, -6, -5, 'a');
      line(-6, -5, 6, -5, 'a');
      line(0, 8, 5, -4, 'a');
      line(0, 8, -5, -4, 'a');
      line(-5, -4, 5, -4, 'a');
      M.paint((x, y, z) => y === 1 && (Math.abs(x) + z) % 4 === 0, 'b');
      for (const [x, z] of [
        [0, 9],
        [0, 8],
        [6, -5],
        [-6, -5],
        [5, -5],
        [-5, -5],
      ])
        M.set(x, 0, z, 'g').set(x, 1, z, 'g');
      M.set(5, 2, -4, 'w').set(-5, 2, -4, 'w');
      for (let z = -6; z >= -20; z--) {
        const y = Math.round(1 + 2 * Math.sin(z * 0.5)),
          x = Math.round(1.2 * Math.sin(z * 0.27));
        M.set(x, y, z, z <= -19 ? 'g' : 'a');
      }
      return M;
    },
    rim_farwake() {
      const M = V();
      M.fn([-6, 6, 0, 7, -13, 13], (x, y, z) => {
        const ax = Math.abs(x);
        if (ax > 5) return null;
        if (ax <= 3 && y <= 4) return null;
        if (y > 6) return null;
        if (y === 6 && ax === 5) return null;
        if (Math.abs(z) === 13 && (y === 6 || ax === 5)) return null;
        const inner = (ax === 4 && y <= 4) || (y === 5 && ax <= 3);
        return inner && ((z + 13) >> 1) % 2 === 0 ? 'x' : 'a';
      });
      M.box(-2, 2, 7, 7, -10, 10, 'a');
      for (const z of [-10, -4, 2, 8])
        for (const s of [1, -1])
          for (let y = -1; y >= -8; y--) {
            const w = y > -4 ? 1 : 0;
            if (y === -8) {
              M.set(s * 5, y, z, 'g');
              continue;
            }
            M.set(s * 5, y, z, y === -7 ? 'g' : 'a');
            if (w) M.set(s * 5, y, z + 1, 'a');
            if (y > -3) M.set(s * 4, y, z, 'a');
          }
      M.set(1, 4, 13, 'w').set(-1, 4, 13, 'w');
      M.box(-2, 2, 5, 5, 13, 13, 'a');
      return M;
    },
  };

  // Original voxel designs completing the approved six-creature reference set.
  // Eye helpers face +z; Haven eye pairs and features are mirrored across x.
  function eyes(M, pts, rim = false) {
    for (const [x, y, z] of pts) {
      if (rim) M.set(x, y, z, 'w');
      else M.box(x, x + 1, y, y + 1, z, z, 'e').set(x, y, z + 1, 'p');
    }
    return M;
  }
  function pair(M, x, y, z) {
    M.mbox(x, x + 1, y, y + 1, z, z, 'e')
      .ms(x, y, z + 1, 'p')
      .ms(x + 2, y - 1, z - 1, 'r');
    return M;
  }
  Object.assign(MODELS, {
    haven_pillowfin() {
      const m = V().ell(0, 0, 0, 4.7, 2.3, 4.6, 'a');
      m.box(-3, 3, -1, 1, -6, -5, 'b').ms(3, 0, -7, 'b').set(0, 0, -7, 'b');
      return pair(m, 1, 0, 4);
    },
    haven_buttonwhorl() {
      const m = V().box(-3, 3, 0, 0, -3, 3, 'a');
      for (const [x, z] of [
        [-2, 2],
        [-1, 2],
        [0, 2],
        [1, 2],
        [2, 2],
        [2, 1],
        [2, 0],
        [2, -1],
        [2, -2],
        [1, -2],
        [0, -2],
        [-1, -2],
        [-2, -2],
        [-2, -1],
        [-2, 0],
        [-1, 0],
        [0, 0],
      ])
        m.set(x, 1, z, 'b');
      for (const z of [-2, 0, 2]) m.ms(4, 0, z, 'b');
      m.set(-2, 1, 1, 'b').box(-1, 1, 1, 1, -1, 1, 'g').box(-1, 1, 2, 2, 0, 1, 'e').set(0, 3, 1, 'p');
      return m;
    },
    haven_peachskip() {
      const m = V().fn([-3, 3, -3, 4, -3, 3], (x, y, z) =>
        Math.abs(x) <= Math.max(1, 3 - Math.floor((y + 3) / 3)) && Math.abs(z) <= 3 ? 'a' : null,
      );
      m.mbox(4, 4, -3, 3, -1, 0, 'b').mbox(5, 5, -2, 2, -1, 0, 'b').mbox(1, 2, -2, -1, -6, -4, 'b');
      pair(m, 1, -1, 4);
      m.box(-1, 1, 2, 3, 4, 4, 'e').set(0, 2, 5, 'p');
      return m;
    },
    haven_lintbell() {
      const m = V().ell(0, 1, 0, 4.6, 3.8, 4.6, 'a', (x, y, z) => y >= 0 && (y >= 3 || x * x + z * z >= 9));
      for (const [x, z] of [
        [-3, -2],
        [-3, 2],
        [3, -2],
        [3, 2],
        [-1, -4],
        [1, -4],
        [-1, 4],
        [1, 4],
      ])
        m.box(x, x, -4, -1, z, z, 'b');
      return pair(m, 1, 3, 2);
    },
    haven_teacrest() {
      const m = V().ell(0, 0, 0, 5.8, 2.5, 6.4, 'a', (x, y) => y >= -1);
      m.box(0, 0, 2, 5, -3, 3, 'b').box(0, 0, 6, 7, -1, 1, 'b');
      for (const x of [-3, 0, 3]) m.box(x, x, -1, 0, -9, -6, 'b');
      return pair(m, 3, 0, 4);
    },
    haven_mittenray() {
      const m = V().ell(0, 0, 0, 6.2, 1.6, 6.5, 'a');
      m.ell(0, 2, 2, 2.3, 2.7, 2.4, 'b').box(-2, 2, 0, 0, -9, -6, 'b');
      return pair(m, 1, -2, 4);
    },
    haven_nubbock() {
      const m = V().box(-3, 3, -1, 2, -5, 4, 'a').ell(0, 1, 4, 3.6, 2, 1.5, 'a');
      for (const z of [-3, 2]) m.mbox(3, 4, -3, -1, z, z + 1, 'b');
      m.mbox(2, 2, 3, 4, 3, 3, 'b');
      return pair(m, 1, 4, 4);
    },
    haven_lanternloaf() {
      const m = V()
        .box(-4, 4, -2, 1, -8, 7, 'a')
        .ell(0, 1, 0, 4.5, 2.8, 8, 'a', (x, y) => y >= 1);
      for (const z of [-6, -3, 0, 3, 6]) m.box(-1, 1, 3, 4, z, z, 'g');
      m.mbox(4, 5, -3, -2, 0, 2, 'b');
      return pair(m, 1, 0, 8);
    },
    haven_apronwing() {
      const m = V().fn([-8, 8, -1, 0, -8, 8], (x, y, z) =>
        Math.abs(x) <= Math.floor((8 - z) / 2) ? (y === 0 ? 'a' : 'b') : null,
      );
      for (const x of [-5, 0, 5]) m.box(x - 1, x + 1, -1, 0, -11, -9, 'b');
      return pair(m, 1, 0, 5);
    },
    haven_velvetknuckle() {
      const m = V();
      for (let i = 0; i < 5; i++)
        m.box(
          -2,
          2,
          Math.round(Math.sin(i * 0.65) * 2) - 2,
          Math.round(Math.sin(i * 0.65) * 2) + 2,
          -8 + i * 4,
          -5 + i * 4,
          i % 2 ? 'b' : 'a',
        );
      m.ell(0, 0, 9, 3.7, 3.4, 2.7, 'a').mbox(3, 4, 0, 0, -9, -7, 'b');
      return pair(m, 1, 0, 11);
    },
    drift_rivetgill() {
      const m = V().box(-1, 1, -1, 1, -5, 4, 'a');
      for (const z of [-3, 0, 3]) m.box(2, 3, -1, 1, z, z, 'b');
      m.box(-1, 1, 0, 0, -7, -6, 'b');
      return eyes(m, [
        [-2, 0, 3],
        [-2, -1, 0],
      ]);
    },
    drift_sootspindle() {
      const m = V().fn([-2, 2, -2, 2, -5, 5], (x, y, z) =>
        Math.abs(x) + Math.abs(y) <= 2 - Math.floor(Math.abs(z) / 2) ? 'a' : null,
      );
      m.box(2, 4, 0, 0, 0, 1, 'b').box(-3, -2, 0, 0, 0, 0, 'b').box(0, 0, 2, 4, 0, 1, 'b');
      eyes(m, [[0, 0, 5]]);
      m.set(0, 0, -5, 'e').set(0, 0, -6, 'p');
      return m;
    },
    drift_latchling() {
      const m = V().box(-3, -2, -2, 2, -4, 4, 'a').box(-2, 3, -2, 2, -4, -3, 'a').box(2, 3, -2, 2, -3, 0, 'b');
      for (const [x, z] of [
        [-3, -2],
        [-3, 1],
        [-3, 4],
        [3, -3],
        [3, -1],
        [0, -4],
      ])
        m.set(x, -3, z, 'b');
      return eyes(m, [
        [-1, 0, -2],
        [1, -1, -2],
      ]);
    },
    drift_tarnishsail() {
      const m = V().fn([-6, 7, 0, 0, -7, 7], (x, y, z) => (Math.abs(x - 1) + Math.abs(z) <= 7 ? 'a' : null));
      m.box(-2, -2, 0, 0, -12, -6, 'b').box(2, 2, 0, 0, -10, -6, 'b');
      return eyes(m, [
        [-4, 1, 1],
        [-2, 1, 3],
        [1, 1, 5],
        [3, 1, 3],
      ]);
    },
    drift_shimgrazer() {
      const m = V();
      for (let i = 0; i < 4; i++) m.box(-3 + (i % 2), 3 + (i % 2), -2, i - 1, -6 + i * 3, -4 + i * 3, 'a');
      m.box(-1, 0, 0, 1, 6, 11, 'b').box(-4, -3, -3, -3, -2, 1, 'b').box(3, 5, -3, -3, -2, 0, 'b');
      return eyes(m, [
        [-2, 2, 6],
        [1, 1, 6],
      ]);
    },
    drift_gasketcoil() {
      const m = V().box(-5, 5, -1, 1, -5, -4, 'a').box(-5, -4, -1, 1, -4, 4, 'a').box(4, 5, -1, 1, -4, 4, 'b');
      m.ell(-4, 0, 5, 2, 2, 2, 'a').ell(4, 0, 4, 2, 2, 2, 'b');
      for (const z of [-2, 1]) m.box(-3, -2, 0, 0, z, z, 'b').box(2, 3, 0, 0, z, z, 'b');
      return eyes(m, [
        [-5, 1, 6],
        [4, 0, 6],
      ]);
    },
    drift_offsetdrum() {
      const m = V().ell(-3, 0, -5, 4.4, 4.4, 4, 'a').ell(2, 1, 5, 3.5, 3.4, 3.8, 'a').box(-1, 1, 0, 1, -2, 3, 'b');
      m.box(-6, -5, 0, 0, -6, -3, 'g').box(5, 7, 0, 0, 4, 6, 'b').box(-8, -7, 0, 0, -5, -3, 'b');
      return eyes(m, [
        [-5, 2, -1],
        [1, 2, 8],
        [3, 0, 8],
      ]);
    },
    drift_chimneyfrond() {
      const m = V().box(-2, 2, -6, 7, -2, 2, 'a');
      for (let y = -4; y <= 7; y++) m.box(-1, 1, y, y, -1, 1, 'k');
      for (let i = 0; i < 7; i++) {
        const y = -4 + i * 2,
          s = i % 2 ? 1 : -1;
        m.box(s < 0 ? -7 : 3, s < 0 ? -3 : 7, y, y, -2, 2, 'b');
      }
      return eyes(m, [
        [-1, 4, 3],
        [1, 3, 3],
      ]);
    },
    drift_mottlefork() {
      const m = V()
        .box(-2, 2, -1, 1, -10, -2, 'a')
        .box(-5, -3, -1, 1, -2, 10, 'a')
        .box(2, 4, 0, 2, -2, 9, 'b')
        .box(-4, 3, -1, 1, -3, -2, 'a');
      for (const z of [-9, -6, -3]) m.box(-1, 1, -3, -2, z, z, 'b');
      return eyes(m, [
        [-5, 0, 11],
        [2, 1, 10],
      ]);
    },
    drift_pleatstalker() {
      const m = V().box(-1, 1, -1, 0, -9, 8, 'b');
      for (let i = 0; i < 6; i++)
        m.box(-4 + (i % 2), 4 + (i % 2), 0, 4 + (i === 2 ? -1 : 0), -8 + i * 3, -8 + i * 3, 'a');
      for (const [x, z] of [
        [-3, -6],
        [3, -6],
        [-3, 6],
        [3, 6],
      ])
        m.box(x, x, -3, -1, z, z, 'b');
      return eyes(m, [
        [-2, 3, -7],
        [1, 2, -7],
      ]);
    },
    rim_rednotch() {
      const m = V().fn([-4, 4, -1, 1, -3, 4], (x, y, z) =>
        z === 4 - Math.abs(x) || z === 3 - Math.abs(x) ? (y === 1 ? 'g' : 'a') : null,
      );
      m.box(-3, -2, 0, 0, -3, -1, 'a').box(2, 3, 0, 0, -3, -1, 'a').set(0, 0, 4, 'w');
      return m;
    },
    rim_veilcomb() {
      const m = V().box(-4, 4, 0, 1, 3, 4, 'a');
      for (const x of [-4, -2, 0, 2, 4]) m.box(x, x, 0, 1, -5, 2, 'a').set(x, 1, -5, 'g');
      return eyes(
        m,
        [
          [-2, 2, 4],
          [2, 2, 4],
        ],
        true,
      );
    },
    rim_siltprism() {
      const m = V().fn([-4, 4, -5, 5, -4, 4], (x, y, z) => (Math.abs(x) <= Math.floor((4 - z) / 2) ? 'a' : null));
      for (const [x, z] of [
        [-4, -4],
        [4, -4],
        [0, 4],
      ]) {
        m.box(x, x, -5, 5, z, z, 'g');
        m.box(x - 1, x + 1, -6, -6, z, z + 1, 'a');
      }
      return eyes(
        m,
        [
          [0, 1, 5],
          [-4, 1, -2],
          [4, 1, -2],
        ],
        true,
      );
    },
    rim_palesocket() {
      const m = V()
        .box(-4, 4, -2, -2, -4, 4, 'a')
        .box(-4, -4, -1, 2, -4, 4, 'a')
        .box(4, 4, -1, 2, -4, 4, 'a')
        .box(-3, 3, -1, 2, -4, -4, 'a')
        .box(-3, 3, -1, 2, 4, 4, 'a');
      for (const [x, z] of [
        [-3, 0],
        [3, 0],
        [0, -3],
        [0, 3],
      ])
        m.set(x, 1, z, 'g');
      m.mbox(5, 6, -1, -1, -1, 1, 'b').set(0, -1, 0, 'w');
      m.paint((x, y, z) => y === 2, 'g');
      return m;
    },
    rim_foldmorrow() {
      const m = V();
      for (let i = 0; i < 3; i++)
        m.box(-5, 5, i % 2 ? 1 : -1, i % 2 ? 1 : -1, -6 + i * 4, -3 + i * 4, 'a').box(
          -5,
          5,
          0,
          0,
          -3 + i * 4,
          -3 + i * 4,
          'g',
        );
      for (const z of [-8, 6]) m.mbox(2, 3, -1, -1, z, z + 1, 'a');
      return eyes(
        m,
        [
          [-2, -2, 4],
          [2, -2, 4],
        ],
        true,
      );
    },
    rim_needlechoir() {
      const m = V().box(-2, 2, -2, 2, -2, 2, 'a');
      for (const [dx, dy, dz, len] of [
        [1, 0, 0, 8],
        [-1, 0, 0, 6],
        [0, 1, 0, 7],
        [0, -1, 0, 5],
        [0, 0, 1, 9],
        [0, 0, -1, 7],
      ])
        for (let i = 3; i <= len; i++) m.set(dx * i, dy * i, dz * i, i === len ? 'g' : 'a');
      return eyes(
        m,
        [
          [-1, 1, 3],
          [1, 1, 3],
        ],
        true,
      );
    },
    rim_umberscreen() {
      const m = V().box(-1, 1, -5, -3, -1, 1, 'g');
      for (let i = 0; i < 8; i++) {
        const x = -7 + i * 2;
        m.box(x, x, -3, 7 - Math.floor(Math.abs(x) / 3), 0, 0, 'a').box(
          Math.min(x, 0),
          Math.max(x, 0),
          -3,
          -3,
          0,
          0,
          'a',
        );
      }
      return eyes(
        m,
        [
          [-1, -3, 2],
          [1, -3, 2],
        ],
        true,
      );
    },
    rim_hollowbead() {
      const m = V().box(0, 0, 0, 0, -8, 8, 'b');
      for (const z of [-6, 0, 6]) {
        m.box(-2, 2, -2, 2, z - 2, z + 2, 'a');
        m.box(-1, 1, 0, 1, z + 2, z + 2, 'g');
      }
      m.box(-3, 3, -1, -1, -10, -9, 'a').box(-3, 3, -1, -1, 9, 10, 'a');
      return eyes(m, [[0, 2, 3]], true);
    },
    rim_stillcairn() {
      const m = V();
      for (let i = 0; i < 7; i++) {
        const x = Math.floor(i / 2);
        m.box(x - 4, x + 4, i * 2, i * 2, -4, 4, 'g').box(x - 4, x + 4, i * 2 + 1, i * 2 + 1, -4, 4, 'a');
      }
      for (const x of [-3, 3])
        for (const z of [-3, 3]) {
          m.box(x, x, -4, -1, z, z, 'a');
          m.set(x, -4, z, 'g');
        }
      return eyes(
        m,
        [
          [-2, 2, 5],
          [2, 2, 5],
        ],
        true,
      );
    },
    rim_vesperglass() {
      const m = V().fn([-5, 5, -7, 7, -5, 5], (x, y, z) =>
        Math.max(Math.abs(x), Math.abs(z)) <= Math.max(1, Math.floor(Math.abs(y) * 0.65))
          ? (Math.abs(x) === Math.max(1, Math.floor(Math.abs(y) * 0.65)) &&
              Math.abs(z) === Math.max(1, Math.floor(Math.abs(y) * 0.65))) ||
            (Math.abs(y) === 7 && Math.max(Math.abs(x), Math.abs(z)) === 4)
            ? 'g'
            : 't'
          : null,
      );
      m.box(-6, 6, -8, -8, -3, 3, 'a');
      return eyes(
        m,
        [
          [-4, 5, 4],
          [4, 5, 4],
          [-4, 5, -4],
          [4, 5, -4],
        ],
        true,
      );
    },
    junk_cargo_tab() {
      const m = V().box(-3, 3, 0, 0, -3, 3, 'a');
      m.del(3, 0, 3).del(2, 0, 3).del(3, 0, 2).box(-1, 1, 1, 1, -1, 1, 'k');
      return m;
    },
    junk_bent_clip() {
      return V()
        .box(-2, -2, 0, 0, -3, 3, 'a')
        .box(2, 2, 0, 0, -3, 1, 'a')
        .box(-1, 1, 0, 0, -3, -3, 'b')
        .box(2, 2, 1, 2, 1, 1, 'a');
    },
    junk_packing_block() {
      const m = V().box(-3, 3, -3, 3, -3, 3, 'a');
      for (const [x, y, z] of [
        [-1, 3, 0],
        [3, 0, 0],
        [0, 0, 3],
      ])
        m.del(x, y, z);
      m.box(-3, -2, -3, -2, 2, 3, 'b');
      return m;
    },
    junk_blind_gauge() {
      return V()
        .box(-3, 3, -1, 1, -3, 3, 'a')
        .box(-2, 2, 2, 2, -2, 2, 'k')
        .box(-1, 0, 3, 3, 0, 1, 'b')
        .set(1, 3, 2, 'b');
    },
    junk_frayed_sleeve() {
      const m = V().fn([-3, 3, -3, 3, -4, 2], (x, y, z) => (Math.max(Math.abs(x), Math.abs(y)) === 3 ? 'a' : null));
      for (const [x, y, len] of [
        [-3, 0, 3],
        [3, 0, 2],
        [0, -3, 4],
        [0, 3, 1],
      ])
        m.box(x, x, y, y, 3, 3 + len, 'b');
      return m;
    },
    junk_loose_spacer() {
      return V().fn([-4, 4, 0, 1, -4, 4], (x, y, z) =>
        Math.max(Math.abs(x), Math.abs(z)) <= 4 && !(x >= -1 && x <= 2 && z >= -2 && z <= 1)
          ? x === -4
            ? 'b'
            : 'a'
          : null,
      );
    },
    junk_blank_marker() {
      return V().box(-3, 3, 0, 0, -4, 4, 'a').set(-3, 0, -4, 'g').set(3, 0, 4, 'g').box(-1, 1, 1, 1, 0, 0, 'b');
    },
    junk_split_shroud() {
      return V().fn([-5, 5, -2, 2, -5, 5], (x, y, z) =>
        y === Math.floor((x * x) / 12) - 1 && x !== Math.floor(z / 3) ? (y < 0 ? 'b' : 'a') : null,
      );
    },
    junk_empty_mount() {
      const m = V().box(-3, 3, 0, 0, -3, 3, 'a');
      for (const x of [-3, 3]) for (const z of [-3, 3]) m.box(x, x, 1, 3, z, z, 'b');
      m.box(-1, 1, 1, 1, -1, 1, 'k').set(0, 1, 0, 'g');
      return m;
    },
  });
  const GLOW = new Set(['g', 'w', 'x']),
    CACHE = new Map();
  const CAMERA = { drift_keelwander: [1, 0.35, 0.45], rim_hushkite: [0.55, 1.2, 0.8], rim_palesocket: [0.85, 1.3, 1] };
  function palette(k, f) {
    const [c0, c1, c2] = f.c,
      P = {
        a: c0,
        b: c1 || c0,
        g: c2 || c1 || c0,
        x: c1 || c0,
        t: '#716882',
        k: '#2a2622',
        e: '#fbf6ea',
        p: '#1d1a18',
        w: '#e8e4ff',
        r: '#e9a48e',
      };
    if (f.s === 'drift') {
      P.e = '#e6e2cf';
      P.p = '#2a2724';
    }
    if (f.s === 'rim') {
      P.a = '#292a36';
      P.b = '#39333f';
      P.e = '#d6d0e6';
      P.w = f.c.includes('#8a5cff') && k !== 'rim_farwake' ? '#d9ccff' : '#ffe9ea';
      P.k = '#151419';
      P.g = /rednotch|siltprism|foldmorrow|umberscreen|stillcairn/.test(k) ? '#a13344' : '#8a5cff';
    }
    if (k === 'rim_hushkite') {
      P.a = c0;
      P.b = c1;
      P.g = c2 || c1;
    }
    if (k === 'rim_farwake') {
      P.a = c2;
      P.x = c0;
      P.g = c1;
    }
    if (k === 'haven_lanternloaf' || k === 'drift_offsetdrum') {
      P.b = c2;
      P.g = c1;
    }
    return P;
  }
  // Six outward-wound quads; faces touching another voxel are omitted.
  const FACES = [
    [
      [1, 0, 0],
      [
        [0.5, -0.5, 0.5],
        [0.5, -0.5, -0.5],
        [0.5, 0.5, -0.5],
        [0.5, 0.5, 0.5],
      ],
    ],
    [
      [-1, 0, 0],
      [
        [-0.5, -0.5, -0.5],
        [-0.5, -0.5, 0.5],
        [-0.5, 0.5, 0.5],
        [-0.5, 0.5, -0.5],
      ],
    ],
    [
      [0, 1, 0],
      [
        [-0.5, 0.5, 0.5],
        [0.5, 0.5, 0.5],
        [0.5, 0.5, -0.5],
        [-0.5, 0.5, -0.5],
      ],
    ],
    [
      [0, -1, 0],
      [
        [-0.5, -0.5, -0.5],
        [0.5, -0.5, -0.5],
        [0.5, -0.5, 0.5],
        [-0.5, -0.5, 0.5],
      ],
    ],
    [
      [0, 0, 1],
      [
        [-0.5, -0.5, 0.5],
        [0.5, -0.5, 0.5],
        [0.5, 0.5, 0.5],
        [-0.5, 0.5, 0.5],
      ],
    ],
    [
      [0, 0, -1],
      [
        [0.5, -0.5, -0.5],
        [-0.5, -0.5, -0.5],
        [-0.5, 0.5, -0.5],
        [0.5, 0.5, -0.5],
      ],
    ],
  ];
  function model(k) {
    if (CACHE.has(k)) return CACHE.get(k);
    if (!MODELS[k]) return null;
    const m = MODELS[k](),
      list = m.list(),
      groups = {},
      min = [Infinity, Infinity, Infinity],
      max = [-Infinity, -Infinity, -Infinity];
    for (const [x, y, z, s] of list) {
      [x, y, z].forEach((n, i) => {
        min[i] = Math.min(min[i], n - 0.5);
        max[i] = Math.max(max[i], n + 0.5);
      });
      const group = groups[s] || (groups[s] = { positions: [], normals: [] });
      for (const [n, q] of FACES) {
        const neighbor = m.get(x + n[0], y + n[1], z + n[2]);
        if (neighbor && (neighbor !== 't' || s === 't')) continue;
        for (const i of [0, 1, 2, 0, 2, 3]) {
          group.positions.push(x + q[i][0], y + q[i][1], z + q[i][2]);
          group.normals.push(...n);
        }
      }
    }
    const result = { list, groups, min, max, dir: CAMERA[k] || [0.85, 0.5, 1] };
    CACHE.set(k, result);
    return result;
  }
  return { MODELS, palette, GLOW, model, CAMERA };
});
