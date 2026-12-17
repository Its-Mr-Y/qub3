// Offline data conversion only. Native runtime contains no JavaScript engine.
const fs = require('node:fs'),
  path = require('node:path'),
  crypto = require('node:crypto');
const root = path.resolve(__dirname, '../..'),
  three = (() => {
    try {
      return require(root + '/node_modules/three');
    } catch {
      return require('three');
    }
  })(),
  S = require(root + '/shared.js')(three);
const catalog = {
  source: '2b67c77',
  hash: crypto
    .createHash('sha256')
    .update(fs.readFileSync(root + '/shared.js'))
    .digest('hex'),
};
for (const key of [
  'GRAVITY',
  'VOXEL_DENSITY',
  'HULLS',
  'WEAPONS',
  'SHIELDS',
  'PAINTS',
  'ENGINES',
  'SKINS',
  'PRICES',
  'UPGRADES',
  'UP_MAX',
  'STARTERS',
  'CRAFT',
  'FIT_SLOTS',
  'REFINE',
  'NAMES2',
  'VAULT_KEYS',
  'MATERIAL_ORIGIN',
  'BAITS',
  'BAIT_CAP',
  'FINISHES',
  'PAINT_CASES',
  'PAINT_TIERS',
  'FISH',
  'FISH_KEYS',
  'PROJECTS',
  'TRAILS',
  'TRAIL_RECIPES',
  'SKILL_MAX',
  'XP_AT',
  'DEFAULT_MOUNT',
]) {
  if (S[key] === undefined) throw Error('Missing catalog field ' + key);
  catalog[key] = S[key];
}
catalog.upCosts = Array.from({ length: S.UP_MAX }, (_, level) => S.upCost(level));
catalog.fishPrices = Object.fromEntries(S.FISH_KEYS.map(k => [k, S.fishPrice(k)]));
const text = JSON.stringify(catalog) + '\n',
  file = root + '/native/Unity/Assets/Resources/service-catalog.json';
if (process.argv.includes('--verify')) {
  if (fs.readFileSync(file, 'utf8') !== text) throw Error('Service catalog drift: re-run export-service-catalog.cjs');
  console.log(
    'Verified source-derived station catalog: ' +
      catalog.VAULT_KEYS.length +
      ' items, ' +
      Object.keys(catalog.CRAFT).length +
      ' recipes, hash ' +
      catalog.hash,
  );
} else {
  fs.writeFileSync(file, text);
  console.log('Exported original station catalog.');
}

// Keep the hand-curated flavor asset intact outside the new scoop materials.
const flavorFile = root + '/native/Unity/Assets/Resources/item-flavor.json';
const flavor = JSON.parse(fs.readFileSync(flavorFile, 'utf8'));
for (const id of ['gas_h2o', 'gas_nitrogen', 'liquidNitrogen']) {
  if (process.argv.includes('--verify') && JSON.stringify(flavor[id]) !== JSON.stringify(S.FLAVOR[id]))
    throw Error('Material flavor drift: ' + id);
  flavor[id] = S.FLAVOR[id];
}
if (!process.argv.includes('--verify')) fs.writeFileSync(flavorFile, JSON.stringify(flavor) + '\n');
