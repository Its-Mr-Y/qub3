// Preserve the suites' established root-relative fixture paths while organizing
// their source by purpose. Never copy the fixture auth module as a runtime file.
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');

const authFixture = 'tests/fixtures/site-stub-for-tests.js';
// Only these established root-relative suites/helpers belong to this runner.
// Direct tests/*.js and tests/*.cjs inputs are also supported. Native C# harness
// directories keep their own layout and run independently from native-core CI;
// flattening their tools would both break relative imports and collide by name.
const rootRelativeGroups = new Set(['browser', 'fixtures', 'integration', 'performance', 'protocol', 'unit']);
const hash = file => crypto.createHash('sha256').update(fs.readFileSync(file)).digest('hex');

function collectTests(repo) {
  const files = [];
  function visit(relative) {
    if (fs.lstatSync(path.join(repo, relative)).isSymbolicLink())
      throw Error('Test input must not be a symlink: ' + relative);
    for (const entry of fs.readdirSync(path.join(repo, relative), { withFileTypes: true })) {
      const source = path.posix.join(relative, entry.name);
      const filename = path.join(repo, source);
      if (fs.lstatSync(filename).isSymbolicLink()) throw Error('Test input must not be a symlink: ' + source);
      if (source === 'tests/legacy' || source === authFixture) continue;
      if (entry.isDirectory()) {
        if (relative === 'tests' && !rootRelativeGroups.has(entry.name)) continue;
        visit(source);
      } else if (entry.isFile() && /\.(?:c?js)$/.test(entry.name)) {
        files.push({ source, target: entry.name });
      }
    }
  }
  visit('tests');
  return files.sort((a, b) => a.source.localeCompare(b.source));
}

function stageTests(repo, stage) {
  const files = collectTests(repo);
  const names = new Set(fs.readdirSync(stage).map(name => name.toLowerCase()));
  // Validate the entire map before copying anything. A test must never replace
  // the real server, authentication, another test, or an existing staged input.
  for (const file of files) {
    const key = file.target.toLowerCase();
    if (names.has(key)) throw Error('Test fixture destination collision: ' + file.source + ' -> ' + file.target);
    names.add(key);
  }
  for (const file of files) {
    const source = path.join(repo, file.source);
    const target = path.join(stage, file.target);
    file.sha256 = hash(source);
    fs.copyFileSync(source, target, fs.constants.COPYFILE_EXCL);
    if (hash(target) !== file.sha256) throw Error('Staged test differs: ' + file.source);
  }
  return files;
}

module.exports = { authFixture, collectTests, stageTests };
