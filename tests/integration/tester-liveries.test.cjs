const test = require('node:test');
const assert = require('node:assert/strict');
const crypto = require('node:crypto');
const fs = require('node:fs');
const http = require('node:http');
const os = require('node:os');
const path = require('node:path');
const { spawn } = require('node:child_process');
const { once } = require('node:events');
const { setTimeout: delay } = require('node:timers/promises');
const WebSocket = require('ws');
const { grantTesterLiveries } = require('./accounts');

const ids = ['flight-recorder', 'sounding-line', 'redshift', 'night-survey', 'event-horizon'];
const appId = '1234567';
const base = 'http://127.0.0.1:8420';
const read = file => JSON.parse(fs.readFileSync(file, 'utf8'));
const write = (file, value) => fs.writeFileSync(file, JSON.stringify(value));

test('each livery requires both exact thresholds and is awarded once', () => {
  for (const [i, n] of [1, 2, 3, 4, 10].entries()) {
    const a = {},
      seconds = n * 36000;
    grantTesterLiveries(a, seconds - 1, n);
    grantTesterLiveries(a, seconds, n - 1);
    assert.deepEqual(a.testerLiveries || [], ids.slice(0, i));
    assert.deepEqual(
      grantTesterLiveries(a, seconds, n).map(x => x.id),
      [ids[i]],
    );
    assert.deepEqual(grantTesterLiveries(a, seconds, n), []);
  }
});

async function until(fn, timeout = 5000) {
  const deadline = Date.now() + timeout;
  do {
    const value = await fn();
    if (value) return value;
    await delay(50);
  } while (Date.now() < deadline);
  throw Error('Timed out waiting for ' + fn);
}

