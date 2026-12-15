'use strict';
// Offline source-executed negative controls. Not a substitute for a Unity player.
const { test } = require('node:test');
const assert = require('node:assert/strict');
const { spawnSync } = require('node:child_process');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const root = path.resolve(__dirname, '../..');
const read = p => fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3', p), 'utf8');
const observer = read('Runtime/NativeSocialMatchSmoke.cs');
const match = read('Runtime/NativeMatchPanel.cs');
const social = read('Runtime/NativeSocialPanel.cs');
const host = read('Runtime/NativeApp.cs');
const flightDeck = read('Runtime/NativeApp.FlightDeck.cs');
const game = read('Core/Game.cs');
const socialCore = read('Core/NativeSocial.cs');
function guard(o = observer, m = match, s = social, h = host, g = game, fd = flightDeck) {
  assert.match(o, /^#if DEVELOPMENT_BUILD \|\| UNITY_EDITOR/m);
  assert.match(o, /Need\(ConfigAdmitted\(rawArgs, explicitServer, true, true, true\)/);
  assert.match(h, /matches \? 9\s*: social \? 8 : mining \? 7/);
  assert.match(o, /InputSystem\.QueueStateEvent\(keyboard, key == Key\.None/);
  assert.match(o, /InputSystem\.QueueTextEvent\(keyboard, ch\)/);
  assert.match(o, /To\(Phase\.PanelMenu\); Queue\(Key\.Escape\)/);
  assert.match(o, /if \(!app\.MenuOpenForSocial\).*social-menu-open-timeout/);
  assert.match(o, /To\(Phase\.Panel\); Queue\(socialShoulder: true\)/);
  assert.match(o, /new GamepadState\(\)\.WithButton\(GamepadButton\.LeftShoulder\)/);
  assert.match(o, /GetComponent<NativeSocialPanel>\(\)\?\.OwnsInput == true/);
  assert.match(o, /To\(Phase\.PanelFlight\);[\s\S]*To\(Phase\.PanelExit\); Queue\(Key\.Escape\)/);
  assert.match(o, /To\(Phase\.ChatOpen\); Queue\(Key\.Enter\)/);
  assert.doesNotMatch(o, /Queue\(Key\.Tab\)/);
  assert.match(s, /app\.MenuOpenForSocial && \(pad\?\.leftShoulder\.wasPressedThisFrame/);
  assert.match(o, /line\.Text == Message && line\.From == g\.Callsign && !line\.Bot/);
  assert.match(o, /Need\(echo && practiceSent && arenaSpawn >= 0 && g\.Matches\.Mode == "tdm"/);
  assert.match(o, /g\.Matches\.Current\(g\.Generation, g\.WorldEpoch, g\.MatchMid\)/);
  assert.match(o, /g\.World\.CompetitiveArena && g\.World\.StrictSector/);
  assert.match(o, /SelfScope\(g\) && PrivateOwn\(g\)/);
  assert.match(o, /ReferenceEquals\(actor\.GetValue\(g\), own\)/);
  assert.match(o, /ReferenceEquals\(world\.GetValue\(g\), g\.World\)/);
  assert.match(o, /g\.Predictor\.LastAck > 0 && g\.Predictor\.LastAck <= g\.Predictor\.Sequence/);
  assert.match(o, /app\.View\.InitialGeometryCompleted == app\.View\.InitialGeometryTotal/);
  assert.match(o, /To\(Phase\.Recover\); Queue\(Key\.UpArrow\)/);
  assert.match(o, /Queue\(Key\.Enter\); recoveryGeneration = initialGeneration/);
  assert.match(o, /g\.PilotId == pilot && g\.CompetitiveSupported/);
  assert.match(o, /\["physicalHardwareOrPixelsAccepted"\] = false/);
  assert.match(m, /public bool ActivatePracticeForSmoke\(Game game\)/);
  assert.match(m, /return game\.MatchControl\("practice", Mode == "dom" \? "dom" : "tdm"\);/);
  assert.match(
    fd,
    /MenuRowButton\("practice", "Instant practice vs bots",[\s\S]*?\(\) => game\.MatchControl\("practice", matchPanel\.Mode == "dom" \? "dom" : "tdm"\)\);/,
  );
  assert.match(s, /input\.Pressed\("chat", keyboard, Mouse\.current\)/);
  assert.match(s, /game\.SendSocial\("chat", message\)/);
  assert.match(g, /Matches\.Begin\(m, Generation, worldEpoch, matchMid, You\)/);
  assert.doesNotMatch(o, /\b(?:g|app\.CurrentGame)\.(?:Step|Flush|Pump|Receive|SendSocial|MatchControl|Send)\(/);
}
test('observer requires real GUI text, admitted echo and arena; preserves existing 1.9 UI paths', () => {
  guard();
  assert.match(socialCore, /text\.Trim\(\)\.Substring\(0, Math\.Min\(140/);
  for (const [index, [o, m, s, h, g]] of [
    [
      observer.replace('Need(ConfigAdmitted(rawArgs, explicitServer, true, true, true)', 'Need(true'),
      match,
      social,
      host,
      game,
    ],
    [observer.replace('&& !line.Bot', '|| !line.Bot'), match, social, host, game],
    [
      observer.replaceAll('g.Matches.Current(g.Generation, g.WorldEpoch, g.MatchMid)', 'true'),
      match,
      social,
      host,
      game,
    ],
    [
      observer,
      match.replace('return game.MatchControl("practice", Mode == "dom" ? "dom" : "tdm");', 'return true;'),
      social,
      host,
      game,
    ],
    [observer, match, social.replaceAll('game.SendSocial("chat", message)', 'game.SendSocial("pcreate")'), host, game],
    [observer.replaceAll('SelfScope(g) && PrivateOwn(g)', 'SelfScope(g) && true'), match, social, host, game],
    [observer.replace('Queue(socialShoulder: true)', 'Queue(Key.Tab)'), match, social, host, game],
    [
      observer.replace('To(Phase.PanelExit); Queue(Key.Escape)', 'To(Phase.ChatOpen); Queue(Key.Enter)'),
      match,
      social,
      host,
      game,
    ],
    [
      observer,
      match,
      social.replace('app.MenuOpenForSocial && (pad?.leftShoulder.wasPressedThisFrame ?? false)', 'false'),
      host,
      game,
    ],
    [
      observer.replace('g.Predictor.LastAck > 0 && g.Predictor.LastAck <= g.Predictor.Sequence', 'true'),
      match,
      social,
      host,
      game,
    ],
    [observer, match, social, host.replace('matches ? 9', 'matches ? 8'), game],
  ].entries())
    assert.throws(() => guard(o, m, s, h, g), `wrong variant ${index}`);
});
test('actual pure C#9 scope gate rejects wrong generation/MID/epoch/spawn and disabled edits', () => {
  guard();
  const extracted = observer.match(
    /        internal static bool ExactScope\([\s\S]*?&& selfEpoch == epoch && selfSpawn == spawn && !selfHidden;/,
  )?.[0];
  assert.ok(extracted, 'extract exact installed predicate, not a copied implementation');
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-social-match-gate-'));
  try {
    fs.writeFileSync(
      path.join(dir, 'Gate.csproj'),
      '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><LangVersion>9.0</LangVersion><Nullable>disable</Nullable></PropertyGroup></Project>',
    );
    const run = (code, label) => {
      fs.writeFileSync(
        path.join(dir, 'Program.cs'),
        `using System; class Gate { ${code}
        static void Main() {
          bool V(int gen=4,int sess=4,int mid=22,int editMid=22,long epoch=7,long editEpoch=7,int spawn=3,int selfGen=4,int selfMid=22,long selfEpoch=7,int selfSpawn=3,bool editsReady=true,bool hidden=false)
            => ExactScope(gen,sess,mid,editMid,epoch,editEpoch,spawn,selfGen,selfMid,selfEpoch,selfSpawn,editsReady,hidden);
          if (!V() || V(sess:3) || V(editMid:21) || V(editEpoch:6) || V(selfGen:3) || V(selfMid:21) || V(selfEpoch:6) || V(selfSpawn:2) || V(editsReady:false) || V(hidden:true) || V(mid:-1) || V(spawn:-1))
            throw new Exception("scope-mutation-accepted");
          Console.WriteLine("SOURCE-EXECUTED exact scope PASS"); }
      }`,
      );
      return spawnSync(
        process.env.DOTNET || '/home/freehand/.local/tools/dotnet8/dotnet',
        ['run', '--project', path.join(dir, 'Gate.csproj'), '-c', 'Release'],
        { encoding: 'utf8', timeout: 90000, env: { ...process.env, DOTNET_CLI_HOME: '/home/freehand' } },
      );
    };
    const good = run(extracted, 'current');
    assert.equal(good.status, 0, good.stdout + good.stderr);
    assert.match(good.stdout, /SOURCE-EXECUTED exact scope PASS/);
    for (const [name, from, to] of [
      ['wrong generation', 'generation == sessionGeneration', 'true'],
      ['stale MID', 'editsMid == mid', 'true'],
      ['stale epoch', 'selfEpoch == epoch', 'true'],
      ['wrong spawn', 'selfSpawn == spawn', 'true'],
      ['unknown edits', 'editsReady &&', 'true &&'],
    ]) {
      assert.ok(extracted.includes(from), name);
      const bad = run(extracted.replace(from, to), name);
      assert.notEqual(bad.status, 0, name + ': wrong variant must fail');
      assert.match(bad.stderr, /scope-mutation-accepted/, name);
    }
  } finally {
    fs.rmSync(dir, { recursive: true, force: true });
  }
});

test('opt-in OS-virtual text waits for the real focused IMGUI field without inventing chat or relaxing deadlines', () => {
  const check = o => {
    const type = o.split('case Phase.Type:')[1]?.split('case Phase.Submit:')[0];
    const submit = o.split('case Phase.Submit:')[1]?.split('case Phase.Echo:')[0];
    const gui = o.split('void OnGUI()')[1]?.split('void Finish(')[0];
    assert.ok(type && submit && gui, 'real observer branches');
    assert.match(o, /osVirtualText = Flag\("--native-social-match-os-text"\)/);
    assert.match(o, /Directory\.GetFileSystemEntries\(dir\)\.Length == 0/);
    assert.match(type, /age > 5/);
    assert.match(type, /if \(osVirtualText\) break;/);
    assert.ok(type.indexOf('if (osVirtualText) break;') < type.indexOf('InputSystem.QueueTextEvent(keyboard, ch)'));
    assert.match(submit, /age < 4/);
    assert.match(submit, /\(string\)field\.GetValue\(panel\) != Message/);
    assert.match(gui, /phase != Phase.Type/);
    assert.match(gui, /Now - entered < \.2 \|\| Now - entered > 5/);
    assert.match(gui, /Event\.current\.type != EventType\.Repaint/);
    assert.match(gui, /panel == null \|\| !panel\.OwnsInput/);
    assert.match(gui, /\(bool\)chatField\.GetValue\(panel\)/);
    assert.match(gui, /GUI\.GetNameOfFocusedControl\(\) != "sectorChatEntry"/);
    assert.match(gui, /To\(Phase\.Submit\);[^\n]*\n\s*File\.WriteAllText/);
    assert.match(gui, /native-social-match-os-text-ready\.json/);
    assert.match(gui, /\["osVirtualInputOnly"\] = true/);
    assert.doesNotMatch(gui, /QueueTextEvent|SendSocial|SetValue|KeyboardEvent|message\s*=/);
    assert.doesNotMatch(o, /field\.SetValue\(panel|message\s*=\s*Message/);
  };
  check(observer);
  for (const [from, to] of [
    ['if (osVirtualText) break;', 'if (false) break;'],
    ['panel == null || !panel.OwnsInput', 'panel == null'],
    ['GUI.GetNameOfFocusedControl() != "sectorChatEntry"', 'false'],
    ['(string)field.GetValue(panel) != Message', 'false'],
    ['To(Phase.Submit); // release managed keys before the external runner sees readiness', '/* no state handoff */'],
  ]) {
    assert.ok(observer.includes(from));
    assert.throws(() => check(observer.replace(from, to)), `wrong OS observation: ${from}`);
  }
});

test('installed social menu assertion requires neutral input and its actual overlay ownership', () => {
  // Compile the actual installed Need expression, not a hand-copied guard or a
  // deliberately wrong expectation. The menu precondition is the real preceding
  // phase admission; all eight neutral/menu/overlay combinations are checked.
  const panel = observer.split('case Phase.PanelMenu:')[1]?.split('case Phase.Panel:')[0];
  const expression = panel?.match(/Need\(([^\n]+), "social-menu-leaked-flight-or-fire"\);/)?.[1];
  assert.ok(expression, 'extract installed menu assertion');
  assert.match(panel, /if \(!app\.MenuOpenForSocial\)/);
  const overlay = host.split('public bool IsOverlayOpen =>')[1]?.split('public WorldView View')[0];
  assert.match(overlay, /\|\| menu\s/);
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-social-menu-overlay-'));
  try {
    fs.writeFileSync(
      path.join(dir, 'Overlay.csproj'),
      '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><LangVersion>9.0</LangVersion></PropertyGroup></Project>',
    );
    const run = code => {
      const compiled = code.replaceAll('Neutral()', 'neutral').replaceAll('app.IsOverlayOpen', 'overlay');
      fs.writeFileSync(
        path.join(dir, 'Program.cs'),
        `using System; class Check {
        static bool Admit(bool neutral, bool menu, bool overlay) => menu && (${compiled});
        static void Main() { for(int bits=0;bits<8;bits++) {
          bool n=(bits&1)!=0,m=(bits&2)!=0,o=(bits&4)!=0;
          if(Admit(n,m,o)!=(n&&m&&o)) throw new Exception("menu-overlay-ownership-rejected");
        } Console.WriteLine("ACTUAL social menu overlay eight cases PASS"); }
      }`,
      );
      const build = spawnSync(
        process.env.DOTNET || '/home/freehand/.local/tools/dotnet8/dotnet',
        ['build', path.join(dir, 'Overlay.csproj'), '-c', 'Release', '--nologo'],
        { encoding: 'utf8', timeout: 90000 },
      );
      assert.equal(build.status, 0, build.stdout + build.stderr);
      return spawnSync(
        process.env.DOTNET || '/home/freehand/.local/tools/dotnet8/dotnet',
        [path.join(dir, 'bin/Release/net8.0/Overlay.dll')],
        { encoding: 'utf8', timeout: 30000 },
      );
    };
    const good = run(expression);
    assert.equal(good.status, 0, good.stdout + good.stderr);
    assert.match(good.stdout, /ACTUAL social menu overlay eight cases PASS/);
    for (const [from, to] of [
      ['app.IsOverlayOpen', '!app.IsOverlayOpen'],
      ['Neutral()', 'true'],
      ['app.IsOverlayOpen', 'true'],
    ]) {
      assert.ok(expression.includes(from));
      const bad = run(expression.replace(from, to));
      assert.notEqual(bad.status, 0);
      assert.match(bad.stderr, /menu-overlay-ownership-rejected/);
    }
  } finally {
    fs.rmSync(dir, { recursive: true, force: true });
  }
});
