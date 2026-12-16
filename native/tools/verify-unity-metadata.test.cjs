'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const cp = require('node:child_process');
const { scan, validate, parse } = require('./verify-unity-metadata.cjs');
const sourceRoot = path.resolve(__dirname, '../..');
const sha = 'defc874c8ca15c21fe25796ca6a87d57c7d91145';
const bad = 'bb667bd47ac566437ab069cd8112e8a78774e92b';
const A = 'native/Unity/Assets/A.cs.meta',
  B = 'native/Unity/Assets/B.prefab.meta';
const a = 'a'.repeat(32),
  b = 'b'.repeat(32);
const meta = (guid, newline = '\n') => Buffer.from(`fileFormatVersion: 2\nguid: ${guid}${newline}`);
const kinds = result => result.findings.map(x => x.kind);
const sandbox = fn => {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-metadata-preflight-'));
  try {
    return fn(dir);
  } finally {
    fs.rmSync(dir, { recursive: true, force: true });
  }
};
function put(root, rel, content) {
  const file = path.join(root, rel);
  fs.mkdirSync(path.dirname(file), { recursive: true });
  fs.writeFileSync(file, content);
  return file;
}
test('valid working-tree LF/newline and EOF metadata; all assets and untracked entries counted', () =>
  sandbox(dir => {
    put(dir, A, meta(a));
    put(dir, B, meta(b, ''));
    assert.deepEqual(scan(dir), {
      schema: 'qub3-unity-metadata-v1',
      mode: 'working-tree',
      commit: null,
      checked: 2,
      ok: true,
      findings: [],
    });
    const nested = put(dir, 'native/Unity/Assets/Deep/C.asset.meta', meta('c'.repeat(32), '\r\n'));
    assert.equal(scan(dir).checked, 3);
    fs.unlinkSync(nested);
  }));
test('invalid GUID length, invalid hex/case, missing GUID and duplicate fields rejected without rewriting', () =>
  sandbox(dir => {
    const file = put(dir, A, meta(a));
    for (const [raw, kind] of [
      [meta(a + 'f'), 'invalid-guid'],
      [meta('z'.repeat(32)), 'invalid-guid'],
      [meta('A'.repeat(32)), 'invalid-guid'],
      [Buffer.from('fileFormatVersion: 2\n'), 'missing-guid'],
      [Buffer.from(`fileFormatVersion: 2\nguid: ${a}\nguid: ${b}\n`), 'duplicate-guid-field'],
      [Buffer.from(`fileFormatVersion: 2\nguid: ${a}\nfileFormatVersion: 2\n`), 'duplicate-format-field'],
      [Buffer.from(`fileFormatVersion: 3\nguid: ${a}\n`), 'invalid-format'],
    ]) {
      fs.writeFileSync(file, raw);
      const seen = scan(dir);
      assert.equal(seen.ok, false);
      assert.deepEqual(kinds(seen), [kind]);
      assert.deepEqual(fs.readFileSync(file), raw, 'never repair metadata');
      assert.equal(seen.findings[0].paths[0], A);
      assert.equal(JSON.stringify(seen).includes(a), false, 'do not print raw GUID/content');
    }
  }));
test('global duplicate GUID across unrelated asset types and empty scan fail closed', () =>
  sandbox(dir => {
    fs.mkdirSync(path.join(dir, 'native/Unity/Assets'), { recursive: true });
    assert.deepEqual(kinds(scan(dir)), ['no-metadata']);
    put(dir, A, meta(a));
    put(dir, B, meta(a));
    const result = scan(dir);
    assert.deepEqual(result.findings, [{ kind: 'duplicate-guid', paths: [A, B] }]);
    assert.equal(result.checked, 2);
  }));
