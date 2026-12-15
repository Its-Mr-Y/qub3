const test = require('node:test');
const assert = require('node:assert/strict');
const path = require('node:path');
const { isolatedEnvironment } = require('./environment.cjs');
test('isolated fixtures preserve software rendering while rejecting production settings', () => {
  const input = {
    PATH: 'test-bin',
    CHROME_PATH: 'test-chrome',
    QUB3_SOFTWARE_WEBGL: '1',
    QUB3_DATA: 'production-data',
    QUB3_LEDGER: 'production-ledger',
    QUB3_SMTP_PASS: 'synthetic-password',
    QUB3_UNKNOWN: 'untrusted-setting',
    HOST: '0.0.0.0',
    PORT: '80',
    URL: 'https://example.invalid',
  };
  const output = isolatedEnvironment(input, 'fixture');
  assert.equal(output.QUB3_SOFTWARE_WEBGL, '1');
  assert.equal(output.CHROME_PATH, input.CHROME_PATH);
  assert.equal(output.PATH, input.PATH);
  assert.equal(output.QUB3_DATA, path.join('fixture', 'default-data', 'qub3.json'));
  assert.equal(output.QUB3_LEDGER, path.join('fixture', 'default-data', 'ledger.jsonl'));
  assert.equal(output.QUB3_SMTP_PASS, '');
  assert.equal(output.HOST, '127.0.0.1');
  for (const key of ['QUB3_UNKNOWN', 'PORT', 'URL']) assert.equal(output[key], undefined);
  assert.equal(input.QUB3_DATA, 'production-data');
});
test('software rendering is opt-in and cannot inject other values', () => {
  for (const value of [undefined, '', '0', 'true', '--unexpected-flag'])
    assert.equal(isolatedEnvironment({ QUB3_SOFTWARE_WEBGL: value }, 'fixture').QUB3_SOFTWARE_WEBGL, '0');
});
