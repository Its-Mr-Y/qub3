'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const vm = require('node:vm');
const { spawnSync } = require('node:child_process');
const root = path.resolve(__dirname, '../..');
const receipt = require('./current-source-receipts.json');
const version = process.env.QUB3_ORACLE_SOURCE || receipt.integratedCombat.version;
const read = file => fs.readFileSync(path.join(root, file), 'utf8');
const cut = (src, a, b) => src.slice(src.indexOf(a), src.indexOf(b, src.indexOf(a) + a.length));

test('current oracle path executes frozen outputs without Git; historical combat guards still fail closed', t => {
  const copy = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-current-oracles-'));
  t.after(() => fs.rmSync(copy, { recursive: true, force: true }));
  const tools = [
    'native/tools/flight-input-oracle.cjs',
    'native/tools/wheel-input-oracle.cjs',
    'native/tools/wheel-burst-oracle.cjs',
    'native/tools/actor-oracle.cjs',
    'native/tools/engine-audio-oracle.cjs',
    'native/tools/settings-oracle.cjs',
    'native/tools/settings-audio.test.cjs',
    'tests/RemoteMotionChecks/tools/remote-motion-oracle.cjs',
    'tests/OwnSpawnChecks/tools/original-oracle.cjs',
    'tests/CombatAudioChecks/tools/combat-audio-source-oracle.cjs',
    'native/tools/combat-input.test.cjs',
    'tests/CombatChecks/tools/death-browser.cjs',
  ];
  for (const file of [
    ...Object.keys(receipt.files).filter(f => !f.startsWith('node_modules/')),
    ...tools,
    'native/tools/source-admission.cjs',
    'native/tools/current-source-receipts.json',
    'native/Unity/Assets/QUB3/Runtime/NativeSettings.cs',
    'public/_head.html',
    'public/_visuals.js',
    ...[
      'flight-input.tsv',
      'wheel-input.tsv',
      'wheel-bursts.tsv',
      'actor-browser-cases.json',
      'engine-audio-oracle.csv',
      'remote-motion-parity.json',
      'combat-audio-source.json',
    ].map(f => 'native/fixtures/' + f),
  ]) {
    const dest = path.join(copy, file);
    fs.mkdirSync(path.dirname(dest), { recursive: true });
    fs.copyFileSync(path.join(root, file), dest);
  }
  fs.symlinkSync(path.join(root, 'node_modules'), path.join(copy, 'node_modules'), 'junction');
  for (let dir = copy; ; dir = path.dirname(dir)) {
    assert.equal(fs.existsSync(path.join(dir, '.git')), false, 'no Git history in fixture or ancestors');
    if (dir === path.dirname(dir)) break;
  }
  const run = (tool, current) =>
    spawnSync(process.execPath, [tool], {
      cwd: copy,
      encoding: 'utf8',
      timeout: 30000,
      env: {
        ...process.env,
        QUB3_ORACLE_SOURCE: current ? (typeof current === 'string' ? current : version) : '',
        QUB3_REPO: copy,
        QUB3_SOURCE: copy,
        QUB3_REVIEW_SOURCE: copy,
      },
    });
  for (const tool of tools) {
    const result = run(tool, true);
    assert.equal(result.status, 0, tool + '\n' + result.stdout + result.stderr);
  }
  for (const tool of ['native/tools/combat-input.test.cjs', 'tests/CombatChecks/tools/death-browser.cjs']) {
    const historical = run(tool, false);
    assert.notEqual(historical.status, 0, 'historical guard must not silently admit current source');
    assert.match(historical.stderr, /historical source drift/);
  }
  // Independently exercise the reviewed integration commit's exact one-sentence
  // transformation as a second Git-free source identity, never a wildcard hash.
  for (const file of ['public/_partB.js', 'public/_client.js']) {
    const original = fs.readFileSync(path.join(copy, file), 'utf8');
    const { from, to } = receipt.integrated.replacement;
    if (original.includes(from)) {
      assert.equal(original.split(from).length, 2);
      fs.writeFileSync(path.join(copy, file), original.replace(from, to));
    } else assert.equal(original.split(to).length, 2);
  }
  for (const tool of tools) {
    const integrated = run(tool, receipt.integrated.version);
    if (version === receipt.integratedCombat.version && tool === 'native/tools/combat-input.test.cjs') {
      assert.notEqual(integrated.status, 0, 'v32.5-2 cannot bless the newer capital-ray server');
      assert.match(integrated.stderr, /current-v32.5-2 source drift: server.js/);
    } else assert.equal(integrated.status, 0, 'integrated ' + tool + '\n' + integrated.stdout + integrated.stderr);
  }
  fs.appendFileSync(path.join(copy, 'public/_partB.js'), '\n// unreviewed source drift\n');
  const drift = run('native/tools/wheel-input-oracle.cjs', receipt.integrated.version);
  assert.notEqual(drift.status, 0);
  assert.match(drift.stderr, /current-v32.5-[123] source drift/);
});

