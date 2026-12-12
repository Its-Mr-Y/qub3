// Executes extracted, unmodified original JS writers. No shipping Game copied.
const fs = require('fs'),
  path = require('path'),
  vm = require('vm'),
  crypto = require('crypto');
const root = path.resolve(__dirname, '../..');
const p = path.join(root, 'public/_partB.js');
const src = fs.readFileSync(p, 'utf8');
function section(start, end) {
  const a = src.indexOf(start),
    b = src.indexOf(end, a + start.length);
  if (a < 0 || b < 0) throw Error('source marker missing: ' + start);
  return src.slice(a, b);
}
const note = section("    case 'note':", "    case 'party':");
const writers = section('function notice(t) {', '\n// ---------- match flow');
const center = section('let cmT = 0;', '\n// ---------- per-frame simulation');
const prefix = section(
  "  if (performance.now() >= (G.noteUntil || 0)) $('#bignote').textContent = '';",
  '  const my =',
);
const death = section('  if (!P.alive && G.over === null) {', '\n  const'); // check end marker below
const world = {
  name: 'QUB3 original extracted writer oracle',
  G: { state: 'match', noteUntil: 0, stationNote: '', over: null, hitT: 0, hurtT: 0, hack: null },
  P: { alive: true, respawnT: 3.01 },
  me: {},
  now: 0,
  el: {
    center: {
      textContent: '',
      _d: undefined,
      small: '',
      append(e) {
        this.small = e.textContent;
        this.textContent += e.textContent;
      },
    },
  },
  station: false,
  dom: { bignote: { textContent: '' }, stnote: { textContent: '' }, msgnote: { textContent: '' } },
  performance: {
    now() {
      return world.now;
    },
  },
  document: {
    createElement() {
      return { textContent: '' };
    },
  },
  renderRimReceipt() {},
  show() {},
  hackTick() {},
  $(id) {
    if (id === '#station')
      return {
        classList: {
          contains() {
            return world.station;
          },
        },
      };
    return world.dom[id.slice(1)];
  },
};
vm.createContext(world);
// `notice`, `centerMsg`, `bigNote` are the unchanged source definitions.
vm.runInContext(
  writers +
    center +
    '\nfunction noteMessage(m){ switch (m.t){' +
    note +
    ' default: break; }}\n' +
    'function hudPrefix(dt){ if (!P || G.state !== "match") return; ' +
    prefix +
    '}\n' +
    'function deathWriter(){' +
    death +
    '\n}',
  world,
);
const steps = [];
function snap(op, dt) {
  steps.push({
    op,
    dt: dt ?? 0,
    now: world.now,
    center: world.el.center.textContent,
    small: world.el.center.small,
    big: world.dom.bignote.textContent,
    until: world.G.noteUntil,
    station: world.dom.stnote.textContent,
    menu: world.dom.msgnote.textContent,
    cache: world.el.center._d ?? null,
    seconds: vm.runInContext('cmT', world),
  });
}
world.now = 1000;
world.noteMessage({ t: 'note', msg: 'cargo hold full' });
snap('big');
world.now = 1400;
world.noteMessage({ t: 'note', msg: 'cargo hold full' });
snap('repeat-big');
world.now = 1800;
world.noteMessage({ t: 'note', msg: 'a sector notice' });
snap('center');
world.now = 1801;
world.noteMessage({ t: 'note', msg: 'a sector notice' });
snap('repeat-center');
world.now = 3899;
world.hudPrefix(0.05);
snap('tick');
world.now = 3900;
world.hudPrefix(0.05);
snap('boundary');
world.station = true;
world.noteMessage({ t: 'note', msg: 'at station' });
snap('station');
world.noteMessage({ t: 'note', msg: 'hold full' });
snap('station-big');
world.noteMessage({ t: 'note', msg: 'needs Mining level 2', loss: { ore: 1 } });
snap('loss');
world.station = false;
world.P.alive = false;
world.P.respawnT = 2.01;
world.G.deathBy = { name: 'attacker' };
world.hudPrefix(0.05);
world.deathWriter();
snap('death');
world.hudPrefix(0.05);
world.deathWriter();
snap('death-repeat');
world.centerMsg('Arrival', 'A text', 3.5);
snap('arrival-interrupt');
world.hudPrefix(0.05);
world.deathWriter();
snap('death-rewrite');
world.P.alive = true;
world.hudPrefix(0.05);
world.deathWriter();
snap('alive');
// Execute the unmodified original begin callbacks under controlled timer delivery.
const shared = fs.readFileSync(path.join(root, 'shared.js'), 'utf8');
const sectorStart = shared.indexOf('  const SECTOR_TEXT = {');
const sectorEnd = shared.indexOf('  // pirate and hunter radio lines', sectorStart);
if (sectorStart < 0 || sectorEnd < 0) throw Error('source sector text markers missing');
const sectorText = vm.runInNewContext(shared.slice(sectorStart, sectorEnd) + '; SECTOR_TEXT');
const arrivalBlock = section("  if (G.sector && G.sector !== 'hub' && S.SECTOR_TEXT[G.sector]) {", '  P_hack_reset();');
world.S = {
  SECTOR_TEXT: sectorText,
  SECTORS: {
    haven: { name: 'Haven' },
    drift: { name: 'The Drift' },
    rim: { name: 'Black Rim' },
    hub: { name: 'The Hub' },
  },
};
world.BK = { engine: 'Y', gear: 'N', chat: 'Enter' };
world.keyName = key => key;
const timers = [];
world.setTimeout = (callback, ms) => {
  if (ms !== 700) throw Error('changed original arrival delay');
  timers.push(callback);
};
vm.runInContext('function requestArrival(){' + arrivalBlock + '}', world);
const arrival = [];
function schedule(sector) {
  world.G.sector = sector;
  world.requestArrival();
  arrival.push({ op: 'plan', sector, scheduled: timers.length });
}
function deliver(sector, index, engine, gear, chat) {
  world.G.sector = sector;
  world.BK = { engine, gear, chat };
  const was = world.el.center.textContent;
  timers[index]();
  arrival.push({
    op: 'callback',
    sector,
    index,
    wrote: world.el.center.textContent !== was,
    heading: world.el.center.textContent,
    small: world.el.center.small,
    seconds: vm.runInContext('cmT', world),
  });
}
world.el.center.textContent = '';
world.el.center.small = '';
schedule('haven');
deliver('hub', 0, 'X', 'G', 'Enter');
deliver('haven', 0, 'X', 'G', 'Enter');
schedule('hub');
deliver('hub', 1, 'Y', 'N', 'Return');
schedule('drift');
deliver('rim', 2, 'Y', 'N', 'Enter');
deliver('drift', 2, 'Y', 'N', 'Enter');
const result = {
  sha256: crypto.createHash('sha256').update(src).digest('hex'),
  sharedSha256: crypto.createHash('sha256').update(shared).digest('hex'),
  arrival,
  extractHashes: {
    note: crypto.createHash('sha256').update(note).digest('hex'),
    prefix: crypto.createHash('sha256').update(prefix).digest('hex'),
    death: crypto.createHash('sha256').update(death).digest('hex'),
  },
  steps,
};
fs.writeFileSync(process.argv[2], JSON.stringify(result, null, 2));
console.log(
  `executed ${steps.length} ordered original-JS writer steps + ${arrival.length} arrival requests/deliveries, sha256 ${result.sha256}`,
);