const catchCard = 'native/Unity/Assets/QUB3/Runtime/FishingCatchCardLayout.cs.meta';
function checkCommit(repo, commit, repaired) {
  assert.deepEqual(scan(repo, commit), {
    schema: 'qub3-unity-metadata-v1',
    mode: 'commit',
    commit,
    checked: 391,
    ok: repaired,
    findings: repaired ? [] : [{ kind: 'invalid-guid', paths: [catchCard] }],
  });
}
test('commit mode is explicit and immutable; broken bb versus repaired defc', () =>
  sandbox(dir => {
    assert.throws(() => parse(['--commit', sha]), /explicit --repo/);
    assert.throws(() => scan(sourceRoot, 'not-a-sha'), /full lowercase 40-hex/);

    // Always test real Git objects, even in a shallow public checkout. Only
    // the unrelated 390 entries are synthetic. The two catch-card blobs
    // below are byte-identical to the broken and repaired historical files.
    const git = (args, input) => cp.execFileSync('git', ['-C', dir, ...args], { input, encoding: 'utf8' }).trim();
    git(['init', '--quiet', '--object-format=sha1']);
    const change = (file, bytes) => `M 100644 inline ${file}\ndata ${bytes.length}\n${bytes}\n`;
    const commit = name =>
      `commit refs/heads/${name}\ncommitter Fixture <fixture@example.invalid> 1700000000 +0000\ndata ${name.length}\n${name}\n`;
    let stream = commit('broken');
    for (let i = 1; i <= 390; i++)
      stream += change(`native/Unity/Assets/Synthetic/${i}.cs.meta`, meta(i.toString(16).padStart(32, '0')));
    stream += change(catchCard, meta('f38772a433af4aeabbbfc258051af74cf'));
    stream += '\n' + commit('repaired') + 'from refs/heads/broken\n';
    stream += change(catchCard, meta('bd8d312f9bc7de914edf59dca7f02734'));
    git(['fast-import', '--quiet'], stream + '\ndone\n');
    // Deliberately disagree with both commits in the working tree.
    put(dir, catchCard, 'not metadata\n');
    for (const [name, blob, repaired] of [
      ['broken', '57a1a6f3446e301feaa50e7b980ac3985583df09', false],
      ['repaired', 'd23069b88144f0516f0c6d80ba1cbd72686054f8', true],
    ]) {
      const id = git(['rev-parse', '--verify', 'refs/heads/' + name]);
      assert.equal(git(['rev-parse', id + ':' + catchCard]), blob);
      checkCommit(dir, id, repaired);
    }
    assert.equal(fs.readFileSync(path.join(dir, catchCard), 'utf8'), 'not metadata\n');

    // Additionally enforce each original private commit whenever present.
    const historical = [bad, sha];
    const types = cp
      .execFileSync('git', ['-C', sourceRoot, 'cat-file', '--batch-check=%(objecttype)'], {
        input: historical.join('\n') + '\n',
        encoding: 'utf8',
        env: { ...process.env, GIT_NO_LAZY_FETCH: '1' },
      })
      .trim()
      .split(/\r?\n/);
    assert.equal(types.length, historical.length);
    for (const [i, id] of historical.entries()) {
      if (types[i] === id + ' missing') continue;
      assert.equal(types[i], 'commit');
      checkCommit(sourceRoot, id, id === sha);
    }
  }));
test('linked Assets root cannot pass by scanning valid metadata outside the repository', () =>
  sandbox(dir => {
    const repo = path.join(dir, 'repo'),
      external = path.join(dir, 'outside'),
      root = path.join(repo, 'native/Unity/Assets');
    put(external, 'A.cs.meta', meta(a));
    fs.mkdirSync(path.dirname(root), { recursive: true });
    fs.symlinkSync(external, root, 'dir');
    assert.throws(() => scan(repo), /Symlink in Unity Assets path: native\/Unity\/Assets/);
    assert.deepEqual(fs.readFileSync(path.join(external, 'A.cs.meta')), meta(a));
  }));
