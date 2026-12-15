'use strict';
const fs = require('node:fs'),
  path = require('node:path'),
  vm = require('node:vm'),
  assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../../..'),
  T = require(root + '/node_modules/three'),
  S = require(root + '/shared.js')(T);
const a = fs.readFileSync(root + '/public/_partA.js', 'utf8'),
  b = fs.readFileSync(root + '/public/_partB.js', 'utf8');
const part = (text, start, end) => {
  const i = text.indexOf(start),
    j = text.indexOf(end, i);
  assert(i >= 0 && j > i, start);
  return text.slice(i, j);
};
const mats = part(a, 'const MAT_BODY =', 'function turretMesh('),
  draw = part(b, 'const ck = s.ckT > 0 || !!(G.ghIds', 'if (s.sgT > 0 && Math.random()');
const ctx = vm.createContext({ T });
vm.runInContext(
  mats + 'globalThis.sourceCloak=MAT_CLOAK; globalThis.sourceBody=MAT_BODY;globalThis.sourceGlow=MAT_GLOW;',
  ctx,
);
const cloak = ctx.sourceCloak;
assert.equal(cloak.color.getHexString(), '9fd8ff');
assert.equal(cloak.opacity, 0.16);
assert.equal(cloak.transparent, true);
assert.equal(cloak.depthWrite, false);
assert.equal(cloak.blending, T.AdditiveBlending);
const cases = [];
for (const ckT of [0, 0.01, 6])
  for (const livery of [false, true]) {
    const body = { id: livery ? 'livery' : 'body' },
      glow = { id: 'glow' },
      gear = { id: 'gear' };
    const children = [{ material: body }, { material: glow }, { material: gear }];
    const s = {
      id: 2,
      ckT,
      mesh: { children, userData: { visualMaterial: body, mountParts: { visible: true }, eng: { visible: true } } },
    };
    vm.runInContext('globalThis.run=(s,G)=>{ {' + draw + '};', ctx);
    ctx.run(s, {});
    cases.push({
      ckT,
      livery,
      cloaked: children[0].material === cloak && children[1].material === cloak,
      gearOriginal: children[2].material === gear,
      bodyRestored: children[0].material === body,
      glowRestored: children[1].material === glow,
    });
  }
// Source skill activation and state tick: own row does not update ckT in onSnap.
const own = S.newShip({ lo: S.cleanLo({ hull: 'recon' }) });
own.alive = true;
assert.equal(S.useSkill(own, 2), 'cloak');
const ownTimers = [own.ckT];
S.skillTick(own, 0.05);
ownTimers.push(own.ckT);
S.skillTick(own, 6);
ownTimers.push(own.ckT);
// Original onSnap allied cloak retains buffered P/Q/V; enemy becomes hidden.
const flags = part(b, 'const ck = !!(fl & 128);', 's.sgT = fl & 256 ? 1 : 0;'),
  remote = [];
for (const team of [7, 8])
  for (const flag of [1, 129]) {
    const s = { team, ckT: 0, hid: false, buf: [] },
      G = { myTeam: 7 },
      P = { tgt: null };
    vm.runInNewContext(`for (const fl of [${flag}]) {${flags}}`, { s, G, P, m: { ts: 1 }, a: new Array(23).fill(0) });
    remote.push({ team, flag, hidden: s.hid, buffered: s.buf.length > 0, cloaked: s.ckT > 0 });
  }
const result = {
  source: ['public/_partA.js', 'public/_partB.js', 'shared.js'],
  cloakMaterial: {
    hex: cloak.color.getHexString(),
    opacity: cloak.opacity,
    depthWrite: cloak.depthWrite,
    transparent: cloak.transparent,
    additive: cloak.blending === T.AdditiveBlending,
  },
  cases,
  ownTimers,
  remote,
};
fs.writeFileSync(process.argv[2], JSON.stringify(result));
console.log(`PASS source cloak material, ${cases.length} body/gear and ${remote.length} remote flag states`);
