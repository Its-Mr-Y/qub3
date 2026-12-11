'use strict';
const { Vector3, Quaternion } = require('three');

const HOUR = 3600000;
const DAY = 24 * HOUR;
const CRUISE = 240;
const CLOUD = 15;
const CRAWL = 18;
const MOUTH = 495;
const UP = new Vector3(0, 1, 0);

// Jitter one visit within each eight-hour window. The margins keep all three
// on the intended Eastern calendar date on both sides of daylight saving.
function jitter(key) {
  let n = Math.imul(key ^ 0x9e3779b9, 0x85ebca6b);
  n = Math.imul(n ^ (n >>> 13), 0xc2b2ae35);
  return ((n ^ (n >>> 16)) >>> 0) / 0x100000000;
}
function nextWhaleAt(now) {
  const day = Math.floor((now - 5 * HOUR) / DAY);
  const midnight = day * DAY + 5 * HOUR;
  for (let i = 0; i < 4; i++) {
    const start = midnight + i * 8 * HOUR + (0.25 + 6.25 * jitter(day * 3 + i)) * HOUR;
    if (Math.floor(start) >= now) return Math.floor(start);
  }
}

function startWhale(match, now, elapsed = 0) {
  if (match.sector !== 'hub') return;
  const seed = Math.floor(now / 1000);
  const a = jitter(seed) * Math.PI * 2;
  const dir = new Vector3(Math.cos(a), 0, Math.sin(a));
  const cross = new Vector3(-dir.z, 0, dir.x);
  const p = cross.multiplyScalar(300 + 490 * jitter(seed + 1));
  p.y = 920 + 150 * jitter(seed + 2);
  p.addScaledVector(dir, (-CRUISE * CRAWL) / 2);
  const cloud = p.clone().addScaledVector(dir, (CRUISE + CLOUD) * CRAWL);
  p.addScaledVector(dir, elapsed * CRAWL);
  match.whale = {
    id: now,
    phase: elapsed >= CRUISE ? 'cloud' : 'cruise',
    age: elapsed >= CRUISE ? elapsed - CRUISE : elapsed,
    p,
    dir,
    cloud,
    portal: null,
    provokedBy: null,
    spawnN: null,
  };
}

// The body, two flukes and two pectorals are tapered independently. Each
// section uses oriented planes so a ray grazing the void between fins misses.
// Cross sections list station, lateral and vertical center, and the two radii.
function hull(sections, sideAxis = false) {
  const pieces = [];
  for (let i = 1; i < sections.length; i++) {
    const [u0, v0, h0, w0, r0] = sections[i - 1];
    const [u1, v1, h1, w1, r1] = sections[i];
    const planes = [
      [-1, 0, 0, -u0, 1],
      [1, 0, 0, u1, 1],
    ];
    for (let j = 0; j < 12; j++) {
      const a = (j * Math.PI) / 6,
        c = Math.cos(a),
        s = Math.sin(a);
      const d0 = v0 * c + h0 * s + Math.hypot(w0 * c, r0 * s);
      const d1 = v1 * c + h1 * s + Math.hypot(w1 * c, r1 * s);
      const slope = (d1 - d0) / (u1 - u0);
      planes.push([-slope, c, s, d0 - slope * u0, Math.hypot(1, slope)]);
    }
    if (sideAxis) for (const n of planes) [n[0], n[1]] = [n[1], n[0]];
    pieces.push(planes);
  }
  return pieces;
}
const body = hull([
  [-430, 0, 12, 12, 12],
  [-390, 0, 12, 20, 25],
  [-280, 0, 8, 54, 54],
  [-150, 0, 4, 96, 84],
  [0, 0, 0, 126, 103],
  [150, 0, 0, 145, 110],
  [280, 0, 0, 143, 96],
  [400, 0, -4, 118, 71],
  [480, 0, -6, 77, 42],
  [525, 0, -7, 16, 12],
]);
const flukes = [];
const pectorals = [];
for (const side of [1, -1]) {
  const mirrored = sections =>
    hull(
      sections.map(([u, ...rest]) => [u * side, ...rest]).sort((a, b) => a[0] - b[0]),
      true,
    );
  flukes.push(
    ...mirrored([
      [0, -397, 12, 37, 16],
      [70, -412, 12, 49, 16],
      [146, -445, 15, 48, 11],
      [205, -494, 18, 10, 8],
    ]),
  );
  pectorals.push({
    side,
    pieces: mirrored([
      [90, 90, -20, 48, 18],
      [158, 35, -42, 48, 16],
      [225, -50, -57, 34, 12],
      [265, -102, -58, 8, 8],
    ]),
  });
}
body.push(
  ...hull([
    [-252, 0, 55, 8, 10],
    [-184, 0, 76, 12, 26],
    [-132, 0, 61, 10, 15],
  ]),
);

