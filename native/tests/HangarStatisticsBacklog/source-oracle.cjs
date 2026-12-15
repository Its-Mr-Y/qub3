'use strict';
// Original shared.js executes in Node without starting the server or a browser.
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../../..');
const shared = fs.readFileSync(path.join(root, 'shared.js'));
const hash = crypto.createHash('sha256').update(shared).digest('hex');
assert.equal(hash, '5226c7ee24f0055999e4fc8ecaf188d3974025b475e134e772d730df615c05aa');
const S = require(path.join(root, 'shared.js'))({
  Vector3: class {},
  Quaternion: class {},
  Euler: class {},
  Matrix4: class {},
});
const catalog = JSON.parse(fs.readFileSync(path.join(root, 'native/Unity/Assets/Resources/service-catalog.json')));
assert.equal(catalog.hash, hash);
for (const kind of ['HULLS', 'WEAPONS', 'SHIELDS'])
  assert.deepEqual(catalog[kind], S[kind], kind + ' catalog must match original source');
assert.equal(Object.keys(S.HULLS).length, 16);
const round = x => Math.round(x);
const row = (label, value, max, text) => ({ label, value, max, text, pct: S.clamp((value / max) * 100, 3, 100) });
const cases = [];
for (const hull of Object.keys(S.HULLS))
  for (const wep of Object.keys(S.WEAPONS))
    for (const wep2 of Object.keys(S.WEAPONS))
      for (const shd of Object.keys(S.SHIELDS)) {
        const lo = { hull, wep, wep2, shd };
        const stat = S.stats(lo, {});
        const dps = S.dps(lo),
          range = Math.max(S.wrange(lo, 0), S.wrange(lo, 1));
        const weapon = id => {
          const w = S.WEAPONS[id];
          return {
            name: w.name,
            type: w.type,
            dps: w.dmg / w.rof,
            range: w.beam ? w.range : w.spd * w.life,
            beam: !!w.beam,
            label: `${w.type} · ${round(w.dmg / w.rof)} dps · ${round(w.beam ? w.range : w.spd * w.life)} m${w.beam ? ' beam' : ''}`,
          };
        };
        cases.push({
          lo,
          skill: {
            id: S.SHIPSKILL[hull],
            name: S.SKILLS[S.SHIPSKILL[hull]].name,
            description: S.SKILLS[S.SHIPSKILL[hull]].blurb,
          },
          primary: weapon(wep),
          secondary: weapon(wep2),
          rows: [
            row('Hull', stat.hp, 1500, String(stat.hp)),
            row('Shield', stat.sh, 880, String(stat.sh)),
            row('Speed', stat.spd, 104, `${round(stat.spd)} m/s`),
            row('Agility', stat.turn, 2.9, stat.turn.toFixed(2)),
            row('Firepower', dps, 700, `${round(dps)} dps`),
            row('Range', range, 1250, `${round(range)} m`),
            ...S.DT.map(t => row(`${S.DTNAME[t]} resist`, stat.res[t], 1, `${round(stat.res[t] * 100)}%`)),
          ],
        });
      }
const fixture = { sourceSha256: hash, cases };
fs.writeFileSync(path.join(__dirname, 'expected.json'), JSON.stringify(fixture));
console.log(
  `source oracle PASS: ${cases.length} original shared.js ranked combinations, 16 hulls × 4 × 4 weapons × 4 shields`,
);
