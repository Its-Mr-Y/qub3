'use strict';
const fs = require('node:fs');
const assert = require('node:assert/strict');
const root = 'native/Unity/Assets/QUB3/';
const read = p => fs.readFileSync(root + p, 'utf8');
// NativeApp is a partial class; SignOut lives in NativeApp.Authentication.cs, so load every NativeApp partial.
const runtimeDir = 'Runtime/';
const app = [
  read('Runtime/NativeApp.cs'),
  ...fs
    .readdirSync(root + runtimeDir)
    .filter(f => /^NativeApp\.[^/]*\.cs$/.test(f))
    .sort()
    .map(f => fs.readFileSync(root + runtimeDir + f, 'utf8')),
].join('\n');
const social = read('Core/NativeSocial.cs');
const preview = read('Runtime/NativeLobbyFleetPreview.cs');
const plan = read('Core/LobbyFleetPresentation.cs');
let count = 0;
const check = (ok, reason) => {
  assert.ok(ok, reason);
  count++;
};
const between = (a, b) => {
  const x = app.indexOf(a),
    y = app.indexOf(b, x);
  check(x >= 0 && y > x, 'region ' + a);
  return app.slice(x, y);
};
const draw = between('void DrawMenuPresentation(', 'NativeSocialPanel socialPanel;');
const realMenu = between('void OnGUI()', 'async void ChangePassword()');
check(
  draw.includes('game.Station.GuideProfile') &&
    !draw.includes('game.Station.Profile;') &&
    draw.includes('game.Station.Revision') &&
    draw.includes('PilotCareerPresentation.TryBuild'),
  'career from accepted full Station snapshot plus revision only',
);
check(
  app.includes('game.NameConfirmed && !accountNeedsNaming && game.PilotId != null') &&
    app.includes('session.Connected && game.Generation == session.Generation') &&
    app.includes('game.Station.Supported'),
  'name/account/socket/capability bound gate',
);
check(
  realMenu.indexOf('DrawMenuPresentation(small, title)') > realMenu.indexOf('GUILayout.BeginScrollView(menuScroll)') &&
    realMenu.indexOf('DrawMenuPresentation(small, title)') < realMenu.indexOf('flightManifest.Draw('),
  'visible in flight menu before manifest and action rows, not dock-only',
);
check(
  realMenu.includes('BeginMenuRows()') &&
    realMenu.includes('PublishMenuRows()') &&
    realMenu.includes('menuScroll.y = NativePanelLayout.MenuScroll('),
  'focus and menu scrolling preserved',
);
check(
  draw.includes('social.AcceptedPartyVisualFrame') &&
    draw.includes('social.PartyVisualRevision') &&
    draw.includes('LobbyFleetPresentation.TryCreate(') &&
    draw.includes('menuFleet.Render(') &&
    draw.includes('menuFleet.Draw(rect)'),
  'accepted current party is actually rendered',
);
check(
  draw.includes('partyVisualCurrent ? social.Members : null') &&
    draw.includes('partyVisualCurrent ? admittedFrame : null') &&
    !draw.includes('PARTY VISUALS PENDING'),
  'old world party visuals are never drawn; accepted own hull can remain visible',
);
check(
  !draw.includes('session.Send(') && !draw.includes('game.Service(') && !draw.includes('game.Station.Accept('),
  'menu projections read only',
);
check(
  app.includes('if (!MenuPresentationCurrent) RetireMenuFleet();') &&
    app.includes('if (!menu) RetireMenuFleet();') &&
    app.includes('menuFleet?.Dispose();'),
  'scope/menu close/destruction retire preview',
);
for (const anchor of ['void OnWorldLoading()', 'void OnWorldChanged()', 'async void SignOut()', 'void FailHost('])
  check(
    app.slice(app.indexOf(anchor), app.indexOf(anchor) + 750).includes('RetireMenuFleet();'),
    'retire on ' + anchor,
  );
check(
  social.indexOf('partyVisualFrame = (JObject)frame.DeepClone();') >
    social.indexOf('if (leaders != 1 || ownMembers != 1 || ownLead != lead)') &&
    social.indexOf('partyVisualFrame = (JObject)frame.DeepClone();') < social.indexOf('case "hubpilots":'),
  'sidecar installed only after exact party acceptance',
);
check(
  social.includes('partyVisualFrame = null; PartyVisualRevision++; return;') &&
    social.includes('partyVisualFrame = null; PartyVisualRevision++;\n        }'),
  'party null/reset retire sidecar',
);
check(
  social
    .slice(social.indexOf('public void ChangeSector()'), social.indexOf('static string Str('))
    .includes('partyVisualFrame = null; PartyVisualRevision++;'),
  'world/sector change retires optional party visuals but not server membership',
);
check(
  plan.includes('if (m["lo"]==null || m["lo"].Type==JTokenType.Null) continue;') &&
    plan.includes('if (!(m["lo"] is JObject lo) || !ValidLoadout(lo,catalog)'),
  'missing peer full loadout skipped, malformed full gear refused',
);
check(
  preview.includes('const int PrivateLayer = 31') &&
    preview.includes('stage.SetActive(false);') &&
    preview.includes('camera.Render();') &&
    !preview.includes('AddComponent<AudioListener>') &&
    !preview.includes('Camera.main') &&
    preview.includes('camera.cullingMask=1<<PrivateLayer'),
  'private manual camera renders inactive layer31 without listener/main camera takeover',
);
check(
  preview.includes('AddOwnMount(mesh, ship)') &&
    preview.includes('FishingMountCatalog.Anchor(') &&
    preview.includes('key.cullingMask = 1 << PrivateLayer;') &&
    preview.includes('ReleaseTarget();'),
  'accepted own mount/light/texture rendered and owned',
);
check(
  draw.includes('catch (Exception) { menuFleet.Clear(); } // optional GPU art cannot fail menu input'),
  'manual camera Render/GUI failures retire private resources instead of breaking menu input',
);
console.log('MENU SOURCE27 HOST: ' + count + ' menu/identity/focus/lifecycle guards PASS (source-only, no player)');