test('executed wheel sign, engine frequency and interpolation cap mutants contradict frozen outputs', () => {
  const browser = read('public/_partB.js'),
    controls = read('public/_partC.js');
  const wheel = cut(controls, "addEventListener(\n  'wheel',", "addEventListener('mousemove', e => {");
  // Use fresh lexical state for each actual listener evaluation.
  function wheelValue(source) {
    const ctx = {
      PAD: { active: true },
      G: { state: 'match', released: false },
      P: { thr: 0.25 },
      S: { THR_MIN: -0.45 },
      clamp: (v, a, b) => Math.max(a, Math.min(b, v)),
    };
    ctx.addEventListener = (_name, fn) => {
      ctx.listener = fn;
    };
    vm.runInNewContext(source, ctx);
    ctx.listener({ deltaY: 120 });
    return ctx.P.thr;
  }
  assert.equal(wheelValue(wheel), 0.15);
  assert.notEqual(wheelValue(wheel.replace('P.thr - Math.sign', 'P.thr + Math.sign')), 0.15);
  const engine = browser.match(/function engineUpd\(\) \{[\s\S]*?\n\}/)[0];
  function frequency(source) {
    const ctx = {
      nearbyEngineUpd: () => {},
      AC: { currentTime: 1 },
      P: { alive: true, boosting: false, engineOff: false, vel: { length: () => 100 } },
      G: { state: 'match' },
    };
    const param = { setTargetAtTime: () => {} };
    ctx.ENG = {
      a: {
        frequency: {
          setTargetAtTime: v => {
            ctx.value = v;
          },
        },
      },
      b: { frequency: param },
      f: { frequency: param },
      g: { gain: param },
    };
    vm.runInNewContext(source + ';engineUpd();', ctx);
    return ctx.value;
  }
  assert.equal(frequency(engine), 75);
  assert.notEqual(frequency(engine.replace('sp * 0.35', 'sp * 0.7')), 75);
  const T = require('three');
  const interp = cut(browser, 'function interp(s, rt) {', 'function update(dt) {');
  const fixture = JSON.parse(read('native/fixtures/remote-motion-parity.json')).cases.find(
    c => c.name === 'extrapolate-cap-250ms',
  );
  function position(source) {
    const fn = vm.runInNewContext('(' + source.trim() + ')', {
      clamp: (v, a, b) => Math.max(a, Math.min(b, v)),
      lerp: (a, b, t) => a + (b - a) * t,
      _qa: new T.Quaternion(),
      _qb: new T.Quaternion(),
    });
    const ship = { buf: fixture.buf, pos: new T.Vector3(), vel: new T.Vector3(), q: new T.Quaternion() };
    fn(ship, fixture.rt);
    return ship.pos.toArray();
  }
  assert.deepEqual(position(interp), fixture.expected.p);
  assert.notDeepEqual(position(interp.replace('Math.min(0.25', 'Math.min(1')), fixture.expected.p);
});
