'use strict';
// Focused source19 host seam checks. Does not run Unity or claim pixel parity.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const root = path.resolve(__dirname, '../..');
const runtime = file => fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime', file), 'utf8');
const ui = runtime('StationUI.cs');
const world = runtime('WorldView.cs');
const preview = runtime('NativeLiveryPreview.cs');
const showroom = runtime('NativeLiveryShowroom.cs');
// StationUI is a partial class: the button gate, storage, workshop (mounts + bait) and hangar pages live in sibling files.
const styles = runtime('StationUIStyles.cs');
const storage = runtime('StationUIStorage.cs');
const workshopPage = runtime('StationUIWorkshop.cs');
const stationHangar = runtime('NativeStationHangar.cs');
const station = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Core/Station.cs'), 'utf8');
const game = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Core/Game.cs'), 'utf8');
const section = (source, start, end) => {
  const from = source.indexOf(start);
  const to = source.indexOf(end, from + start.length);
  assert.ok(from >= 0 && to > from, 'current production section exists: ' + start);
  return source.slice(from, to);
};
const tail = (source, start) => {
  const from = source.indexOf(start);
  assert.ok(from >= 0, 'current production section exists: ' + start);
  return source.slice(from);
};
const click = section(styles, '        bool Button(string id', '        // Navigation remains available');
const update = section(ui, '        void Update()', '        // Used by physical controller navigation');
const hangar = section(stationHangar, '        void HangarView()', '        // Browser .ups:');
const workshop = tail(workshopPage, '        void Workshop()');
const vault =
  section(storage, '        void VaultPage()', '        void VaultCell(') + tail(workshopPage, '        void Bait()');
