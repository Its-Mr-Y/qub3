#!/usr/bin/env node
// QUB3 testers: one /play password per tester, and how long each one plays. Run inside the game container as root.
//   node /opt/qub3/testers.js help
// Files (in the game's data folder, /var/lib/qub3 unless QUB3_DATA says otherwise):
//   testers.json           the registry: a signing secret and each tester's id, label and password hash (scrypt)
//   tester-sessions.jsonl  one line per game connection: tester, pilot, start, end, seconds (written by site.js)
//   tester-live.json       connections open right now (site.js updates it every minute and on every change)
// The server re-reads testers.json within a couple of seconds of a change: no restart needed.
const fs = require('fs'),
  path = require('path'),
  crypto = require('crypto');
const DIR = path.dirname(process.env.QUB3_DATA || '/var/lib/qub3/qub3.json');
const TF = path.join(DIR, 'testers.json'),
  SF = path.join(DIR, 'tester-sessions.jsonl'),
  LF = path.join(DIR, 'tester-live.json');
const WORDS = (
  'asteroid comet nebula quasar pulsar galaxy rocket orbit meteor nova supernova cosmos stardust starlight eclipse ' +
  'zenith horizon voyager pioneer explorer satellite station shuttle module thruster booster lander rover probe beacon ' +
  'gravity vacuum ion plasma photon proton neutron quantum warp hyperdrive wormhole singularity redshift parsec lightyear ' +
  'telescope observatory astronaut cosmonaut moonbase moonlight sunrise sunflare solar lunar stellar celestial galactic ' +
  'jupiter saturn neptune uranus mercury venus mars pluto titan europa io callisto ganymede phobos deimos triton oberon ' +
  'andromeda orion pegasus phoenix draco lyra vega sirius polaris rigel antares altair deneb betelgeuse aldebaran capella ' +
  'kepler hubble apollo gemini artemis voyager mariner cassini galileo copernicus starship starfall starburst skylark ' +
  'aurora corona meteorite asterism constellation darkmatter blackhole cluster magnetar protostar exoplanet spacewalk ' +
  'countdown liftoff launchpad payload capsule airlock cockpit hangar dockyard drydock outpost frontier stargazer moonwalk'
)
  .split(/\s+/)
  .filter(Boolean);
const uniq = [...new Set(WORDS)];
const help = `QUB3 testers
  node testers.js                         playtime per tester: total, sessions, today, last 7 days, last seen, pilots
  node testers.js sessions [label] [n]    the last n sessions (default 20), optionally for one tester
  node testers.js add <label> [password]  add a tester; prints their password once (a random space word unless given)
  node testers.js remove <label>          remove a tester: their password and cookie stop working
  node testers.js rename <old> <new>      rename a tester (their password, cookie and playtime stay)
  node testers.js reset <label> [password]  give a tester a new password, random unless given (old one and their cookie stop working)
  node testers.js init                    create testers.json with the shared QUB3_PLAY_PASS tester (done by the deploy)`;
const load = () => {
  try {
    return JSON.parse(fs.readFileSync(TF, 'utf8'));
  } catch (e) {
    if (e.code === 'ENOENT') return null;
    throw e;
  }
};
function save(r) {
  const tmp = TF + '.tmp';
  fs.writeFileSync(tmp, JSON.stringify(r, null, 1) + '\n', { mode: 0o600 });
  try {
    const st = fs.statSync(DIR);
    fs.chownSync(tmp, st.uid, st.gid);
  } catch (e) {}
  fs.renameSync(tmp, TF);
}
const need = () => {
  const r = load();
  if (!r) {
    console.log('No testers yet: run  node testers.js init');
    process.exit(1);
  }
  return r;
};
const okLabel = l => /^[a-z0-9][a-z0-9._-]{0,31}$/i.test(l || '');
const find = (r, l) => r.testers.find(t => t.label.toLowerCase() === String(l || '').toLowerCase());
function newPassword(r, taken) {
  const used = new Set(taken || []);
  for (;;) {
    const w = uniq[crypto.randomInt(uniq.length)];
    if (w !== 'spaceship' && !used.has(w)) return w;
  }
}
function setPassword(t, pw) {
  if (pw === 'starship') t.chatDisabled = true;
  t.salt = crypto.randomBytes(16).toString('hex');
  t.hash = crypto.scryptSync(pw, Buffer.from(t.salt, 'hex'), 32, { N: 16384, r: 8, p: 1 }).toString('hex');
}
// passwords in use can't be read back (only hashes are kept), so check a candidate against every hash
const inUse = (r, pw) =>
  pw === 'spaceship' ||
  r.testers.some(
    t =>
      t.salt &&
      t.hash &&
      crypto.scryptSync(pw, Buffer.from(t.salt, 'hex'), 32, { N: 16384, r: 8, p: 1 }).toString('hex') === t.hash,
  );

