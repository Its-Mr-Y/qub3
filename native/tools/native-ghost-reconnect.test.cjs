'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const source = fs.readFileSync(path.join(__dirname, '../../server.js'), 'utf8');
const start = source.indexOf('    const g = this.ffa && this.ships.find(');
const end = source.indexOf('    const initTeam = Number.isInteger(teamOverride)', start);
assert.ok(start >= 0 && end > start, 'real Match.enter ghost reclaim source must exist');
const branch = source.slice(start, end);
function reclaim(code, native) {
  const profile = { credits: 451, vault: { ore: 3 }, cargo: { scrap: 2 }, xp: 42 };
  const saved = JSON.stringify(profile);
  const ship = {
    tok: 'synthetic',
    alive: true,
    id: 12,
    name: 'Synthetic',
    ghost: 9,
    human: null,
    livery: '',
    inQ: [[93]],
    inLast: 93,
    inBud: 0.2,
    ack: 93,
    spawnN: 5,
    pos: [1, 2, 3],
    vel: [4, 5, 6],
    quat: [0, 0, 0, 1],
  };
  const c = { tok: 'synthetic', native, prof: profile };
  const match = {
    ffa: true,
    ships: [ship],
    ev: [],
    sector: 'rim',
    sendStart(client) {
      this.startAck = client.ship.ack;
    },
    cargo() {},
    note() {},
  };
  const run = vm.runInNewContext('(function(c){' + code + '})', { pilotLivery: () => '', log() {} });
  run.call(match, c);
  assert.equal(c.ship, ship);
  assert.equal(c.match, match);
  assert.equal(ship.human, c);
  assert.equal(ship.spawnN, 5);
  assert.equal(ship.alive, true);
  assert.deepEqual(ship.pos, [1, 2, 3]);
  assert.deepEqual(ship.vel, [4, 5, 6]);
  assert.deepEqual(ship.quat, [0, 0, 0, 1]);
  assert.equal(ship.inLast, 0);
  assert.equal(ship.inQ.length, 0);
  assert.equal(ship.inBud, 0);
  assert.equal(JSON.stringify(profile), saved);
  return match.startAck;
}
test('native ghost reclaim resets ACK before match admission without replacing ship or profile', () => {
  for (const minor of [0, 1, 2, 3]) assert.equal(reclaim(branch, { minor }), 0);
});
test('browser ghost acknowledgement remains unchanged', () => {
  assert.equal(reclaim(branch, null), 93);
});
test('negative control reproduces the old future-ACK reconnect stall', () => {
  const old = branch.replace('if (c.native) g.ack = 0;', '');
  assert.notEqual(old, branch);
  assert.equal(reclaim(old, { minor: 3 }), 93);
});
