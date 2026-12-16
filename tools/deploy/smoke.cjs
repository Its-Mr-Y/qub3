'use strict';
const { createRequire } = require('node:module');
const path = require('node:path');
const { sha } = require('./common.cjs');
async function smoke(base, m, root) {
  const get = (url, options = {}) =>
    fetch(new URL(url, base), { redirect: 'manual', signal: AbortSignal.timeout(15000), ...options });
  const versionResponse = await get('/api/version');
  if (!versionResponse.ok) throw Error('/api/version did not succeed');
  const version = await versionResponse.json();
  if (
    version.commit !== m.commit ||
    version.build !== m.build ||
    version.builtAt !== m.builtAt ||
    version.unchanged !== true ||
    version.changedFiles !== 0
  )
    throw Error('Release identity/integrity mismatch');
  for (const [url, expected] of [
    ['/api/health', 200],
    ['/login', 200],
    ['/', 200],
    ['/play', 200],
  ]) {
    const res = await get(url);
    if (res.status !== expected) throw Error(`${url}: HTTP ${res.status}`);
    const body = await res.text();
    if (
      url === '/' &&
      (!body.includes('href="/#guide"') || !body.includes('id="skills"') || !body.includes('id="gear"'))
    )
      throw Error('Pilot guide is missing skills or gear.');
    if (url === '/api/health' && body !== 'ok') throw Error('Health response changed');
    if (
      url === '/play' &&
      (!body.includes('href="/download/QUB3-Launcher.exe"') ||
        !body.includes('href="/download/QUB3-Launcher-macOS.zip"') ||
        body.includes("const BUILD='"))
    )
      throw Error('Retired /play must serve the Windows and macOS launcher links.');
  }
  for (const [file, hash] of Object.entries(m.files)) {
    if (file !== 'shared.js' && !/^public\/(media|assets)\//.test(file)) continue;
    // Retained v1 tools are historical assets; the server routes the v2 replacements.
    if (/\/(mining-laser|fishing-rig)-v1\.png$/.test(file)) continue;
    const res = await get('/' + file.replace(/^public\//, ''));
    if (res.status !== 200 || sha(Buffer.from(await res.arrayBuffer())) !== hash)
      throw Error('Public asset differs: ' + file);
  }
  const bad = await get('/login', { headers: { Cookie: 'x=%' } });
  if (bad.status !== 200) throw Error('Malformed cookie rejected unexpectedly');
  await bad.arrayBuffer();
  const { WebSocket } = createRequire(path.join(root, 'package.json'))('ws');
  await new Promise((resolve, reject) => {
    const url = new URL('/ws', base);
    url.protocol = url.protocol === 'https:' ? 'wss:' : 'ws:';
    const ws = new WebSocket(url);
    const timer = setTimeout(() => {
      ws.terminate();
      reject(Error('WebSocket timeout'));
    }, 15000);
    ws.on('error', e => {
      clearTimeout(timer);
      reject(e);
    });
    ws.on('close', code => {
      clearTimeout(timer);
      code === 4003 ? resolve() : reject(Error('WebSocket auth: ' + code));
    });
  });
}
module.exports = { smoke };
