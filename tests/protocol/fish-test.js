// Fishing test (v30): two headless pilots.
//  A at the Hub: crafts a Fishing Rig Mk I, fits it, then sells the fish seeded in its vault.
//  B in Haven with a rig fitted: casts into empty space, tows through gas for bites, hooks them and reels
//  them in with a simple "let go when the strain passes 0.65" rule; lets one bite go to check the miss; reels in an empty
//  line; flies too far from the bobber to snap it. Checks cargo, XP, the fish log, the ledger-facing notes.
// usage: node fish-test.js --seed /tmp/q/qub3.json
//        QUB3_ACCOUNTS=off QUB3_TEST=1 QUB3_DATA=/tmp/q/qub3.json PORT=8099 node server.js   then   node fish-test.js
const WebSocket = require('ws'),
  T = require('three'),
  S = require('./shared.js')(T),
  fs = require('fs');
const URL = process.env.URL || 'ws://localhost:8099/ws',
  TA = 'f'.repeat(47) + '1',
  TB = 'e'.repeat(47) + '2',
  TC = 'd'.repeat(47) + '3',
  HAVEN = S.genField(S.SECTORS.haven.seed, S.SECTORS.haven);
const SPOT = new T.Vector3(...require('./fish-test-spots.cjs')('haven'));
if (process.argv[2] === '--seed') {
  const base = o =>
    Object.assign(
      {
        callsign: 'x',
        rating: 1000,
        w: 0,
        l: 0,
        d: 0,
        matches: 0,
        credits: 0,
        picked: true,
        owned: { hull: ['fighter'] },
        lo: { hull: 'fighter', wep: 'laser', wep2: 'laser', shd: 'refractor' },
        los: {},
        up: {},
        cargo: {},
        vault: {},
        fit: {},
        skills: {},
        fitMoved: 1,
        named: true,
        tutDone: true,
      },
      o,
    );
  fs.writeFileSync(
    process.argv[3],
    JSON.stringify({
      players: {
        [TA]: base({
          callsign: 'FishA',
          vault: { plate: 12, haven_crumbpod: 3, drift_rivetgill: 2 },
          loc: { s: 'hub', p: [0, 33, 34] },
        }),
        [TB]: base({
          callsign: 'FishB',
          bait: { item: 'flashBait', n: 3 },
          fit: { tool: 'rig1' },
          skills: { fishing: S.XP_AT[26] },
          loc: { s: 'haven', p: SPOT.toArray() },
        }),
        [TC]: base({ callsign: 'MiningBuddy', loc: { s: 'haven', p: SPOT.toArray() } }),
      },
      bots: null,
      steam: {},
      bans: {},
    }),
  );
  console.log('seeded', process.argv[3]);
  process.exit(0);
}
const log = (...a) => console.log(((Date.now() - T0) / 1000).toFixed(1).padStart(5), ...a),
  T0 = Date.now();
