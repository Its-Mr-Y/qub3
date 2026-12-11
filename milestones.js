'use strict';

const oreTypes = ['ferrite', 'lumen', 'pyrene', 'qubite'];
const salvageMaterials = ['scrap', 'circuitry', 'core'];
const moduleSlots = ['tool', 'util', 'mod', 'gun'];
const validMap = value => value && typeof value === 'object' && !Array.isArray(value);
const quantity = n => (Number.isSafeInteger(n) && n > 0 ? n : 0);

function progress(p) {
  if (!validMap(p.cosmeticProgress)) p.cosmeticProgress = {};
  return p.cosmeticProgress;
}

function add(counts, key, n) {
  counts[key] = Math.min(Number.MAX_SAFE_INTEGER, quantity(counts[key]) + n);
}

function mine(p, sector, ore) {
  if (!oreTypes.includes(ore)) return;
  const counts = progress(p);
  add(counts, 'cubes', 1);
  if (!validMap(counts.ore)) counts.ore = {};
  add(counts.ore, ore, 1);
  collect(p, sector, 'mine', ore, 1);
}

function craft(p, recipe) {
  if (!moduleSlots.includes(recipe.slot) || ![1, 4].includes(recipe.tier)) return;
  add(progress(p), `tier${recipe.tier}Craft`, 1);
}

function flight(p, metres) {
  if (!(metres > 0) || !Number.isFinite(metres)) return false;
  const counts = progress(p);
  const before = Number.isFinite(counts.flightMetres) && counts.flightMetres > 0 ? counts.flightMetres : 0;
  counts.flightMetres = Math.min(Number.MAX_SAFE_INTEGER, before + metres);
  return before < 100000 && counts.flightMetres >= 100000;
}

function ranked(match, ship, key) {
  if (match.practice || match.end || !ship.human || !['dom', 'tdm'].includes(match.mode)) return false;
  if (key !== 'assists' && !(key === 'captures' && match.mode === 'dom')) return false;
  const counts = progress(ship.human.prof);
  add(counts, key, 1);
  return counts[key] === (key === 'captures' ? 10 : 25);
}

// Each eligible unit has one origin. Only these server acquisition paths create provenance.
function collect(p, sector, method, item, units) {
  const n = quantity(units);
  if (!n || !['haven', 'drift', 'rim'].includes(sector) || !['mine', 'fish', 'salvage'].includes(method)) return;
  if (!validMap(p.fieldCargo)) p.fieldCargo = {};
  if (!validMap(p.fieldCargo[item])) p.fieldCargo[item] = {};
  add(p.fieldCargo[item], `${sector}/${method}`, n);
}

function releaseFish(p, sector, item) {
  const origins = p.fieldCargo?.[item];
  const origin = `${sector}/fish`;
  if (!origins || !quantity(origins[origin])) return;
  if (--origins[origin] === 0) delete origins[origin];
  if (!Object.keys(origins).length) delete p.fieldCargo[item];
}

// Wrecks can contain both fresh salvage and a hunter's stolen hold. Damage and partial pickups
// consume their share of the fresh stack. Player-dropped stock starts with an empty fieldItems map.
function takeWreckField(wreck, item, n) {
  if (!wreck.fieldItems) return n;
  const total = quantity(wreck.items[item]);
  if (!total) return 0;
  const eligible = Math.min(total, quantity(wreck.fieldItems[item]));
  const taken = Math.floor((eligible * Math.min(n, total)) / total);
  wreck.fieldItems[item] = eligible - taken;
  return taken;
}

function unload(p, moved) {
  if (!validMap(p.fieldCargo)) return;
  const counts = progress(p);
  for (const [item, units] of Object.entries(moved)) {
    let remaining = quantity(units);
    const origins = p.fieldCargo[item];
    if (!validMap(origins)) continue;
    for (const [origin, amount] of Object.entries(origins)) {
      const n = Math.min(remaining, quantity(amount));
      if (!n) continue;
      const [sector, method] = origin.split('/');
      if (!['haven', 'drift', 'rim'].includes(sector) || !['mine', 'fish', 'salvage'].includes(method)) continue;
      remaining -= n;
      if (sector === 'haven' || sector === 'drift') add(counts, `${sector}Delivered`, n);
      if (method === 'salvage' && salvageMaterials.includes(item)) add(counts, 'salvageDelivered', n);
      if (origin === 'rim/mine' && item === 'qubite') add(counts, 'qubiteDelivered', n);
    }
  }
  // The station transfers the whole hold. Any later reload, purchase or reward has no field origin.
  delete p.fieldCargo;
}

module.exports = {
  mine,
  craft,
  flight,
  ranked,
  collect,
  releaseFish,
  takeWreckField,
  unload,
  hack: p => add(progress(p), 'hacks', 1),
};
