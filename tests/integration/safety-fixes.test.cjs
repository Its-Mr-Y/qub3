// Checks for the two December 9 safety fixes: the per-tick cap on new fishing-line detours, and safe saves.
// Run through test-support/run.cjs --suite=save-safety (uses available localhost ports and a temp folder).
'use strict';
const test = require('node:test'),
  assert = require('node:assert/strict'),
  fs = require('node:fs'),
  os = require('node:os'),
  path = require('node:path'),
  net = require('node:net'),
  { spawn } = require('node:child_process');
const T = require('three'),
  S = require('./shared.js')(T);
const v = (x = 0, y = 0, z = 0) => new T.Vector3(x, y, z);
const spin = ms => {
  const t = performance.now();
  while (performance.now() - t < ms) {}
};

test('rope cap: over budget, a new detour is deferred and the line keeps its last path', () => {
  const ship = { id: 2, pos: v(), pp: v(), r: 4, alive: true };
  S.fishRopeStats(true);
  S.fishRopeTick(0.001, 10);
  spin(2);
  const F = {};
  assert.ok(S.fishRope(F, v(-14), v(14), [], null, [ship]), 'a deferred line is not blocked');
  assert.equal(F.rope.length, 2, 'no prior path, so it waits as a straight line');
  assert.equal(F.ropeStale, true);
  assert.equal(S.fishRopeStats().deferred, 1);
  assert.equal(S.fishRopeStats().routed, 0);
  S.fishRopeTick(0);
  assert.ok(S.fishRope(F, v(-14), v(14), [], null, [ship]));
  assert.ok(F.rope.length > 2, 'routes once the cap is lifted');
  assert.equal(F.ropeStale, false);
  assert.equal(F.ropeWait, 0);
  const bends = F.rope.length;
  // The ship moves so the line needs a new detour; with the cap spent the existing bends are kept with the new ends.
  S.fishRopeTick(0.001, 10);
  spin(2);
  ship.pp.copy(ship.pos);
  ship.pos.set(0, 0, 30);
  const far = { id: 3, pos: v(0, 0.5, 0), pp: v(0, 0.5, 0), r: 4, alive: true };
  assert.ok(S.fishRope(F, v(-15), v(15), [], null, [far]));
  if (F.ropeStale) {
    assert.equal(F.rope.length, bends, 'kept the last path');
    assert.ok(F.rope[0].equals(v(-15)) && F.rope[F.rope.length - 1].equals(v(15)), 'ends follow the ship and hook');
  }
  S.fishRopeTick(0);
});

test('rope cap: a line that waited longer than the starve time routes anyway', () => {
  const ship = { id: 2, pos: v(), pp: v(), r: 4, alive: true },
    F = {};
  S.fishRopeStats(true);
  S.fishRopeTick(0.001, 0.003);
  spin(2);
  S.fishRope(F, v(-14), v(14), [], null, [ship]);
  assert.equal(F.ropeStale, true);
  spin(5);
  assert.ok(S.fishRope(F, v(-14), v(14), [], null, [ship]));
  assert.equal(F.ropeStale, false);
  assert.ok(F.rope.length > 2);
  assert.equal(S.fishRopeStats().forced, 1);
  S.fishRopeTick(0);
});

test('rope cap: no cap set means no change (the client never sets one)', () => {
  const ship = { id: 2, pos: v(), pp: v(), r: 4, alive: true },
    F = {};
  S.fishRopeTick(0);
  spin(2);
  assert.ok(S.fishRope(F, v(-14), v(14), [], null, [ship]));
  assert.ok(F.rope.length > 2);
  assert.notEqual(F.ropeStale, true);
});

// ---- saves: start the real server against a temp data file
const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-safety-'));
const freePort = () =>
  new Promise((resolve, reject) => {
    const server = net.createServer();
    server.once('error', reject);
    server.listen(0, '127.0.0.1', () => {
      const port = server.address().port;
      server.close(() => resolve(port));
    });
  });
