// Internal, offline owner-development import. Pinned to the reviewed browser catalog and media bytes.
// Usage: node native/tools/export-original-audio.cjs --current --export | --verify
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../..');
const currentMode = process.argv.includes('--current');
const args = process.argv.slice(2).filter(a => a !== '--current');
const catalogName = currentMode ? 'catalog-current-v325.json' : 'catalog.json';
const mode = args.shift();
let source = root;
let output = path.join(root, 'native/Unity/Assets/Resources/OriginalAudio');
while (args.length) {
  const key = args.shift(),
    value = args.shift();
  if (!value || !['--source', '--output'].includes(key))
    throw Error('Usage: --export|--verify [--current] [--source DIR] [--output DIR]');
  if (key === '--source') source = path.resolve(value);
  else output = path.resolve(value);
}
if (!['--export', '--verify'].includes(mode))
  throw Error('Usage: --export|--verify [--current] [--source DIR] [--output DIR]');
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
const historicalSource = Object.freeze({
  'shared.js': '0fd147a7c933166d288da229da20e8e6a5711a8fdfb0612052fcc338f4e416fd',
  'public/_partA.js': 'cc485f4a25172857217afe51dfe6128cb166851c00c098d5e9b97967c9223ece',
  'public/_partB.js': 'dd6c110fd2f79f1bdf31c054ef5260d6e5fb17d4d4954b068d0505d6c0cbda31',
  'public/_partC.js': '7788879635121674a217fc6fcf5298be6b06864a286bff7e09efbd22b041da9a',
});
// Current receipt is separate from the immutable original receipt. Admission is also
// gated by the explicit five-track catalog, route-segment hash and every media byte
// below; unrelated browser/gravity changes cannot bless different audio.
const currentSource = Object.freeze({
  'shared.js': 'f779c7cb406b4773a6249f18236194cf286914eb8918e3254ac8ff3f7e2a2f18',
  'public/_partA.js': '33adc9034151115ff6ada06e22c6cac1ce537d8e8b3b075127394386dc3dd030',
  'public/_partB.js': '25b1f94a0534529bb46ac2b29f4b95db37f978df6f3ce693dec71e9bbbee7f70',
  'public/_partC.js': '016028f5c336df107190d570556d13de9114601614fbc67d83abfdbf1ff5e40b',
});
// Owner-reviewed guidance-only edit: this receipt is versioned rather than
// rewriting the retained catalog. Prove normalization back to the prior bytes.
const guidanceSource = Object.freeze({
  ...currentSource,
  'public/_partB.js': '5e3a8016efef0ffc92f69a08c73450951aed0c07f0aadf42f8b3b2337d965d2c',
});
const pinnedRoute = '49df7dab96c8d008534437e9fcdeb43cf50a45c71ffcf6efa1c04fd974257aea';
// Launcher redirects expanded this enclosing route segment. Exercise audio-only
// routing independently below rather than assuming a new whole-segment hash is proof.
const currentRoute = '0a5cfe9181f52fb3496e47fb35e95f600e7373243f77d88276a4de89bb2f98bc';
const hash = buffer => crypto.createHash('sha256').update(buffer).digest('hex');
const bytes = rel => fs.readFileSync(path.join(source, rel));
const checkFile = (file, size, digest) => {
  const data = fs.readFileSync(file);
  if (data.length !== size || hash(data) !== digest) throw Error('Missing or changed audio bytes: ' + file);
};
// Execute complete real routing statements with deterministic filesystem/response
// stubs. No server, network, credentials, downloads or actual playback is involved.
function verifyMusicRouting(route, S) {
  const aliases = [
    ['/qub3menumusic.wav', expected[0]],
    ['/qub3spacemusic.wav', expected[1]],
  ];
  const requests = [...expected.map(track => [track[1], track]), ...aliases];
  function request(url, method = 'GET', range = '', missing = false) {
    const result = {};
    const script = `(function () { ${route} })()`;
    vm.runInNewContext(
      script,
      {
        S,
        path,
        u: { pathname: url },
        PUB: '/synthetic-public',
        DLDIR: '/synthetic-downloads',
        req: { method, headers: { range } },
        res: {
          writeHead(status, headers) {
            result.status = status;
            result.headers = headers;
          },
          end(body) {
            result.ended = true;
            result.body = body;
          },
        },
        fs: {
          readFileSync() {
            throw Error('Audio request must not read launcher metadata');
          },
          stat(file, callback) {
            result.file = file;
            const track = expected.find(t => file === path.join('/synthetic-public', t[1].slice(1)));
            assert.ok(track, 'Audio must resolve only inside public/music');
            callback(missing ? Error('missing') : null, { isFile: () => true, size: track[2] });
          },
          createReadStream(file, options) {
            result.stream = { file, options };
            return {
              pipe() {
                result.piped = true;
              },
            };
          },
        },
      },
      { timeout: 3000 },
    );
    return result;
  }
  for (const [url, track] of requests) {
    const file = path.join('/synthetic-public', track[1].slice(1));
    const mime = track[1].endsWith('.wav') ? 'audio/wav' : 'audio/mpeg';
    for (const method of ['GET', 'HEAD']) {
      const full = request(url, method);
      assert.equal(full.status, 200, url + ' full status');
      assert.equal(full.file, file, url + ' resolved file');
      assert.equal(full.headers['content-type'], mime);
      assert.equal(full.headers['content-length'], track[2]);
      assert.equal(full.headers['accept-ranges'], 'bytes');
      assert.equal(!!full.piped, method === 'GET', 'HEAD must not stream bytes');
      for (const [range, a, b] of [
        ['bytes=2-5', 2, 5],
        ['bytes=-4', track[2] - 4, track[2] - 1],
        ['bytes=7-', 7, track[2] - 1],
      ]) {
        const part = request(url, method, range);
        assert.equal(part.status, 206);
        assert.equal(part.headers['content-range'], `bytes ${a}-${b}/${track[2]}`);
        assert.equal(part.headers['content-length'], b - a + 1);
        assert.equal(!!part.piped, method === 'GET');
        if (method === 'GET') {
          assert.equal(part.stream.file, file);
          assert.equal(part.stream.options.start, a);
          assert.equal(part.stream.options.end, b);
        }
      }
    }
    for (const range of [`bytes=${track[2]}-`, 'bytes=8-2']) {
      const invalid = request(url, 'GET', range);
      assert.equal(invalid.status, 416);
      assert.equal(invalid.headers['content-range'], `bytes */${track[2]}`);
      assert.ok(!invalid.stream);
    }
    assert.equal(request(url, 'GET', '', true).status, 404);
  }
  for (const url of ['/music/not-reviewed.mp3', '/music/../server.js'])
    assert.ok(!request(url).file, 'Unknown audio route is not admitted');
}
function run() {
  const sourceSha256 = {};
  for (const rel of Object.keys(historicalSource)) sourceSha256[rel] = hash(bytes(rel));
  if (
    ![historicalSource, currentSource, ...(currentMode ? [guidanceSource] : [])].some(receipt =>
      Object.entries(receipt).every(([rel, digest]) => sourceSha256[rel] === digest),
    )
  )
    throw Error('Reviewed source drift: audio requires a complete historical or current receipt');
  if (currentMode && sourceSha256['public/_partB.js'] === guidanceSource['public/_partB.js']) {
    const normalized = bytes('public/_partB.js')
      .toString('utf8')
      .replace(
        'Mine in Haven or start in Solara Belt (Lv 1–10). The Drift has pirates. Black Rim has Hunters (Lv 50–60 PvE). You keep your cargo on death.',
        'Haven is safe. The Drift has pirates but keeps your items on death. Black Rim has open PvP. Your cargo drops on death and you keep your fitted modules.',
      );
    assert.equal(
      hash(normalized),
      currentSource['public/_partB.js'],
      'Only the reviewed guidance changed in audio source',
    );
  }
  const retained = path.join(root, 'native/Unity/Assets/Resources/OriginalAudio/catalog.json');
  if (currentMode)
    assert.equal(
      hash(fs.readFileSync(retained)),
      '1e1bc72f0bd73c50cbd809718767a5386d375b3e615258347a1f8710c7b14c85',
      'Retained audio catalog bytes',
    );
  const server = bytes('server.js').toString('utf8');
  const start = server.indexOf('const musicPath =');
  const end = server.indexOf("if (u.pathname === '/api/health')", start);
  const route = server.slice(start, end);
  const routeHash = hash(Buffer.from(route));
  if (start < 0 || end <= start || ![pinnedRoute, currentRoute].includes(routeHash))
    throw Error('Reviewed server music routing drift');
  sourceSha256.serverMusicRoute = routeHash;
  // Execute the real shared module, rather than trusting copied catalog text. No server or network.
  const three = require(path.join(root, 'node_modules/three'));
  const S = require(path.join(source, 'shared.js'))(three);
  if (!Array.isArray(S.MUSIC_TRACKS) || S.MUSIC_TRACKS.length !== expected.length)
    throw Error('Reviewed music catalog count changed');
  verifyMusicRouting(route, S);
  // Behavioral negative controls are not rejected merely by the segment hash.
  for (const [before, after] of [
    ["? '/music/enigma.wav'", "? '/music/stalled.wav'"],
    ["wav: 'audio/wav'", "wav: 'text/plain'"],
    ['music ? PUB : DLDIR', 'DLDIR'],
    ["if (req.method === 'HEAD') return res.end();", 'if (false) return res.end();'],
    ['let a = rg[1] ? +rg[1]', 'let a = rg[1] ? +rg[1] + 1'],
  ]) {
    assert.ok(route.includes(before), 'Music negative control target exists: ' + before);
    assert.throws(
      () => verifyMusicRouting(route.replace(before, after), S),
      undefined,
      'Changed route behavior must fail: ' + before,
    );
  }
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
    const catalogPath = path.join(output, catalogName);
    if (fs.existsSync(catalogPath) && fs.lstatSync(catalogPath).isSymbolicLink()) throw Error('Catalog is symlink');
    fs.writeFileSync(catalogPath, text);
  } else {
    if (fs.readFileSync(path.join(output, catalogName), 'utf8') !== text)
      throw Error('Native catalog missing or changed');
    const allowed = new Set(['catalog.json', 'catalog-current-v325.json']);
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
