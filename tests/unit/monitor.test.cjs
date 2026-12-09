const test = require('node:test'),
  assert = require('node:assert/strict'),
  fs = require('fs'),
  os = require('os'),
  path = require('path'),
  http = require('http');
const { create } = require('./monitor');
async function fixture(t, options = {}) {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-monitor-')),
    at = Date.now(),
    sent = [];
  const DB = {
    players: {
      secretToken: {
        callsign: 'Pilot <script>',
        playSec: 9000,
        rating: 1200,
        w: 3,
        l: 1,
        matches: 4,
        kills: 12,
        deaths: 6,
        credits: 456,
        skills: { mining: 100 },
        flog: { fish1: 2 },
        lo: { hull: 'fighter' },
      },
    },
    accounts: {
      admin: { id: 'admin', user: 'mr_y-old', tester: 't1', testerLabel: 'Alpha', pilot: 'secretToken' },
      tester: { id: 'tester', user: 'tester', tester: 't2', testerLabel: 'Beta', pilot: 'secretToken' },
    },
  };
  const ACC = { account: req => DB.accounts[req.headers.cookie] || null };
  fs.writeFileSync(
    path.join(dir, 'testers.json'),
    JSON.stringify({
      secret: 'registry-secret',
      testers: [
        { id: 't1', label: 'Alpha', hash: 'never-export' },
        { id: 't2', label: 'Beta' },
        { id: 'unused', label: 'Not yet playing' },
      ],
    }),
  );
  fs.writeFileSync(
    path.join(dir, 'tester-sessions.jsonl'),
    JSON.stringify({
      id: 't2',
      label: 'Beta',
      acct: 'tester',
      pid: 'public-pid',
      pilot: 'Pilot',
      start: new Date(at - 3600e3).toISOString(),
      end: new Date(at - 1800e3).toISOString(),
      secs: 1800,
      ip: 'private-ip',
    }) + '\nmalformed\n',
  );
  const live = [
    {
      tok: 'secretToken',
      prof: DB.players.secretToken,
      acct: DB.accounts.tester,
      ws: { readyState: 1 },
      monitorStart: at - 600e3,
      match: { cfg: { name: 'Haven' } },
    },
  ];
  const settings = {
    DB,
    ACC,
    S: { HULLS: { fighter: { name: 'Fighter' } }, FISH: { fish1: { n: 'Moonfish' } }, levelOf: () => 2 },
    dataDir: dir,
    publicDir: path.join(__dirname, 'public'),
    pidOf: () => 'public-pid',
    connections: () => live,
    adminUsers: 'mr_y-old',
    log() {},
    transport: {
      async sendMail(m) {
        sent.push(m);
        if (options.fail) throw Error('Temporary SMTP failure');
        return { accepted: ['dev@qub3.dev'] };
      },
    },
  };
  const monitor = create(settings);
  const server = http.createServer((req, res) => {
    if (!monitor.route(req, res, new URL(req.url, 'http://x'))) {
      res.writeHead(404);
      res.end();
    }
  });
  await new Promise(r => server.listen(0, '127.0.0.1', r));
  t.after(async () => {
    monitor.close();
    await new Promise(r => server.close(r));
    fs.rmSync(dir, { recursive: true, force: true });
  });
  const base = 'http://127.0.0.1:' + server.address().port;
  const request = (url, cookie, body, headers = {}) =>
    fetch(base + url, {
      method: body === undefined ? 'GET' : 'POST',
      headers: { ...(cookie ? { cookie } : {}), 'content-type': 'application/json', ...headers },
      ...(body === undefined ? {} : { body: JSON.stringify(body) }),
      redirect: 'manual',
    });
  return { DB, live, dir, monitor, settings, sent, request, base };
}
const suggestion = (id = 'a'.repeat(32)) => ({ id, category: 'Suggestion', text: 'Please add a moonfish aquarium.' });
test('dashboard authenticates every route, exports only public stats, includes unused testers and live sessions', async t => {
  const f = await fixture(t);
  for (const route of ['/api/monitor', '/monitor/app.js', '/monitor/style.css']) {
    assert.equal((await f.request(route)).status, 401);
    assert.equal((await f.request(route, 'tester')).status, 403);
  }
  assert.equal((await f.request('/monitor')).status, 302);
  assert.equal((await f.request('/monitor', 'admin')).status, 200);
  const r = await f.request('/api/monitor', 'admin'),
    data = await r.json();
  assert.equal(data.summary.online, 1);
  assert.equal(data.summary.testers, 3);
  assert.equal(data.summary.playSec, 9000);
  assert.equal(data.testers.find(t => t.id === 'unused').pilots.length, 0);
  const beta = data.testers.find(t => t.id === 't2');
  assert.equal(beta.sessions, 2);
  assert.equal(beta.pilots[0].activity, 'Haven');
  assert.equal(beta.pilots[0].catches[0].name, 'Moonfish');
  assert.equal(beta.connectedSec, 2400);
  for (const secret of ['secretToken', 'registry-secret', 'never-export', 'private-ip'])
    assert.ok(!JSON.stringify(data).includes(secret));
  f.DB.accounts.admin.disabled = true;
  assert.equal((await f.request('/api/monitor', 'admin')).status, 403);
});
test('suggestions validate authentication, method, origin, body, rate limits, idempotency and mail destination', async t => {
  const f = await fixture(t);
  assert.equal((await f.request('/api/suggestions')).status, 405);
  assert.equal((await f.request('/api/suggestions', null, suggestion())).status, 401);
  assert.equal(
    (await f.request('/api/suggestions', 'tester', suggestion(), { origin: 'https://evil.example' })).status,
    403,
  );
  assert.equal((await f.request('/api/suggestions', 'tester', { ...suggestion(), text: 'x' })).status, 400);
  assert.equal(
    (await f.request('/api/suggestions', 'tester', { ...suggestion(), text: 'x'.repeat(18001) })).status,
    413,
  );
  let r = await f.request('/api/suggestions', 'tester', suggestion());
  assert.equal(r.status, 202);
  assert.equal((await r.json()).status, 'queued');
  await new Promise(r => setTimeout(r, 40));
  await f.monitor.deliver();
  assert.equal(f.sent.length, 1);
  assert.equal(f.sent[0].to, 'dev@qub3.dev');
  assert.match(f.sent[0].text, /Please add a moonfish aquarium/);
  assert.equal((await f.request('/api/suggestions', 'tester', suggestion())).status, 200);
  assert.equal(f.sent.length, 1);
  assert.equal((await f.request('/api/suggestions', 'admin', suggestion())).status, 409);
  assert.equal((await f.request('/api/suggestions', 'tester', suggestion('b'.repeat(32)))).status, 429);
  const record = JSON.parse(fs.readFileSync(path.join(f.dir, 'suggestions', 'a'.repeat(32) + '.json')));
  assert.equal(record.status, 'sent');
});
test('SMTP failure keeps durable text, retries after restart and does not report delivery', async t => {
  const options = { fail: true },
    f = await fixture(t, options);
  assert.equal((await f.request('/api/suggestions', 'tester', suggestion())).status, 202);
  await new Promise(r => setTimeout(r, 40));
  const p = path.join(f.dir, 'suggestions', 'a'.repeat(32) + '.json'),
    r = JSON.parse(fs.readFileSync(p));
  assert.equal(r.status, 'queued');
  assert.equal(r.attempts, 1);
  assert.ok(r.nextAttempt > Date.now());
  options.fail = false;
  r.nextAttempt = 0;
  fs.writeFileSync(p, JSON.stringify(r));
  f.monitor.close();
  const restarted = create(f.settings);
  t.after(() => restarted.close());
  await new Promise(r => setTimeout(r, 40));
  await restarted.deliver();
  assert.equal(JSON.parse(fs.readFileSync(p)).status, 'sent');
  assert.equal(f.sent.length, 2);
});
