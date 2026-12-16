const fs = require('node:fs'),
  path = require('node:path'),
  crypto = require('node:crypto');
const root = path.resolve(__dirname, '../..');
const fileName = path.resolve(root, process.argv[2] || 'native/fixtures/recorded-station-current.json');
const recording = fs.readFileSync(fileName);
const fixture = JSON.parse(recording);
if (!fixture.synthetic || fixture.kind !== 'recorded-disposable-station') throw Error('Wrong station fixture');
for (const [file, hash] of Object.entries(fixture.sourceHashes)) {
  if (!['shared.js', 'native-protocol.cjs', 'server.js', 'trading.js'].includes(file))
    throw Error('Unexpected source key');
  if (
    crypto
      .createHash('sha256')
      .update(fs.readFileSync(path.join(root, file)))
      .digest('hex') !== hash
  )
    throw Error('Station source drift: ' + file + '; review and deliberately re-record');
}
if (Object.keys(fixture.sourceHashes).sort().join(',') !== 'native-protocol.cjs,server.js,shared.js,trading.js')
  throw Error('Complete station source receipts required');
if (!Array.isArray(fixture.frames) || fixture.frames.length === 0) throw Error('Station recording is empty');
const serialized = JSON.stringify(fixture);
if (/"(?:pass|password|cookie|authorization)":/i.test(serialized)) throw Error('Credentials must not be in recording');
if (path.basename(fileName) === 'recorded-station-v325-3.json') {
  // A fresh real-server run after the capital-beam fix. Keep both recordings
  // immutable, including the distinct measured unload distances and rewards.
  const assert = require('node:assert/strict');
  const { integrated, integratedCombat } = require('./current-source-receipts.json');
  const parent = fs.readFileSync(path.join(root, 'native/fixtures/recorded-station-v325.json'));
  const sha = bytes => crypto.createHash('sha256').update(bytes).digest('hex');
  assert.equal(process.env.QUB3_ORACLE_SOURCE || integratedCombat.version, 'current-v32.5-3');
  assert.equal(sha(parent), '3a7d50d8a2c0585965b395a7a9ab2807fdcf71de85f3a67b9508969a5ddf3550');
  assert.equal(sha(recording), '3b35b6db089a77836557b76bbe0ff71d920f164fedee356a886dddb36733bf20');
  const previous = JSON.parse(parent);
  assert.equal(previous.sourceHashes['server.js'], integrated.files['server.js']);
  assert.deepEqual(fixture.sourceHashes, {
    ...previous.sourceHashes,
    'server.js': integratedCombat.files['server.js'],
  });
}
console.log(
  'Verified ' +
    fixture.frames.length +
    ' recorded synthetic station frames and exact source hashes; no account credential fields',
);
