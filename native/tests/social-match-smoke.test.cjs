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
const game = read('Core/Game.cs');
const socialCore = read('Core/NativeSocial.cs');
function guard(o = observer, m = match, s = social, h = host, g = game) {
  assert.match(o, /^#if DEVELOPMENT_BUILD \|\| UNITY_EDITOR/m);
  assert.match(o, /Need\(ConfigAdmitted\(rawArgs, explicitServer, true, true, true\)/);
  assert.match(h, /nativeMatchesRequested \? 9 : nativeSocialRequested \? 8 : nativeMiningRequested \? 7/);
  assert.match(o, /InputSystem\.QueueStateEvent\(keyboard, key == Key\.None/);
  assert.match(o, /InputSystem\.QueueTextEvent\(keyboard, ch\)/);
  assert.match(o, /line\.Text == Message && line\.From == g\.Callsign && !line\.Bot/);
  assert.match(o, /Need\(echo && practiceSent && arenaSpawn >= 0 && g\.Matches\.Mode == "tdm"/);
  assert.match(o, /g\.Matches\.Current\(g\.Generation, g\.WorldEpoch, g\.MatchMid\)/);
  assert.match(o, /g\.World\.CompetitiveArena && g\.World\.StrictSector/);
  assert.match(o, /SelfScope\(g\) && PrivateOwn\(g\)/);
  assert.match(o, /ReferenceEquals\(actor\.GetValue\(g\), own\)/);
  assert.match(o, /ReferenceEquals\(world\.GetValue\(g\), g\.World\)/);
  assert.match(o, /g\.Predictor\.LastAck > 0 && g\.Predictor\.LastAck <= g\.Predictor\.Sequence/);
  assert.match(o, /app\.View\.InitialGeometryCompleted == app\.View\.InitialGeometryTotal/);
  assert.match(o, /To\(Phase\.Recover\); Queue\(Key\.DownArrow\)/);
  assert.match(o, /Queue\(Key\.Enter\); recoveryGeneration = initialGeneration/);
  assert.match(o, /g\.PilotId == pilot && g\.CompetitiveSupported/);
  assert.match(o, /\["physicalHardwareOrPixelsAccepted"\] = false/);
  assert.match(m, /public bool ActivatePracticeForSmoke\(Game game\)/);
  assert.match(m, /return game\.MatchControl\("practice", mode == "dom" \? "dom" : "tdm"\);/);
  assert.match(
    m,
    /if \(GUILayout\.Button\("PRACTICE \(AI\)"\)\) game\.MatchControl\("practice", mode == "dom" \? "dom" : "tdm"\);/,
  );
  assert.match(s, /if \(!open && enter && !app\.MenuOpenForSocial && app\.FlightControlsReady/);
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
      match.replace('return game.MatchControl("practice", mode == "dom" ? "dom" : "tdm");', 'return true;'),
      social,
      host,
      game,
    ],
    [observer, match, social.replaceAll('game.SendSocial("chat", message)', 'game.SendSocial("pcreate")'), host, game],
    [observer.replaceAll('SelfScope(g) && PrivateOwn(g)', 'SelfScope(g) && true'), match, social, host, game],
    [
      observer.replace('g.Predictor.LastAck > 0 && g.Predictor.LastAck <= g.Predictor.Sequence', 'true'),
      match,
      social,
      host,
      game,
    ],
    [observer, match, social, host.replace('nativeMatchesRequested ? 9', 'nativeMatchesRequested ? 8'), game],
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
