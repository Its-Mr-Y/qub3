const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const root = path.resolve(__dirname, '../..');
const browser = fs.readFileSync(path.join(root, 'public/_partA.js'), 'utf8');
const begin = browser.indexOf('function fishLines(dt) {');
const end = browser.indexOf('// the mining beam:', begin + 1);
assert.ok(begin >= 0 && end > begin);
const original = browser.slice(begin, end);
const view = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeFishingView.cs'), 'utf8');
function contract(source) {
  const draw = source.slice(source.indexOf('public void Draw(Game game,'));
  assert.match(draw, /!game\.FishingScopeCurrent\(\)\) \{ Clear\(\); return; \}/);
  const guard = draw.indexOf('if (!game.Fishing.HasLines) { Clear(); return; }');
  assert.ok(guard >= 0 && guard < draw.indexOf('sceneCache.TryFrame('), 'idle must skip world validation');
  assert.ok(guard < draw.indexOf('EnsureResources();'), 'idle must skip mesh/material allocation');
  assert.match(source, /ClearVisuals\(\); sceneCache\.Retire\(\); owner = null; world = null;/);
}
test('execute original fishLines: absent lines perform no geometry or scene work', () => {
  const ship = { fl: null };
  Object.defineProperty(ship, 'alive', {
    get() {
      throw Error('idle line touched ship work');
    },
  });
  vm.runInNewContext(original + '; fishLines(.016);', { G: { ships: [ship, { fl: undefined }] } });
  let removed = 0;
  vm.runInNewContext(original + '; fishLines(.016);', {
    G: { ships: [{ fl: {}, alive: false }] },
    fishLine(_ship, line) {
      assert.equal(line, null);
      removed++;
    },
  });
  assert.equal(removed, 1, 'an actual dead line still needs source removal');
});
test('native empty-line path clears visuals/cache before all expensive world and resource work', () => {
  contract(view);
  assert.throws(() => contract(view.replace('if (!game.Fishing.HasLines) { Clear(); return; }', '')));
  assert.throws(() =>
    contract(
      view.replace(
        'if (!game.Fishing.HasLines) { Clear(); return; }',
        'if (game.Fishing.HasLines) { Clear(); return; }',
      ),
    ),
  );
  assert.throws(() =>
    contract(
      view.replace(
        'ClearVisuals(); sceneCache.Retire(); owner = null; world = null;',
        'ClearVisuals(); owner = null; world = null;',
      ),
    ),
  );
});
