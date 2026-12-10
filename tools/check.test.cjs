'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { execFileSync, spawnSync } = require('node:child_process');

test('staged checks reject partial formatting/build inputs and preserve unrelated edits', () => {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-check-'));
  const git = (...args) => execFileSync('git', args, { cwd: dir, encoding: 'utf8' });
  const write = (f, value) => {
    fs.mkdirSync(path.dirname(path.join(dir, f)), { recursive: true });
    fs.writeFileSync(path.join(dir, f), value);
  };
  const check = () => spawnSync(process.execPath, ['tools/check.cjs', '--staged'], { cwd: dir, encoding: 'utf8' });
  try {
    git('init');
    write('tools/check.cjs', fs.readFileSync(__filename.replace('.test.cjs', '.cjs')));
    // This fixture deliberately accepts formatting: the guard must reject before it runs.
    write('node_modules/prettier/bin/prettier.cjs', 'process.exit(0);\n');
    write('build.cjs', "require('node:fs').writeFileSync('build-ran', 'yes');\n");
    write('public/_partA.js', '// original\n');
    write('public/_client.js', '// generated\n');
    write('public/index.html', '<html></html>\n');
    write('notes.md', 'original\n');
    git('add', '.');
    git('-c', 'user.name=Test', '-c', 'user.email=test@example.invalid', 'commit', '-m', 'fixture');
    write('probe.cjs', 'const probe={a:1,b:2};\n');
    git('add', 'probe.cjs');
    write('probe.cjs', 'const probe = { a: 1, b: 2 };\n');
    assert.equal(check().status, 1);
    assert.match(check().stderr, /probe.cjs/);
    git('reset', '--', 'probe.cjs');
    write('public/_partA.js', '// staged change\n');
    git('add', 'public/_partA.js');
    write('public/_partA.js', '// original\n');
    assert.equal(check().status, 1);
    assert.equal(fs.existsSync(path.join(dir, 'build-ran')), false);
    assert.equal(git('show', ':public/_partA.js'), '// staged change\n');
    git('reset', '--', 'public/_partA.js');
    write('notes.md', 'staged docs\n');
    git('add', 'notes.md');
    write('public/_partA.js', '// unrelated unstaged work\n');
    assert.equal(check().status, 0);
    assert.equal(fs.readFileSync(path.join(dir, 'public/_partA.js'), 'utf8'), '// unrelated unstaged work\n');
    assert.equal(fs.existsSync(path.join(dir, 'build-ran')), false);
    // A deletion also changes the build and must trigger validation.
    git('rm', '-f', 'public/_partA.js');
    assert.equal(check().status, 0);
    assert.equal(fs.existsSync(path.join(dir, 'build-ran')), true);
  } finally {
    fs.rmSync(dir, { recursive: true, force: true });
  }
});