let fails = 0;
const ok = (c, msg) => {
  console.log(c ? '  PASS' : '  FAIL', msg);
  if (!c) fails++;
};
function pilot(name, tok) {
  const P = {
    name,
    tok,
    seq: 0,
    ack: 0,
    notes: [],
    mode: null,
    id: 0,
    sp: 0,
    cg: null,
    fs: null,
    fsl: [],
    catches: [],
    prof: null,
    ev: [],
    aim: null,
    fire: false,
    thr: 0,
  };
  P.connect = () =>
    new Promise(res => {
      const ws = new WebSocket(URL);
      P.ws = ws;
      ws.on('open', () => {
        ws.send(JSON.stringify({ t: 'hello', token: tok }));
        setTimeout(() => {
          ws.send(JSON.stringify({ t: 'sector' }));
          res();
        }, 300);
      });
      ws.on('message', d => {
        const m = JSON.parse(d);
        if (m.t === 'match') {
          P.mode = m.mode;
          P.sites = m.peachSites;
          P.sharedPockets = m.peachMarks;
          P.id = m.you;
          const me = m.ships.find(s => s.id === m.you);
          P.sp = me.sp;
          P.pos = new T.Vector3(...me.p);
          P.q = new T.Quaternion(...me.q);
        }
        if (m.t === 'peachTrail') P.trail = m;
        if (m.t === 'peachPocket') P.pocket = m;
        if (m.t === 'peachMark') P.mark = m;
        if (m.t === 'm') {
          P.ack = m.ack;
          P.park = m.park;
          P.engineOff = m.eo;
          P.pos = new T.Vector3(...m.p);
          P.q = new T.Quaternion(...m.q);
          P.sp = m.sp;
        }
        if (m.t === 'e')
          for (const e of m.e) {
            if (e[0] === 'sp' && e[1] === P.id) {
              P.sp = e[9];
              P.pos = new T.Vector3(e[2], e[3], e[4]);
              P.q = new T.Quaternion(e[5], e[6], e[7], e[8]);
            }
            if (['fl', 'fb', 'fc'].includes(e[0]) && e[1] === P.id) P.ev.push(e);
          }
        if (m.t === 'cg') P.cg = m;
        if (m.t === 'prof') P.prof = m.prof;
        if (m.t === 'note') P.notes.push(m.msg);
        if (m.t === 'fs') {
          P.fs = m.ph ? m : null;
          P.fsl.push(m);
        }
        if (m.t === 'fcatch') P.catches.push(m);
      });
    });
  // hold still facing P.aim; P.fire = tool fire held this step
  P.tick = () => {
    if (!P.ws || P.ws.readyState !== 1 || !P.mode || !P.pos) return;
    // Keep hook/reel edges close to server time even if timer scheduling drifts.
    if (P.seq - P.ack >= 6) return;
    const c = [++P.seq, 0, 0, 0, 0, 0, S.THR_MIN, false];
    if (P.docking) {
      c[6] = 0;
      c.push(256);
    } else if (P.aim) {
      const d = P.aim.clone().sub(P.pos).normalize(),
        loc = d.clone().applyQuaternion(P.q.clone().invert());
      c[1] = S.clamp(-loc.x * 4, -1, 1);
      c[2] = S.clamp(loc.y * 4, -1, 1);
      c[6] = P.thr;
      if (P.fire) {
        const f = S.fwdOf(P, new T.Vector3());
        c.push(1 | 32, Date.now(), f.x, f.y, f.z, f.x, f.y, f.z);
      }
    }
    P.ws.send(JSON.stringify({ t: 'in', sp: P.sp, c: [c] }));
  };
  return P;
}
const sleep = ms => new Promise(r => setTimeout(r, ms)),
  until = async (f, ms, step = 50) => {
    const t = Date.now();
    while (Date.now() - t < ms) {
      if (f()) return true;
      await sleep(step);
    }
    return false;
  };