test('linked native or Unity ancestors cannot substitute valid external Assets', () =>
  sandbox(dir => {
    for (const ancestor of ['native', 'native/Unity']) {
      const repo = path.join(dir, ancestor.replace('/', '-') + '-repo'),
        external = path.join(dir, ancestor.replace('/', '-') + '-outside'),
        link = path.join(repo, ancestor);
      const rest = ancestor === 'native' ? 'Unity/Assets/A.cs.meta' : 'Assets/A.cs.meta';
      put(external, rest, meta(a));
      fs.mkdirSync(path.dirname(link), { recursive: true });
      fs.symlinkSync(external, link, 'dir');
      assert.throws(
        () => scan(repo),
        error => error.message === `Symlink in Unity Assets path: ${ancestor}`,
      );
      assert.deepEqual(fs.readFileSync(path.join(external, rest)), meta(a));
    }
  }));
test('compiler preflight refuses invalid working metadata before compiler, with typed report', () =>
  sandbox(dir => {
    const fixture = path.join(dir, 'mockrepo'),
      output = path.join(dir, 'refused'),
      sentinel = path.join(dir, 'compiler-called');
    put(fixture, A, meta(a + 'f'));
    const dotnet = put(dir, 'not-dotnet', `#!/bin/sh\nprintf invoked > '${sentinel}'\nexit 5\n`);
    fs.chmodSync(dotnet, 0o755);
    const verifier = path.join(sourceRoot, 'native/tools/verify-sector-build.cjs');
    const editor = put(dir, 'Unity-6000.0.62f1/Editor/Unity', 'synthetic executable placeholder');
    const library = path.join(dir, 'Library');
    fs.mkdirSync(library);
    const result = cp.spawnSync(
      process.execPath,
      [
        verifier,
        '--repo',
        fixture,
        '--output',
        output,
        '--unity-editor',
        editor,
        '--dotnet',
        dotnet,
        '--library',
        library,
      ],
      { encoding: 'utf8', timeout: 20000 },
    );
    assert.equal(result.status, 1, result.stdout + '\n' + result.stderr);
    assert.equal(fs.existsSync(sentinel), false, 'no compiler host launched on invalid metadata');
    const metadata = JSON.parse(fs.readFileSync(path.join(output, 'metadata-preflight.json'), 'utf8'));
    const report = JSON.parse(fs.readFileSync(path.join(output, 'report.json'), 'utf8'));
    assert.deepEqual(kinds(metadata), ['invalid-guid']);
    assert.equal(metadata.findings[0].paths[0], A);
    assert.equal(report.pass, false);
    assert.deepEqual(report.compilations, []);
    assert.equal(fs.existsSync(path.join(output, 'source')), false, 'no compile source snapshot before metadata gate');
    assert.deepEqual(fs.readFileSync(path.join(fixture, A)), meta(a + 'f'));

    // Previously an Assets root link to valid metadata bypassed the validator.
    const external = path.join(dir, 'valid-external-assets'),
      assets = path.join(fixture, 'native/Unity/Assets'),
      linkedOutput = path.join(dir, 'linked-refused');
    put(external, 'A.cs.meta', meta(a));
    fs.unlinkSync(path.join(fixture, A));
    fs.rmdirSync(assets);
    fs.symlinkSync(external, assets, 'dir');
    const linked = cp.spawnSync(
      process.execPath,
      [
        verifier,
        '--repo',
        fixture,
        '--output',
        linkedOutput,
        '--unity-editor',
        editor,
        '--dotnet',
        dotnet,
        '--library',
        library,
      ],
      { encoding: 'utf8', timeout: 20000 },
    );
    assert.equal(linked.status, 2, linked.stdout + '\n' + linked.stderr); // fail-closed setup error
    const linkedReport = JSON.parse(fs.readFileSync(path.join(linkedOutput, 'report.json'), 'utf8'));
    assert.equal(linkedReport.pass, false);
    assert.deepEqual(linkedReport.compilations, []);
    assert.equal(fs.existsSync(sentinel), false, 'linked root must refuse compiler host');
    assert.equal(fs.existsSync(path.join(linkedOutput, 'source')), false);
    assert.deepEqual(fs.readFileSync(path.join(external, 'A.cs.meta')), meta(a));
  }));
