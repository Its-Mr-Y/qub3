// Security regressions against real protocol/source; never starts a server or Unity.
// Full-fixture mode is coordinator-only and requires an already-running disposable server.
'use strict';
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const crypto = require('node:crypto');
const { createRequire } = require('node:module');

const args = process.argv.slice(2);
const values = new Set(['--source', '--protocol', '--server', '--core', '--url']);
const flags = new Set(['--sectors', '--full-fixture', '--disposable-fixture', '--help']);
const opts = {};
for (let i = 0; i < args.length; i++) {
  const a = args[i];
  if (values.has(a)) {
    assert.ok(args[i + 1] && !args[i + 1].startsWith('--'), 'Missing value for ' + a);
    assert.ok(opts[a] === undefined, 'Duplicate option ' + a);
    opts[a] = args[++i];
  } else {
    assert.ok(flags.has(a), 'Unknown option ' + a);
    opts[a] = true;
  }
}
if (opts['--help']) {
  console.log(`Usage: node native/tools/sector-security-check.cjs [--sectors]
  [--source REPO] [--protocol FILE] [--server FILE] [--core Game.cs]
  [--full-fixture --disposable-fixture --url http://127.0.0.1:PORT]
Default checks baseline 1.0–1.2. --sectors adds strict reviewed 1.3 checks.
Proposed protocol is copied beside the selected source's actual shared.js in an OS temp directory.
No server/Unity launch, fixture/golden generation, save read or source edits occur.
Full-fixture requires --disposable-fixture, QUB3_SECURITY_FIXTURE=1 and QUB3_SECURITY_FIXTURE_INVITE
(the disposable fixture's PUBLIC synthetic invite, never a live credential).
It creates one synthetic account using real HTTP, then exercises real WebSocket guards.
Source-derived and C# pattern checks are NOT real auth or Unity runtime evidence.`);
  process.exit(0);
}
const source = path.resolve(opts['--source'] || path.join(__dirname, '../..'));
const serverPath = path.resolve(opts['--server'] || path.join(source, 'server.js'));
const protocolPath = path.resolve(opts['--protocol'] || path.join(source, 'native-protocol.cjs'));
const corePath = path.resolve(opts['--core'] || path.join(source, 'native/Unity/Assets/QUB3/Core/Game.cs'));
const stationPath = path.join(source, 'native/Unity/Assets/QUB3/Core/Station.cs');
const sessionPath = path.join(source, 'native/Unity/Assets/QUB3/Core/Session.cs');
const server = fs.readFileSync(serverPath, 'utf8');
const core = fs.readFileSync(corePath, 'utf8');
const station = fs.readFileSync(stationPath, 'utf8');
const session = fs.readFileSync(sessionPath, 'utf8');
const sharedPath = path.join(source, 'shared.js');
const shared = fs.readFileSync(sharedPath, 'utf8');
const hash = s => crypto.createHash('sha256').update(s).digest('hex');
const stage = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-security-source-'));
process.on('exit', () => fs.rmSync(stage, { recursive: true, force: true }));
fs.copyFileSync(protocolPath, path.join(stage, 'native-protocol.cjs'));
fs.copyFileSync(sharedPath, path.join(stage, 'shared.js'));
const N = require(path.join(stage, 'native-protocol.cjs'));
const repo = createRequire(path.join(source, 'package.json'));
const T = repo('three');
const S = repo('./shared.js')(T);
const sectors = !!opts['--sectors'];
const services = [
  'starter',
  'buy',
  'upgrade',
  'lo',
  'mount',
  'craft',
  'fit',
  'sell',
  'refine',
  'postBook',
  'postOrder',
  'workshopItem',
  'equipLivery',
  'project',
  'license',
];
const baseOperations = ['ping', 'sector', 'in', 'leave'];
const forbidden = [
  'fire',
  'hit',
  'mine',
  'mining',
  'skill',
  'skills',
  'hack',
  'hackdone',
  'hackx',
  'fish',
  'fishx',
  'fishTag',
  'fishKeep',
  'fishMark',
  'chat',
  'pcreate',
  'pjoin',
  'pleave',
  'pinvite',
  'queue',
  'practice',
  'tutorial',
  'trial',
  'duelchallenge',
  'duelaccept',
  'duelcancel',
  'tp',
  'worldtest',
  'rimwarn',
  'pname',
  'name',
  'tutoffer',
  'tutdone',
  'cancel',
  'unknown',
  '',
  'constructor',
  '__proto__',
  'toString',
  'rimok\0',
  'RIMOK',
  'rimok ',
  'sector-travel',
];
const request = minor => ({ name: 'qub3-native', major: 1, minor });
const protocol = minor => {
  const result = N.negotiate(request(minor), true);
  assert.ok(result.protocol, 'Valid protocol must negotiate');
  return result.protocol;
};
const own = (o, k) => (Object.prototype.hasOwnProperty.call(o, k) ? o[k] : undefined);
const num = x => typeof x === 'number' && Number.isFinite(x);
const json = x => JSON.parse(JSON.stringify(x));
const results = [];
async function check(category, title, fn) {
  try {
    await fn();
    results.push({ category, title, ok: true });
    console.log('PASS [' + category + '] ' + title);
  } catch (e) {
    results.push({ category, title, ok: false });
    console.error('FAIL [' + category + '] ' + title + '\n  ' + e.message);
  }
}
function between(text, startText, endText) {
  const start = text.indexOf(startText);
  const end = text.indexOf(endText, start + startText.length);
  assert.ok(start >= 0 && end > start, 'Source anchor missing: ' + startText);
  return text.slice(start, end);
}
// Execute the original complete handle function with synthetic boundary dependencies.
// Unknown free variables deliberately throw if a denied operation gets past its guard.
const handleSource = between(server, 'function handle(c, m) {', '// ---------- loop').trim();
const dockSource = between(server, 'function dockedAtHub(c) {', 'function flushMarketChanges()');
const dockSetSource = between(server, 'const dockServices = new Set([', 'function dockedAtHub(c) {');
const dockedAtHub = new Function(dockSource + ';return dockedAtHub;')();
const dockServices = new Function(dockSetSource + ';return dockServices;')();
function handler(effects) {
  const bindings = {
    NATIVE: N,
    S,
    own,
    num,
    dockedAtHub,
    dockServices,
    TESTHOOK: false,
    send: (c, m) => effects.sent.push(m),
    flightBlock: () => null,
    ready: () => effects.ready++,
    sector: mode => ({ enter: (c, why, p) => effects.entered.push({ mode, why, p }) }),
    pubProf: p => json(p),
    save: () => effects.saved++,
    market: {
      expire: () => effects.market++,
      book: () => ({ orders: [] }),
    },
    flushMarketChanges: () => {},
  };
  return new Function(...Object.keys(bindings), handleSource + ';return handle;')(...Object.values(bindings));
}
function actor(p, { mode = 'hub', alive = true, park = 0, match = true } = {}) {
  const c = {
    native: p,
    party: null,
    tok: 'synthetic',
    prof: { named: true, callsign: 'Synthetic Security', credits: 1234, cargo: {}, vault: {}, skills: {}, tradeSeq: 0 },
    match: match ? { id: 91, sector: mode, mode, end: false, ships: [], gates: [] } : null,
  };
  c.ship = {
    id: 7,
    human: c,
    alive,
    park,
    spawnN: 11,
    inLast: 0,
    inQ: [],
    team: 1,
    gateAt: null,
    rimOk: 0,
    spool: 1,
    pos: new T.Vector3(),
  };
  if (c.match) c.match.ships.push(c.ship);
  return c;
}
function dispatch(c, m) {
  const effects = { sent: [], entered: [], ready: 0, saved: 0, market: 0 };
  handler(effects)(c, json(m));
  return effects;
}
function wire(commands, p, extra = {}) {
  const c = actor(p);
  dispatch(c, {
    t: 'in',
    ...(p?.minor >= 3 && p.features.includes('sector-travel') ? { mid: c.match.id } : {}),
    sp: 11,
    c: commands,
    ...extra,
  });
  return c.ship;
}
// This is the source's gate loop, not a copied simulation or full server instance.
const gateSource = between(server, '  sectorStep(dt) {', '    if (this.ffa) this.hunterStep();');
const gateLoop = gateSource.slice(gateSource.indexOf('    for (const s of this.ships.slice()) {'));
assert.ok(gateLoop.startsWith('    for (const s of this.ships.slice()) {'), 'Gate loop source must be found');
const gateStep = new Function('dt', 'S', 'DB', gateLoop);
function gates(c, to = 'haven', { at = true, oldGate = null, accepted = false } = {}) {
  c.ship.gateAt = oldGate;
  c.ship.rimOk = accepted ? 1 : 0;
  c.ship.warned = -99;
  c.ship.lastHit = -99;
  const events = { jumps: [], warnings: [] };
  const M = {
    ships: [c.ship],
    gates: at ? [{ to, p: new T.Vector3() }] : [],
    cfg: { spool: 0 },
    t: 10,
    jump: (s, dest) => events.jumps.push(dest),
    rimWarn: (s, dest) => events.warnings.push(dest),
    note: () => {},
  };
  gateStep.call(M, 1 / 60, S, { players: { synthetic: { skills: { piloting: 0 } } } });
  return events;
}

