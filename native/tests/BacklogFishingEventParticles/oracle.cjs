'use strict';
const fs = require('node:fs');
const assert = require('node:assert/strict');
const path = require('node:path');
const root = path.resolve(__dirname, '../../..');
const source = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
const partA = fs.readFileSync(path.join(root, 'public/_partA.js'), 'utf8');
const shared = fs.readFileSync(path.join(root, 'shared.js'), 'utf8');
const core = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Core/FishingEventParticlePolicy.cs'), 'utf8');
const catalog = JSON.parse(
  fs.readFileSync(path.join(root, 'native/Unity/Assets/Resources/service-catalog.json'), 'utf8'),
);
assert.match(source, /if \(!s \|\| !s\.fl\) return;[\s\S]*?const b = s\.fl\.b;[\s\S]*?i < \(e\[2\] \? 12 : 6\)/);
assert.match(
  source,
  /multiplyScalar\(e\[2\] \? 12 : 5\)[\s\S]*?rnd\(0\.3, 0\.7\)[\s\S]*?rnd\(0\.3, 0\.6\)[\s\S]*?0xbff6ff,[\s\S]*?1\.5/,
);
assert.match(
  source,
  /const f = S\.FISH\[e\[2\]\];[\s\S]*?if \(!f\) return;[\s\S]*?i < 18; i\+\+[\s\S]*?normalize\(\)\.multiplyScalar\(rnd\(6, 20\)\)[\s\S]*?rnd\(0\.4, 1\)[\s\S]*?rnd\(0\.4, 1\)[\s\S]*?pick\(cols\),[\s\S]*?1\.2/,
);
assert.match(partA, /const PMAX = 1600/);
assert.match(source, /p\.v\.multiplyScalar\(Math\.exp\(-p\.drag \* dt\)\)/);
let n = 0;
for (const [key, f] of Object.entries(catalog.FISH)) {
  const clause = `            { "${key}", new[] { ${f.c.map(x => '0x' + x.slice(1)).join(', ')} } },`;
  assert.ok(core.includes(clause), key + ' palette');
  const at = shared.indexOf(`'${key}':`);
  assert.ok(
    at >= 0 && shared.slice(at, at + 520).includes(`'c': [${f.c.map(x => `'${x}'`).join(', ')}]`),
    key + ' original palette',
  );
  n++;
}
assert.equal(n, 45);
console.log('PASS browser fb/fc branch, cube physics/cap, all 45 source fish/junk palettes');
