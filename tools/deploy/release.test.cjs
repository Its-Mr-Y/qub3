'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const { sha, write, run, TOP } = require('./common.cjs');
const { readRelease, createReleaseInfo } = require('../../release-info.cjs');
const { requireGreenMain } = require('./github.cjs');
const { validateArchive } = require('./archive.cjs');
const { requireCleanMain } = require('./package.cjs');

function fixture(t) {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-release-test-'));
  t.after(() => fs.rmSync(dir, { recursive: true, force: true }));
  fs.mkdirSync(path.join(dir, 'public'));
  const m = { commit: 'a'.repeat(40), build: 'b'.repeat(10), builtAt: '2026-12-10T00:00:00.000Z', files: {} };
  for (const file of ['server.js', 'public/index.html']) {
    fs.writeFileSync(path.join(dir, file), 'fixture ' + file);
    m.files[file] = sha(fs.readFileSync(path.join(dir, file)));
  }
  write(path.join(dir, 'release.json'), m);
  return { dir, m };
}
test('release identity detects modified and missing files without returning filenames', async t => {
  const { dir, m } = fixture(t);
  assert.deepEqual(await readRelease(dir), { commit: m.commit, builtAt: m.builtAt, unchanged: true, changedFiles: 0 });
  fs.appendFileSync(path.join(dir, 'server.js'), 'modified');
  fs.unlinkSync(path.join(dir, 'public/index.html'));
  assert.deepEqual(await readRelease(dir), { commit: m.commit, builtAt: m.builtAt, unchanged: false, changedFiles: 2 });
});
test('missing release is development; malformed, unsafe and unreadable manifests fail closed', async t => {
  const { dir, m } = fixture(t);
  const file = path.join(dir, 'release.json');
  fs.unlinkSync(file);
  assert.equal((await readRelease(dir)).commit, null);
  for (const value of [
    '{',
    'null',
    '[]',
    JSON.stringify({ ...m, files: {} }),
    JSON.stringify({ ...m, files: { ...m.files, '../secret': 'a'.repeat(64) } }),
    JSON.stringify({ ...m, commit: 'unknown' }),
  ]) {
    fs.writeFileSync(file, value);
    await assert.rejects(readRelease(dir));
  }
  fs.unlinkSync(file);
  fs.mkdirSync(file);
  await assert.rejects(readRelease(dir));
});
test('release scans share in-flight work, cache results and refresh after TTL', async t => {
  const { dir } = fixture(t);
  let time = 0;
  const info = createReleaseInfo(dir, { now: () => time, ttl: 60 });
  const first = info();
  time = 100;
  assert.equal(info(), first);
  assert.equal((await first).unchanged, true);
  fs.appendFileSync(path.join(dir, 'server.js'), 'modified');
  assert.equal(info(), first);
  time = 161;
  assert.equal((await info()).changedFiles, 1);
});
test('release checks refuse files through symlinked directories', async t => {
  const { dir } = fixture(t);
  const elsewhere = path.join(dir, 'elsewhere');
  fs.renameSync(path.join(dir, 'public'), elsewhere);
  fs.symlinkSync(elsewhere, path.join(dir, 'public'), 'junction');
  assert.equal((await readRelease(dir)).changedFiles, 1);
  fs.unlinkSync(path.join(dir, 'public'));
});
test('main gate supports public read-only verification and rejects stale main, non-main CI and latest failed/pending runs', async () => {
  const commit = 'a'.repeat(40);
  const good = { status: 'completed', conclusion: 'success', head_sha: commit, head_branch: 'main', event: 'push' };
  const request =
    (run, main = commit) =>
    async url => ({
      ok: true,
      json: async () =>
        url.endsWith('git/ref/heads/main') ? { object: { sha: main } } : { workflow_runs: [run, good] },
    });
  assert.deepEqual(await requireGreenMain(commit, '', request(good)), good);
  await assert.rejects(requireGreenMain(commit, 'fixture', request(good, 'b'.repeat(40))), /current main/);
  for (const bad of [
    { conclusion: 'failure' },
    { status: 'in_progress' },
    { head_branch: 'other' },
    { head_sha: 'b'.repeat(40) },
    { event: 'pull_request' },
  ])
    await assert.rejects(requireGreenMain(commit, 'fixture', request({ ...good, ...bad })), /has not passed/);
  assert.deepEqual(await requireGreenMain(commit, 'fixture', request(good)), good);
  await assert.rejects(
    requireGreenMain(commit, 'fixture', async () => ({ ok: false, status: 403 })),
    /403/,
  );
});
test('checkout gate fetches origin and rejects dirty, ahead and behind worktrees', t => {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-main-gate-'));
  t.after(() => fs.rmSync(dir, { recursive: true, force: true }));
  const origin = path.join(dir, 'origin'),
    clone = path.join(dir, 'clone');
  fs.mkdirSync(origin);
  const git = (cwd, ...args) => run('git', args, { cwd, stdio: ['ignore', 'pipe', 'pipe'] });
  git(origin, 'init', '-b', 'main');
  git(origin, 'config', 'user.name', 'Release fixture');
  git(origin, 'config', 'user.email', 'fixture@example.invalid');
  git(origin, 'commit', '--allow-empty', '-m', 'initial');
  git(dir, 'clone', origin, clone);
  const first = requireCleanMain(clone);
  fs.writeFileSync(path.join(clone, 'stray.txt'), 'dirty');
  assert.throws(() => requireCleanMain(clone), /clean checkout/);
  fs.unlinkSync(path.join(clone, 'stray.txt'));
  git(clone, 'config', 'user.name', 'Release fixture');
  git(clone, 'config', 'user.email', 'fixture@example.invalid');
  git(clone, 'commit', '--allow-empty', '-m', 'ahead');
  assert.throws(() => requireCleanMain(clone), /clean checkout/);
  git(clone, 'checkout', '--detach', first);
  git(origin, 'commit', '--allow-empty', '-m', 'remote moved');
  assert.throws(() => requireCleanMain(clone), /clean checkout/);
});

