const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const runtimeDir = path.join(__dirname, '../Unity/Assets/QUB3/Runtime');
const host = [
  fs.readFileSync(path.join(runtimeDir, 'NativeApp.cs'), 'utf8'),
  ...fs
    .readdirSync(runtimeDir)
    .filter(f => /^NativeApp\.[^/]*\.cs$/.test(f))
    .sort()
    .map(f => fs.readFileSync(path.join(runtimeDir, f), 'utf8')),
].join('\n');
function contract(source) {
  assert.equal((source.match(/game\.OwnRegistrationAccepted \+= sourceNotices\.OwnRegistration;/g) || []).length, 1);
  assert.equal(
    (
      source.match(
        /if \(game != null && sourceNotices != null\) game\.OwnRegistrationAccepted -= sourceNotices\.OwnRegistration;\s*if \(game != null\) \{[^\n]*game\.NoticeAccepted -=/g,
      ) || []
    ).length,
    3,
  );
}
test('auth-failure, signout and destruction detach the exact source notice registration owner', () => contract(host));
test('each missing detach and unsafe null-owner teardown is rejected', () => {
  const line =
    'if (game != null && sourceNotices != null) game.OwnRegistrationAccepted -= sourceNotices.OwnRegistration;';
  let from = 0;
  for (let i = 0; i < 3; i++) {
    const index = host.indexOf(line, from);
    assert.ok(index >= 0);
    assert.throws(() => contract(host.slice(0, index) + host.slice(index + line.length)));
    from = index + line.length;
  }
  assert.throws(() => contract(host.replace('game != null && sourceNotices != null', 'game != null')));
});
