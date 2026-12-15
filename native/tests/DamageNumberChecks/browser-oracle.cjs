'use strict';
// Execute unchanged original browser dm event branch and source constants with deterministic
// VISUAL rnd injection; no Node server/player and no fabricated accepted hit.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const crypto = require('node:crypto');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../../..');
const THREE = require(path.join(root, 'node_modules/three'));
const S = require(path.join(root, 'shared.js'))(THREE);
const browserSource = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
const sharedSource = fs.readFileSync(path.join(root, 'shared.js'), 'utf8');
function block(src, token) {
  const index = src.indexOf(token);
  assert(index >= 0, 'missing actual source ' + token);
  const start = src.indexOf('{', index + token.length - 1);
  let depth = 0,
    quoted = null;
  for (let i = start; i < src.length; i++) {
    const c = src[i],
      p = src[i - 1];
    if (quoted) {
      if (c === quoted && p !== '\\') quoted = null;
      continue;
    }
    if (c === '"' || c === "'" || c === '`') {
      quoted = c;
      continue;
    }
    if (c === '{') depth++;
    if (c === '}' && --depth === 0 && c === '}') return src.slice(start, i + 1);
  }
  throw Error('missing closing source block');
}
const branch = block(browserSource, "} else if (k === 'dm') {");
const execute = vm.runInNewContext('(function(e,G,P,S,TYPECOL,_v,rnd)' + branch + ')');
const colors = vm.runInNewContext(browserSource.match(/const TYPECOL = \{[^;]+;/)?.[0] + ' TYPECOL;');
const actor = {
  id: 9,
  lo: { hull: 'fighter', shd: 'deflector' },
  sh: 100,
  r: S.HULLS.fighter.r * S.HULLS.fighter.size,
  pos: new THREE.Vector3(100, 20, -500),
};
const player = { lo: { hull: 'fighter', wep: 'kinetic', wep2: 'laser' } };
const G = { myId: 7, byId: new Map([[9, actor]]), dn: [] };
const vec = new THREE.Vector3(),
  rnd = () => 0;
const dmg = (src = 7, target = 9, amount = 17, slot = 0) =>
  execute(['dm', src, target, amount, slot], G, player, S, colors, vec, rnd);
dmg(8);
assert.equal(G.dn.length, 0, 'foreign src no own popup');
dmg(7, 10);
assert.equal(G.dn.length, 0, 'unknown target no popup');
dmg(7, 9, 0);
assert.equal(G.dn.length, 0, 'zero source damage no popup');
dmg();
assert.equal(G.dn.length, 1, 'real branch admitted one dm');
assert.equal(G.dn[0].col, '#93a1ad', 'source kinetic vs deflector shield weak gray');
assert.equal(G.dn[0].p.y, actor.pos.y + actor.r + 2, 'source initial vertical actor radius+2');
const initial = G.dn[0].p.toArray();
G.dn[0].t = 0.1;
actor.pos.x = 105;
dmg(7, 9, 5, 0);
assert.equal(G.dn.length, 1);
assert.equal(G.dn[0].n, 22);
assert.equal(G.dn[0].t, 0);
assert.equal(G.dn[0].p.x, 105);
assert.equal(G.dn[0].p.y, actor.pos.y, 'source coalesced anchor resets to center');
dmg(7, 9, 6, 1);
assert.equal(G.dn.length, 2);
assert.equal(G.dn[1].col, '#9ff4ff');
G.dn[0].t = 0.3;
dmg(7, 9, 8, 0);
assert.equal(G.dn.length, 3, 'equal .3 must not coalesce');
const updates = block(browserSource, 'for (let i = G.dn.length - 1; i >= 0; i--) {');
const advance = vm.runInNewContext('(function(G,dt){for(let i=G.dn.length-1;i>=0;i--)' + updates + '})');
const one = { dn: [{ t: 1.19 }] };
advance(one, 0.01);
assert.equal(one.dn.length, 1, 'browser strict >1.2');
advance(one, 0.01);
assert.equal(one.dn.length, 0, 'browser expiry >1.2');
// Execute the unchanged browser k branch after a freshly credited dm. The
// killLocal stub changes only target alive, as the real killLocal does; it does
// not touch G.dn (and the extracted browser k/tick/draw blocks decide lifetime).
G.dn.length = 0;
actor.alive = true;
actor.vel = new THREE.Vector3();
dmg(7, 9, 17, 0);
const credited = G.dn[0];
const killBranch = block(browserSource, "} else if (k === 'k') {");
const originalKillLocal = block(browserSource, 'function killLocal(');
assert(
  originalKillLocal.includes('v.alive = false;') && !originalKillLocal.includes('G.dn'),
  'actual original killLocal kills actor but does not remove credited popup',
);
const kill = vm.runInNewContext('(function(e,G,P,killLocal,s)' + killBranch + ')');
kill(
  ['k', 7, 9, 105, 20, -500, 0, 0, 0, 0],
  G,
  player,
  v => {
    v.alive = false;
  },
  player,
);
assert.equal(actor.alive, false, 'original k branch killed the target');
assert.equal(G.dn[0], credited, 'original k does not erase credited number');
const drawLoop = block(browserSource, 'for (const d of G.dn) {');
assert(
  browserSource.indexOf('for (const d of G.dn) {') <
    browserSource.indexOf('if (!P.alive) return;', browserSource.indexOf('for (const d of G.dn) {')),
  'browser draws damage before own-death return',
);
const draw = vm.runInNewContext('(function(G,ctx,_c,cam,toScreen,clamp,SP){for(const d of G.dn)' + drawLoop + '})');
const labels = [];
const ctx = { fillText: text => labels.push(text), set globalAlpha(v) {}, set fillStyle(v) {} };
const clamp = (v, a, b) => Math.max(a, Math.min(b, v));
function paint() {
  labels.length = 0;
  draw(G, ctx, new THREE.Vector3(), { matrixWorldInverse: new THREE.Matrix4() }, () => {}, clamp, { x: 0, y: 0 });
  return [...labels];
}
assert.deepEqual(paint(), ['17'], 'original browser paints credited popup after target k before first paint');
advance(G, 1.2);
assert.deepEqual(paint(), ['17'], 'original browser retains popup at 1.2s after target death');
advance(G, 0.01);
assert.deepEqual(paint(), [], 'original browser retires credited popup only after 1.2s');
const source = {
  source: 'executed public/_partB.js dm plus shared.js wepOf/through; bounded original visual oracle',
  hashes: {
    browser: crypto.createHash('sha256').update(browserSource).digest('hex'),
    shared: crypto.createHash('sha256').update(sharedSource).digest('hex'),
  },
  own: 7,
  target: 9,
  spawn: 1,
  mid: 270,
  fixturePosition: [105, 20, -500],
  sourceLoadout: player.lo,
  targetLoadout: actor.lo,
  welcome4: require(path.join(root, 'native/fixtures/remote-motion-session.json')).welcome,
  match4: require(path.join(root, 'native/fixtures/remote-motion-session.json')).match,
  aliveSnapshot: (() => {
    const frame = structuredClone(require(path.join(root, 'native/fixtures/remote-motion-session.json')).aliveSnapshot);
    frame.s[1][12] = actor.sh;
    return frame;
  })(),
  initial,
  initialColor: '#93a1ad',
  coalesced: { amount: 22, position: [105, 20, -500] },
  secondaryColor: '#9ff4ff',
  sourceColors: colors,
  weakThreshold: 0.5,
  coalesceSeconds: 0.3,
  lifeSeconds: 1.2,
  floatPixelsPerSecond: 40,
  alphaAt1_2: S.clamp(1.4 - 1.2, 0, 1),
  jitterMeters: 3,
  lethalPopupAfterTargetK: true,
};
assert(browserSource.includes('SP.y - d.t * 40'));
assert(browserSource.includes('ctx.globalAlpha = clamp(1.4 - d.t, 0, 1)'));
fs.writeFileSync(process.argv[2], JSON.stringify(source, null, 2) + '\n');
console.log(
  'PASS unchanged browser dm foreign/unknown/zero/coalesced/both slots/weak color/lifetime and target-k-before-paint; fixture-only, no hit',
);
