'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { run, validateManifest, TOP, allowed } = require('./common.cjs');
const { verificationPath, localSnapshot, verifyExport, requireReleaseCI } = require('./provenance.cjs');
const { githubGet } = require('./github.cjs');
const { requireCleanMain, releaseOptions } = require('./package.cjs');
const names = [
  'server.js',
  'package.json',
  'pnpm-lock.yaml',
  '.github/workflows/ci.yml',
  'tools/deploy/package.cjs',
  'test-support/run.cjs',
  'mmo/db.js',
  'tests/unit/a.cjs',
  'native/Unity/player.cs',
  'public/index.html',
];
const entries = () => names.map(p => ({ path: p, mode: '100644', type: 'blob', sha: 'a'.repeat(40) }));
const tree = entries => ({ truncated: false, tree: entries });
test('GitHub GET recovers from a stale transport once, but does not retry HTTP or invalid JSON', async () => {
  let attempts = 0;
  const signals = [];
  const get = githubGet('', async (_url, options) => {
    attempts++;
    assert.equal(options.headers.Connection, 'close');
    assert.ok(
      signals.every(signal => signal !== options.signal),
      'fresh timeout signal per attempt',
    );
    signals.push(options.signal);
    if (attempts === 1) throw new TypeError('fetch failed');
    return { ok: true, json: async () => ({ verified: true }) };
  });
  assert.deepEqual(await get('git/ref/heads/main'), { verified: true });
  assert.equal(attempts, 2);

  attempts = 0;
  const unavailable = githubGet('', async () => {
    attempts++;
    throw new TypeError('fetch failed');
  });
  await assert.rejects(unavailable('git/ref/heads/main'), /fetch failed/);
  assert.equal(attempts, 3, 'transport retries are bounded');

  for (const bad of [
    { ok: false, status: 503 },
    {
      ok: true,
      json: async () => {
        throw Error('Invalid JSON');
      },
    },
  ]) {
    attempts = 0;
    const one = githubGet('', async () => {
      attempts++;
      return bad;
    });
    await assert.rejects(one('git/ref/heads/main'));
    assert.equal(attempts, 1, 'semantic or HTTP failure must fail closed');
  }
});
test('independent histories are verified by exact executable, asset, native and test content', () => {
  const a = entries();
  assert.match(verifyExport(a, tree([...a].reverse())), /^[a-f0-9]{64}$/);
  assert.equal(verificationPath('AGENTS.md'), false);
  assert.equal(verificationPath('integrations/discord/dockbot.cjs'), false);
  assert.equal(verificationPath('native/tools/check.cjs'), true);
  assert.equal(verificationPath('public/monitor-app.js'), true);
  assert.equal(verificationPath('site.js'), true);
  assert.equal(verificationPath('pnpm-lock.yaml'), true);
  for (let i = 0; i < a.length; i++) {
    const edited = structuredClone(a);
    edited[i].sha = 'b'.repeat(40);
    assert.throws(() => verifyExport(a, tree(edited)), /differs/);
    assert.throws(() => verifyExport(a, tree(a.filter((_, n) => n !== i))), /differs/);
  }
  assert.throws(() => verifyExport(a, tree([...a, { ...a[0], path: 'tools/extra.cjs' }])), /differs/);
  assert.throws(() => verifyExport(a, tree(a.map((e, i) => (i ? e : { ...e, mode: '100755' })))), /differs/);
});
test('incomplete trees, symlinks, duplicate entries and missing validation inputs fail closed', () => {
  const a = entries();
  for (const remote of [
    null,
    {},
    { truncated: true, tree: a },
    { truncated: false },
    tree([...a, a[0]]),
    tree(a.map((e, i) => (i ? e : { ...e, mode: '120000' }))),
  ])
    assert.throws(() => verifyExport(a, remote));
  assert.throws(() => verifyExport([], tree([])), /Missing verification input/);
});
function repo(t) {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-provenance-'));
  t.after(() => fs.rmSync(dir, { recursive: true, force: true }));
  const git = (...args) => run('git', args, { cwd: dir, stdio: ['ignore', 'pipe', 'pipe'] });
  git('init', '-b', 'main');
  git('config', 'user.name', 'Release fixture');
  git('config', 'user.email', 'fixture@example.invalid');
  for (const file of names) {
    const dest = path.join(dir, file);
    fs.mkdirSync(path.dirname(dest), { recursive: true });
    fs.writeFileSync(dest, 'fixture ' + file + '\n');
  }
  git('add', '.');
  git('commit', '-m', 'fixture');
  return { dir, git, commit: git('rev-parse', 'HEAD') };
}
test('separate public commit still needs latest successful push CI and stable main', async t => {
  const f = repo(t),
    ci = 'b'.repeat(40),
    local = localSnapshot(f.dir, f.commit);
  assert.notEqual(f.commit, ci);
  function request({ failed = false, moved = false, truncated = false } = {}) {
    let refs = 0;
    return async (url, options) => {
      assert.equal(options.headers.Authorization, undefined, 'public GET requires no personal token');
      assert.ok(url.startsWith('https://api.github.com/repos/Its-Mr-Y/qub3/'));
      const result = url.endsWith('git/ref/heads/main')
        ? { object: { sha: moved && ++refs > 1 ? 'c'.repeat(40) : ci } }
        : url.includes('/trees/')
          ? { truncated, tree: local }
          : {
              workflow_runs: [
                {
                  head_sha: ci,
                  head_branch: 'main',
                  event: 'push',
                  status: 'completed',
                  conclusion: failed ? 'failure' : 'success',
                  html_url: 'https://example.invalid/ci',
                },
              ],
            };
      return { ok: true, json: async () => result };
    };
  }
  const proof = await requireReleaseCI(f.dir, f.commit, '', request());
  assert.equal(proof.ciCommit, ci);
  assert.match(proof.verificationHash, /^[a-f0-9]{64}$/);
  await assert.rejects(requireReleaseCI(f.dir, f.commit, '', request({ failed: true })), /has not passed/);
  await assert.rejects(requireReleaseCI(f.dir, f.commit, '', request({ moved: true })), /current main/);
  await assert.rejects(requireReleaseCI(f.dir, f.commit, '', request({ truncated: true })), /Incomplete/);
});
test('an explicitly selected source remote must still be clean and exactly main', t => {
  const f = repo(t),
    clone = path.join(f.dir, 'clone');
  run('git', ['clone', '--origin', 'private-main', f.dir, clone], { stdio: ['ignore', 'pipe', 'pipe'] });
  assert.equal(requireCleanMain(clone, { remote: 'private-main' }), f.commit);
  fs.writeFileSync(path.join(clone, 'dirty'), 'x');
  assert.throws(() => requireCleanMain(clone, { remote: 'private-main' }), /clean checkout/);
  assert.throws(() => requireCleanMain(clone, { remote: '--upload-pack=x' }), /Invalid source remote/);
  assert.deepEqual(releaseOptions(['--source-remote=homelab', '--fetch-git=git.exe', '--full']), {
    remote: 'homelab',
    fetchGit: 'git.exe',
  });
  for (const args of [['--skip-ci'], ['--source-remote=a', '--source-remote=b'], ['--fetch-git=']])
    assert.throws(() => releaseOptions(args));
});
test('runtime allowlist includes required MMO modules but never their tests or private data', () => {
  for (const f of ['approvals.js', 'mmo/db.js', 'mmo/loot.js', 'mmo/bio.js', 'mmo/wvw.js'])
    assert.ok(TOP.has(f) && allowed(f));
  for (const f of [
    'mmo/test-db.cjs',
    'mmo/qub3.json',
    'mmo/.env',
    'downloads/mac-latest.yml',
    'integrations/discord/config.json',
  ])
    assert.equal(allowed(f), false);
  const base = {
    commit: 'a'.repeat(40),
    build: 'b'.repeat(10),
    files: Object.fromEntries([...TOP, 'public/index.html', 'public/_client.js'].map(p => [p, 'c'.repeat(64)])),
  };
  for (const proof of [
    { ciCommit: 'b'.repeat(40) },
    { verificationHash: 'c'.repeat(64) },
    { ciCommit: 'not-a-sha', verificationHash: 'c'.repeat(64) },
  ])
    assert.throws(() => validateManifest({ ...base, ...proof }), /provenance/);
  validateManifest({ ...base, ciCommit: 'b'.repeat(40), verificationHash: 'c'.repeat(64) });
});

