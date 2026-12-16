'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const { descendants } = require('./process-tree.cjs');
test('cleanup selects only descendants, including detached groups, deepest first', () => {
  assert.deepEqual(descendants('12 11\n900 1\n10 50\n11 10\n13 10\n901 900\n', 10), [12, 13, 11]);
  assert.deepEqual(descendants('1 0\n22 1\n23 22\n', 10), []);
  assert.deepEqual(descendants('bad row\n0 10\n10 10\n', 10), []);
});
