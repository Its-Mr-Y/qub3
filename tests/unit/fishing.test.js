'use strict';
const test = require('node:test'),
  assert = require('node:assert/strict'),
  S = require('./shared')(require('three'));
test('catalogue has 36 keepers, 9 junk, unique cargo keys and complete names/values', () => {
  assert.equal(Object.keys(S.FISH).length, 45);
  assert.equal(S.FISH_KEYS.length, 36);
  assert.equal(new Set(S.VAULT_KEYS).size, S.VAULT_KEYS.length);
  for (const [id, f] of Object.entries(S.FISH)) {
    assert.equal(S.NAMES2[id], f.n);
    assert.ok(f.l >= 1 && f.l <= 60);
    assert.ok(f.c.length >= 2);
    assert.equal(S.VAULT_KEYS.includes(id), f.r !== 'junk');
    if (f.r !== 'junk') {
      assert.equal(S.VALUE[id], f.v);
      assert.equal(S.fishPrice(id), Math.floor(f.v * S.FISH_SELL));
    } else assert.equal(S.fishPrice(id), 0);
  }
});
test('all sector/level/rig rolls obey creature gates and never cross sectors', () => {
  const R = S.rng(7391);
  for (const sec of ['haven', 'drift', 'rim'])
    for (const level of [1, 9, 10, 24, 25, 29, 30, 44, 45, 59, 60])
      for (let tier = 1; tier <= 5; tier++) {
        const rig = S.CRAFT['rig' + tier].fx.fish;
        for (let i = 0; i < 300; i++) {
          const f = S.FISH[S.fishRoll(sec, level, rig.luck, R)];
          assert.equal(f.s, sec);
          assert.ok(f.l <= level);
          if (level < S.fishMin(sec)) assert.equal(f.r, 'junk');
        }
      }
  assert.equal(S.fishRoll('hub', 60, 0, R), null);
});
test('rarity weights at level 60 track the declared Mk I distribution', () => {
  const R = S.rng(42),
    n = 50000,
    c = { junk: 0, common: 0, uncommon: 0, rare: 0, legendary: 0 };
  for (let i = 0; i < n; i++) c[S.FISH[S.fishRoll('haven', 60, 0, R)].r]++;
  for (const [k, w] of Object.entries({
    junk: 0.08,
    common: 0.92 * 0.6,
    uncommon: 0.92 * 0.28,
    rare: 0.92 * 0.1,
    legendary: 0.92 * 0.02,
  }))
    assert.ok(Math.abs(c[k] / n - w) < 0.009, `${k}: ${c[k] / n}`);
});
test('every keeper is landable with Mk I and careful tension control', () => {
  for (const id of S.FISH_KEYS)
    for (const phase of [0, 2, 5, 8]) {
      const F = { id, tn: 0.2, pg: 0.15, rt: phase, k: 1 },
        rig = S.CRAFT.rig1.fx.fish;
      let r = 0,
        held = true,
        t = 0;
      while (!r && t < 60) {
        if (F.tn > 0.62) held = false;
        else if (F.tn < 0.3) held = true;
        r = S.fishReel(F, held, 1 / 30, rig);
        t += 1 / 30;
      }
      assert.equal(r, 1, id + ' at phase ' + phase);
      assert.ok(t < 35);
    }
});
test('holding through a legendary surge snaps; releasing reduces strain and gives back line', () => {
  const id = S.FISH_KEYS.find(k => S.FISH[k].r === 'legendary'),
    F = { id, tn: 0.95, pg: 0.2, rt: 0, k: 1 };
  assert.equal(S.fishReel(F, true, 2, S.CRAFT.rig1.fx.fish), -1);
  const G = { id, tn: 0.8, pg: 0.5, rt: 0, k: 1 };
  S.fishReel(G, false, 0.2, S.CRAFT.rig1.fx.fish);
  assert.ok(G.tn < 0.8);
  assert.ok(G.pg < 0.5);
});