test('the CI boundary cannot bless a substituted public runtime, native player, test, workflow or lockfile', async t => {
  const f = repo(t),
    ci = 'd'.repeat(40),
    local = localSnapshot(f.dir, f.commit);
  for (const file of names) {
    let ciRequests = 0;
    const request = async url => {
      if (url.endsWith('git/ref/heads/main')) return { ok: true, json: async () => ({ object: { sha: ci } }) };
      if (url.endsWith(`git/trees/${ci}?recursive=1`))
        return {
          ok: true,
          json: async () => tree(local.map(e => (e.path === file ? { ...e, sha: 'e'.repeat(40) } : e))),
        };
      ciRequests++;
      return {
        ok: true,
        json: async () => ({
          workflow_runs: [
            { head_sha: ci, head_branch: 'main', event: 'push', status: 'completed', conclusion: 'success' },
          ],
        }),
      };
    };
    await assert.rejects(requireReleaseCI(f.dir, f.commit, '', request), /Public export differs/, file);
    assert.equal(ciRequests, 0, 'green CI is not authority for mismatching source bytes');
  }
  for (const status of [403, 404, 500]) {
    await assert.rejects(
      requireReleaseCI(f.dir, f.commit, '', async () => ({ ok: false, status })),
      new RegExp(String(status)),
    );
  }
});
