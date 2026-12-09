// counts new-hull events and world objects in a practice match (the pilot just sits there)
const WebSocket = require('ws');
const TOK = 'ab'.repeat(24);
const ws = new WebSocket(process.env.URL || 'ws://localhost:8099/ws');
const C = {},
  O = {};
let snaps = 0;
const add = (m, k) => (m[k] = (m[k] || 0) + 1);
ws.on('open', () => {
  ws.send(JSON.stringify({ t: 'hello', token: TOK, callsign: 'HullTest' }));
  setTimeout(() => ws.send(JSON.stringify({ t: 'practice', mode: process.env.MODE || 'dom' })), 300);
});
ws.on('message', d => {
  const m = JSON.parse(d);
  if (m.t === 'e') for (const e of m.e) add(C, e[0]);
  if (m.t === 's') {
    snaps++;
    for (const o of m.ob || []) add(O, o[0]);
  }
});
setTimeout(
  () => {
    console.log(JSON.stringify({ ev: C, ob: O, snaps }));
    process.exit(0);
  },
  (+process.argv[2] || 50) * 1000,
);
