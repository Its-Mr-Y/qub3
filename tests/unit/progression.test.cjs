const test = require('node:test'),
  assert = require('node:assert/strict'),
  S = require('./shared.js')(require('three')),
  P = require('./progression.js')(S);
function player() {
  const p = { owned: { hull: ['fighter'] } };
  P.normalize(p);
  return p;
}
test('legacy pilots get independent solo stats and bounded project state', () => {
  const p = player();
  assert.equal(p.solo.rating, 1000);
  assert.equal(P.status(p).done, false);
  p.project.count.fish = Infinity;
  p.project.selected = 'constructor';
  P.normalize(p);
  assert.equal(p.project.count.fish, 0);
  assert.equal(p.project.selected, null);
});
test('all routes complete independently; selection does not discard progress', () => {
  for (const [key, d] of Object.entries(S.PROJECTS)) {
    const p = player();
    for (const [k, n] of Object.entries(d.needs)) P.event(p, k, n);
    assert.equal(P.complete(p, key), true);
    p.project.selected = 'arena';
    P.normalize(p);
    assert.equal(P.complete(p, key), true);
  }
});
test('one earned license, no cash conversion or repeated claims', () => {
  const p = player();
  assert.equal(
    P.claim(p, 'frigate', () => {}),
    false,
  );
  for (const [k, n] of Object.entries(S.PROJECTS.collector.needs)) P.event(p, k, n);
  let writes = 0;
  assert.equal(
    P.claim(p, 'interceptor', () => writes++),
    true,
  );
  assert.equal(
    P.claim(p, 'frigate', () => writes++),
    false,
  );
  assert.equal(writes, 1);
  assert.deepEqual(p.owned.hull, ['fighter', 'interceptor']);
  P.normalize(p);
  assert.equal(P.status(p).done, true);
});
test('failed durable save restores ownership and allows retry', () => {
  const p = player();
  P.event(p, 'arena', 2);
  assert.throws(() =>
    P.claim(p, 'frigate', () => {
      throw Error('disk full');
    }),
  );
  assert.deepEqual(p.owned.hull, ['fighter']);
  assert.equal(p.project.claim, null);
  assert.equal(
    P.claim(p, 'frigate', () => {}),
    true,
  );
});
test('existing owners cannot claim duplicate hulls or both licenses', () => {
  const p = player();
  p.owned.hull.push('frigate');
  P.event(p, 'arena', 2);
  assert.equal(
    P.claim(p, 'frigate', () => {}),
    false,
  );
  assert.equal(
    P.claim(p, 'interceptor', () => {}),
    true,
  );
  assert.equal(P.status(p).done, true);
});
