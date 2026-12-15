const fs = require('fs');
const path = require('path');
const vm = require('vm');
const root = path.resolve(__dirname, '../../..');
const shared = fs.readFileSync(path.join(root, 'shared.js'), 'utf8');
const browser = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
const tiers = shared.slice(
  shared.indexOf('  const TIERS = ['),
  shared.indexOf('  const NAMES = [', shared.indexOf('  const TIERS = [')),
);
const badge = browser.slice(
  browser.indexOf('function badge(r) {'),
  browser.indexOf('function renderManifest() {', browser.indexOf('function badge(r) {')),
);
const menu = browser.slice(
  browser.indexOf('  const t = tier(me.rating),', browser.indexOf('function renderMenu() {')),
  browser.indexOf("  $$('[data-mode]')", browser.indexOf('function renderMenu() {')),
);
const lobby = browser.slice(
  browser.indexOf('function lobbyStatus() {'),
  browser.indexOf('function notice(t) {', browser.indexOf('function lobbyStatus() {')),
);
if (
  !menu.includes("$('#loadtag').innerHTML") ||
  !lobby.includes("$('#solorank').textContent") ||
  !tiers.includes('1700')
)
  throw Error('source oracle changed');
const catalog = {
  HULLS: { fighter: { name: 'Fighter' } },
  WEAPONS: { laser: { name: 'Pulse Laser' }, rocket: { name: 'Rockets' } },
  SHIELDS: { adaptive: { name: 'Adaptive' } },
};
const cases = [];
for (const [rating, hasSolo, wins = 3, losses = 1, draws = rating % 2 ? 2 : 0, credits = 42] of [
  [-1, true],
  [0, true],
  [1, true],
  [1099, true],
  [1100, true],
  [1101, true],
  [1299, true],
  [1300, true],
  [1301, true],
  [1499, true],
  [1500, true],
  [1501, true],
  [1699, true],
  [1700, true],
  [1701, true],
  [2100, true],
  [1100, false],
  [1100, true, 0, 0, 0, 0],
  [1300, true, 0, 0, 3, 0],
]) {
  const me = {
    rating,
    w: wins,
    l: losses,
    d: draws,
    credits,
    callsign: 'Pilot',
    lo: { hull: 'fighter', wep: 'laser', wep2: 'rocket', shd: 'adaptive' },
  };
  if (hasSolo) me.solo = { rating: 1234, w: 2, l: 4, d: 1 };
  const elements = {};
  const context = {
    me,
    N: { queued: false },
    G: { sector: null },
    HULLS: catalog.HULLS,
    WEAPONS: catalog.WEAPONS,
    SHIELDS: catalog.SHIELDS,
    document: { activeElement: null },
    $: id => (elements[id] ??= { value: '', textContent: '', innerHTML: '' }),
  };
  vm.createContext(context);
  vm.runInContext(tiers + badge + lobby + '\nlobbyStatus();\n' + menu, context);
  const html = elements['#rankcard'].innerHTML;
  const group = (pattern, name) => {
    const m = html.match(pattern);
    if (!m) throw Error(name + ': ' + html);
    return m[1];
  };
  cases.push({
    rating,
    hasSolo,
    wins,
    losses,
    draws,
    credits,
    tier: group(/class="t" style="color:[^"]+">([^<]+)/, 'tier'),
    color: group(/class="t" style="color:([^"]+)/, 'color'),
    initial: group(/font-size="13" fill="#0a0e16">([^<]+)/, 'initial'),
    record: group(/<div class="r">([\s\S]+?)<\/div>/, 'record').replace(/<[^>]*>/g, ''),
    progressText: group(/style="width:([^%]+)%"/, 'progress'),
    next: group(/style="margin-top:4px">([^<]+)/, 'next'),
    solo: elements['#solorank'].textContent,
    loadout: elements['#loadtag'].innerHTML,
  });
}
fs.writeFileSync(path.join(__dirname, 'oracle.json'), JSON.stringify(cases, null, 2) + '\n');
console.log(
  'EXEC original shared tier/badge + browser renderMenu/lobbyStatus, ' + cases.length + ' boundary/fallback cases',
);