test('shipping requires exact archive members, matching manifests and a successful preparation receipt', t => {
  const { dir, m } = fixture(t);
  const source = path.join(dir, 'source');
  fs.mkdirSync(source);
  for (const file of [...TOP, 'public/index.html', 'public/_client.js']) {
    const dest = path.join(source, file);
    fs.mkdirSync(path.dirname(dest), { recursive: true });
    fs.writeFileSync(dest, 'fixture ' + file);
    m.files[file] = sha(fs.readFileSync(dest));
  }
  write(path.join(source, 'release.json'), m);
  const archive = path.join(dir, 'bundle.tar.gz');
  const pack = () => {
    run('tar', ['-czf', archive, '-C', source, '.']);
    write(archive + '.json', { ...m, archiveSha256: sha(fs.readFileSync(archive)) });
  };
  pack();
  const valid = validateArchive(archive);
  assert.throws(() => validateArchive(archive, true), /ENOENT/);
  write(archive + '.ci.json', {
    commit: m.commit,
    archiveSha256: valid.archiveSha256,
    conclusion: 'success',
    smokePassed: true,
  });
  assert.equal(validateArchive(archive, true).commit, m.commit);
  write(archive + '.ci.json', {
    commit: m.commit,
    archiveSha256: valid.archiveSha256,
    conclusion: 'success',
    smokePassed: false,
  });
  assert.throws(() => validateArchive(archive, true), /receipt/);
  write(archive + '.json', { ...valid, commit: 'c'.repeat(40) });
  assert.throws(() => validateArchive(archive), /manifests differ/);
  pack();
  fs.appendFileSync(archive, 'tamper');
  assert.throws(() => validateArchive(archive), /hash mismatch/);
  fs.writeFileSync(path.join(source, 'public/extra.js'), 'extra');
  pack();
  assert.throws(() => validateArchive(archive), /Unexpected archive/);
  fs.unlinkSync(path.join(source, 'public/extra.js'));
  // Independent source/CI identities must be bound to the exact readiness receipt.
  m.ciCommit = 'd'.repeat(40);
  m.verificationHash = 'e'.repeat(64);
  write(path.join(source, 'release.json'), m);
  pack();
  const withProof = validateArchive(archive);
  const receipt = {
    commit: m.commit,
    ciCommit: m.ciCommit,
    verificationHash: m.verificationHash,
    archiveSha256: withProof.archiveSha256,
    conclusion: 'success',
    smokePassed: true,
  };
  write(archive + '.ci.json', receipt);
  assert.equal(validateArchive(archive, true).ciCommit, m.ciCommit);
  for (const field of ['commit', 'ciCommit', 'verificationHash', 'archiveSha256', 'conclusion', 'smokePassed']) {
    const wrong = typeof receipt[field] === 'boolean' ? false : '0'.repeat(String(receipt[field]).length);
    write(archive + '.ci.json', { ...receipt, [field]: wrong });
    assert.throws(() => validateArchive(archive, true), /receipt/, 'substituted ' + field);
  }
  for (const field of ['ciCommit', 'verificationHash']) {
    write(archive + '.ci.json', { ...receipt, [field]: undefined });
    assert.throws(() => validateArchive(archive, true), /receipt/);
  }
  fs.unlinkSync(path.join(source, 'server.js'));
  pack();
  assert.throws(() => validateArchive(archive), /Missing archive/);
});
