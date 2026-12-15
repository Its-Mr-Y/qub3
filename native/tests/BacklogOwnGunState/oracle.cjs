'use strict';
// Original shared.js executes here. All inputs are disposable synthetic poses;
// no server, Unity process, production data or fixture is touched.
const path = require('node:path');
const base = path.resolve(__dirname, '../../..');
const THREE = require(process.env.QUB3_THREE_PATH || path.join(base, 'node_modules/three'));
const S = require(path.join(base, 'shared.js'))(THREE);
const arr = v => [v.x, v.y, v.z];
const gun = s => [s.heat, s.heat2, s.oh ? 1 : 0, s.oh2 ? 1 : 0, s.fireT, s.fireT2, s.side, s.side2];
const q = new THREE.Quaternion(0.12, -0.21, 0.04, 0.97).normalize();
const pose = [11, 4, -29],
  vel = [3, -1, 0.25];
let cases = [];
const weps = [
  ['laser', 'kinetic'],
  ['kinetic', 'rocket'],
  ['mag', 'laser'],
];
for (const hull of Object.keys(S.HULLS))
  for (const [wep, wep2] of weps)
    for (let mode = 0; mode < 4; mode++) {
      const s = S.newShip({ lo: { ...S.DEFLO, hull, wep, wep2 }, up: { cool: 2 }, human: true });
      S.skillReset(s);
      s.pos.set(...pose);
      s.vel.set(...vel);
      s.q.copy(q);
      s.heat = 0.93;
      s.heat2 = 0.97;
      s.oh = mode === 3;
      s.oh2 = mode === 3;
      s.fireT = -2;
      s.fireT2 = -0.34;
      s.side = mode % 2 ? -1 : 1;
      s.side2 = -1;
      const rows = [];
      for (let seq = 1; seq <= 21; seq++) {
        const fire0 = seq % 6 !== 2,
          fire1 = seq % 3 !== 2,
          replay = seq % 5 === 0;
        const nose = new THREE.Vector3(0, 0, -1).applyQuaternion(s.q);
        // Outside-length, outside-cone and NaN all fall back to the nose.
        let a0 =
          seq % 9 === 0
            ? nose.clone().multiplyScalar(0.49)
            : seq % 8 === 0
              ? nose.clone().multiplyScalar(1.51)
              : seq % 7 === 0
                ? new THREE.Vector3(NaN, 1, 1)
                : nose.clone();
        let a1 = seq % 6 === 0 ? new THREE.Vector3(1, 0, 0) : nose.clone().multiplyScalar(1.3);
        if (seq % 11 === 0) {
          a0 = nose
            .clone()
            .add(new THREE.Vector3(0.08, 0, 0))
            .normalize();
          a1 = nose.clone().multiplyScalar(0.5);
        }
        const input = [seq, 0, 0, 0, 0, 0, 0, 0, (fire0 ? 1 : 0) | (fire1 ? 2 : 0), 0, ...arr(a0), ...arr(a1)];
        const ocBefore = mode & 1 ? (seq % 4 === 1 ? 0.008 : 0.05) : 0;
        const sgBefore = mode & 2 ? (seq % 4 === 1 ? 0.008 : 0.06) : 0;
        s.ocT = ocBefore;
        s.sgT = sgBefore;
        S.gunCool(s, S.STEP);
        S.skillTick(s, S.STEP);
        const aim = [],
          shots = [];
        for (let slot = 0; slot < 2; slot++) {
          let d = S.cmdAim(s, input, 10 + 3 * slot, new THREE.Vector3());
          aim.push(arr(d));
          if (!(slot ? fire1 : fire0)) {
            shots.push(null);
            continue;
          }
          const muzzle = new THREE.Vector3(),
            velocity = new THREE.Vector3();
          const w = S.gunFire(s, d, slot, S.shotRand(seq, slot), muzzle, velocity);
          shots.push(w ? { id: slot ? wep2 : wep, muzzle: arr(muzzle), velocity: arr(velocity) } : null);
        }
        rows.push({
          seq,
          fire0,
          fire1,
          replay,
          aimInput0: arr(a0).map(n => (Number.isFinite(n) ? n : null)),
          aimInput1: arr(a1),
          aim,
          ocAfter: s.ocT,
          sgAfter: s.sgT,
          shots,
          gun: gun(s),
        });
      }
      cases.push({
        hull,
        wep,
        wep2,
        mode,
        heatFactor: s.st.heat,
        initial: [0.93, 0.97, mode === 3 ? 1 : 0, mode === 3 ? 1 : 0, -2, -0.34, mode % 2 ? -1 : 1, -1],
        rows,
      });
    }
const random = [];
for (const seq of [0, 1, 2, 2147483647, 2147483648, 4294967295, 4294967296, 9007199254740991])
  for (const slot of [0, 1])
    random.push({ seq, slot, samples: Array.from({ length: 8 }, () => S.shotRand(seq, slot)) });
// The source function returns a fresh RNG. Correctly consume each source RNG in order.
for (const row of random) {
  const r = S.shotRand(row.seq, row.slot);
  row.samples = Array.from({ length: 8 }, () => r());
}
const catalog = {
  hulls: Object.fromEntries(
    Object.keys(S.HULLS).map(k => [k, { size: S.HULLS[k].size, mount: [S.GUNS[k], S.GUNS2[k]] }]),
  ),
  weapons: Object.fromEntries(
    Object.entries(S.WEAPONS).map(([k, v]) => [
      k,
      {
        rate: v.rof,
        speed: v.spd,
        heat: v.heat,
        spread: v.spread,
        size: v.size,
        life: v.life,
        color: v.col,
        beam: !!v.beam,
        rocket: !!v.rocket,
      },
    ]),
  ),
};
process.stdout.write(
  JSON.stringify({ source: 'shared.js', catalog, random, pose, q: [q.x, q.y, q.z, q.w], vel, cases }),
);
