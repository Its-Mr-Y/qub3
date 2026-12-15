// In-memory disposable HTTP adapter, executing the ACTUAL source accounts.js route.
// No persistent saves, credentials from production, email or admin API are read.
'use strict';
const http = require('node:http');
const accounts = require(process.argv[2] + '/accounts.js');
const DB = { accounts: {}, users: {}, sessions: {} };
const named = new Set();
let next = 0;
accounts.init({
  DB,
  save() {},
  log() {},
  publicDir: process.argv[2] + '/public',
  secureCookies: false,
  pilots: {
    exists: tok => named.has(tok),
    create(name) {
      const tok = String(++next).padStart(48, '0');
      named.add(tok);
      return tok;
    },
    nameTaken: () => false,
    cleanName: x => (typeof x === 'string' && x.trim().length > 0 && x.trim().length <= 16 ? x.trim() : null),
    setName() {},
    pidOf: () => 'fixture',
    byPid: () => null,
    claimable: () => false,
  },
  tester: {
    fromPassword: async x => (x === 'fixture-invite' ? { id: 'local', label: 'Fixture' } : null),
    fromReq: () => null,
    active: () => true,
    pilotsOf: async () => [],
  },
});
const server = http.createServer((req, res) => {
  const u = new URL(req.url, 'http://localhost');
  if (!accounts.route(req, res, u)) {
    res.writeHead(404);
    res.end();
  }
});
server.listen(0, '127.0.0.1', () => console.log('PORT=' + server.address().port));
process.on('SIGTERM', () => server.close());
