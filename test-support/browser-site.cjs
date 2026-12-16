// Disposable legacy-renderer fixture only. Never imported by the runtime or included in a release.
// The production /play route stays retired. Real account/WebSocket handlers are not replaced.
'use strict';
const fs = require('node:fs');
const path = require('node:path');
function mount(site, root) {
  const original = site.route;
  site.route = (req, res, url = new URL(req.url, 'http://localhost')) => {
    const file = ['/play', '/play/', '/index.html'].includes(url.pathname)
      ? 'index.html'
      : url.pathname === '/_client.js'
        ? '_client.js'
        : null;
    if (!file) return original.call(site, req, res, url);
    if (!['127.0.0.1', '::1', '::ffff:127.0.0.1'].includes(req.socket?.remoteAddress)) {
      res.writeHead(403);
      res.end('Local fixture only');
      return true;
    }
    fs.readFile(path.join(root, 'public', file), (error, bytes) => {
      res.writeHead(error ? 404 : 200, {
        'content-type': file.endsWith('.js') ? 'text/javascript; charset=utf-8' : 'text/html; charset=utf-8',
        'cache-control': 'no-store',
      });
      res.end(error ? 'Fixture file missing' : bytes);
    });
    return true;
  };
}
module.exports = { mount };
