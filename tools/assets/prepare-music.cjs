// Lossless PCM trim apart from a short fade; the original upload stays untouched.
const fs = require('node:fs'),
  path = require('node:path'),
  assert = require('node:assert/strict');
if (!process.argv[2] || !process.argv[3])
  throw Error(
    'Usage: node tools/assets/prepare-music.cjs <original menu WAV> <space WAV> [trim seconds]. Normal builds use the checked-in WAV assets.',
  );
const source = path.resolve(process.argv[2]),
  spaceSource = path.resolve(process.argv[3]);
const b = fs.readFileSync(source),
  chunks = [];
assert.equal(b.toString('ascii', 0, 4), 'RIFF');
assert.equal(b.toString('ascii', 8, 12), 'WAVE');
for (let i = 12; i + 8 <= b.length;) {
  const size = b.readUInt32LE(i + 4);
  chunks.push({ id: b.toString('ascii', i, i + 4), data: b.subarray(i + 8, i + 8 + size) });
  i += 8 + size + (size % 2);
}
const fmt = chunks.find(c => c.id === 'fmt ').data,
  data = chunks.find(c => c.id === 'data').data;
assert.equal(fmt.readUInt16LE(0), 1);
assert.equal(fmt.readUInt16LE(14), 24);
const rate = fmt.readUInt32LE(4),
  align = fmt.readUInt16LE(12),
  channels = fmt.readUInt16LE(2),
  trimSeconds = Number(process.argv[4] || 5),
  fadeSeconds = 0.75;
assert.ok(trimSeconds > 0 && Number.isFinite(trimSeconds));
const frames = data.length / align,
  keep = frames - Math.round(trimSeconds * rate),
  fade = Math.round(fadeSeconds * rate);
assert.ok(keep > fade);
const trimmed = Buffer.from(data.subarray(0, keep * align));
for (let i = 0; i < fade; i++) {
  const gain = (fade - 1 - i) / (fade - 1);
  for (let c = 0; c < channels; c++) {
    const offset = (keep - fade + i) * align + c * 3;
    trimmed.writeIntLE(Math.round(trimmed.readIntLE(offset, 3) * gain), offset, 3);
  }
}
const pcm = Buffer.alloc(44 + trimmed.length);
pcm.write('RIFF');
pcm.writeUInt32LE(pcm.length - 8, 4);
pcm.write('WAVEfmt ', 8);
pcm.writeUInt32LE(16, 16);
fmt.copy(pcm, 20, 0, 16);
pcm.write('data', 36);
pcm.writeUInt32LE(trimmed.length, 40);
trimmed.copy(pcm, 44);
assert.ok(pcm.subarray(44, 44 + (keep - fade) * align).equals(data.subarray(0, (keep - fade) * align)));
const musicDir = path.join(__dirname, '../../public/music');
fs.mkdirSync(musicDir, { recursive: true });
fs.writeFileSync(path.join(musicDir, 'enigma.wav'), pcm);
fs.copyFileSync(spaceSource, path.join(musicDir, 'stalled.wav'));
console.log(
  JSON.stringify(
    { originalSeconds: frames / rate, trimSeconds, fadeSeconds, editedSeconds: keep / rate, originalSource: source },
    null,
    2,
  ),
);
