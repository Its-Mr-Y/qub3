'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const proof = require('./art-current-proof.cjs');
const root = path.resolve(__dirname, '../..');
test('current art preserves full models and frozen samples, rejecting semantic mutations', { timeout: 90000 }, () => {
  const generated = proof.generate(root);
  proof.compare(root, generated);
  const fresh = () => ({ models: new Map(generated.models), cases: structuredClone(generated.cases) });
  const mutations = [
    value => value.models.delete('art/fighter.bytes'),
    value => {
      const bytes = Buffer.from(value.models.get('art/fighter.bytes'));
      bytes[200] ^= 1;
      value.models.set('art/fighter.bytes', bytes);
    },
    value => {
      value.cases[0].samples[0].p[0] += 0.01;
    },
    value => {
      value.cases[0].samples[0].c[0] += 0.01;
    },
    value => {
      value.cases.find(c => c.lo.wep === 'flak').samples.find(s => s.index === 13068).c[0] -= 0.1;
    },
    value => {
      value.cases.find(c => c.lo.wep === 'flak').samples[0].p[0] += 0.01;
    },
    value => {
      value.cases.find(c => c.lo.wep === 'flak').lo.wep = 'unknown';
    },
  ];
  for (const mutate of mutations) {
    const value = fresh();
    mutate(value);
    assert.throws(() => proof.compare(root, value), 'semantic mutation must fail independently of source admission');
  }
});
test('current art rejects source or historical reference drift without Git objects', t => {
  const copy = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-art-receipt-'));
  t.after(() => fs.rmSync(copy, { recursive: true, force: true }));
  const files = Object.keys({ ...proof.receipt.source, ...proof.receipt.retained });
  for (const file of files) {
    const dest = path.join(copy, file);
    fs.mkdirSync(path.dirname(dest), { recursive: true });
    fs.copyFileSync(path.join(root, file), dest);
  }
  proof.admit(copy);
  for (const file of files) {
    const dest = path.join(copy, file),
      before = fs.readFileSync(dest);
    fs.appendFileSync(dest, '\n');
    assert.throws(() => proof.admit(copy), /receipt drift/);
    fs.writeFileSync(dest, before);
  }
  proof.admit(copy);
});
