// Internal, offline owner-development import. Pinned to the reviewed browser catalog and media bytes.
// Usage: node native/tools/export-original-audio.cjs --export | --verify
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const root = path.resolve(__dirname, '../..');
const args = process.argv.slice(2);
const mode = args.shift();
let source = root;
let output = path.join(root, 'native/Unity/Assets/Resources/OriginalAudio');
while (args.length) {
  const key = args.shift(),
    value = args.shift();
  if (!value || !['--source', '--output'].includes(key))
    throw Error('Usage: --export|--verify [--source DIR] [--output DIR]');
  if (key === '--source') source = path.resolve(value);
  else output = path.resolve(value);
}
if (!['--export', '--verify'].includes(mode)) throw Error('Usage: --export|--verify [--source DIR] [--output DIR]');
if (output === source || output.startsWith(source + path.sep + 'public' + path.sep))
  throw Error('Output cannot overwrite source media');
const expected = [
  ['Enigma', '/music/enigma.wav', 36530390, '7656270e0d6fd63fea3cf07f87561501c804add97d7675236045e03e4b2f67d0', false],
  [
    'Stalled',
    '/music/stalled.wav',
    29587406,
    '18a178ef437e6e1c46891e4268fb6774bdbef54cfe9bcb9172a2923c6ceebe02',
    false,
  ],
  ['Fling', '/music/fling.mp3', 2732243, '37d0c8778069d0ae284ac8093376b619aa76a6b477875067fdf85552d050c911', false],
  ['Adrift', '/music/adrift.mp3', 2554819, '7121164b7acc0ed30733bfaf96dbb7a61b20804376060777f91fb02349287a42', false],
  ['Docked', '/music/docked.mp3', 2664533, '1abfca2db07135b77d13e7cd163f39262bc29ba154af100e01c924fcbf0a27f4', true],
];
const pinnedSource = {
  'shared.js': '95505362c1e81178f359cc1455f408dbc4e3a5f56da74e086bb2f058b6c0c394',
  'public/_partA.js': 'cc485f4a25172857217afe51dfe6128cb166851c00c098d5e9b97967c9223ece',
  'public/_partB.js': 'dd6c110fd2f79f1bdf31c054ef5260d6e5fb17d4d4954b068d0505d6c0cbda31',
  'public/_partC.js': '7788879635121674a217fc6fcf5298be6b06864a286bff7e09efbd22b041da9a',
};
const pinnedRoute = '49df7dab96c8d008534437e9fcdeb43cf50a45c71ffcf6efa1c04fd974257aea';
const hash = buffer => crypto.createHash('sha256').update(buffer).digest('hex');
const bytes = rel => fs.readFileSync(path.join(source, rel));
const checkFile = (file, size, digest) => {
  const data = fs.readFileSync(file);
  if (data.length !== size || hash(data) !== digest) throw Error('Missing or changed audio bytes: ' + file);
};
function run() {
  const sourceSha256 = {};
  for (const [rel, digest] of Object.entries(pinnedSource)) {
    sourceSha256[rel] = hash(bytes(rel));
    if (sourceSha256[rel] !== digest) throw Error('Reviewed source drift: ' + rel);
  }
  const server = bytes('server.js').toString('utf8');
  const start = server.indexOf('const musicPath =');
  const end = server.indexOf("if (u.pathname === '/api/health')", start);
  if (start < 0 || end <= start || hash(Buffer.from(server.slice(start, end))) !== pinnedRoute)
    throw Error('Reviewed server music routing drift');
  sourceSha256.serverMusicRoute = pinnedRoute;
  // Execute the real shared module, rather than trusting copied catalog text. No server or network.
  const three = require(path.join(root, 'node_modules/three'));
  const S = require(path.join(source, 'shared.js'))(three);
  if (!Array.isArray(S.MUSIC_TRACKS) || S.MUSIC_TRACKS.length !== expected.length)
    throw Error('Reviewed music catalog count changed');
  const tracks = expected.map(([title, route, size, digest, docked], i) => {
    const actual = S.MUSIC_TRACKS[i];
    if (
      !actual ||
      Object.keys(actual).sort().join(',') !== (docked ? 'docked,src,title' : 'src,title') ||
      actual.title !== title ||
      actual.src !== route ||
      !!actual.docked !== docked
    )
      throw Error('Reviewed music catalog/order changed: ' + i);
    const file = path.join(source, 'public', route.slice(1));
    checkFile(file, size, digest);
    return {
      title,
      resourceName: path.posix.basename(route, path.posix.extname(route)),
      route,
      docked,
      bytes: size,
      sha256: digest,
    };
  });
  const catalog = {
    tracks,
    aliases: { '/qub3menumusic.wav': '/music/enigma.wav', '/qub3spacemusic.wav': '/music/stalled.wav' },
    sourceSha256,
  };
  const text = JSON.stringify(catalog, null, 2) + '\n';
  if (mode === '--export') {
    fs.mkdirSync(output, { recursive: true });
    for (const track of tracks) {
      const dest = path.join(output, path.posix.basename(track.route));
      // Never follow pre-existing symlinks into another checkout or source files.
      if (fs.existsSync(dest) && !fs.statSync(dest, { throwIfNoEntry: false }).isFile())
        throw Error('Destination is not a regular file: ' + dest);
      if (fs.existsSync(dest) && fs.lstatSync(dest).isSymbolicLink()) throw Error('Destination is symlink: ' + dest);
      if (!fs.existsSync(dest))
        fs.copyFileSync(path.join(source, 'public', track.route.slice(1)), dest, fs.constants.COPYFILE_EXCL);
      checkFile(dest, track.bytes, track.sha256);
    }
    const catalogPath = path.join(output, 'catalog.json');
    if (fs.existsSync(catalogPath) && fs.lstatSync(catalogPath).isSymbolicLink()) throw Error('Catalog is symlink');
    fs.writeFileSync(catalogPath, text);
  } else {
    if (fs.readFileSync(path.join(output, 'catalog.json'), 'utf8') !== text)
      throw Error('Native catalog missing or changed');
    const allowed = new Set(['catalog.json']);
    for (const track of tracks) {
      const name = path.posix.basename(track.route);
      allowed.add(name);
      checkFile(path.join(output, name), track.bytes, track.sha256);
    }
    for (const name of fs.readdirSync(output))
      if (!allowed.has(name) && !name.endsWith('.meta')) throw Error('Unexpected native audio asset: ' + name);
  }
  console.log('OriginalAudio ' + mode.slice(2) + ': 5 catalog tracks, 2 route aliases, source and native SHA-256 OK');
}
try {
  run();
} catch (error) {
  console.error(error.message);
  process.exitCode = 1;
}