function whaleHitDistance(match, from, to, radius = 0) {
  const w = match.whale;
  if (match.sector !== 'hub' || !w || !(w.phase === 'cruise' || (w.phase === 'cloud' && w.age < CLOUD - 2)))
    return Infinity;
  const delta = to.clone().sub(from),
    rel = from.clone().sub(w.p);
  const len = delta.length(),
    nearest = len ? Math.max(0, Math.min(1, -rel.dot(delta) / (len * len))) : 0;
  if (rel.clone().addScaledVector(delta, nearest).lengthSq() > (570 + radius) ** 2) return Infinity;
  const right = new Vector3().crossVectors(UP, w.dir).normalize();
  const top = new Vector3().crossVectors(w.dir, right);
  const local = v => new Vector3(v.dot(right), v.dot(top), v.dot(w.dir));
  const origin = local(rel),
    travel = local(delta);
  let entry = clipHull(body, origin, travel, radius);
  if (entry === 0) return 0;
  const stroke = Math.sin((w.age + (w.phase === 'cloud' ? CRUISE : 0)) * 0.85);
  const animatedHit = (pieces, pivot, axis, angle) => {
    const start = origin.clone().sub(pivot).applyAxisAngle(axis, -angle).add(pivot);
    const line = travel.clone().applyAxisAngle(axis, -angle);
    return clipHull(pieces, start, line, radius);
  };
  entry = Math.min(entry, animatedHit(flukes, new Vector3(0, 12, -354), new Vector3(1, 0, 0), stroke * 0.11));
  for (const { side, pieces } of pectorals) {
    entry = Math.min(
      entry,
      animatedHit(pieces, new Vector3(side * 96, -20, 96), new Vector3(0, 0, 1), -side * (0.075 + 0.065 * stroke)),
    );
  }
  return entry === Infinity ? Infinity : len * entry;
}
function clipHull(pieces, origin, travel, radius) {
  let best = Infinity;
  for (const piece of pieces) {
    let enter = 0,
      leave = Math.min(1, best);
    for (const [a, b, c, d, normal] of piece) {
      const gap = d + radius * normal - (a * origin.z + b * origin.x + c * origin.y),
        rate = a * travel.z + b * travel.x + c * travel.y;
      if (Math.abs(rate) < 1e-9) {
        if (gap < 0) {
          leave = -1;
          break;
        }
      } else if (rate > 0) leave = Math.min(leave, gap / rate);
      else enter = Math.max(enter, gap / rate);
      if (enter > leave) break;
    }
    if (enter <= leave) best = Math.min(best, enter);
  }
  return best;
}
function whaleContact(match, ship, from, to, radius = 0) {
  if (!ship?.human || !ship.alive || !Number.isFinite(whaleHitDistance(match, from, to, radius))) return false;
  const w = match.whale;
  w.provokedBy = ship;
  w.spawnN = ship.spawnN;
  w.phase = 'chase';
  w.age = 0;
  return true;
}

function pursue(w, ship, dt) {
  const mouth = w.p.clone().addScaledVector(w.dir, MOUTH);
  const towards = ship.pos.clone().sub(mouth);
  const distance = towards.length();
  const reach = 30 + (ship.r || 0);
  if (distance <= reach) return true;
  towards.multiplyScalar(1 / distance);
  // Turn around the snout; even a ship that bumped the trailing fluke must
  // actually reach the mouth before it dies. Quaternion rotation also handles
  // a target directly astern without choosing the zero vector.
  const rotation = new Quaternion().setFromUnitVectors(w.dir, towards);
  const turn = new Quaternion().rotateTowards(rotation, dt * 2.4);
  w.dir.applyQuaternion(turn).normalize();
  const aligned = Math.max(0, w.dir.dot(towards));
  const speed = Math.max(400, (ship.st?.spd || 0) * 3.3);
  const advance = Math.min(distance, speed * aligned * aligned * dt);
  mouth.addScaledVector(w.dir, advance);
  w.p.copy(mouth).addScaledVector(w.dir, -MOUTH);
  return mouth.distanceToSquared(ship.pos) <= reach * reach;
}
function stepWhale(match, now, dt, onSwallow) {
  if (match.sector !== 'hub') return;
  // Initialize to the next future visit on process startup. A restart cannot
  // replay a pass already eaten or missed, and idle Hub ticks keep real time.
  match.nextWhaleAt ??= nextWhaleAt(now);
  if (now >= match.nextWhaleAt) {
    const due = match.nextWhaleAt;
    match.nextWhaleAt = nextWhaleAt(now + 1);
    const elapsed = (now - due) / 1000;
    if (!match.whale && elapsed < CRUISE) startWhale(match, due, elapsed);
  }
  const w = match.whale;
  if (!w) return;
  w.age += dt;
  switch (w.phase) {
    case 'cruise':
      w.p.addScaledVector(w.dir, CRAWL * dt);
      if (w.age >= CRUISE) {
        w.phase = 'cloud';
        w.age -= CRUISE;
      }
      break;
    case 'cloud':
      w.p.addScaledVector(w.dir, CRAWL * dt);
      if (w.age >= CLOUD) match.whale = null;
      break;
    case 'chase': {
      const ship = w.provokedBy;
      if (!ship.alive || !ship.human || !match.ships.includes(ship) || ship.spawnN !== w.spawnN) {
        w.phase = 'cloud';
        w.age = 0;
        w.provokedBy = null;
        w.cloud.copy(w.p).addScaledVector(w.dir, CLOUD * CRAWL);
      } else if (w.age >= 0.7 && pursue(w, ship, dt)) {
        w.phase = 'swallowed';
        w.age = 0;
        w.portal = w.p.clone().addScaledVector(w.dir, 720);
        onSwallow(ship);
      }
      break;
    }
    case 'swallowed':
      w.p.addScaledVector(w.dir, 12 * dt);
      if (w.age >= 2) {
        w.phase = 'wormhole';
        w.age -= 2;
      }
      break;
    case 'wormhole':
      w.p.addScaledVector(w.dir, 350 * dt);
      if (w.age >= 4) match.whale = null;
      break;
  }
}
function whaleSnapshot(match) {
  const w = match.whale;
  if (!w || match.sector !== 'hub') return null;
  return {
    id: w.id,
    phase: w.phase,
    age: Math.round(w.age * 100) / 100,
    p: w.p.toArray(),
    dir: w.dir.toArray(),
    target: w.provokedBy?.id ?? null,
    cloud: w.cloud.toArray(),
    portal: w.portal?.toArray() ?? null,
  };
}
module.exports = { nextWhaleAt, startWhale, stepWhale, whaleSnapshot, whaleContact, whaleHitDistance };