const tap = async P => {
  P.fire = true;
  await sleep(120);
  P.fire = false;
  await sleep(60);
};
const facing = P => {
  const f = S.fwdOf(P, new T.Vector3());
  return f.dot(P.aim.clone().sub(P.pos).normalize());
};
(async () => {
  const A = pilot('A', TA),
    B = pilot('B', TB);
  setInterval(
    () => {
      A.tick();
      B.tick();
    },
    Math.ceil(1000 / 60),
  );
  // ---- A: craft, fit, sell
  await A.connect();
  await until(() => A.mode && A.cg, 4000);
  ok(A.mode === 'hub', 'A is at the Hub');
  A.docking = true;
  A.ws.send(JSON.stringify({ t: 'tp', p: require('./dock-pilot.cjs').ringPoint(Math.PI / 16), q: [0, 0, 0, 1] }));
  ok(await until(() => A.park && !A.engineOff, 3000), 'A is docked on the moving deck before using the Workshop');
  A.ws.send(JSON.stringify({ t: 'craft', item: 'rig1' }));
  ok(await until(() => A.cg && A.cg.vault.rig1 === 1, 3000), 'A crafts a Fishing Rig Mk I at the current recipe cost');
  A.ws.send(JSON.stringify({ t: 'fit', slot: 'tool', item: 'rig1' }));
  ok(await until(() => A.cg && A.cg.fit.tool === 'rig1' && A.cg.vault.rig1 === 0, 3000), 'A fits it in the tool slot');
  A.ws.send(JSON.stringify({ t: 'sell', k: 'haven_crumbpod', n: 1 }));
  ok(
    await until(() => A.prof && A.prof.credits === S.fishPrice('haven_crumbpod'), 3000),
    `selling one Crumbpod pays ${S.fishPrice('haven_crumbpod')} cr`,
  );
  A.ws.send(JSON.stringify({ t: 'sell', k: 'all' }));
  const want = S.fishPrice('haven_crumbpod') * 3 + S.fishPrice('drift_rivetgill') * 2;
  ok(
    await until(
      () => A.prof && A.prof.credits === want && A.cg.vault.haven_crumbpod === 0 && A.cg.vault.drift_rivetgill === 0,
      3000,
    ),
    `selling all fish pays ${want} cr in total (got ${A.prof && A.prof.credits})`,
  );
  A.ws.send(JSON.stringify({ t: 'sell', k: 'plate', n: 1 }));
  await sleep(400);
  ok(A.cg.vault.plate === 12 - S.CRAFT.rig1.cost.plate && A.prof.credits === want, 'ore and parts cannot be sold');
  // ---- B: fishing in Haven
  await B.connect();
  await until(() => B.mode && B.cg, 4000);
  ok(B.mode === 'haven', 'B is in Haven');
  ok(B.cg && B.cg.fit.tool === 'rig1', 'B has a rig fitted');
  B.ws.send(JSON.stringify({ t: 'tp', p: SPOT.toArray(), q: [0, 0, 0, 1] }));
  await sleep(200);
  B.aim = SPOT.clone().add(new T.Vector3(0, 0, -4000));
  // reel in an empty line
  await tap(B);
  ok(await until(() => B.fs && B.fs.ph === 'wait', 1500), 'a cast in open space puts a line out');
  ok(
    B.ev.some(e => e[0] === 'fl' && e.length > 2),
    'others see the line (fl event)',
  );
  await sleep(800);
  await tap(B);
  ok(
    (await until(() => !B.fs, 1500)) && B.fsl.some(m => m.why === 'reel'),
    'clicking while waiting reels the empty line in',
  );
  B.thr = -0.08;
  // let one bite go
  await tap(B);
  await until(() => B.fs && B.fs.ph === 'wait', 1500);
  ok(await until(() => B.fs && B.fs.ph === 'bite', 25000), 'a bite comes within the wait window');
  ok(
    await until(() => B.fsl.some(m => m.why === 'miss'), 3000),
    'an unanswered bite swims off and the line keeps waiting',
  );
  // land fish
  let landed = 0,
    snaps = 0;
  ok(B.cg.bait?.n === 3, 'Missed bites and empty retrieves leave all bait attached');
  const xp0 = B.cg.skills.fishing,
    t0 = Date.now();
  while (landed < 3 && Date.now() - t0 < 150000) {
    if (B.fs?.ph === 'retrieve') {
      // A late hook press can start retrieval after the bite expires. Cancel it
      // through the normal input edge instead of towing an empty line forever.
      B.thr = 0;
      await tap(B);
      await until(() => !B.fs, 1500);
      continue;
    }
    if (!B.fs) {
      B.ws.send(JSON.stringify({ t: 'tp', p: SPOT.toArray(), q: [0, 0, 0, 1] }));
      await sleep(150);
      B.thr = -0.08;
      await tap(B);
      await until(() => B.fs, 1500);
      continue;
    }
    if (B.fs.ph === 'bite') {
      await sleep(250);
      await tap(B);
      await until(() => (B.fs && B.fs.ph === 'reel') || !B.fs, 1500);
      continue;
    }
    if (B.fs.ph === 'reel') {
      B.thr = 0;
      const n0 = B.catches.length,
        s0 = B.fsl.filter(m => m.why === 'snap').length;
      B.fire = true;
      while (B.fs && B.fs.ph === 'reel') {
        if (B.fire && B.fs.tn > 0.65) B.fire = false;
        else if (!B.fire && B.fs.tn < 0.3) B.fire = true;
        await sleep(20);
      }
      B.fire = false;
      await sleep(200);
      if (B.catches.length > n0) {
        const c = B.catches[B.catches.length - 1];
        landed++;
        log('caught', c.id, S.FISH[c.id].r, 'xp', c.xp, 'kept', c.kept);
      } else if (B.fsl.filter(m => m.why === 'snap').length > s0) {
        snaps++;
        log('snapped');
      }
      await sleep(300);
      continue;
    }
    await sleep(50);
  }
  if (landed < 3) console.log('Catch timeout state:', JSON.stringify({ fish: B.fs, position: B.pos, throttle: B.thr }));
  ok(landed >= 3, `landed 3 catches in ${((Date.now() - t0) / 1000).toFixed(0)} s (snaps: ${snaps})`);
  ok((B.cg.bait?.n || 0) === Math.max(0, 3 - B.catches.length), 'Exactly one piece is spent per landed catch');
  const kept = B.catches.filter(c => c.kept),
    cargoFish = S.FISH_KEYS.reduce((n, k) => n + (B.cg.cargo[k] || 0), 0);
  ok(cargoFish === kept.length, `kept catches are in the hold (${cargoFish} of ${kept.length})`);
  ok(
    B.catches.every(c => B.fsl.some(m => m.ph === 'reel' && m.id === c.id)),
    'hooked artwork identity agrees with every landed catch',
  );
  ok(
    B.catches.every(c => S.FISH[c.id].s === 'haven'),
    'every catch is a Haven creature',
  );
  ok(
    B.catches.every(c => S.FISH[c.id].l <= 26),
    "nothing above the pilot's Fishing level",
  );
  ok(B.cg.skills.fishing === xp0 + B.catches.slice(-landed).reduce((n, c) => n + c.xp, 0), 'Fishing XP adds up');
  ok(
    B.catches.every(c => c.xp === S.fishXP(c.id)),
    'XP matches the table',
  );
  ok(
    B.ev.some(e => e[0] === 'fc'),
    'others see the catch (fc event)',
  );
  // fly too far from the line
  await tap(B);
  await until(() => B.fs, 1500);
  B.ws.send(
    JSON.stringify({
      t: 'tp',
      p: B.pos
        .clone()
        .add(new T.Vector3(0, 0, 400))
        .toArray(),
    }),
  );
  ok(await until(() => B.fsl.some(m => m.why === 'far'), 2000), 'flying away from the bobber snaps the line');
  // Follow a physical dust tell, land the tracked catch, then tag and share the discovery.
  ok(B.sites?.length >= 2, 'Haven sends dust around multiple actual overhangs');
  if (B.sites?.length) {
    const site = B.sites[0],
      aim = new T.Vector3(...site.aim),
      pocket = new T.Vector3(...site.pocket);
    const outward = aim.clone().sub(pocket).normalize(),
      approach = aim.clone().addScaledVector(outward, 32);
    const q = new T.Quaternion().setFromRotationMatrix(new T.Matrix4().lookAt(approach, aim, new T.Vector3(0, 1, 0)));
    B.aim = aim;
    B.thr = 0;
    B.fire = false;
    B.ws.send(JSON.stringify({ t: 'tp', p: approach.toArray(), q: q.toArray() }));
    await sleep(450);
    await tap(B);
    ok(
      await until(() => B.fs?.ph === 'bite' && B.fs.tracked, 4500),
      'aiming ahead of the dust earns a stationary tracked bite',
    );
    await tap(B);
    ok(await until(() => B.fs?.ph === 'reel' && B.fs.id === 'haven_peachskip', 1500), 'tracked bite hooks Peachskip');
    const before = B.cg.cargo.haven_peachskip,
      flog = B.cg.flog?.haven_peachskip || 0;
    B.fire = true;
    await until(
      () => {
        if (!B.fs || B.fs.ph !== 'reel') return true;
        if (B.fs.tn > 0.63) B.fire = false;
        else if (B.fs.tn < 0.3) B.fire = true;
        return false;
      },
      30000,
      25,
    );
    B.fire = false;
    const landedTag = await until(
      () => B.catches.some(c => c.tag > 0) && B.cg.cargo.haven_peachskip === before + 1,
      2000,
    );
    ok(landedTag, 'tracked catch is sellable by default');
    if (landedTag) {
      const tag = B.catches.find(c => c.tag > 0).tag;
      B.ws.send(JSON.stringify({ t: 'fishTag', tag }));
      B.ws.send(JSON.stringify({ t: 'fishTag', tag }));
      ok(
        await until(() => B.trail?.tag === tag && B.cg.cargo.haven_peachskip === before, 2500),
        'releasing consumes one Peachskip and provides its sheltered route',
      );
      B.ws.send(JSON.stringify({ t: 'fishMark', tag }));
      await sleep(150);
      ok(!B.mark, 'sharing requires reaching the pocket');
      if (B.trail) {
        B.ws.send(JSON.stringify({ t: 'tp', p: aim.clone().addScaledVector(outward, 5).toArray(), q: q.toArray() }));
        ok(await until(() => B.pocket?.tag === tag, 5000), 'following the released creature reveals the pocket');
        B.ws.send(JSON.stringify({ t: 'fishMark', tag }));
        ok(
          await until(() => Array.isArray(B.mark?.p) && new T.Vector3(...B.mark.p).distanceTo(pocket) < 0.02, 1500),
          'discovery shares the actual pocket coordinates',
        );
        if (B.cg.flog) ok(B.cg.flog.haven_peachskip === flog + 1, 'tagging preserves collection credit exactly once');
        const C = pilot('C', TC);
        await C.connect();
        ok(
          await until(
            () =>
              C.sharedPockets?.some(
                mark => mark.by === 'FishB' && mark.rock === site.rock && mark.support === site.support,
              ),
            2500,
          ),
          'mining pilot joining Haven later receives the shared ore pocket',
        );
        ok(!A.mark, 'Haven discovery is scoped to its sector');
        C.ws.close();
      }
    }
  }
  console.log(fails ? `${fails} FAILED` : 'ALL PASS');
  process.exit(fails ? 1 : 0);
})();
