// Real input packets, authoritative motion acknowledgements and the normal Hub death/respawn route.
const assert = require('node:assert/strict');
const { startFixture, until, sleep } = require('./hub-fixture.cjs');

function stream(peer, boost, brake, count, period) {
  clearInterval(peer.timer);
  const send = () => {
    const c = Array.from({ length: count }, () => [++peer.seq, 0, 0, 0, 0, 0, 0, boost, brake ? 64 : 0]);
    peer.send({ t: 'in', sp: peer.sp, c });
  };
  send();
  peer.timer = setInterval(send, period);
}

async function run(fixture) {
  const pilots = await Promise.all([fixture.join(0), fixture.join(1), fixture.join(2)]);
  const trials = pilots.map((peer, i) => {
    const trial = {
      peer,
      id: peer.id,
      // Compare full-rate batches with low-frame-rate clients sending one command per 100 ms.
      count: i === 0 ? 3 : 1,
      period: i === 0 ? 50 : 100,
      warnings: [],
    };
    peer.ws.on('message', data => {
      const msg = JSON.parse(data);
      const now = performance.now();
      if (msg.t === 'm' && msg.ack >= trial.firstSeq && trial.killedAt === undefined) {
        trial.firstAckAt ??= now;
        if (now - trial.started >= 14500 && now - trial.started < 15000) trial.aliveNearBoundary = true;
      }
      if (msg.t === 'note' && /engine overload/i.test(msg.msg)) trial.warnings.push(now);
      if (msg.t === 'e' && msg.e.some(e => e[0] === 'k' && e[2] === trial.id)) {
        trial.killedAt = now;
        clearInterval(peer.timer);
      }
    });
    stream(peer, true, true, trial.count, trial.period);
    return trial;
  });

  // Give every pilot enough prior hold time to expose an incorrectly retained countdown.
  await sleep(2000);
  stream(pilots[0], false, true, 3, 50);
  stream(pilots[1], true, false, 1, 100);
  clearInterval(pilots[2].timer);
  await sleep(1600);

  for (const trial of trials) {
    trial.started = performance.now();
    trial.firstSeq = trial.peer.seq + 1;
    stream(trial.peer, true, true, trial.count, trial.period);
  }
  await until(() => trials.every(t => t.killedAt !== undefined), 'three overload explosions', 19000);
  await until(
    () => pilots.every(p => trials.every(t => p.events.some(e => e[0] === 'k' && e[2] === t.id))),
    'shared kill events',
  );
  for (const t of trials) {
    assert.ok(t.aliveNearBoundary, 'authoritative living ship within the final half second of the hold');
    assert.ok(t.killedAt - t.started > 15000, 'the full 15 seconds must elapse before the explosion');
    assert.ok(t.killedAt - t.firstAckAt < 16000, 'the first fresh commands past the threshold trigger the explosion');
    assert.equal(t.warnings.length, 1, 'five-second warning occurs once during a continuous hold');
    assert.ok(t.killedAt - t.warnings[0] > 4400 && t.killedAt - t.warnings[0] < 5600);
    for (const p of pilots) {
      const deaths = p.events.filter(e => e[0] === 'k' && e[2] === t.id);
      assert.equal(deaths.length, 1, 'both bystanders and the pilot receive a single ordinary kill event');
      assert.equal(deaths[0][1], 0);
      assert.equal(deaths[0].at(-1), 'overload');
    }
  }
  await until(() => trials.every(t => t.peer.matches.length === 2 && t.peer.id !== t.id), 'normal Hub respawn');
  for (const { peer, count, period } of trials) {
    assert.equal(peer.matches[1].mode, 'hub');
    stream(peer, true, true, count, period);
  }
  await sleep(1200);
  for (const { peer } of trials) {
    assert.equal(
      peer.snap.s.find(row => row[0] === peer.id)[13] & 3,
      1,
      'fresh life is alive with boost thrust suppressed',
    );
    assert.ok(!peer.events.some(e => e[0] === 'k' && e[2] === peer.id), 'previous hold does not carry over');
  }
  assert.doesNotMatch(fixture.log, /handler error|match step error/);
  console.log(
    'PASS boost/brake hold across input rates, both releases, input gap, overload warning, death and respawn',
  );
}

(async () => {
  const fixture = await startFixture('boost-brake', 8434);
  try {
    await run(fixture);
  } finally {
    await fixture.close();
  }
})().catch(error => {
  console.error(error);
  process.exitCode = 1;
});
