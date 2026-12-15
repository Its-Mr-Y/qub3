const T = require('three'),
  S = require('./shared')(T);
module.exports = function spot(sec) {
  const cfg = S.SECTORS[sec],
    field = S.genField(cfg.seed, cfg),
    rocks = field.concat(S.genHulks(cfg.seed, cfg, field));
  for (const c of S.genGasClouds(sec)) {
    let clear = true;
    for (let z = -150; z <= 300; z += 10) {
      const p = c.c.clone().add(new T.Vector3(0, 0, z));
      if (rocks.some(a => p.distanceTo(a.c) < (a.r0 || a.r) + 20)) {
        clear = false;
        break;
      }
    }
    if (clear)
      return c.c
        .clone()
        .add(new T.Vector3(0, 0, -100))
        .toArray();
  }
  throw Error('No clear cloud tow route in ' + sec);
};
