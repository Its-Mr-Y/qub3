'use strict';
// Narrow source21 host contracts against installed production source, not Unity/player acceptance.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const root = path.resolve(__dirname, '../..');
const runtime = name => fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime', name), 'utf8');
const station = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Core/Station.cs'), 'utf8');
const originalStation = '0751737df5a3294681e790d2dbe2a3ec2d7b2ba32053581993012cfe60e81f99';
const crypto = require('node:crypto');
assert.equal(
  crypto.createHash('sha256').update(station).digest('hex'),
  originalStation,
  'reviewed source20 Station untouched',
);
const ui = runtime('StationUI.cs');
const segment = (start, end) => {
  const a = ui.indexOf('        void ' + start + '()');
  const b = ui.indexOf('        void ' + end + '()', a + start.length);
  assert.ok(a >= 0 && b > a, 'actual current StationUI methods present: ' + start);
  return ui.slice(a, b);
};
const workshop = segment('Workshop', 'VaultPage');
const vault = segment('VaultPage', 'Exchange');
const journey = ui.slice(ui.indexOf('        void Journey()')); // final StationUI page
const update = ui.slice(
  ui.indexOf('        void Update()'),
  ui.indexOf('        // Used by physical controller navigation'),
);
const world = runtime('WorldView.cs');
const preview = runtime('NativeFinishPreview.cs');
let assertions = 0;
const requireMatch = (text, re, name) => {
  assert.match(text, re, name);
  assertions++;
};
const verify = x => {
  requireMatch(
    x.workshop,
    /workshopRecipes\.Draw\([\s\S]*?Catalog, profile, shownRevision, game\.Docked,[\s\S]*?game\.Station\.RecoveryRequired,[\s\S]*?Label, Navigation, Click/,
    'workshop accepted profile, dock, pending and unknown',
  );
  requireMatch(
    x.workshop,
    /intent\.ProfileRevision == game\.Station\.Revision[\s\S]*?game\.Generation == game\.Session\.Generation[\s\S]*?!game\.Station\.PendingRequest && !game\.Station\.PendingTrade[\s\S]*?!game\.Station\.RecoveryRequired/,
    'workshop rechecks live generation and unknown before sending',
  );
  requireMatch(
    x.workshop,
    /intent\.Operation == "refine"\) Act\("refine", "r", intent\.Item, "n", intent\.Quantity\)/,
    'refine intent uses original authoritative operation',
  );
  requireMatch(
    x.workshop,
    /rigPreparation\.Choices\(profile, Catalog, game\.Docked\)[\s\S]*?Act\("mount",/,
    'rig/mount preserved',
  );
  requireMatch(
    x.vault,
    /fishBuyer\.Bind\(Catalog, profile, game\.Station\.Revision, game\.Session,[\s\S]*?game\.Station\.RecoveryRequired\)/,
    'fish binds exact accepted generation and unknown',
  );
  requireMatch(
    x.vault,
    /fishBuyer\.Draw\([\s\S]*?game\.Station\.RecoveryRequired,[\s\S]*?request => game\.Service\(request, Time\.realtimeSinceStartupAsDouble\)\)/,
    'fish buyer sends only guarded service intents',
  );
  requireMatch(x.vault, /fishBuyer\.Show\(\)/, 'fish buyer remains a reachable inner Vault journey');
  requireMatch(
    x.vault,
    /Act\("workshopItem", "action", "identify"[\s\S]*?Act\("workshopItem", "action", "unlock"[\s\S]*?Act\("workshopItem", "action", "plot"/,
    'existing vault identify/unlock/plot remain authoritative',
  );
  requireMatch(
    x.vault,
    /finishInventory\.Draw\(Catalog, profile, game\.Station\.Revision, Navigation, text, title\)/,
    'finish preview uses accepted profile and navigation, no service',
  );
  requireMatch(x.vault, /fishBuyer\.Open[\s\S]*?finishInventory\.Hide\(\)/, 'buyer owns vault preview exclusivity');
  requireMatch(
    x.journey,
    /NativeProjectLicenses\.Draw\(NativeProjectLicenses\.Snapshot\(Catalog, profile\),[\s\S]*?Click\(id, caption, allowed\)[\s\S]*?candidate => Send\(candidate\)/,
    'project and license only send source intents via guarded seam',
  );
  requireMatch(
    x.journey,
    /var collectionLog = NativeCollectionDetails\.Snapshot\(Catalog, profile\)/,
    'collection journey preserved',
  );
  requireMatch(
    x.update,
    /fishBuyer\.Navigate\([\s\S]*?game\.Station\.RecoveryRequired,[\s\S]*?request => game\.Service\(request, Time\.realtimeSinceStartupAsDouble\)\)/,
    'pad buyer navigation is guarded by live unknown',
  );
  requireMatch(
    x.ui,
    /bool ready = allowed && !game\.Station\.PendingRequest && !game\.Station\.PendingTrade\s*&& !game\.Station\.RecoveryRequired/,
    'global click recovery barrier',
  );
  requireMatch(
    x.ui,
    /game\.Station\.RecoveryRequired\s*\? game\.Station\.Note : app\.CurrentStationNotice/,
    'recovery warning outranks old notes',
  );
  requireMatch(
    x.ui,
    /public void Close\(\)[\s\S]*?collectionPreview\.Hide\(\);\s*liveryShowroom\.Hide\(\);\s*finishInventory\.Hide\(\);\s*fishBuyer\.Retire\(\);/,
    'all previews and buyer retire on close',
  );
  requireMatch(
    x.ui,
    /if \(value != 3\)[\s\S]*?fishBuyer\.Close\(\);[\s\S]*?finishInventory\.Hide\(\)/,
    'vault previews retire on navigation',
  );
  requireMatch(
    x.ui,
    /if \(finishInventory\)\s*finishInventory\.Hide\(\);[\s\S]*?fishBuyer\.Retire\(\);/,
    'host teardown retires finish and buyer',
  );
  requireMatch(
    x.world,
    /FlightCamera\.cullingMask &= ~\(\(1 << 26\) \| \(1 << 27\) \| \(1 << 28\) \| \(1 << 29\)\)/,
    'live camera excludes finish and other preview layers',
  );
  requireMatch(
    x.preview,
    /public const int PreviewLayer = 26;[\s\S]*?eye\.cullingMask = 1 << PreviewLayer/,
    'finish preview owns unique layer26',
  );
};
const live = { ui, workshop, vault, journey, update, world, preview };
verify(live);
const checks = assertions;
const mutants = [
  ['workshop recovery', { ...live, workshop: workshop.replace('|| game.Station.RecoveryRequired,', ',') }],
  [
    'workshop revision',
    { ...live, workshop: workshop.replace('intent.ProfileRevision == game.Station.Revision', 'true') },
  ],
  ['fish recovery', { ...live, vault: vault.replaceAll('game.Station.RecoveryRequired', 'false') }],
  [
    'vault finish accepted revision',
    { ...live, vault: vault.replace('game.Station.Revision, Navigation', '0, Navigation') },
  ],
  [
    'journey local grant',
    { ...live, journey: journey.replace('candidate => Send(candidate)', 'candidate => profile["owned"] = candidate') },
  ],
  ['missing finish layer', { ...live, world: world.replace('(1 << 26) | ', '') }],
  [
    'close fails to hide finish',
    {
      ...live,
      ui: ui.replace('liveryShowroom.Hide();\n            finishInventory.Hide();', 'liveryShowroom.Hide();'),
    },
  ],
];
for (const [name, modified] of mutants)
  assert.throws(() => verify(modified), undefined, 'refused host mutant: ' + name);
console.log(
  `PASS source21 current Station host ${checks} contracts / ${mutants.length} refused mutants; no Unity/player acceptance`,
);