test('verified launch, feedback, flight, persistence and the closed earning window', async t => {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-liveries-'));
  const file = path.join(dir, 'qub3.json'),
    outbox = path.join(dir, 'suggestions');
  fs.mkdirSync(outbox);
  const db = { accounts: {}, players: {}, sessions: {} },
    pilots = {},
    cookies = {};
  const tickets = new Map(),
    sockets = new Set();
  let serial = 0,
    child;
  function receipt(account, category) {
    return {
      id: (++serial).toString(16).padStart(32, '0'),
      account,
      category,
      text: 'Test flight feedback.',
      at: '2025-01-01T00:00:00Z',
      status: 'queued',
      attempts: 0,
    };
  }
  function pilot(id, seconds, receipts) {
    const tok = crypto.randomBytes(24).toString('hex'),
      session = crypto.randomBytes(24).toString('hex');
    db.accounts[id] = { id, user: id, tester: 'shared', pilot: tok, named: true };
    db.players[tok] = {
      callsign: id,
      picked: true,
      named: true,
      lo: { hull: 'fighter', paint: 2, trim: 1 },
      playSec: seconds,
    };
    db.sessions[crypto.createHash('sha256').update(session).digest('hex')] = { a: id, exp: Date.now() + 30 * 864e5 };
    pilots[id] = tok;
    cookies[id] = 'qub3_sess=' + session;
    for (let i = 0; i < receipts; i++) {
      const r = receipt(id, ['Suggestion', 'Balance', 'Bug report'][i % 3]);
      write(path.join(outbox, r.id + '.json'), r);
    }
  }
  pilot('veteran', 360000, 9);
  pilot('rookie', 35985, 1);
  pilot('late', 360000, 10);
  write(file, db);
  const veteranTicket = 'a1'.repeat(32),
    rookieTicket = 'b2'.repeat(32),
    lateTicket = 'c3'.repeat(32);
  tickets.set(veteranTicket, '76561198000000001');
  tickets.set(rookieTicket, '76561198000000002');
  tickets.set(lateTicket, '76561198000000003');
  const valve = http.createServer((req, res) => {
    const u = new URL(req.url, base),
      q = u.searchParams;
    const sid =
      u.pathname === '/ISteamUserAuth/AuthenticateUserTicket/v1/' &&
      q.get('identity') === 'qub3' &&
      tickets.get(q.get('ticket'));
    const ok = sid && [appId, '480'].includes(q.get('appid'));
    res.end(
      JSON.stringify({
        response: ok ? { params: { result: 'OK', steamid: sid } } : { error: { errordesc: 'Invalid test ticket' } },
      }),
    );
  });
  async function stop() {
    for (const ws of sockets) ws.terminate();
    sockets.clear();
    if (child && child.exitCode === null && !child.signalCode) {
      const exit = once(child, 'exit');
      child.kill();
      await exit;
    }
  }
  t.after(async () => {
    await stop();
    await new Promise(resolve => valve.close(resolve));
    fs.rmSync(dir, { recursive: true, force: true });
  });
  valve.listen(0, '127.0.0.1');
  await once(valve, 'listening');
  async function start(steamApp, earningApp) {
    child = spawn(process.execPath, ['server.js'], {
      cwd: __dirname,
      windowsHide: true,
      env: {
        ...process.env,
        PORT: '8420',
        ADMIN_PORT: '8421',
        HOST: '127.0.0.1',
        QUB3_DATA: file,
        QUB3_LEDGER: path.join(dir, 'ledger.jsonl'),
        QUB3_PLAY_PASS: 'fixture',
        QUB3_ACCOUNTS: 'on',
        STEAM_API: 'http://127.0.0.1:' + valve.address().port,
        STEAM_KEY: 'fixture',
        STEAM_APP: steamApp,
        QUB3_STEAM_PLAYTEST_APP_ID: earningApp,
        REQUIRE_STEAM: '',
      },
    });
    let output = '';
    for (const stream of [child.stdout, child.stderr]) stream.on('data', d => (output += d));
    // Cold CI runners can take more than five seconds to construct the world.
    // Give only startup the same readiness budget as the release health probe.
    await until(async () => {
      if (child.exitCode !== null || child.signalCode !== null) throw Error(output);
      return fetch(base + '/api/health').then(
        async r => r.ok && (await r.text()) === 'ok',
        () => false,
      );
    }, 30000);
  }
  async function connect(id, ticket) {
    const ws = new WebSocket(base.replace('http:', 'ws:') + '/ws', { headers: { cookie: cookies[id] } });
    const messages = [];
    sockets.add(ws);
    ws.on('message', data => {
      const m = JSON.parse(data);
      if (['welcome', 'refused', 'testerLiveries', 'liveryEquipped'].includes(m.t)) messages.push(m);
    });
    await once(ws, 'open');
    ws.send(JSON.stringify({ t: 'hello', steam: ticket ? { ticket } : undefined }));
    const welcome = await until(() => messages[0]);
    assert.equal(welcome.t, 'welcome');
    return { ws, messages, welcome };
  }
  const owned = async id => {
    const r = await fetch(base + '/api/account/me', { headers: { cookie: cookies[id] } });
    return (await r.json()).account.testerLiveries.map(x => x.id);
  };
  const submit = feedback =>
    fetch(base + '/api/suggestions', {
      method: 'POST',
      headers: {
        cookie: cookies.veteran,
        'content-type': 'application/json',
        origin: base,
      },
      body: JSON.stringify(feedback),
    });

  await start(appId, appId);
  await connect('veteran');
  assert.deepEqual(await owned('veteran'), []);
  assert.equal((await connect('veteran', 'ff'.repeat(32))).welcome.steam.ok, false);
  assert.deepEqual(await owned('veteran'), []);
  const veteran = await connect('veteran', veteranTicket);
  assert.deepEqual(
    (await until(() => veteran.messages[1])).owned.map(x => x.id),
    ids.slice(0, 4),
  );
  await connect('rookie', veteranTicket);
  assert.deepEqual(await owned('rookie'), []);
  const last = receipt('veteran', 'Bug report');
  assert.equal((await submit(last)).status, 202);
  assert.equal((await submit(last)).status, 200);
  assert.deepEqual(await owned('veteran'), ids);
  assert.deepEqual((await until(() => veteran.messages[2])).added, ['Event Horizon']);
  veteran.ws.send(JSON.stringify({ t: 'equipLivery', id: 'event-horizon' }));
  assert.equal((await until(() => veteran.messages[3])).id, '');
  assert.match(veteran.messages[3].error, /dock/i);
  const rookie = await connect('rookie', rookieTicket);
  assert.deepEqual(await owned('rookie'), []);
  rookie.ws.send(JSON.stringify({ t: 'equipLivery', id: 'event-horizon' }));
  assert.equal((await until(() => rookie.messages[1])).id, '');
  assert.ok(rookie.messages[1].error);
  rookie.ws.send(JSON.stringify({ t: 'sector' }));
  assert.deepEqual((await until(() => rookie.messages[2], 22000)).added, ['Flight Recorder']);
  await until(() => read(file).accounts.rookie.testerLiveries?.length === 1);
  let saved = read(file);
  assert.deepEqual(saved.accounts.veteran.testerLiveries, ids);
  assert.equal(saved.players[pilots.veteran].lo.paint, 2);
  assert.equal(saved.players[pilots.veteran].lo.trim, 1);
  await stop();

  // A durable receipt can outlive the pending account save after a process interruption.
  saved = read(file);
  saved.accounts.veteran.testerLiveries.pop();
  write(file, saved);
  await start(appId, appId);
  assert.deepEqual(await owned('veteran'), ids);
  await until(() => read(file).accounts.veteran.testerLiveries.length === 5);
  await stop();
  for (const [steamApp, earningApp] of [
    [appId, ''],
    [appId, '1234568'],
    ['480', '480'],
  ]) {
    await start(steamApp, earningApp);
    const returning = await connect('veteran');
    assert.equal(returning.welcome.acct.equippedLivery, '');
    assert.deepEqual(
      returning.welcome.acct.testerLiveries.map(x => x.id),
      ids,
    );
    await connect('late', lateTicket);
    assert.deepEqual(await owned('late'), []);
    await stop();
  }
});
