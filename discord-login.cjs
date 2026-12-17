'use strict';
// Native OAuth and the older private Dockbot codes are independent proofs
// of the same Discord user ID. Neither requires a bot token in the game.
const net = require('node:net');
const fs = require('node:fs');
const crypto = require('node:crypto');
const hash = value => crypto.createHash('sha256').update(value).digest('hex');
const clientId = '1582802308234743961';
const redirectUri = 'http://127.0.0.1:43821/discord/callback';
const random = () => crypto.randomBytes(32).toString('base64url');
const valid = input => typeof input === 'string' && /^[\w-]{43}$/.test(input);

function identity(id, name) {
  if (typeof id !== 'string' || !/^\d{16,22}$/.test(id) || typeof name !== 'string' || !/^[\w.]{2,32}$/i.test(name))
    throw Error('Invalid Discord identity');
  return { key: hash('qub3:discord:' + id), name: name.toLowerCase() };
}

// Only the server knows the PKCE verifier. A browser redirect by itself
// cannot sign in. The initiating game also holds a separate private ticket.
function createOAuth(now = Date.now, request = globalThis.fetch) {
  const starts = new Map(),
    approvals = new Map();
  function insert(rows, row, lifetime) {
    const at = now();
    for (const [k, value] of rows) if (value.until <= at) rows.delete(k);
    if (rows.size >= 2048) return null;
    const value = random();
    rows.set(hash(value), { ...row, until: at + lifetime });
    return value;
  }
  function take(rows, value) {
    if (!valid(value)) return null;
    const key = hash(value),
      row = rows.get(key);
    rows.delete(key);
    return row && row.until > now() ? row : null;
  }
  function start() {
    const verifier = random(),
      state = random();
    const ticket = insert(starts, { verifier, state }, 180000);
    const challenge = crypto.createHash('sha256').update(verifier).digest('base64url');
    return ticket ? { ticket, state, challenge } : null;
  }
  async function finish({ ticket, state, code }, linked) {
    const pending = take(starts, ticket);
    if (!pending || pending.state !== state || typeof code !== 'string' || !/^[\w.~+-]{1,512}$/.test(code)) return null;
    const signal = AbortSignal.timeout(9000);
    // Fixed origins. No credentials, provider errors or raw bodies enter logs.
    const token = await request('https://discord.com/api/v10/oauth2/token', {
      method: 'POST',
      redirect: 'error',
      signal,
      body: new URLSearchParams({
        grant_type: 'authorization_code',
        client_id: clientId,
        redirect_uri: redirectUri,
        code,
        code_verifier: pending.verifier,
      }),
    });
    if (!token.ok) return null;
    const grant = await token.json();
    if (
      typeof grant.access_token !== 'string' ||
      !grant.access_token ||
      grant.token_type !== 'Bearer' ||
      typeof grant.scope !== 'string' ||
      !grant.scope.split(/\s+/).includes('identify')
    )
      return null;
    const profile = await request('https://discord.com/api/v10/users/@me', {
      headers: { Authorization: 'Bearer ' + grant.access_token },
      redirect: 'error',
      signal,
    });
    if (!profile.ok || now() >= pending.until) return null;
    const user = await profile.json();
    if (user.bot || user.system) return null;
    const who = identity(user.id, user.username);
    const bound = linked(who.key);
    const proof = insert(approvals, { ...who, action: bound ? 'login' : 'link' }, 180000);
    return proof ? { proof, linked: bound, handle: who.name } : null;
  }
  return { start, finish, consume: value => take(approvals, value) };
}

function createCodes(now = Date.now) {
  const codes = new Map();
  function issue(id, name) {
    const { key } = identity(id, name);
    for (const [k, row] of codes) if (row.until <= now() || row.key === key) codes.delete(k);
    if (codes.size >= 2048) throw Error('Busy');
    const code = crypto.randomBytes(8).toString('hex').toUpperCase();
    codes.set(hash(code), { key, name: name.toLowerCase(), until: now() + 180000 });
    return code;
  }
  function consume(input) {
    if (typeof input !== 'string') return null;
    const k = hash(input.trim().toUpperCase()),
      row = codes.get(k);
    codes.delete(k);
    return row && row.until > now() ? row : null;
  }
  return { issue, consume };
}

function listen(file, codes) {
  const parent = fs.statSync(require('node:path').dirname(file));
  if (parent.uid !== process.getuid() || parent.mode & 0o077) throw Error('Private Discord runtime directory required');
  if (fs.existsSync(file)) {
    if (!fs.lstatSync(file).isSocket()) throw Error('Invalid Discord socket');
    fs.unlinkSync(file);
  }
  const server = net.createServer(socket => {
    socket.setTimeout(3000, () => socket.destroy());
    socket.on('error', () => socket.destroy());
    socket.setEncoding('utf8');
    let line = '',
      done = false;
    socket.on('data', data => {
      if (done || (line += data).length > 256) return socket.destroy();
      if (!line.includes('\n')) return;
      done = true;
      try {
        const { id, name } = JSON.parse(line);
        socket.end(codes.issue(id, name));
      } catch {
        socket.destroy();
      }
    });
  });
  server.on('error', () => console.error('Dockbot login unavailable'));
  server.listen(file, () => fs.chmodSync(file, 0o600));
  return server;
}
module.exports = { createOAuth, createCodes, listen };
