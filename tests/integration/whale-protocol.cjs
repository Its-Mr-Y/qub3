const assert = require('node:assert/strict');
const T = require('three');
const S = require('./shared.js')(T);
const { whaleHitDistance } = require('./hub-whale.js');
const { startFixture, until, sleep, pose, place } = require('./whale-fixture.cjs');

async function main(f) {
  const miner = await f.join(0);
  miner.send({ t: 'worldtest', action: 'whale' });
  await until(() => miner.whale?.phase === 'cruise', 'scheduled visitor');
  const observer = await f.join(2);
  assert.equal(observer.matches[0].whale.id, miner.whale.id, 'late arrival sees the existing whale');
  assert.equal(observer.matches[0].whale.phase, 'cruise');
  const angler = await f.join(1);
  const spectatorId = observer.id;
  const safe = new T.Vector3(0, 1050, 600);

  async function finish(victim, setup) {
    const id = victim.id,
      joins = victim.matches.length;
    const first = observer.history.length,
      event = observer.events.length;
    await setup();
    const phases = () => observer.history.slice(first);
    await until(() => phases().some(w => w?.phase === 'chase' && w.target === id), 'chase of the provoking pilot');
    victim.fire = false;
    await until(() => observer.events.slice(event).some(e => e[0] === 'k' && e[2] === id), 'normal sector kill');
    await until(() => phases().some(w => w?.phase === 'wormhole'), 'wormhole after the swallow');
    await until(() => observer.whale === null, 'wormhole departure');
    await until(() => victim.matches.length > joins && victim.id !== id, 'fresh pilot ship after respawn');
    assert.equal(victim.matches.at(-1).mode, 'hub');
    assert.deepEqual(
      observer.events
        .slice(event)
        .filter(e => e[0] === 'k')
        .map(e => e[2]),
      [id],
    );
    assert.equal(observer.id, spectatorId);
    assert.equal(observer.snap.s.find(row => row[0] === spectatorId)[13] & 1, 1);
    assert.ok(phases().some(w => w?.phase === 'swallowed'));
    assert.ok(
      phases()
        .filter(w => w?.phase === 'chase')
        .every(w => w.target === id),
    );
    return phases().find(w => w?.phase === 'chase');
  }
  async function next() {
    observer.send({ t: 'worldtest', action: 'whale' });
    await until(() => observer.whale?.phase === 'cruise', 'next test pass');
    return pose(observer.whale);
  }
  let route = pose(observer.whale);
  const sidePosition = (v, distance) => v.p.clone().addScaledVector(v.side, distance);

  // The laser reaches 170 m. Start beyond the body surface and point away first.
  const beamPos = sidePosition(route, 225);
  place(miner, beamPos, route.side);
  miner.fire = true;
  await sleep(320);
  assert.equal(observer.whale.phase, 'cruise', 'missed laser leaves whale calm');
  miner.fire = false;
  await finish(miner, async () => {
    place(miner, beamPos, route.side.clone().negate());
    miner.fire = true;
  });
  console.log('PASS laser contact, shared target, wormhole, bystander safety and ordinary Hub respawn');

  route = await next();
  await finish(angler, async () => {
    // The bow of the fighter is outside the whale. Its 132 m cast ends inside the flank.
    place(angler, sidePosition(route, 210), route.side.clone().negate());
    await sleep(110);
    assert.equal(observer.whale.phase, 'cruise', 'angler is clear of the hull before the cast');
    angler.fire = true;
  });
  console.log('PASS an actual Hub hook cast provokes the whale');

  route = await next();
  let hull, hook, chain;
  const hit = await finish(angler, async () => {
    // Cross the path just ahead of the moving nose. The whale reaches the middle of the paid-out
    // line while its owner and bobber are still displaced 66 m to either side of the narrow nose.
    const pos = route.p.clone().addScaledVector(route.dir, 533).addScaledVector(route.side, -66);
    place(angler, pos, route.side);
    await sleep(100);
    angler.fire = true;
    await until(() => angler.line?.ph === 'wait', 'fully cast fishing line');
    angler.fire = false;
    assert.equal(observer.whale.phase, 'cruise', 'stationary hook and owner both clear the whale when cast');
    assert.ok(angler.line.line.length >= 2);
    assert.ok(new T.Vector3(...angler.line.b).distanceTo(pos) > 120, 'full line spans the approach');
    hull = new T.Vector3(...angler.pos);
    hook = new T.Vector3(...angler.line.b);
    chain = angler.line.line.map(point => new T.Vector3(...point));
  });
  // During the initial angry tell the whale holds the exact contact pose. Recheck each contact
  // volume there: an implementation that misses the chain and later hits either endpoint fails.
  const contact = { sector: 'hub', whale: { ...hit, ...pose(hit), phase: 'cruise' } };
  assert.equal(whaleHitDistance(contact, hull, hull, S.HULLS.fighter.r), Infinity);
  assert.equal(whaleHitDistance(contact, hook, hook, S.FISH_HOOK_RADIUS), Infinity);
  assert.ok(
    chain.some((p, i) => i && Number.isFinite(whaleHitDistance(contact, chain[i - 1], p, S.FISH_CHAIN_RADIUS))),
  );
  console.log('PASS advancing whale touches the middle of an existing chain');

  route = await next();
  await finish(miner, async () => {
    place(miner, route.p.clone().addScaledVector(route.dir, -150), route.dir);
  });
  console.log('PASS hull impact alone provokes and kills the touching ship');

  route = await next();
  const kills = observer.events.filter(e => e[0] === 'k').length;
  const first = observer.history.length;
  place(miner, safe, route.dir);
  place(angler, safe.clone().add(new T.Vector3(80, 0, 0)), route.dir);
  observer.send({ t: 'worldtest', action: 'whale-cloud' });
  await until(() => observer.history.slice(first).some(w => w?.phase === 'cloud'), 'undisturbed passage into gas');
  await until(() => observer.whale === null, 'empty sector after the cloud', 24000);
  assert.equal(observer.events.filter(e => e[0] === 'k').length, kills);
  assert.ok(observer.history.slice(first).every(w => !w || ['cruise', 'cloud'].includes(w.phase)));
  console.log('PASS undisturbed cloud departure leaves every pilot alive');

  route = await next();
  place(miner, sidePosition(route, 225), route.side.clone().negate());
  miner.fire = true;
  await until(() => observer.whale?.phase === 'chase' && observer.whale.target === miner.id, 'disconnect setup');
  miner.ws.close();
  await until(() => observer.whale?.phase === 'cloud', 'abandoned chase');
  assert.equal(observer.whale.target, null, 'departure clears the missing pilot');
  assert.equal(observer.events.filter(e => e[0] === 'k').length, kills);
  assert.equal(observer.snap.s.find(row => row[0] === angler.id)[13] & 1, 1);
  assert.doesNotMatch(f.log, /handler error|match step error/);
  console.log('PASS disconnecting offender leaves spectators and other pilots alive');
}

(async () => {
  const fixture = await startFixture('whale-protocol', 8410);
  try {
    await main(fixture);
  } finally {
    await fixture.close();
  }
})().catch(error => {
  console.error(error);
  process.exitCode = 1;
});
