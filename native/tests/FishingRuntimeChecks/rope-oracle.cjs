'use strict';
// Execute original unmodified shared.js fishMove/fishRope on controlled source-shaped scenes.
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const assert = require('node:assert/strict');
const T = require('three');
const source = fs.readFileSync(path.join(__dirname, '../../../shared.js'), 'utf8');
const S = require('../../../shared.js')(T);
const P = coords => new T.Vector3(...coords);
const cases = [
  { name: 'open', a: [0, 0, 0], b: [12, 0, 0], sphere: null },
  { name: 'sphere-between', a: [0, 0, 0], b: [12, 0, 0], sphere: { c: [6, 0, 0], r: 2 } },
  { name: 'sphere-above', a: [0, 3, 0], b: [12, 3, 0], sphere: { c: [6, 0, 0], r: 2 } },
  { name: 'parallel-offset', a: [-3, 2, -7], b: [15, 2, 9], sphere: { c: [6, 0, 1], r: 3 } },
];
const result = cases.map(test => {
  const rocks = test.sphere ? [{ c: P(test.sphere.c), r: test.sphere.r }] : [];
  const start = P(test.a),
    end = P(test.b);
  const state = {};
  const moved = S.fishMove(start, end, rocks, new Map(), [], null, false, 1.6);
  const route = S.fishRope(state, start, end, rocks, new Map(), [], null, 400, false);
  return {
    name: test.name,
    moved: moved.toArray(),
    route: route?.map(p => p.toArray()) || null,
    stored: state.rope?.map(p => p.toArray()) || null,
    length: state.ropeLength,
    blocked: !!state.ropeBlocked,
  };
});
const trace = {
  sourceSha256: crypto.createHash('sha256').update(source).digest('hex'),
  note: 'Real original S.fishMove/fishRope. Controlled zero-ship scenes; no fishTow, clock, catch, Unity renderer or full-game claim.',
  cases,
  result,
};
const fixture = path.join(__dirname, 'original-rope.json');
if (process.argv.includes('--write')) fs.writeFileSync(fixture, JSON.stringify(trace, null, 2) + '\n');
else {
  assert.deepStrictEqual(JSON.parse(fs.readFileSync(fixture)), trace);
  console.log('PASS original S.fishMove/fishRope', cases.length, 'source cases, SHA', trace.sourceSha256);
}
