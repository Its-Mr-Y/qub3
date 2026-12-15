const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const NATIVE = require('./native-protocol.cjs');
const source = fs.readFileSync('server.js', 'utf8');
const hello = (minor, capabilities) =>
  NATIVE.negotiate({ name: NATIVE.NAME, major: NATIVE.MAJOR, minor, ...(capabilities ? { capabilities } : {}) }, true)
    .protocol;

test('capability is opt-in and leaves legacy feature lists untouched', () => {
  const legacy = hello(13),
    plain = hello(13, []),
    opted = hello(13, ['station-correlation']);
  assert.deepEqual(plain, legacy);
  assert.equal(legacy.features.includes('station-correlation'), false);
  assert.deepEqual(opted.features.slice(0, legacy.features.length), legacy.features);
  assert.deepEqual(opted.features.slice(-1), ['station-correlation']);
  assert.equal(NATIVE.correlation(opted), true);
  assert.equal(NATIVE.correlation(legacy), false);
  assert.equal(NATIVE.correlation(null), false);
  assert.equal(NATIVE.correlation(hello(1, ['station-correlation'])), false, 'needs hub-services (minor 2)');
  assert.equal(NATIVE.correlation(hello(2, ['station-correlation'])), true);
  assert.equal(NATIVE.correlation(hello(13, 'station-correlation')), false, 'capabilities must be an array');
  assert.equal(hello(13, ['station-correlation']).minor, 13);
});

test('command id validation', () => {
  for (const ok of [0, 1, 2147483647, 'a', 'cmd-1_2.3:x', 'x'.repeat(32)])
    assert.equal(NATIVE.commandId(ok), ok, String(ok));
  for (const bad of [
    undefined,
    null,
    '',
    'x'.repeat(33),
    'has space',
    'new\nline',
    -1,
    1.5,
    2147483648,
    NaN,
    Infinity,
    {},
    [],
    true,
    'é',
  ])
    assert.equal(NATIVE.commandId(bad), undefined, JSON.stringify(bad));
});

// Run the real handle() wrapper and send() prefix from server.js with a stubbed inner handler.
const hs = source.indexOf('function handle(c, m) {'),
  he = source.indexOf('function handleCommand(c, m) {'),
  ss = source.indexOf('function send(c, o) {'),
  se = source.indexOf('  wsSend(c.ws', ss);
assert.ok(hs > 0 && he > hs && ss > 0 && se > ss);
const out = [];
let inner = () => {};
const context = {
  NATIVE,
  out,
  chatAllowed: () => true,
  handleCommand: (c, m) => inner(c, m),
};
vm.runInNewContext(
  `function send(c, o) { if (o.t === 'chat' && !chatAllowed(c)) return;
  ${source.slice(ss, se).split('\n').slice(2).join('\n')}
  out.push(JSON.stringify(o)); }
  ${source.slice(hs, he)}
  this.handle = handle;`,
  context,
);
const run = (native, m, fn) => {
  out.length = 0;
  const c = { native };
  inner = (cc, mm) => fn?.(cc, mm, context);
  let thrown;
  try {
    context.handle(c, m);
  } catch (e) {
    thrown = e;
  }
  return { frames: out.map(s => JSON.parse(s)), c, thrown };
};
const reply = (c, m, ctx) => {
  ctx.send(c, { t: 'note', msg: 'ok' });
  ctx.send(c, { t: 'cg' });
};
test('negotiated client: replies carry cid and a cdone terminator', () => {
  const p = hello(13, ['station-correlation']);
  const r = run(p, { t: 'sell', k: 'all', cid: 'c7' }, reply);
  assert.deepEqual(r.frames, [
    { t: 'note', msg: 'ok', cid: 'c7' },
    { t: 'cg', cid: 'c7' },
    { t: 'cdone', cid: 'c7' },
  ]);
  assert.equal(r.c.cid, undefined);
  assert.deepEqual(run(p, { t: 'buy', cid: 42 }).frames, [{ t: 'cdone', cid: 42 }], 'silent command still terminates');
  assert.deepEqual(run(p, { t: 'refine', cid: 0 }, reply).frames.at(-1), { t: 'cdone', cid: 0 });
});

test('error replies echo the id; handler exception still terminates', () => {
  const p = hello(13, ['station-correlation']);
  const err = run(p, { t: 'craft', cid: 'e1' }, (c, m, ctx) => ctx.send(c, { t: 'note', msg: 'needs Engineering 3' }));
  assert.deepEqual(err.frames, [
    { t: 'note', msg: 'needs Engineering 3', cid: 'e1' },
    { t: 'cdone', cid: 'e1' },
  ]);
  const boom = run(p, { t: 'fit', cid: 'e2' }, () => {
    throw new Error('x');
  });
  assert.ok(boom.thrown);
  assert.deepEqual(boom.frames, [{ t: 'cdone', cid: 'e2', err: true }]);
  assert.equal(boom.c.cid, undefined);
});

test('missing or invalid id on a negotiated client is rejected without running the command', () => {
  const p = hello(13, ['station-correlation']);
  for (const cid of [undefined, '', 'bad id', -5, 1.5, {}, 'x'.repeat(40)]) {
    let ran = false;
    const r = run(p, { t: 'sell', cid }, () => (ran = true));
    assert.equal(ran, false);
    assert.equal(r.frames.length, 1);
    assert.equal(r.frames[0].err, 'bad-cid');
    assert.equal('cid' in r.frames[0], false);
  }
});

test('legacy native, non-station ops and browser clients are byte-identical', () => {
  const legacy = hello(13);
  const p = hello(13, ['station-correlation']);
  assert.deepEqual(run(legacy, { t: 'sell', cid: 'c7' }, reply).frames, [{ t: 'note', msg: 'ok' }, { t: 'cg' }]);
  assert.deepEqual(run(null, { t: 'sell', cid: 'c7' }, reply).frames, [{ t: 'note', msg: 'ok' }, { t: 'cg' }]);
  assert.deepEqual(run(p, { t: 'chat', cid: 'c7' }, reply).frames, [{ t: 'note', msg: 'ok' }, { t: 'cg' }]);
  assert.deepEqual(run(p, { t: 'ping' }, reply).frames, [{ t: 'note', msg: 'ok' }, { t: 'cg' }]);
});

test('every station operation is covered by serviceOperations', () => {
  for (const op of ['buy', 'sell', 'refine', 'craft', 'fit', 'postBook', 'postOrder', 'upgrade', 'mount'])
    assert.ok(NATIVE.serviceOperations.has(op), op);
});
