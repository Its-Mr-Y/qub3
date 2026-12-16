'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const root = fs.existsSync(path.join(__dirname, '../server.js')) ? path.resolve(__dirname, '..') : __dirname;
const N = require(path.join(root, 'native-protocol.cjs'));
const BIO = require(path.join(root, 'mmo/bio.js'));
const S = { FISH_KEYS: [], levelOf: () => 1 };
const protocol = N.negotiate({ name: N.NAME, major: 1, minor: 13 }, true).protocol;
const server = fs.readFileSync(path.join(root, 'server.js'), 'utf8');
const start = server.indexOf('function send(c, o) {');
const end = server.indexOf('\nconst num =', start);
assert(start >= 0 && end > start);
const makeSend = new Function('NATIVE', 'wsSend', 'chatAllowed', server.slice(start, end) + '\nreturn send;');
const publish = (frame, native = protocol) => {
  let wire;
  makeSend(
    N,
    (_ws, bytes) => {
      wire = bytes;
    },
    () => true,
  )({ native, ws: {}, cid: 17 }, frame);
  return JSON.parse(wire);
};
for (const state of ['missing', 'inactive', 'expired', 'active']) {
  test('real native send handles ' + state + ' ration without changing other data', () => {
    const now = Date.now();
    const p = { bio: { seeded: true }, skills: {}, vault: {}, cargo: {} };
    if (state === 'inactive') p.bio.buff = null;
    if (state === 'expired' || state === 'active')
      p.bio.buff = {
        id: 'food_cryo_broth',
        name: 'Cryomoss Bastion Broth',
        stat: 'def',
        mult: 1.12,
        label: '+12% Max Hull & Shield',
        expiresAt: now + (state === 'active' ? 60000 : -1),
      };
    const snapshot = BIO.buildBioSnapshot(p, S, now),
      original = JSON.stringify(snapshot);
    const expected = { ...snapshot, cid: 17 };
    if (state !== 'active') delete expected.buff;
    assert.deepEqual(publish(snapshot), expected);
    assert.equal(JSON.stringify(snapshot), original, 'publication does not mutate shared frame');
    assert.deepEqual(publish(snapshot, null), { ...snapshot, cid: 17 }, 'browser data is unchanged');
    if (state === 'active') assert.deepEqual(publish(snapshot).buff, snapshot.buff);
    else assert.equal(Object.hasOwn(publish(snapshot), 'buff'), false);
  });
}
test('non-bio, active and absent-buff frames remain untouched; every native minor is protected', () => {
  for (const frame of [
    { t: 'bio_state', ok: false, note: 'Slow down a moment.' },
    { t: 'bio_state', buff: { name: 'Active', remSec: 25 } },
    { t: 'other', buff: null },
  ])
    assert.equal(N.bioPublication(protocol, frame), frame);
  for (let minor = 0; minor <= N.MINOR; minor++) {
    const p = N.negotiate({ name: N.NAME, major: 1, minor }, true).protocol;
    assert.deepEqual(N.bioPublication(p, { t: 'bio_state', buff: null, stock: { x: 1 } }), {
      t: 'bio_state',
      stock: { x: 1 },
    });
  }
});