const sessions = () => {
  let a = [];
  try {
    a = fs
      .readFileSync(SF, 'utf8')
      .split('\n')
      .filter(Boolean)
      .map(l => {
        try {
          return JSON.parse(l);
        } catch (e) {
          return null;
        }
      })
      .filter(Boolean);
  } catch (e) {}
  let open = [];
  try {
    const j = JSON.parse(fs.readFileSync(LF, 'utf8'));
    const now = Date.now();
    open = (j.open || []).map(s => ({
      ...s,
      end: new Date(now).toISOString(),
      secs: Math.round((now - Date.parse(s.start)) / 1000),
      live: true,
    }));
  } catch (e) {}
  return a.concat(open);
};
const hm = s => {
  s = Math.round(s);
  const h = Math.floor(s / 3600),
    m = Math.floor((s % 3600) / 60);
  return h ? `${h}h ${String(m).padStart(2, '0')}m` : m ? `${m}m` : `${s % 60}s`;
};
const when = iso => (iso ? iso.slice(0, 16).replace('T', ' ') + ' UTC' : 'never');
// seconds of a session that fall inside [a,b)
const within = (s, a, b) => Math.max(0, (Math.min(Date.parse(s.end), b) - Math.max(Date.parse(s.start), a)) / 1000);

function report() {
  const r = need(),
    all = sessions(),
    now = Date.now(),
    day0 = new Date(new Date().toISOString().slice(0, 10)).getTime(),
    wk = now - 7 * 864e5;
  const rows = r.testers.map(t => {
    const ss = all.filter(s => s.id === t.id),
      last = ss.reduce((m, s) => (s.end > m ? s.end : m), '');
    return {
      tester: t.label,
      online: ss.some(s => s.live) ? 'yes' : '',
      total: hm(ss.reduce((n, s) => n + s.secs, 0)),
      sessions: ss.length,
      'today (UTC)': hm(ss.reduce((n, s) => n + within(s, day0, now + 1), 0)),
      'last 7 days': hm(ss.reduce((n, s) => n + within(s, wk, now + 1), 0)),
      'last seen': ss.some(s => s.live) ? 'now' : when(last),
      accounts: [...new Set(ss.map(s => s.acct).filter(Boolean))].join(', '),
      pilots: [...new Set(ss.map(s => s.pilot).filter(Boolean))].join(', '),
    };
  });
  const gone = [...new Set(all.filter(s => !r.testers.some(t => t.id === s.id)).map(s => s.label))];
  console.table(rows);
  // per account (v28 accounts): each account's playtime, under the tester password that opened it
  const accs = {};
  for (const s of all) {
    if (!s.acct) continue;
    const t = r.testers.find(x => x.id === s.id),
      e = accs[s.acct] || (accs[s.acct] = { account: s.acct, tester: (t || s).label, secs: 0, sessions: 0, last: '' });
    e.secs += s.secs;
    e.sessions++;
    if (s.live) e.last = 'now';
    else if (e.last !== 'now' && s.end > e.last) e.last = s.end;
  }
  if (Object.keys(accs).length) {
    console.log('Per account:');
    console.table(
      Object.values(accs)
        .sort((a, b) => b.secs - a.secs)
        .map(e => ({
          account: e.account,
          tester: e.tester,
          total: hm(e.secs),
          sessions: e.sessions,
          'last seen': e.last === 'now' ? 'now' : when(e.last),
        })),
    );
  }
  if (gone.length) console.log('Sessions also on file for removed testers: ' + gone.join(', '));
  console.log('Times count from when the game connects to when it disconnects (a tab left open counts).');
  activity(
    r,
    all.filter(s => Date.parse(s.end) >= wk),
  );
}

// ---------- what each tester did in the last 7 days, from what the server already keeps: the transaction log
// (ledger.jsonl: mining, unloads, refining, crafting, hacks, purchases) and the game's own log lines in the journal
// (sector entered/left, match starts). Nothing extra is recorded for this.
const SECT = { hub: 'the Hub', haven: 'Haven', drift: 'the Drift', rim: 'Black Rim' },
  MODE = { tdm: 'Team Deathmatch', dom: 'Domination' };
