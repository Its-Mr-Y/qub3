// Staged by test-support/run.cjs. The real game server only sees synthetic pilots on loopback.
const fs = require('node:fs');
const path = require('node:path');
const { spawn } = require('node:child_process');
const WS = require('ws');
const T = require('three');

const tokens = ['a'.repeat(48), 'b'.repeat(48), 'c'.repeat(48)];
const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));

async function until(read, label, timeout = 12000) {
  const end = Date.now() + timeout;
  while (Date.now() < end) {
    const value = read();
    if (value) return value;
    await sleep(20);
  }
  throw Error('Timed out waiting for ' + label);
}

async function startFixture(name, port, pilots = []) {
  const out = path.resolve(__dirname, '../test-results', name);
  fs.mkdirSync(out, { recursive: true });
  const db = path.join(out, 'players.json');
  const players = Object.fromEntries(
    tokens.map((token, i) => [
      token,
      {
        callsign: ['LaserReview', 'WinchReview', 'Lookout'][i],
        picked: true,
        named: true,
        tutDone: true,
        tutOffer: false,
        lo: { hull: 'fighter' },
        owned: { hull: ['fighter'] },
        fitMoved: 1,
        fit: i === 1 ? { tool: 'rig5' } : {},
        cargo: { ferrite: 3 },
        loc: { s: 'hub', p: [0, 1150, 400 + i * 80] },
        ...pilots[i],
      },
    ]),
  );
  fs.writeFileSync(db, JSON.stringify({ players }));
  let log = '';
  const server = spawn(process.execPath, ['server.js'], {
    cwd: __dirname,
    windowsHide: true,
    env: {
      ...process.env,
      HOST: '127.0.0.1',
      PORT: String(port),
      ADMIN_PORT: String(port + 1),
      QUB3_DATA: db,
      QUB3_LEDGER: path.join(out, 'ledger.jsonl'),
      QUB3_TEST: '1',
      STUB_OPEN: '1',
      QUB3_ACCOUNTS: 'off',
      PIRATES: '0',
      RIM_HUNTERS: '0',
    },
  });
  server.stdout.on('data', data => (log += data));
  server.stderr.on('data', data => (log += data));
  const peers = [];
  async function close() {
    for (const peer of peers) {
      clearInterval(peer.timer);
      peer.ws.terminate();
    }
    if (server.exitCode === null && server.signalCode === null) {
      const ended = new Promise(resolve => server.once('exit', resolve));
      server.kill();
      await ended;
    }
    fs.writeFileSync(path.join(out, 'server.log'), log);
  }
  try {
    await until(() => log.includes('QUB3 server on'), 'fixture startup');
  } catch (e) {
    await close();
    throw e;
  }
  async function join(index) {
    const ws = new WS('ws://127.0.0.1:' + port + '/ws');
    const p = {
      ws,
      send: m => ws.send(JSON.stringify(m)),
      matches: [],
      events: [],
      history: [],
      seq: 0,
      fire: false,
      aim: [0, 0, -1],
    };
    peers.push(p);
    ws.on('message', data => {
      const m = JSON.parse(data);
      if (m.t === 'match') {
        p.matches.push(m);
        p.id = m.you;
        p.sp = m.ships.find(s => s.id === p.id).sp;
        p.whale = m.whale;
      }
      if (m.t === 's') {
        p.snap = m;
        p.whale = m.whale;
        p.history.push(m.whale);
      }
      if (m.t === 'e') p.events.push(...m.e);
      if (m.t === 'fs') p.line = m.ph ? m : null;
      if (m.t === 'm') {
        p.pos = m.p;
        p.sp = m.sp;
      }
      if (m.t === 'welcome' || m.t === 'prof') p.profile = m.prof;
    });
    await new Promise((resolve, reject) => {
      ws.once('open', resolve);
      ws.once('error', reject);
    });
    p.send({ t: 'hello', token: tokens[index] });
    await until(() => p.profile, 'pilot profile');
    p.send({ t: 'sector' });
    await until(() => p.matches.length && p.pos, 'Hub entry');
    p.timer = setInterval(() => {
      if (ws.readyState !== WS.OPEN) return;
      p.send({
        t: 'in',
        sp: p.sp,
        c: [[++p.seq, 0, 0, 0, 0, 0, 0, false, 128 | 32 | (p.fire ? 1 : 0), Date.now(), ...p.aim, ...p.aim]],
      });
    }, 1000 / 30);
    return p;
  }
  return {
    out,
    port,
    join,
    close,
    get log() {
      return log;
    },
  };
}

function pose(w) {
  const dir = new T.Vector3(...w.dir);
  return { p: new T.Vector3(...w.p), dir, side: new T.Vector3(dir.z, 0, -dir.x).normalize() };
}

function place(peer, pos, aim) {
  const q = new T.Quaternion().setFromRotationMatrix(
    new T.Matrix4().lookAt(pos, pos.clone().add(aim), new T.Vector3(0, 1, 0)),
  );
  peer.aim = aim.toArray();
  peer.send({ t: 'tp', p: pos.toArray(), q: q.toArray() });
}

module.exports = { startFixture, until, sleep, tokens, pose, place };
