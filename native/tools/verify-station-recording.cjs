const fs = require('node:fs'),
  path = require('node:path'),
  crypto = require('node:crypto');
const root = path.resolve(__dirname, '../..');
const fixture = JSON.parse(
  fs.readFileSync(path.resolve(root, process.argv[2] || 'native/fixtures/recorded-station-current.json'), 'utf8'),
);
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
console.log(
  'Verified ' +
    fixture.frames.length +
    ' recorded synthetic station frames and exact source hashes; no account credential fields',
);
