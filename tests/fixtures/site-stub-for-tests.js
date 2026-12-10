// NOT FOR DEPLOY: local test stand-in for the server-only site.js. Copy to site.js only in a scratch copy of the source.
// LOCAL TEST STUB ONLY (the real site.js lives on the server). Tester passwords: alpha -> A.A, bravo -> B.B; gate cookie q3play=<id>
const T = { t1: { id: 't1', label: 'A.A', pw: 'alpha' }, t2: { id: 't2', label: 'B.B', pw: 'bravo' } };
const sessions = [];
const ck = req => (/(?:^|;\s*)q3play=(\w+)/.exec(req.headers.cookie || '') || [])[1];
module.exports = {
  init() {},
  route() {
    return false;
  },
  authed: req => process.env.STUB_OPEN === '1' || !!T[ck(req)],
  gatePage(res) {
    res.writeHead(403);
    res.end('gate');
  },
  signups: () => [],
  _sessions: sessions,
  tester: {
    fromPassword: async pw => {
      for (const k in T) if (T[k].pw === pw) return T[k];
      return null;
    },
    fromReq: req => T[ck(req)] || null,
    active: id => !!T[id] && !T[id].gone,
    pilotsOf: id =>
      id === 't2' ? [require('crypto').createHash('sha256').update('ef'.repeat(24)).digest('hex').slice(0, 12)] : [],
    startSession: (req, id, acct) => {
      sessions.push({ id, acct });
      console.log('STUB session', id, acct);
    },
  },
};
