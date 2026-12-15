'use strict';
// Original shared.js FISH + _partB.js fishCatch + _fishart.js fishSprite,
// executed with controlled DOM/art-renderer ports. No browser/Unity/player.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const crypto = require('node:crypto');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../..');
const read = file => fs.readFileSync(path.join(root, file), 'utf8');
const shared = read('shared.js'),
  browser = read('public/_partB.js'),
  art = read('public/_fishart.js');
const S = require(path.join(root, 'shared.js'))(require(path.join(root, 'node_modules/three')));
function cut(source, begin, end) {
  const start = source.indexOf(begin),
    stop = source.indexOf(end, start + begin.length);
  assert(start >= 0 && stop > start, `original function boundary ${begin}`);
  return source.slice(start, stop);
}
const fn =
  cut(browser, 'function fishCatch(m) {', 'function fishCardTick()') +
  '\n' +
  cut(art, 'function fishSprite(k, px, sil = false) {', 'function fishCreatureClear(');
const palette = vm.runInNewContext(cut(browser, 'const RARNAME = {', ';\nfunction') + ';\n({RARNAME,RARCOL})');
const cases = [];
for (const id of Object.keys(S.FISH)) {
  const f = S.FISH[id];
  const rendered = [];
  const card = { innerHTML: '', classList: { add() {} } };
  const ctx = {
    S,
    RARNAME: palette.RARNAME,
    RARCOL: palette.RARCOL,
    P: { fl: null },
    G: { peach: { offer: null }, fish: null },
    FISH_ART: { icons: new Map() },
    fishArtRender: (k, px, sil, width, height) => {
      rendered.push({ id: k, px, sil, width, height });
      return 'source-art-request:' + k; // Oracle-only renderer port, not production art.
    },
    sfx() {},
    centerMsg() {},
    bigNote() {},
    fishLine() {},
    performance: { now: () => 1000 },
    esc: x => x,
    $: () => card,
    m: {
      t: 'fcatch',
      id,
      xp: S.fishXP(id),
      kept: f.r !== 'junk',
      junk: f.r === 'junk',
      first: true,
      lvl: 0,
      n: 1,
      tag: id === 'haven_peachskip' ? 7 : null,
    },
  };
  vm.runInNewContext(fn + '\nfishCatch(m)', ctx, { filename: 'original fishCatch/fishSprite' });
  assert.equal(rendered.length, 1);
  assert.deepEqual(rendered[0], { id, px: 72, sil: false, width: 144, height: 144 });
  assert.ok(card.innerHTML.includes('src="source-art-request:' + id + '"'));
  assert.ok(card.innerHTML.includes(f.f) && card.innerHTML.includes(f.x));
  cases.push({
    id,
    artId: rendered[0].id,
    px: rendered[0].px,
    xp: S.fishXP(id),
    name: f.n,
    rarity: f.r,
    color: palette.RARCOL[f.r],
    sector: f.s,
    sectorName: S.SECTORS[f.s].name,
    level: f.l,
    flavor: f.f,
    description: f.x,
    price: f.r === 'junk' ? null : S.fishPrice(id),
    subtitle: `${palette.RARNAME[f.r]} · ${S.SECTORS[f.s].name} · Fishing ${f.l}${f.r === 'junk' ? '' : ` · sells for ${S.fishPrice(id)} cr`}`,
  });
}
const unknown = { innerHTML: '', classList: { add() {} } };
const context = { S, G: { peach: null }, P: null, m: { id: 'unknown_fish' }, $: () => unknown };
vm.runInNewContext(fn + '\nfishCatch(m)', context, { filename: 'original unknown catch' });
assert.equal(unknown.innerHTML, '');
assert.equal(cases.length, 45);
console.log(
  JSON.stringify({
    sources: Object.fromEntries(
      [
        ['shared.js', shared],
        ['public/_partB.js', browser],
        ['public/_fishart.js', art],
      ].map(([file, value]) => [file, crypto.createHash('sha256').update(value).digest('hex')]),
    ),
    cases,
    unknownSpeciesIgnored: true,
  }),
);
