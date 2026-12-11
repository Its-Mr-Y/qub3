// Staged by test-support/run.cjs; all pilots and saves in this suite are disposable.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const { once } = require('node:events');
const WebSocket = require('ws');
const S = require('./shared')(require('three'));
const pilotToken = 'abc1'.repeat(12),
  loadedToken = 'abc2'.repeat(12);
const racks = { hold: 'racks', winch: 'port' };
if (process.argv[2] === '--seed') {
  const pilot = {
    callsign: 'Mounts',
    named: true,
    tutDone: true,
    matches: 1,
    rating: 1100,
    credits: 0,
    lo: { hull: 'fighter' },
    owned: { hull: ['fighter', 'frigate'], wep: ['laser'], shd: ['adaptive'] },
    fit: { mod: 'sboost1' },
    fitMoved: 1,
  };
  const loaded = {
    ...pilot,
    callsign: 'Loaded',
    cargo: { ferrite: 115 },
    mounts: { fighter: racks },
    loc: { s: 'hub', p: [400, 250, 100] },
  };
  fs.writeFileSync(process.argv[3], JSON.stringify({ players: { [pilotToken]: pilot, [loadedToken]: loaded } }));
  process.exit(0);
}

const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));
const peers = [];
async function peer(token) {
  const socket = new WebSocket(process.env.URL),
    messages = [];
  peers.push(socket);
  socket.on('message', raw => messages.push(JSON.parse(raw)));
  async function request(packet, check) {
    const from = messages.length;
    socket.send(JSON.stringify(packet));
    for (const deadline = Date.now() + 6000; Date.now() < deadline;) {
      const match = messages.slice(from).find(check);
      if (match) return match;
      await sleep(20);
    }
    throw Error('Timed out after ' + JSON.stringify(packet));
  }
  await once(socket, 'open');
  const welcome = await request({ t: 'hello', token }, m => m.t === 'welcome');
  return { request, profile: welcome.prof };
}
async function main() {
  const a = await peer(pilotToken);
  assert.deepEqual(a.profile.mounts, {});
  const hub = await a.request({ t: 'sector' }, m => m.t === 'match' && m.mode === 'hub');
  assert.deepEqual(hub.ships.find(s => s.id === hub.you).mount, S.DEFAULT_MOUNT);
  await require('./dock-pilot.cjs').parkProtocol(a.request);
  const invalid = await a.request({ t: 'mount', hold: 'unknown', winch: 'port' }, m => m.t === 'note');
  assert.match(invalid.msg, /valid hold/);
  const cg = await a.request({ t: 'mount', ...racks }, m => m.t === 'cg');
  assert.deepEqual(cg.mounts.fighter, racks);
  assert.equal(cg.cap, 130);
  assert.ok(Math.abs(cg.st.sh - S.stats(S.DEFLO, {}).sh * 1.12 * 1.1) < 1e-6);
  const other = await a.request({ t: 'lo', lo: { hull: 'frigate' } }, m => m.t === 'cg');
  assert.equal(other.cap, S.CARGO.frigate);
  assert.equal(other.mounts.frigate, undefined);
  const back = await a.request({ t: 'lo', lo: { hull: 'fighter' } }, m => m.t === 'cg');
  assert.deepEqual(back.mounts.fighter, racks);
  assert.equal(back.cap, 130);
  const haven = await a.request(
    { t: 'tp', p: S.SECTORS.hub.gates.find(g => g.to === 'haven').p },
    m => m.t === 'match' && m.mode === 'haven',
  );
  assert.deepEqual(haven.ships.find(s => s.id === haven.you).mount, racks);
  const denied = await a.request({ t: 'mount', ...S.DEFAULT_MOUNT }, m => m.t === 'note' && m.msg.includes('Dock'));
  assert.match(denied.msg, /Hub/);
  const b = await peer(loadedToken);
  await b.request({ t: 'sector' }, m => m.t === 'match' && m.mode === 'hub');
  const small = await b.request({ t: 'mount', ...S.DEFAULT_MOUNT }, m => m.t === 'note');
  assert.match(small.msg, /Dock/);
  const overPad = await b.request(
    { t: 'tp', p: [0, 20, 540] },
    m => m.t === 'm' && !m.park && Math.abs(m.p[2] - 540) < 1,
  );
  assert.equal(overPad.cargoUnits, 115, 'Flying through the unloading ring keeps the cargo aboard');
  await require('./dock-pilot.cjs').parkProtocol(b.request);
  const after = await b.request({ t: 'mount', ...racks }, m => m.t === 'cg');
  assert.equal(after.used, 0);
  assert.equal(after.vault.ferrite, 115);
  await a.request({ t: 'leave' }, m => m.t === 'left');
  const arena = await a.request({ t: 'practice', mode: 'tdm' }, m => m.t === 'match' && m.mode === 'tdm');
  assert.equal(arena.ships.find(s => s.id === arena.you).mount, undefined);
  for (const deadline = Date.now() + 3500; Date.now() < deadline;) {
    const stored = JSON.parse(fs.readFileSync(process.env.QUB3_DATA)).players[pilotToken].mounts?.fighter;
    if (stored) {
      assert.deepEqual(stored, racks);
      console.log(
        'PASS legacy fit, per-hull physical mounts, capacity checks, sector authority, arena isolation and persistence',
      );
      return;
    }
    await sleep(50);
  }
  throw Error('Mount layout did not reach the save');
}
main()
  .catch(err => {
    console.error(err);
    process.exitCode = 1;
  })
  .finally(() => {
    for (const ws of peers) ws.close();
  });
