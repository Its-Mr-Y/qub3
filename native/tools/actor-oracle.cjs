// Verify immutable recorded actors with the exact original browser addShip prefix.
// No live service, runtime fixture regeneration or native rule shadow oracle.
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../..');
const read = p => fs.readFileSync(path.join(root, p));
const hash = b => crypto.createHash('sha256').update(b).digest('hex');
const fixture = read('native/fixtures/actor-browser-cases.json');
assert.equal(
  hash(fixture),
  '8f2ded57ff7a69f8a83c0e03cbebe14aebf3585b47269294618ae936be1d0ef5',
  'immutable recorded actor fixture changed',
);
const { admit, unchanged } = require('./source-admission.cjs');
admit(root, 'public/_partB.js', 'dd6c110fd2f79f1bdf31c054ef5260d6e5fb17d4d4954b068d0505d6c0cbda31');
admit(root, 'shared.js', '5226c7ee24f0055999e4fc8ecaf188d3974025b475e134e772d730df615c05aa');
const N = require('../../native-protocol.cjs');
const T = require('three');
const S = require('../../shared.js')(T);
const browser = read('public/_partB.js').toString();
const start = browser.indexOf('function addShip(info) {');
const end = browser.indexOf('  s.hub =', start);
assert.ok(start >= 0 && end > start);
unchanged('actor prefix', browser.slice(start, end));
const original = new Function('S', 'T', 'info', browser.slice(browser.indexOf('{', start) + 1, end) + '\nreturn s;');
const data = JSON.parse(fixture);
for (const c of data.cases) {
  const expected = original(S, T, c.info).st.hp;
  assert.equal(expected, c.browserMaxHp, c.name + ' original browser denominator');
  const ship = { ...c.info, npcKind: c.info.npc, st: { hp: c.maxHp, sh: c.maxShield } };
  const before = JSON.stringify(ship);
  const random = Math.random;
  let result;
  try {
    Math.random = () => {
      throw Error('presentation cannot consume gameplay RNG');
    };
    result = N.actorSnapshot({ t: 's', s: [c.row.slice(0, 22)] }, [ship], { minor: 3, features: ['sector-travel'] }, S)
      .s[0];
  } finally {
    Math.random = random;
  }
  assert.deepEqual(result, c.row, c.name + ' current protocol matches recorded row');
  assert.equal(result[22].visualHp, expected);
  assert.equal(JSON.stringify(ship), before, 'presentation mutated ship');
}
console.log(
  'PASS ' +
    data.cases.length +
    ' recorded actors vs actual original browser and current native metadata; no RNG/stat mutation',
);
