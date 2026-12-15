// real accounts.js over TLS with Secure cookies, plus a /ws that reports whether the cookie arrived
const https = require('https'),
  fs = require('fs');
const http = require('http');
const WS = require(process.argv[3] + '/node_modules/ws');
const orig = http.createServer;
http.createServer = h => https.createServer({ key: fs.readFileSync('k.pem'), cert: fs.readFileSync('c.pem') }, h);
let src = fs
  .readFileSync(process.argv[2] + '/native/tests/account-fixture.cjs', 'utf8')
  .replace('secureCookies: false', 'secureCookies: true')
  .replace("'127.0.0.1', () =>", "'127.0.0.1', () => {attach(server);")
  .replace('server.address().port));', 'server.address().port)});');
global.attach = s =>
  new WS.WebSocketServer({ server: s, path: '/ws' }).on('connection', (w, q) => {
    const a = accountsMod.account(q);
    console.log('WS cookie=' + !!q.headers.cookie + ' account=' + (a ? a.user : null));
    w.send(JSON.stringify({ t: 'welcome', ok: !!a }));
  });
const accountsMod = require(process.argv[2] + '/accounts.js');
global.accountsMod = accountsMod;
new Function('require', 'process', src)(require, { ...process, argv: process.argv, on: process.on.bind(process) });
