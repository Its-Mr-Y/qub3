'use strict';
// Only the local Discord gateway bot may mint a code. There is no HTTP issuer.
// The game service owns the private runtime directory and never sees the bot token.
const net = require('node:net');
const fs = require('node:fs');
const crypto = require('node:crypto');
const hash = value => crypto.createHash('sha256').update(value).digest('hex');

function createCodes(now = Date.now) {
  const codes = new Map();
  function issue(id, name) {
    if (typeof id !== 'string' || !/^\d{16,22}$/.test(id) || typeof name !== 'string' || !/^[\w.]{2,32}$/i.test(name))
      throw Error('Invalid Discord identity');
    const key = hash('qub3:discord:' + id);
    for (const [k, row] of codes) if (row.until <= now() || row.key === key) codes.delete(k);
    if (codes.size >= 2048) throw Error('Busy');
    const code = crypto.randomBytes(8).toString('hex').toUpperCase();
    codes.set(hash(code), { key, name: name.toLowerCase(), until: now() + 180000 });
    return code;
  }
  function consume(input) {
    if (typeof input !== 'string') return null;
    const k = hash(input.trim().toUpperCase()), row = codes.get(k);
    codes.delete(k);
    return row && row.until > now() ? row : null;
  }
  return { issue, consume };
}

function listen(file, codes) {
  const parent = fs.statSync(require('node:path').dirname(file));
  if (parent.uid !== process.getuid() || (parent.mode & 0o077)) throw Error('Private Discord runtime directory required');
  if (fs.existsSync(file)) {
    if (!fs.lstatSync(file).isSocket()) throw Error('Invalid Discord socket');
    fs.unlinkSync(file);
  }
  const server = net.createServer(socket => {
    socket.setTimeout(3000, () => socket.destroy());
    socket.on('error', () => socket.destroy());
    socket.setEncoding('utf8');
    let line = '', done = false;
    socket.on('data', data => {
      if (done || (line += data).length > 256) return socket.destroy();
      if (!line.includes('\n')) return;
      done = true;
      try {
        const { id, name } = JSON.parse(line);
        socket.end(codes.issue(id, name));
      } catch { socket.destroy(); }
    });
  });
  server.on('error', () => console.error('Dockbot login unavailable'));
  server.listen(file, () => fs.chmodSync(file, 0o600));
  return server;
}
module.exports = { createCodes, listen };