let checks = 0;
const required = (source, pattern, name) => {
  assert.ok(pattern.test(source), name);
  checks++;
};
const verify = inputs => {
  required(
    inputs.ui,
    /app\.StationInputBlocked \|\| app\.CurrentGame\?\.Station\.Supported != true\s*\|\| !app\.CurrentGame\.Docked && page != 5/,
    'show gate',
  );
  required(
    inputs.ui,
    /if \(!Open \|\| game\?\.Station\.Supported != true \|\| !game\.Docked && tab != 5\s*\|\| app\.StationInputBlocked\)/,
    'GUI gate',
  );
  required(
    inputs.click,
    /allowed && \(!action \|\| !game\.Station\.PendingRequest && !game\.Station\.PendingTrade/,
    'global request/cargo gate',
  );
  required(
    inputs.update,
    /if \(game\?\.Station\.Supported != true \|\| !game\.Docked && !\(Open && tab == 5\)\)\s*\{\s*Close\(\);/,
    'session/dock close',
  );
  required(
    inputs.ui,
    /void SetTab\(int value\)[\s\S]*?if \(tab == 1 && value != 1\)\s*\{\s*liveryShowroom\.Hide\(\)/,
    'tab retirement',
  );
  required(
    inputs.ui,
    /public void Close\(\)[\s\S]*?collectionPreview\.Hide\(\);\s*liveryShowroom\.Hide\(\);\s*finishInventory\.Hide\(\);/,
    'all overlay retirement',
  );
  required(inputs.ui, /void OnDestroy\(\)[\s\S]*?if \(liveryShowroom\)\s*liveryShowroom\.Hide\(\);/, 'host teardown');
  required(
    inputs.hangar,
    /liveryShowroom\.Draw\(Catalog, game\.Station, profile, lo,[\s\S]*?game\.Session\.Connected && game\.Generation == game\.Session\.Generation[\s\S]*?game\.Station\.Supported, game\.Docked,[\s\S]*?game\.AcceptedTesterLiveries, acceptedEquipped, Label, Click,[\s\S]*?id => Act\("equipLivery", "id", id\)/,
    'accepted generation + existing equip intent',
  );
  required(
    inputs.hangar,
    /game\.Station\.EquippedLivery \?\? game\.AcceptedAccountEquippedLivery/,
    'explicit account equipped fallback',
  );
  required(
    inputs.hangar,
    /if \(acceptedEquipped == null\)[\s\S]*?liveryShowroom\.Hide\(\)/,
    'unknown equip never displayed as default',
  );
  required(
    inputs.showroom,
    /state\.Refresh\(station\.Liveries, profile, acceptedTesterLiveries, acceptedEquippedLivery/,
    'accepted account snapshots are passed to model',
  );
  required(
    inputs.game,
    /case "testerLiveries":[\s\S]*?Welcomed && Session\.Connected && Generation == Session\.Generation[\s\S]*?Station\.Supported[\s\S]*?acceptedTesterLiveries = ValidateAccountLiveries\(m\["owned"\]\)/,
    'late notice uses accepted owned, never added',
  );
  required(
    inputs.game,
    /if \(Station\.Supported && expectedAccountUser != null && m\["acct"\] is JObject liveryAccount\)[\s\S]*?acceptedTesterLiveries = ValidateAccountLiveries\(liveryAccount\["testerLiveries"\]\)[\s\S]*?liveryAccount\["equippedLivery"\]\?\.Type == JTokenType\.String/,
    'identity-bound account welcome fallback',
  );
  required(
    inputs.game,
    /if \(!tester \|\| !seen\.Add\(id\)\)[\s\S]*?throw new FormatException\("Unknown or duplicate accepted account livery"\)/,
    'unknown tester IDs and duplicate grants refused',
  );
  required(
    inputs.game,
    /Station\.Reset\(\);\s*acceptedTesterLiveries = null;\s*acceptedAccountEquippedLivery = null;/,
    'reconnect retires account facts',
  );
  required(
    inputs.workshop,
    /rigPreparation\.Choices\(profile, Catalog, game\.Docked\)[\s\S]*?Act\("mount", "hull", hull, "hold", hold \? key : currentHold, "winch", hold \? currentWinch : key\)[\s\S]*?x\.CanRequest/,
    'rig choice no new mount command',
  );
  required(
    inputs.vault,
    /rigPreparation\.Bait\(profile, Catalog, game\.Docked, key, baitQuantity\)[\s\S]*?option\.CanLoad[\s\S]*?Act\("workshopItem", "action", "loadBait", "item", key, "n", option\.RequestQuantity\.Value\)/,
    'accepted bait without invented stock',
  );
  required(
    inputs.vault,
    /rigPreparation\.Bait\(profile, Catalog, game\.Docked,[\s\S]*?\.CanUnload, 100\)\)[\s\S]*?Act\("workshopItem", "action", "unloadBait"\)/,
    'accepted unload with existing intent',
  );
  required(
    inputs.world,
    /FlightCamera\.cullingMask &= ~\(\(1 << 26\) \| \(1 << 27\) \| \(1 << 28\) \| \(1 << 29\)\)/,
    'isolate finish, livery, collection and cockpit previews from world',
  );
  required(
    inputs.preview,
    /public const int PreviewLayer = 27;[\s\S]*?eye\.cullingMask = 1 << PreviewLayer/,
    'preview only owns 27',
  );
  required(
    inputs.preview,
    /ship\.SetActive\(false\)[\s\S]*?finish\?\.Dispose\(\)[\s\S]*?target\.Release\(\); Release\(target\)/,
    'per-instance geometry/material/RT teardown',
  );
  required(inputs.showroom, /shownFrame != Time\.frameCount\) \{ Hide\(\); return; \}/, 'hide stale preview');
  required(
    inputs.station,
    /if \(PendingRequest \|\| PendingTrade \|\| RecoveryRequired\)\s*return false;/,
    'Station request guard not relaxed',
  );
};
required(click, /&& !game\.Station\.RecoveryRequired/, 'recovery cannot enable a service button');
required(
  ui,
  /game\.Station\.RecoveryRequired\s*\? game\.Station\.Note : app\.CurrentStationNotice/,
  'recovery warning cannot be hidden by old accepted notice',
);
required(
  ui,
  /Reconnect from the pause menu and check your inventory before trying again\./,
  'manual recovery route is visible',
);
const source = { ui, click, update, hangar, workshop, vault, world, preview, showroom, station, game };
verify(source);
const positiveChecks = checks;
const mutants = [
  [
    'drop recovery policy',
    { ...source, station: station.replace('PendingTrade || RecoveryRequired)', 'PendingTrade)') },
  ],
  ['drop generation', { ...source, hangar: hangar.replace('game.Generation == game.Session.Generation', 'true') }],
  [
    'drop accepted account generation',
    {
      ...source,
      game: game.replace(
        'Welcomed && Session.Connected && Generation == Session.Generation\n                        && Station.Supported',
        'Welcomed && Session.Connected && Station.Supported',
      ),
    },
  ],
  ['drop unknown equipped gate', { ...source, hangar: hangar.replace('if (acceptedEquipped == null)', 'if (false)') }],
  ['drop pending trade', { ...source, click: click.replace(' && !game.Station.PendingTrade', '') }],
  ['drop finish layer isolation', { ...source, world: world.replace('(1 << 26) | ', '') }],
  ['drop layer isolation', { ...source, world: world.replace('(1 << 27) | ', '') }],
  ['grant in host', { ...source, vault: vault.replace('option.CanLoad', 'true') }],
  [
    'suppress teardown',
    {
      ...source,
      ui: ui.replace('liveryShowroom.Hide();\n            finishInventory.Hide();', 'finishInventory.Hide();'),
    },
  ],
];
for (const [name, mutated] of mutants) {
  assert.throws(() => verify(mutated), undefined, 'refused production mutant: ' + name);
}
console.log(
  `PASS current combined rig/livery/recovery host guards (${positiveChecks} checks) and ${mutants.length} refused production mutants; no Editor/player/GPU acceptance`,
);