async function unit() {
  await check('module', 'native negotiation is opt-in and invalid JSON version types fail closed', () => {
    assert.deepEqual(N.negotiate(undefined, false), { legacy: true });
    assert.deepEqual(N.negotiate(undefined, true), { legacy: true });
    for (const minor of [0, 1, 2, 3]) assert.match(N.negotiate(request(minor), false).error, /disabled/i);
    for (const bad of [
      null,
      0,
      false,
      '',
      [],
      {},
      ...[undefined, null, '3', true, -1, 0.5, 1e308, Number.MAX_SAFE_INTEGER + 1].map(minor => request(minor)),
      { ...request(3), name: 'qub3-native\0' },
      { ...request(3), major: '1' },
      { ...request(3), major: 2 },
      JSON.parse('{"__proto__":{"name":"qub3-native","major":1,"minor":3}}'),
    ])
      assert.ok(N.negotiate(json(bad), true).error, 'Reject ' + JSON.stringify(bad));
  });
  await check(
    'module',
    'exact capabilities, catalog SHA and finite future negotiation; request features grant nothing',
    () => {
      assert.equal(N.MINOR, sectors ? 3 : 2, 'Use --sectors to test a reviewed 1.3 draft');
      assert.deepEqual([...N.serviceOperations].sort(), [...services].sort());
      for (const asked of [0, 1, 2, 3, 9, Number.MAX_SAFE_INTEGER]) {
        const p = N.negotiate(
          { ...request(asked), features: ['fire', 'mine', 'fish', 'skills', 'social', 'sector-travel'] },
          true,
        ).protocol;
        const minor = Math.min(asked, sectors ? 3 : 2);
        assert.equal(p.minor, minor);
        assert.deepEqual(p.features, [
          'hub-flight',
          'account-cookie',
          'world-chunks',
          'ack-replay',
          ...(minor >= 1 ? ['hub-docking'] : []),
          ...(minor >= 2 ? ['hub-services'] : []),
          ...(minor >= 3 ? ['sector-travel'] : []),
        ]);
        assert.equal(p.catalogHash, minor >= 2 ? hash(shared) : undefined);
        assert.equal(N.inputMask(p), 64 | 128 | 512 | (minor >= 1 ? 256 : 0));
        for (const op of baseOperations) assert.equal(N.allows(p, op), true, op);
        for (const op of services) assert.equal(N.allows(p, op), minor >= 2, op);
        assert.equal(N.allows(p, 'rimok'), minor >= 3);
        for (const op of [...forbidden, null, false, 0, {}, [], ['in']])
          assert.equal(N.allows(p, op), false, String(op));
      }
    },
  );
  await check('module', 'features and minor BOTH required; missing capabilities cannot expand permissions', () => {
    for (const minor of [0, 1, 2, 3]) {
      const p = { ...protocol(Math.min(minor, sectors ? 3 : 2)), minor, features: [] };
      assert.equal(N.inputMask(p), 704);
      for (const op of services) assert.equal(N.allows(p, op), false, op);
      assert.equal(N.allows(p, 'rimok'), false);
      p.features = ['hub-docking', 'hub-services', 'sector-travel'];
      assert.equal(N.inputMask(p), 704 | (minor >= 1 ? 256 : 0));
      assert.equal(N.allows(p, 'rimok'), sectors && minor >= 3);
      assert.equal(N.allows(p, 'refine'), minor >= 2);
    }
  });
  await check('executed-source', 'actual WebSocket JSON/type admission drops malformed messages before handle', () => {
    const messageStart = server.indexOf("  ws.on('message', raw => {");
    assert.ok(messageStart >= 0, 'Original message callback must exist');
    const admissionStart = server.indexOf('    if (!allow(c)) return;', messageStart);
    const admissionEnd = server.indexOf('    const run = () => {', admissionStart);
    assert.ok(admissionStart > messageStart && admissionEnd > admissionStart);
    const admit = new Function('raw', 'c', 'allow', server.slice(admissionStart, admissionEnd) + ';return m;');
    for (const raw of [
      'null',
      'false',
      '0',
      '"in"',
      '[]',
      '{}',
      '{"t":null}',
      '{"t":3}',
      '{"t":{}}',
      '{',
      '',
      'undefined',
    ])
      assert.equal(
        admit(raw, {}, () => true),
        undefined,
        raw,
      );
    assert.equal(
      admit('{"t":"in"}', {}, () => false),
      undefined,
      'Rate-limited message is not dispatched',
    );
    assert.deepEqual(
      admit('{"t":"in","sp":11,"c":[]}', {}, () => true),
      { t: 'in', sp: 11, c: [] },
    );
    assert.deepEqual(dispatch({ native: null }, { t: 'ping', c: 'synthetic' }).sent, [{ t: 'pong', c: 'synthetic' }]);
    assert.deepEqual(dispatch({ native: protocol(2) }, { t: 'sector' }).entered, [], 'No profile cannot enter sector');
  });
  await check(
    'executed-source',
    'every native version denies unknown/combat/mining/fishing/social RPC before side effects',
    () => {
      for (const minor of [0, 1, 2, ...(sectors ? [3] : [])]) {
        for (const t of forbidden) {
          const c = actor(protocol(minor));
          const before = json(c.prof);
          const e = dispatch(c, { t, p: [1e9, 1e9, 1e9], credits: 1e9, id: 7, seq: 1 });
          assert.equal(e.sent.length, 1, minor + ':' + t);
          assert.equal(e.sent[0].t, 'note');
          assert.deepEqual(c.prof, before);
          assert.deepEqual([e.saved, e.ready, e.market, e.entered.length], [0, 0, 0, 0]);
        }
      }
    },
  );
  await check(
    'executed-source',
    'all station operations require negotiated services AND live authoritative Hub docking',
    () => {
      for (const minor of [0, 1, 2, ...(sectors ? [3] : [])]) {
        for (const state of [
          { match: false },
          { park: 0 },
          { park: -1 },
          { park: 1, alive: false },
          { park: 1, mode: 'haven' },
          { park: 1, mode: 'drift' },
          { park: 1, mode: 'rim' },
        ])
          for (const t of services) {
            const c = actor(protocol(minor), state);
            const before = json(c.prof);
            const e = dispatch(c, { t, seq: 1, action: 'plot', item: 'wreckLead' });
            assert.match(e.sent[0]?.msg || '', minor >= 2 ? /Dock on the Hub/i : /preview/i, t);
            assert.deepEqual(c.prof, before);
            assert.deepEqual([e.saved, e.market], [0, 0]);
          }
      }
      for (const minor of [2, ...(sectors ? [3] : [])]) {
        const e = dispatch(actor(protocol(minor), { park: 1 }), { t: 'postBook' });
        assert.equal(e.market, 1, 'A valid docked catalog query must still reach station service');
        assert.equal(e.sent[0].t, 'orderBook');
      }
    },
  );
  await check('executed-source', 'input flags never enable fire(1/2), skills(4/8/16), mining/fishing(32)', () => {
    // Bit definitions are visible in the actual simulation, not guessed from UI names.
    assert.match(server, /c\[8\] & 28/);
    assert.match(server, /c\[8\] & 32/);
    assert.match(server, /this\.mine\(s, S\.cmdAim/);
    for (const minor of [0, 1, 2, ...(sectors ? [3] : [])]) {
      const p = protocol(minor),
        mask = 704 | (minor >= 1 ? 256 : 0);
      for (let flag = 0; flag < 2048; flag++) {
        const s = wire([[1, 0, 0, 0, 0, 0, 0, true, flag]], p);
        assert.equal(s.inQ[0][8], flag & mask);
        assert.equal(s.inQ[0][8] & 63, 0);
      }
      assert.equal(wire([[1, 0, 0, 0, 0, 0, 0, true, 2 ** 32 + 1023]], p).inQ[0][8], mask);
    }
    assert.equal(wire([[1, 0, 0, 0, 0, 0, 0, true, 1023]], null).inQ[0][8], 1023, 'Browser behavior remains unchanged');
  });
  await check(
    'executed-source',
    'invalid flags/axes/boost/sequence types, stale spawns and queue bounds are safe',
    () => {
      const p = protocol(sectors ? 3 : 2);
      for (const flag of [
        -1,
        -256,
        256.9,
        Number.MAX_SAFE_INTEGER + 1,
        1e308,
        NaN,
        Infinity,
        '1023',
        true,
        null,
        [],
        {},
      ]) {
        assert.equal(wire([[1, 0, 0, 0, 0, 0, 0, false, flag]], p).inQ[0][8], 0, String(flag));
      }
      for (const boost of [false, 1, -1, 'true', 'false', [], {}, null])
        assert.equal(wire([[1, 0, 0, 0, 0, 0, 0, boost, 0]], p).inQ[0][7], false);
      const invalid = [null, false, '1', -1, 0, 0.5, 1e308, Number.MAX_SAFE_INTEGER + 1, [], {}];
      const s = wire([...invalid.map(n => [n]), [1, '1', NaN, Infinity, null, {}, NaN, true, 0]], p);
      assert.deepEqual(s.inQ, [[1, 0, 0, 0, 0, 0, 0.8, true, 0]]);
      assert.equal(s.inLast, 1, 'Invalid sequence cannot poison next legitimate ack');
      assert.deepEqual(wire([[1]], p, { sp: 10 }).inQ, []);
      assert.deepEqual(wire([[1]], p, { sp: '11' }).inQ, []);
      assert.deepEqual(wire({}, p).inQ, []);
      assert.deepEqual(
        wire([[2], [1], [2], [3]], p).inQ.map(c => c[0]),
        [2, 3],
      );
      const c = actor(p);
      for (let batch = 0; batch < 4; batch++) {
        const commands = Array.from({ length: 50 }, (_, i) => [batch * 50 + i + 1, 8, -8, 0, 0, 0, -8, false, 1023]);
        dispatch(c, { t: 'in', mid: c.match.id, sp: 11, c: commands, p: [1e12, 1e12, 1e12], credits: 1e12 });
        assert.ok(c.ship.inQ.length <= 90);
        assert.equal(c.ship.inLast, batch * 50 + 40, 'At most 40 commands from one packet');
        assert.equal(c.ship.inQ.at(-1)[1], 1);
        assert.equal(c.ship.inQ.at(-1)[2], -1);
        assert.equal(c.ship.inQ.at(-1)[6], S.THR_MIN);
        assert.equal(c.prof.credits, 1234);
      }
      assert.equal(c.ship.inQ.length, 90);
    },
  );
  await check(
    'executed-source',
    '<=1.2 cannot send rimok or resume a non-Hub persisted location; no location rewrite',
    () => {
      for (const minor of [0, 1, 2]) {
        const c = actor(protocol(minor));
        c.ship.gateAt = 'rim';
        c.match.gates = [{ to: 'rim', p: new T.Vector3() }];
        dispatch(c, { t: 'rimok' });
        assert.equal(c.ship.rimOk, 0);
        c.match = null;
        c.prof.loc = { s: 'drift', p: [4, 5, 6] };
        const before = json(c.prof.loc);
        const e = dispatch(c, { t: 'sector', s: 'hub' });
        assert.deepEqual(c.prof.loc, before);
        assert.equal(e.entered.length, 0);
        assert.equal(e.ready, 0);
      }
    },
  );
  await check(
    'executed-source',
    '<=1.2 automatic gate traversal stays disabled, including a forged feature without minor',
    () => {
      for (const minor of [0, 1, 2]) {
        for (const to of ['haven', 'drift', 'rim']) {
          const p = protocol(minor);
          p.features.push('sector-travel'); // Server-side gate check must require BOTH.
          const c = actor(p);
          const e = gates(c, to);
          assert.deepEqual(e.jumps, [], 'Native1.' + minor + ' must not jump to ' + to);
          assert.deepEqual(e.warnings, [], 'Old native must not negotiate a Rim encounter');
        }
      }
      if (sectors) {
        const p = protocol(3);
        p.features = p.features.filter(f => f !== 'sector-travel');
        assert.deepEqual(gates(actor(p), 'haven').jumps, [], 'Minor3 without explicit travel feature cannot jump');
        assert.deepEqual(
          gates(actor(protocol(3)), 'haven').jumps,
          ['haven'],
          'Negotiated1.3 still reaches ordinary gate authority',
        );
      }
      const browser = gates(actor(null), 'haven');
      assert.deepEqual(browser.jumps, ['haven'], 'Browser gate authority remains intact');
    },
  );
  if (sectors) {
    await check(
      'executed-source',
      '1.3 input rejects missing/wrong/invalid MID before sequence, queue or target changes',
      () => {
        const c = actor(protocol(3));
        const command = [1, 0, 0, 0, 0, 0, 0, false, 960];
        for (const mid of [undefined, null, 90, 92, '91', true, 91.5, [], {}, Number.MAX_SAFE_INTEGER + 1]) {
          dispatch(c, { t: 'in', mid, sp: c.ship.spawnN, c: [command], tg: 9 });
          assert.deepEqual(c.ship.inQ, [], 'Reject MID ' + JSON.stringify(mid));
          assert.equal(c.ship.inLast, 0, 'Rejected MID cannot advance sequence');
          assert.equal(c.ship.tgt, undefined, 'Rejected MID cannot update target');
        }
        dispatch(c, { t: 'in', mid: c.match.id, sp: c.ship.spawnN, c: [command] });
        assert.equal(c.ship.inQ.length, 1, 'Current MID is accepted after rejected packets');
        assert.equal(c.ship.inLast, 1);
        // Same socket, repeated spawn+sequence: a prior match command is still invalid.
        const next = actor(protocol(3));
        next.match.id = 92;
        dispatch(next, { t: 'in', mid: 91, sp: next.ship.spawnN, c: [command] });
        assert.deepEqual(next.ship.inQ, []);
        assert.equal(next.ship.inLast, 0);
        for (const p of [null, protocol(0), protocol(1), protocol(2)])
          for (const extra of [{}, { mid: 90 }, { mid: '91' }])
            assert.equal(wire([command], p, extra).inQ.length, 1, 'Browser/<=1.2 MID behavior unchanged');
      },
    );
    await check(
      'executed-source',
      '1.3 Rim consent rejects missing/wrong/invalid MID and wrong active gate without changing spool',
      () => {
        for (const mid of [undefined, null, 90, 92, '91', true, 91.5, [], {}]) {
          const c = actor(protocol(3));
          c.ship.gateAt = 'rim';
          c.match.gates = [{ to: 'rim', p: new T.Vector3() }];
          dispatch(c, { t: 'rimok', mid });
          assert.equal(c.ship.rimOk, 0, 'Reject consent MID ' + JSON.stringify(mid));
          assert.equal(c.ship.spool, 1);
          dispatch(c, { t: 'rimok', mid: c.match.id });
          assert.equal(c.ship.rimOk, 1, 'Current MID still accepts explicit consent');
          assert.equal(c.ship.spool, 0);
        }
        const c = actor(protocol(3));
        c.ship.gateAt = 'rim';
        c.match.gates = [
          { to: 'haven', p: new T.Vector3() },
          { to: 'rim', p: new T.Vector3() },
        ];
        dispatch(c, { t: 'rimok', mid: c.match.id });
        assert.equal(c.ship.rimOk, 0, 'A later matching Rim gate cannot override actual first active gate');
        assert.equal(c.ship.spool, 1);
        const browser = actor(null);
        browser.ship.gateAt = 'rim';
        dispatch(browser, { t: 'rimok', mid: 90 });
        assert.equal(browser.ship.rimOk, 1, 'Existing browser receipt remains unchanged');
      },
    );
    await check(
      'executed-source',
      '1.3 resume uses authoritative persisted sector/position, not requested destination',
      () => {
        for (const mode of ['haven', 'drift', 'rim']) {
          const c = actor(protocol(3), { match: false });
          c.prof.loc = { s: mode, p: [4, 5, 6] };
          const e = dispatch(c, { t: 'sector', s: 'hub', p: [0, 0, 0] });
          assert.deepEqual(e.entered, [{ mode, why: 'resume', p: [4, 5, 6] }]);
          assert.equal(c.prof.loc, undefined);
          assert.equal(e.ready, 1);
        }
        const c = actor(protocol(3), { match: false });
        assert.deepEqual(dispatch(c, { t: 'sector', s: 'rim' }).entered, [{ mode: 'hub', why: 'menu', p: undefined }]);
      },
    );
    await check(
      'executed-source',
      '1.3 rimok requires alive ship, current PvP gate and exact physical trigger distance',
      () => {
        const cases = [
          { gateAt: null },
          { gateAt: 'haven' },
          { gateAt: '__proto__' },
          { gateAt: 'unknown' },
          { alive: false },
          { mode: null },
          { distance: S.GATE_R + 0.001 },
          { gateTo: 'haven' },
          { noGates: true },
          { features: ['hub-flight'] },
        ];
        for (const state of cases) {
          const p = protocol(3);
          if (state.features) p.features = state.features;
          const c = actor(p);
          c.ship.gateAt = 'rim';
          if ('gateAt' in state) c.ship.gateAt = state.gateAt;
          if ('alive' in state) c.ship.alive = state.alive;
          if ('mode' in state) c.match.sector = state.mode;
          c.ship.pos.x = state.distance || 0;
          c.match.gates = state.noGates ? [] : [{ to: state.gateTo || 'rim', p: new T.Vector3() }];
          dispatch(c, { t: 'rimok', to: 'rim', mid: 91 });
          assert.equal(c.ship.rimOk, 0, JSON.stringify(state));
          assert.equal(c.ship.spool, 1, 'Rejected confirmation cannot alter spool');
        }
        for (const distance of [0, S.GATE_R]) {
          const c = actor(protocol(3));
          c.ship.gateAt = 'rim';
          c.ship.pos.x = distance;
          c.match.gates = [{ to: 'rim', p: new T.Vector3() }];
          dispatch(c, { t: 'rimok', mid: c.match.id });
          assert.equal(c.ship.rimOk, 1);
          assert.equal(c.ship.spool, 0);
        }
      },
    );
    await check(
      'executed-source',
      'Rim acceptance is cleared outside gates and on switching/reentering gate encounter',
      () => {
        const c = actor(protocol(3));
        gates(c, 'rim', { at: false, oldGate: 'rim', accepted: true });
        assert.equal(c.ship.gateAt, null);
        assert.equal(c.ship.rimOk, 0, 'No old acceptance may survive leaving the gate');
        const browser = actor(null);
        gates(browser, 'rim', { at: false, oldGate: 'rim', accepted: true });
        assert.equal(browser.ship.rimOk, 1, 'Native-only reset must not change existing browser state behavior');
        const e = gates(c, 'rim', { oldGate: null, accepted: true });
        assert.equal(c.ship.rimOk, 0);
        assert.deepEqual(e.jumps, []);
        assert.deepEqual(e.warnings, ['rim']);
        const next = actor(protocol(3));
        next.match.id = 92;
        next.match.gates = [];
        next.ship.gateAt = 'rim'; // Stale cached gate cannot authorize new match's empty gate list.
        dispatch(next, { t: 'rimok', mid: 91 });
        assert.equal(next.ship.rimOk, 0);
      },
    );
  }
  await check(
    'source-pattern',
    'native auth/opt-in, JSON type admission and station catalog guards remain visible',
    () => {
      const hello = between(server, 'async function hello(c, m) {', '  let sid = null,');
      assert.match(hello, /NATIVE\.negotiate\(m\.protocol, process\.env\.QUB3_NATIVE === '1'\)/);
      assert.match(hello, /if \(negotiation\.protocol && !c\.acct\) return refuse/);
      assert.match(server, /if \(!m \|\| typeof m\.t !== 'string'\) return/);
      assert.match(station, /\(int\?\)protocol\["minor"\] >= 2/);
      assert.match(station, /Contains\("hub-services"\)/);
      assert.match(station, /!string\.IsNullOrEmpty\(expectedCatalogHash\)/);
      assert.match(station, /\(string\)protocol\["catalogHash"\] == expectedCatalogHash/);
      assert.match(session, /endpoint = ServerEndpoint\.Parse\(address\)/);
      // These only prove guard text is retained; Station runtime lives in the C# checker.
    },
  );
  if (sectors)
    await check(
      'source-pattern',
      'C# explicit-confirm and epoch-reset guard patterns remain (not stale-wire runtime proof)',
      () => {
        const reset = between(core, 'void ResetConnection(int generation)', 'public void Pump(double now)');
        const match = between(core, 'case "match":', 'case "nw":');
        const warning = between(core, 'case "rimwarn":', 'case "cg":');
        const confirm = between(core, 'public bool ConfirmRim()', 'public void Reconnect()');
        const reconnect = core.slice(core.indexOf('public void Reconnect()'));
        for (const block of [reset, match, reconnect]) assert.match(block, /ClearRimWarning\(\)/);
        assert.match(core, /JObject rimWarning, warningView;/);
        assert.match(core, /public JObject PendingRimWarning => warningView;/);
        assert.match(core, /void ClearRimWarning\(\)\s*\{\s*rimWarning = warningView = null;\s*\}/);
        assert.match(warning, /rimWarning = \(JObject\)m\.DeepClone\(\)/);
        assert.match(warning, /warningView = \(JObject\)rimWarning\.DeepClone\(\)/);
        assert.match(warning, /\(int\?\)m\["mid"\] == matchMid/);
        assert.match(warning, /hasAuthoritativePosition/);
        assert.match(warning, /NearRimGate\(lastAuthoritativePosition\)/);
        assert.match(match, /batch\.Clear\(\)/);
        assert.match(match, /Ships\.Clear\(\)/);
        assert.match(match, /Station\.LeaveDock\(\)/);
        assert.match(match, /Playing = ConfirmedDock = ServerParked = ServerGearDown = false/);
        assert.match(core, /frame\.Generation != Session\.Generation/);
        assert.match(warning, /SectorTravelSupported && World\.Ready/);
        assert.match(warning, /\(string\)m\["to"\] == "rim"/);
        assert.match(warning, /warningMid = matchMid/);
        assert.doesNotMatch(warning, /Session\.Send|ConfirmRim\(/);
        assert.match(confirm, /!SectorTravelSupported \|\| !Playing \|\| !World\.Ready \|\| !Session\.Connected/);
        assert.match(confirm, /warningMid != matchMid/);
        assert.match(confirm, /\(string\)rimWarning\["to"\] != "rim"/);
        assert.match(confirm, /rimWarning == null/);
        assert.match(confirm, /!JToken\.DeepEquals\(warningView, rimWarning\)/);
        assert.match(confirm, /ClearRimWarning\(\)/);
        assert.match(confirm, /Session\.Send\(new JObject \{ \["t"\] = "rimok", \["mid"\] = matchMid \}\)/);
        assert.equal((core.match(/\["t"\] = "rimok"/g) || []).length, 1, 'Only explicit ConfirmRim may send approval');
      },
    );
}

// Real account/API/WebSocket coverage is opt-in. This runner never spawns or stops a server.
async function fullFixture() {
  assert.equal(opts['--disposable-fixture'], true, 'Full fixture requires explicit --disposable-fixture marker');
  assert.equal(process.env.QUB3_SECURITY_FIXTURE, '1', 'Full fixture requires explicit disposable authorization');
  const base = new URL(opts['--url'] || '');
  assert.equal(base.protocol, 'http:');
  assert.ok(['127.0.0.1', '[::1]'].includes(base.hostname), 'Only literal loopback fixture hosts are allowed');
  assert.ok(base.port && !base.username && !base.password && base.pathname === '/' && !base.search && !base.hash);
  const invite = process.env.QUB3_SECURITY_FIXTURE_INVITE;
  assert.ok(invite, 'Set PUBLIC disposable fixture invite; do not supply live credentials');
  const WebSocket = repo('ws');
  const sockets = new Set();
  const sleep = ms => new Promise(r => setTimeout(r, ms));
  async function until(fn, message, ms = 10000) {
    const end = Date.now() + ms;
    while (Date.now() < end) {
      const found = fn();
      if (found) return found;
      await sleep(20);
    }
    throw Error('Fixture timeout: ' + message);
  }
  async function api(op, body, cookie) {
    const r = await fetch(new URL('/api/account/' + op, base), {
      method: 'POST',
      redirect: 'error',
      signal: AbortSignal.timeout(15000),
      headers: { 'content-type': 'application/json', ...(cookie ? { cookie } : {}) },
      body: JSON.stringify(body),
    });
    return { status: r.status, body: await r.json(), cookie: r.headers.get('set-cookie')?.split(';')[0] };
  }
  async function connect(cookie, hello) {
    const url = new URL('/ws', base);
    url.protocol = 'ws:';
    const ws = new WebSocket(url, { headers: cookie ? { cookie } : {}, followRedirects: false });
    sockets.add(ws);
    const o = { ws, messages: [], send: m => ws.send(JSON.stringify(m)) };
    ws.on('message', raw => o.messages.push(JSON.parse(raw)));
    ws.on('close', code => {
      o.closeCode = code;
    });
    ws.on('error', () => {});
    await until(() => ws.readyState === 1, 'WebSocket open');
    o.send(hello);
    o.result = await until(() => o.messages.find(m => ['welcome', 'refused'].includes(m.t)), 'welcome/refused');
    return o;
  }
  async function close(o) {
    if (o.ws.readyState === 3) return;
    o.ws.close();
    await until(() => o.ws.readyState === 3, 'WebSocket close');
    sockets.delete(o.ws);
  }
  const fingerprint = prof => {
    const selected = {};
    for (const key of [
      'credits',
      'cargo',
      'vault',
      'skills',
      'owned',
      'up',
      'lo',
      'fit',
      'mounts',
      'tradeSeq',
      'lastRimLoss',
    ])
      selected[key] = prof[key];
    return selected;
  };
  const nonce = crypto.randomBytes(5).toString('hex');
  const user = 'sec_' + nonce;
  const pass = 'Synthetic-Only-' + crypto.randomBytes(12).toString('hex');
  let cookie;
  try {
    async function refusedAndClosed(o, expected) {
      assert.deepEqual(o.result, expected);
      await until(() => o.ws.readyState === 3, 'server closes unauthenticated socket');
      assert.equal(o.closeCode, 4003, 'Server must close refused socket, not merely send a note');
      assert.ok(
        !o.messages.some(m => ['welcome', 'match', 'nw'].includes(m.t)),
        'No authenticated/world state on refused socket',
      );
      await close(o);
    }
    await check(
      'real-auth',
      'no-cookie forged token is refused by exact original tester admission gate before hello',
      async () => {
        const siteRefusal = { t: 'refused', msg: 'Testing needs the tester password. Reload the page and enter it.' };
        const admission = between(server, "wss.on('connection', (ws, req) => {", '  const gateTester =');
        assert.match(admission, /if \(!acct && !SITE\.authed\(req\)\)/);
        assert.ok(admission.includes("JSON.stringify({ t: 'refused', msg: '" + siteRefusal.msg + "' })"));
        for (const minor of [0, 2, ...(sectors ? [3] : [])]) {
          const o = await connect(null, { t: 'hello', token: 'f'.repeat(48), protocol: request(minor) });
          await refusedAndClosed(o, siteRefusal);
        }
      },
    );
    await check(
      'real-auth',
      'tester-only cookie passes site admission but cannot replace signed-in native account',
      async () => {
        // Only the existing PUBLIC disposable invite is sent, never an external account credential.
        const siteSource = fs.readFileSync(path.join(source, 'site.js'), 'utf8');
        assert.match(siteSource, /u\.pathname === '\/play\/login' && req\.method === 'POST'/);
        const gate = await fetch(new URL('/play/login', base), {
          method: 'POST',
          redirect: 'manual',
          signal: AbortSignal.timeout(15000),
          headers: { 'content-type': 'application/x-www-form-urlencoded' },
          body: new URLSearchParams({ password: invite }).toString(),
        });
        assert.equal(gate.status, 303, 'Public tester gate must actually accept fixture invite');
        assert.equal(gate.headers.get('location'), '/play/');
        const testerCookie = gate.headers.get('set-cookie')?.split(';')[0];
        assert.ok(testerCookie?.startsWith('q3play='), 'Actual tester-only cookie required');
        assert.ok(!testerCookie.includes('qub3_sess'), 'No account cookie may enter tester-only negative');
        await gate.arrayBuffer();
        for (const minor of [0, 2, ...(sectors ? [3] : [])]) {
          const o = await connect(testerCookie, { t: 'hello', token: 'f'.repeat(48), protocol: request(minor) });
          await refusedAndClosed(o, { t: 'refused', msg: 'Sign in to play.', kind: 'signin', ban: null });
        }
      },
    );
    await check('real-auth', 'synthetic signup/login use actual account API, wrong password fails', async () => {
      const signup = await api('signup', { user, name: 'Security ' + nonce, pass, invite });
      assert.equal(signup.status, 200, signup.body.error || 'Fixture signup failed');
      const wrong = await api('login', { user, pass: 'Wrong-Synthetic-Password' });
      assert.equal(wrong.status, 401);
      const login = await api('login', { user, pass });
      assert.equal(login.status, 200);
      assert.ok(login.cookie, 'Actual cookie session required');
      cookie = login.cookie;
    });
    assert.ok(cookie, 'Cannot continue fixture without authenticated synthetic session');
    await check(
      'real-auth',
      'authenticated incompatible major and malformed minor still fail protocol negotiation',
      async () => {
        for (const p of [{ ...request(3), major: 99 }, request('3'), request(null), request(-1)]) {
          const o = await connect(cookie, { t: 'hello', protocol: p });
          assert.equal(o.result.t, 'refused');
          assert.equal(o.result.kind, 'protocol');
          await close(o);
        }
      },
    );
    await check(
      'real-websocket',
      'negotiated versions reject RPC/services and preserve authoritative synthetic profile',
      async () => {
        let firstPilot;
        for (const minor of [0, 1, 2, ...(sectors ? [3] : [])]) {
          const o = await connect(cookie, { t: 'hello', protocol: request(minor) });
          assert.equal(o.result.t, 'welcome');
          assert.deepEqual(
            o.result.protocol,
            protocol(minor),
            'Running server must match selected protocol module and catalog',
          );
          assert.equal(o.result.token, null, 'No pilot bearer token exposed to native');
          if (firstPilot) assert.equal(o.result.pid, firstPilot);
          firstPilot = o.result.pid;
          const before = fingerprint(o.result.prof);
          o.send({ t: 'sector', s: 'rim' }); // Requested destination must not choose a new pilot's sector.
          const match = await until(() => o.messages.find(m => m.t === 'match'), 'Hub match');
          assert.equal(match.mode, 'hub');
          await until(
            () => o.messages.find(m => m.t === 'nw' && m.mid === match.mid && m.end),
            'Atomic world complete',
          );
          for (const t of [
            'unknown',
            'tp',
            'queue',
            'hack',
            'fishx',
            'chat',
            ...services,
            ...(minor < 3 ? ['rimok'] : []),
          ]) {
            const start = o.messages.length;
            o.send({ t, seq: 1, p: [1e9, 1e9, 1e9], credits: 1e9 });
            const note = await until(() => o.messages.slice(start).find(m => m.t === 'note'), 'rejected ' + t);
            assert.match(note.msg, minor >= 2 && services.includes(t) ? /Dock on the Hub/i : /preview/i);
          }
          // Exercise actual JSON admission without pretending silence alone proves authorization.
          for (const invalid of ['null', 'false', '[]', '{}', '{"t":null}', '{"t":3}', '{']) o.ws.send(invalid);
          const start = o.messages.length;
          const marker = crypto.randomBytes(8).toString('hex');
          o.send({ t: 'ping', c: marker });
          await until(
            () => o.messages.slice(start).find(m => m.t === 'pong' && m.c === marker),
            'post-invalid-type ping',
          );
          o.send({ t: 'leave' });
          await until(() => o.messages.slice(start).find(m => m.t === 'left'), 'authoritative leave');
          await close(o);
          const re = await connect(cookie, { t: 'hello', protocol: request(minor) });
          assert.equal(re.result.t, 'welcome');
          assert.equal(re.result.pid, firstPilot);
          assert.deepEqual(
            fingerprint(re.result.prof),
            before,
            'Rejected actions must not grant economy/inventory/skills',
          );
          await close(re);
        }
      },
    );
  } finally {
    for (const ws of sockets) ws.terminate();
    if (cookie) await api('logout', {}, cookie).catch(() => {});
  }
}

(async () => {
  console.log(
    'SECURITY SOURCE HASHES ' +
      JSON.stringify({
        protocol: hash(fs.readFileSync(protocolPath)),
        server: hash(server),
        shared: hash(shared),
        core: hash(core),
        station: hash(station),
        session: hash(session),
        sectors,
      }),
  );
  console.log(
    'Evidence: module != source-extracted handler != source-pattern != real-auth/WebSocket != Unity runtime.',
  );
  await unit();
  if (opts['--full-fixture'])
    await check('fixture-setup', 'coordinator-authorized disposable fixture run', fullFixture);
  else console.log('SKIP real-auth/WebSocket: no --full-fixture; no server was launched.');
  const failed = results.filter(r => !r.ok);
  console.log(
    'SECURITY SUMMARY ' +
      JSON.stringify({ passed: results.length - failed.length, failed: failed.length, failures: failed }),
  );
  if (failed.length) process.exitCode = 1;
})().catch(e => {
  console.error(e.stack);
  process.exitCode = 1;
});