async function run(data, extra = {}, onUp, inject = '') {
  // Each subprocess gets fresh ports: Windows can retain a just-exited listener's address.
  const port = await freePort();
  let adminPort = await freePort();
  while (adminPort === port) adminPort = await freePort();
  return new Promise((res, reject) => {
    const env = {
      ...process.env,
      HOST: '127.0.0.1',
      PORT: String(port),
      ADMIN_PORT: String(adminPort),
      QUB3_DATA: data,
      QUB3_LEDGER: path.join(dir, 'ledger.jsonl'),
      QUB3_SMTP_HOST: '',
      QUB3_SMTP_USER: '',
      QUB3_SMTP_PASS: '',
      ...extra,
    };
    const code = onUp
      ? `require('./server.js');setTimeout(()=>process.emit('SIGTERM'),2500)`
      : `require('./server.js');setTimeout(()=>process.exit(7),2500)`;
    const p = spawn(process.execPath, ['-e', inject + code], { cwd: __dirname, env, windowsHide: true });
    let out = '';
    p.stdout.on('data', d => (out += d));
    p.stderr.on('data', d => (out += d));
    p.once('error', reject);
    p.on('close', c => res({ code: c, out }));
  });
}
const pilots = {
  players: { tokA: { name: 'Ace', credits: 500 }, tokB: { name: 'Bee', credits: 20 } },
  bots: null,
  steam: {},
  bans: {},
};

test('saves: a save that will not parse stops the server and is left untouched', async () => {
  const f = path.join(dir, 'bad.json'),
    bad = '{"players":{"tokA":{"name":"Ace"';
  fs.writeFileSync(f, bad);
  const r = await run(f);
  assert.equal(r.code, 1, r.out);
  assert.match(r.out, /Refusing to start/);
  assert.equal(fs.readFileSync(f, 'utf8'), bad, 'file not overwritten');
  assert.equal(fs.readFileSync(f + '.corrupt', 'utf8'), bad, 'copy kept aside');
});

test('saves: an empty (truncated) save also stops the server', async () => {
  const f = path.join(dir, 'empty.json');
  fs.writeFileSync(f, '');
  const r = await run(f);
  assert.equal(r.code, 1, r.out);
  assert.equal(fs.readFileSync(f, 'utf8'), '');
});

test('saves: QUB3_ALLOW_FRESH=1 lets an operator start empty on purpose', async () => {
  const f = path.join(dir, 'fresh.json');
  fs.writeFileSync(f, 'garbage');
  const r = await run(f, { QUB3_ALLOW_FRESH: '1' });
  assert.equal(r.code, 7, r.out);
});

test('saves: a missing file still starts fresh', async () => {
  const r = await run(path.join(dir, 'none', 'qub3.json'));
  assert.equal(r.code, 7, r.out);
});

test('saves: SIGTERM writes through temp+rename, keeps pilots and the previous save', async () => {
  const f = path.join(dir, 'good.json');
  fs.writeFileSync(f, JSON.stringify(pilots));
  const r = await run(f, {}, true);
  assert.equal(r.code, 0, r.out);
  const d = JSON.parse(fs.readFileSync(f, 'utf8'));
  assert.ok(d.players.tokA && d.players.tokB, 'both pilots kept');
  assert.ok(fs.existsSync(f + '.prev'), 'previous save kept as .prev');
  assert.ok(!fs.existsSync(f + '.tmp'), 'temp file renamed away');
});

test('saves: malformed player collections and records are refused', async () => {
  for (const value of [{ players: [] }, { players: null }, { players: { bad: null } }, { players: { bad: [] } }, {}]) {
    const f = path.join(dir, 'schema.json'),
      raw = JSON.stringify(value);
    fs.writeFileSync(f, raw);
    const r = await run(f);
    assert.equal(r.code, 1, r.out);
    assert.match(r.out, /Refusing to start/);
    assert.equal(fs.readFileSync(f, 'utf8'), raw);
  }
});
test('saves: a failed previous-save backup aborts replacement and reports failure', async () => {
  const f = path.join(dir, 'backup-fail.json'),
    raw = JSON.stringify(pilots);
  fs.writeFileSync(f, raw);
  const inject =
    "const fs=require('fs'),copy=fs.copyFileSync;fs.copyFileSync=(a,b,...args)=>{if(b.endsWith('.prev')){const e=new Error('fixture backup denied');e.code='EACCES';throw e}return copy(a,b,...args)};";
  const r = await run(f, {}, true, inject);
  assert.equal(r.code, 1, r.out);
  assert.match(r.out, /save on SIGTERM failed/);
  assert.equal(fs.readFileSync(f, 'utf8'), raw);
});
