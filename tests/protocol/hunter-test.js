// Black Rim hunters: one pilot with a full hold sits still in Black Rim; hunters must find it, kill it and loot the wreck.
// usage: node rim-test.js --seed /tmp/rim.json, start the server (QUB3_DATA=/tmp/rim.json, no RIM_HUNTERS), then node hunter-test.js [secs]
const WebSocket = require('ws'),
  SECS = +(process.argv[2] || 120),
  TB = 'b'.repeat(47) + '2';
const ws = new WebSocket(process.env.URL || 'ws://localhost:8099/ws'),
  send = o => ws.send(JSON.stringify(o));
let you = 0,
  sp = 0,
  seq = 0,
  names = {},
  T0 = Date.now();
const st = { hunters: new Set(), dmgTaken: 0, deaths: 0, wrecks: 0, looted: 0, notes: [] };
const log = (...a) => console.log(((Date.now() - T0) / 1000).toFixed(0).padStart(4), ...a);
ws.on('open', () => {
  send({ t: 'hello', token: TB });
  setTimeout(() => send({ t: 'sector' }), 300);
});
ws.on('message', d => {
  const m = JSON.parse(d);
  if (m.t === 'match') {
    you = m.you;
    for (const s of m.ships) {
      names[s.id] = s.name;
      if (!s.human) st.hunters.add(s.name);
    }
    log(
      'in',
      m.mode,
      'with',
      m.ships.length - 1,
      'other ships:',
      m.ships
        .filter(s => s.id !== you)
        .map(s => s.name + '/' + s.lo.hull)
        .join(', '),
    );
  }
  if (m.t === 'm') sp = m.sp;
  if (m.t === 'chat') {
    (st.radio = st.radio || []).push(m.from + ': ' + m.msg);
    log('radio:', m.from + (m.bot ? ' (bot)' : ''), '-', m.msg);
  }
  if (m.t === 'note') {
    st.notes.push(m.msg);
    log('note:', m.msg);
  }
  if (m.t === 'e')
    for (const e of m.e) {
      if (e[0] === 'add') {
        names[e[1].id] = e[1].name;
        if (!e[1].human) st.hunters.add(e[1].name);
      }
      if (e[0] === 'k') {
        log('kill:', names[e[1]] || '-', '->', names[e[2]]);
        if (e[2] === you) st.deaths++;
      }
      if (e[0] === 'wk') {
        st.wrecks++;
        log('wreck', e[1], 'items', e[5]);
      }
      if (e[0] === 'wr') {
        st.looted++;
        log('wreck gone', e[1]);
      }
    }
});
setInterval(() => {
  if (ws.readyState === 1 && sp) send({ t: 'in', sp, c: [[++seq, 0, 0, 0, 0, 0, 0, false]] });
}, 1000 / 30);
setTimeout(() => {
  console.log(
    JSON.stringify({
      radio: st.radio || [],
      hunters: [...st.hunters],
      deaths: st.deaths,
      wrecks: st.wrecks,
      wrecksGone: st.looted,
    }),
  );
  process.exit(0);
}, SECS * 1000);
