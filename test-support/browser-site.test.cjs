'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { mount } = require('./browser-site.cjs');
test('legacy renderer mount is localhost-only and preserves real account and WebSocket routing', async t => {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-browser-fixture-'));
  t.after(() => fs.rmSync(root, { recursive: true, force: true }));
  fs.mkdirSync(path.join(root, 'public'));
  fs.writeFileSync(path.join(root, 'public/index.html'), 'retained browser');
  fs.writeFileSync(path.join(root, 'public/_client.js'), 'retained javascript');
  const routed = [];
  const site = {
    route: (req, res, url) => {
      routed.push(url.pathname);
      return false;
    },
    authed: () => false,
  };
  const auth = site.authed;
  mount(site, root);
  const get = (url, ip = '127.0.0.1') =>
    new Promise(resolve => {
      let status, headers;
      const res = {
        writeHead: (s, h) => {
          status = s;
          headers = h;
        },
        end: b => resolve({ status, headers, body: String(b) }),
      };
      const handled = site.route({ url, socket: { remoteAddress: ip } }, res);
      if (!handled) resolve({ handled });
    });
  for (const url of ['/play', '/play/', '/index.html', '/play?renderer=webgpu']) {
    const r = await get(url);
    assert.equal(r.status, 200);
    assert.equal(r.body, 'retained browser');
    assert.equal(r.headers['cache-control'], 'no-store');
    assert.equal((await get(url, '192.0.2.1')).status, 403);
  }
  assert.equal((await get('/_client.js')).body, 'retained javascript');
  for (const url of ['/api/auth/login', '/api/auth/discord/start', '/login', '/ws', '/download', '/../secret'])
    assert.equal((await get(url)).handled, false);
  assert.deepEqual(routed, ['/api/auth/login', '/api/auth/discord/start', '/login', '/ws', '/download', '/secret']);
  assert.equal(site.authed, auth);
});
