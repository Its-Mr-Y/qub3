'use strict';
// Offline original-server operation admission. No socket or account fixture.
const assert = require('node:assert/strict');
const protocol = require('../../native-protocol.cjs');
for (let i = 0; i <= 13; i++) {
  const p = protocol.negotiate({ name: 'qub3-native', major: 1, minor: i }, true).protocol;
  assert.equal(protocol.allows(p, 'pname'), i >= 2, `minor ${i} naming`);
  assert.equal(protocol.allows({ ...p, features: p.features.filter(x => x !== 'account-cookie') }, 'pname'), false);
  assert.equal(protocol.allows({ ...p, features: p.features.filter(x => x !== 'account-naming') }, 'pname'), false);
  assert.equal(protocol.allows(p, 'password'), false, 'HTTP password is not a native socket op');
  assert.equal(protocol.allows(p, 'madeup'), false, 'no broad allowlist');
}
assert.equal(protocol.allows(null, 'pname'), false, 'legacy unauthenticated denied');
const latest = protocol.negotiate({ name: 'qub3-native', major: 1, minor: 14 }, true).protocol;
assert.equal(latest.minor, 13, 'future minor still negotiates current cap');
console.log('PASS native account-naming feature admission only authenticated 1.2..1.13');