function journal(since) {
  try {
    return require('child_process')
      .execFileSync(
        'journalctl',
        [
          '-u',
          'qub3',
          '--since',
          new Date(since).toISOString().replace('T', ' ').slice(0, 19) + ' UTC',
          '-o',
          'cat',
          '--no-pager',
        ],
        { maxBuffer: 64 << 20 },
      )
      .toString()
      .split('\n');
  } catch (e) {
    return [];
  }
}
function activity(r, ss) {
  if (!ss.length) return;
  const from = Math.min(...ss.map(s => Date.parse(s.start)));
  let led = [];
  try {
    led = fs
      .readFileSync(path.join(DIR, 'ledger.jsonl'), 'utf8')
      .split('\n')
      .filter(Boolean)
      .map(l => {
        try {
          return JSON.parse(l);
        } catch (e) {
          return null;
        }
      })
      .filter(e => e && Date.parse(e.t) >= from);
  } catch (e) {}
  const J = journal(from)
    .map(l => {
      const m = /^(\S+Z) (.*)$/.exec(l);
      return m ? { t: Date.parse(m[1]), x: m[2] } : null;
    })
    .filter(Boolean);
  console.log('\nWhat they did (last 7 days):');
  for (const t of r.testers) {
    const mine = ss.filter(s => s.id === t.id);
    if (!mine.length) continue;
    const inS = (ts, s) => ts >= Date.parse(s.start) - 2000 && ts <= Date.parse(s.end) + 2000;
    const sec = {},
      matches = {},
      act = {};
    let mined = 0,
      ores = {};
    for (const s of mine) {
      const name = s.pilot;
      if (!name) continue;
      const a = Date.parse(s.start),
        b = Date.parse(s.end);
      let cur = null;
      for (const e of J) {
        if (e.t < a - 2000 || e.t > b + 2000) continue;
        let m;
        if ((m = /^(\w+): (.+) entered \(/.exec(e.x)) && m[2] === name) {
          cur = { s: m[1], t: e.t };
        } else if (
          (m = /^(\w+): (.+) (left|logged off in space) \(/.exec(e.x)) &&
          m[2] === name &&
          cur &&
          cur.s === m[1]
        ) {
          sec[m[1]] = (sec[m[1]] || 0) + (e.t - cur.t) / 1000;
          cur = null;
        } else if ((m = /^match \d+ (\w+)( practice)? start: (.*)$/.exec(e.x)) && m[3].split(/,\s*/).includes(name)) {
          const k = m[1] === 'tut' ? 'tutorial' : (m[2] ? 'practice ' : 'ranked ') + (MODE[m[1]] || m[1]);
          matches[k] = (matches[k] || 0) + 1;
        }
      }
      if (cur) sec[cur.s] = (sec[cur.s] || 0) + (Math.min(b, Date.now()) - cur.t) / 1000;
      for (const e of led)
        if (e.pid === s.pid && inS(Date.parse(e.t), s)) {
          act[e.k] = (act[e.k] || 0) + 1;
          if (e.k === 'mine' && e.cargo)
            for (const [o, n] of Object.entries(e.cargo))
              if (n > 0) {
                mined += n;
                ores[o] = (ores[o] || 0) + n;
              }
        }
    }
    const parts = [];
    const tot = mine.reduce((n, s) => n + s.secs, 0);
    const sp = Object.entries(sec)
      .filter(([, v]) => v >= 30)
      .sort((a, b) => b[1] - a[1])
      .map(([k, v]) => `${hm(v)} in ${SECT[k] || k}`);
    if (sp.length) parts.push(sp.join(', '));
    const mp = Object.entries(matches).map(
      ([k, n]) => `${n} ${k}${n > 1 && k !== 'tutorial' ? ' matches' : k === 'tutorial' ? '' : ' match'}`,
    );
    if (mp.length) parts.push(mp.join(', '));
    if (mined)
      parts.push(
        `mined ${mined} ore (${Object.entries(ores)
          .map(([o, n]) => n + ' ' + o)
          .join(', ')})`,
      );
    const A = (k, one, many) => (act[k] ? `${act[k]} ${act[k] > 1 ? many : one}` : null);
    const st = [
      A('unload', 'unload', 'unloads'),
      A('refine', 'refine', 'refines'),
      A('craft', 'craft', 'crafts'),
      A('fit', 'fitting change', 'fitting changes'),
      A('upgrade', 'upgrade', 'upgrades'),
      A('buy', 'purchase', 'purchases'),
      act.hack || act.hackfail ? `${act.hack || 0} of ${(act.hack || 0) + (act.hackfail || 0)} hacks cracked` : null,
      A('pickup', 'wreck pickup', 'wreck pickups'),
      A('drop', 'cargo drop', 'cargo drops'),
      A('reward', 'reward', 'rewards'),
    ].filter(Boolean);
    if (st.length) parts.push(st.join(', '));
    console.log(
      `  ${t.label} (${hm(tot)}): ${parts.length ? parts.join('; ') + '.' : 'connected, but no sector, match or station activity on record.'}`,
    );
  }
  console.log(
    '  (Sector times and matches come from the game log; actions from the transaction log. Kills are not logged per session.)',
  );
}

function list(label, n) {
  const r = load() || { testers: [] };
  let ss = sessions();
  if (label) {
    const t = find(r, label);
    ss = ss.filter(s => (t ? s.id === t.id : s.label === label));
  }
  ss.sort((a, b) => (a.start < b.start ? -1 : 1));
  console.table(
    ss.slice(-(+n || 20)).map(s => ({
      tester: (r.testers.find(t => t.id === s.id) || s).label,
      account: s.acct || '',
      pilot: s.pilot || '',
      start: when(s.start),
      length: hm(s.secs) + (s.live ? ' (playing now)' : s.end_by ? ` (${s.end_by})` : ''),
    })),
  );
}

const [cmd, a, b] = process.argv.slice(2);
try {
  if (!cmd || cmd === 'report') report();
  else if (cmd === 'sessions') list(a && !/^\d+$/.test(a) ? a : null, /^\d+$/.test(a || '') ? a : b);
  else if (cmd === 'init') {
    if (load()) return console.log('testers.json already exists: ' + TF);
    save({
      secret: crypto.randomBytes(32).toString('hex'),
      testers: [
        {
          id: crypto.randomBytes(8).toString('hex'),
          label: a && okLabel(a) ? a : 'tester-spaceship',
          env: true,
          created: new Date().toISOString(),
          note: 'the shared QUB3_PLAY_PASS password',
        },
      ],
    });
    console.log('Created ' + TF);
  } else if (cmd === 'add') {
    const r = need();
    if (!okLabel(a)) return console.log('Label: letters, digits, . _ - (up to 32), e.g. tester-7');
    if (find(r, a)) return console.log(a + ' already exists');
    let pw = b ? String(b).trim() : '';
    if (pw && inUse(r, pw)) return console.log('That password is already in use.');
    if (!pw)
      do pw = newPassword(r);
      while (inUse(r, pw));
    const t = { id: crypto.randomBytes(8).toString('hex'), label: a, created: new Date().toISOString() };
    setPassword(t, pw);
    r.testers.push(t);
    save(r);
    console.log(`Added ${a}. Password: ${pw}\n(Shown once: only a hash is stored.)`);
  } else if (cmd === 'reset') {
    const r = need(),
      t = find(r, a);
    if (!t) return console.log('No tester ' + a);
    if (t.env) return console.log(a + ' uses the shared QUB3_PLAY_PASS from site.env: change it there');
    let pw = b ? String(b).trim() : '';
    if (pw && (pw === t.label || inUse(r, pw))) return console.log('That password is already in use.');
    if (!pw)
      do pw = newPassword(r);
      while (inUse(r, pw));
    t.gen = (t.gen | 0) + 1;
    setPassword(t, pw);
    save(r);
    console.log(
      `${t.label}: new password ${pw}\n(Their old password and cookie no longer work; their playtime so far is kept.)`,
    );
  } else if (cmd === 'remove') {
    const r = need(),
      t = find(r, a);
    if (!t) return console.log('No tester ' + a);
    r.testers = r.testers.filter(x => x !== t);
    save(r);
    console.log(
      `Removed ${t.label}: their password and cookie stop working within a few seconds.${t.env ? ' (The shared QUB3_PLAY_PASS still lets people in as "shared-password" until it is removed from site.env.)' : ''} Their playtime stays on file.`,
    );
  } else if (cmd === 'rename') {
    const r = need(),
      t = find(r, a);
    if (!t) return console.log('No tester ' + a);
    if (!okLabel(b)) return console.log('New label: letters, digits, . _ - (up to 32)');
    if (find(r, b)) return console.log(b + ' already exists');
    const old = t.label;
    t.label = b;
    save(r);
    console.log(`Renamed "${old}" to "${b}"`);
  } else console.log(help);
} catch (e) {
  console.error(e.message);
  process.exitCode = 1;
}
