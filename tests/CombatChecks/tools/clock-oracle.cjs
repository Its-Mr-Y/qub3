'use strict';
// Execute the browser's extracted onSnap clock assignments, srvNow and rt/round expressions.
const fs = require('node:fs'),
  path = require('node:path'),
  vm = require('node:vm'),
  assert = require('node:assert/strict');
const repo = process.env.QUB3_SOURCE || path.resolve(__dirname, '../../..');
const text = fs.readFileSync(path.join(repo, 'public/_partB.js'), 'utf8');
function between(start, end) {
  const a = text.indexOf(start);
  assert(a >= 0, start);
  const b = text.indexOf(end, a + start.length);
  assert(b > a, end);
  return text.slice(a, b);
}
const off = between('  const off = m.ts - Date.now();', '  syncWhaleView(m.whale);');
const smoothing = between('  if (N.off === null || off > N.off) N.off = off;', '  const wasLoadout =');
const serverNow = between('function srvNow() {', 'function onTur(');
const rt = between('  const rt = srvNow() - 130;', '  for (const s of G.ships) {');
const round = between('          cmd.push(fb, Math.round(rt),', ' q4(a.x)');
assert(round.includes('Math.round(rt)'));
const ctx = { N: { off: null }, Date: { now: () => ctx.wall }, Math };
vm.createContext(ctx);
vm.runInContext(serverNow, ctx);
const observe = vm.runInContext('(function(m){' + off + smoothing + '})', ctx);
const shot = vm.runInContext(
  '(function(){' + rt + 'return ' + round.slice(round.indexOf('Math.round(rt)'), round.indexOf('),') + 1) + ';})',
  ctx,
);
const trace = [
  { wall: 100000, local: 10, ts: null },
  { wall: 100015, local: 10.015, ts: 200000 },
  { wall: 100050, local: 10.05, ts: 199990 },
  { wall: 100080, local: 10.08, ts: 200090 },
  { wall: 100115, local: 10.115, ts: 200030 },
  { wall: 100145, local: 10.145, ts: 200065 },
  { wall: 100170, local: 10.17, ts: null },
  { wall: 100210, local: 10.21, ts: 200120 },
];
const rows = trace.map(x => {
  ctx.wall = x.wall;
  if (x.ts !== null) observe({ ts: x.ts });
  return { ...x, shot: shot(), offset: ctx.N.off };
});
ctx.N.off = null;
ctx.wall = 101000;
const resetShot = shot();
const data = { source: 'public/_partB.js onSnap/srvNow/frame cmd expressions (executed)', rows, resetShot };
const file = path.join(__dirname, '../clock-oracle.json');
if (process.argv.includes('--write')) {
  fs.writeFileSync(file, JSON.stringify(data, null, 2) + '\n');
  console.log('WROTE explicit clock fixture');
} else {
  assert.deepEqual(data, JSON.parse(fs.readFileSync(file, 'utf8')));
  console.log('PASS immutable browser clock oracle ' + rows.length + ' frames');
}
