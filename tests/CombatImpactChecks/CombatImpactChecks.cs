// Compile ALL actual installed Core. Offline session scaffolding is not socket/player proof.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.Native.AudioPreview;

void Check(bool ok, string label)
{
    if (!ok) throw new Exception(label);
}
var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(
    AppContext.BaseDirectory, "fixtures/combat-impact-source.json"))).RootElement;
var names = new[] { "pop", "boom", "kill" };
int parts = 0, renders = 0;
foreach (var name in names)
{
    var original = fixture.GetProperty("sounds").GetProperty(name);
    var native = CombatSfxDsp.Parts[(int)Enum.Parse<CombatSound>(
        char.ToUpperInvariant(name[0]) + name.Substring(1))];
    Check(original.GetArrayLength() == native.Length, name + " part count");
    for (int j = 0; j < native.Length; j++)
    {
        var p = original[j]; var n = native[j]; var opts = p.GetProperty("opts");
        string wave = p.GetProperty("wave").GetString();
        string filter = p.TryGetProperty("filter", out var ft) ? ft.GetString()
            : opts.TryGetProperty("ff", out _) ? "lowpass" : "none";
        Check(wave == n.Wave.ToString().ToLowerInvariant()
            && filter == n.Filter.ToString().ToLowerInvariant(), name + " wave/filter");
        void Equal(double x, double y, string label) =>
            Check(Math.Abs(x-y) < 1e-12, name + " " + j + " " + label);
        Equal(n.From,p.GetProperty("f0").GetDouble(),"f0");
        Equal(n.To,p.GetProperty("f1").GetDouble(),"f1");
        Equal(n.Seconds,p.GetProperty("dur").GetDouble(),"duration");
        Equal(n.Volume,p.GetProperty("vol").GetDouble(),"volume");
        Equal(n.Delay,opts.TryGetProperty("at",out var at) ? at.GetDouble() : 0,"delay");
        Equal(n.Send,opts.TryGetProperty("rev",out var rev) ? rev.GetDouble()
            : wave == "noise" ? .3 : .25,"reverb send");
        Equal(n.Cutoff,opts.TryGetProperty("ff",out var ff) ? ff.GetDouble() : 0,"cutoff");
        if (wave == "noise") Equal(n.Q,opts.TryGetProperty("q",out var q) ? q.GetDouble() : .8,"Q");
        parts++;
    }
    foreach (int rate in new[] { 22050, 44100, 48000, 96000 })
    {
        var pcm = CombatSfxDsp.RenderDry(Enum.Parse<CombatSound>(char.ToUpperInvariant(name[0]) + name.Substring(1)),rate);
        Check(pcm.Length >= rate * .1 && pcm.All(float.IsFinite) && pcm.Any(x=>x!=0),name+" PCM");
        renders++;
    }
}
int samples = 0;
foreach (var row in fixture.GetProperty("pcm").EnumerateArray())
{
    var name = row.GetProperty("name").GetString();
    var wave = row.GetProperty("part").GetProperty("wave").GetString();
    int index = (int)Enum.Parse<CombatSound>(char.ToUpperInvariant(name[0]) + name.Substring(1));
    var part = CombatSfxDsp.Parts[index].First(p=>p.Wave.ToString().ToLowerInvariant()==wave);
    int rate = row.GetProperty("rate").GetInt32();
    var pcm = CombatSfxDsp.RenderParts(new[]{part},rate);
    var indices = row.GetProperty("indices").EnumerateArray().Select(x=>x.GetInt32()).ToArray();
    var values = row.GetProperty("values").EnumerateArray().Select(x=>x.GetDouble()).ToArray();
    for (int i=0; i<indices.Length; i++)
    {
        Check(Math.Abs(pcm[indices[i]]-values[i])<2e-7,name+" ideal "+rate+"@"+indices[i]);
        samples++;
    }
}
Check((int)CombatSound.Pop == 5 && (int)CombatSound.Boom == 6 && (int)CombatSound.Kill == 7,
    "old keys renumbered");
var admission = new CombatImpactSound();
var own = new RemoteShip { Id=7,ScopeGeneration=2,ScopeWorldEpoch=4,ScopeMid=3,ScopeSpawn=5,SnapshotFlags=1 };
var victim = new RemoteShip { Id=8,ScopeGeneration=2,ScopeWorldEpoch=4,ScopeMid=3,ScopeSpawn=6,SnapshotFlags=1 };
var ships = new Dictionary<int,RemoteShip> { [7]=own,[8]=victim };
bool Admit(string json, out CombatImpactSoundEvent sound, bool alive=true, int gen=2, long epoch=4, int mid=3)
    => admission.TryAccept(JArray.Parse(json),ships,7,alive,gen,epoch,mid,out sound);
const string burst="[\"b\",0,1,2,3,4]";
const string death="[\"k\",7,8,10,20,30,1,2,3,0]";
Check(Admit(burst,out var b) && b.Kind == CombatImpactKind.Pop && b.Position.X==1 && !b.OwnKill,"burst");
Check(Admit(death,out var k) && k.Kind == CombatImpactKind.Boom && k.OwnKill
    && k.Position.Z==30,"credited remote death");
Check(!Admit(death,out _),"duplicate death");
admission.Added(8,6); Check(!Admit(death,out _),"same-spawn add cannot rearm death");
foreach (var bad in new[] {
    "[\"b\",0,1,2]", "[\"b\",0,1,2,3,0]", "[\"b\",0,1,2,3,-2]",
    "[\"b\",0,1,2,3,4,5]", "[\"b\",1,1,2,3,4]", "[\"b\",\"0\",1,2,3,4]",
    "[\"b\",0,1e300,2,3,4]", "[\"b\",0,null,2,3,4]", "[\"b\",0,false,2,3,4]",
    "[\"k\",7,99,10,20,30,1,2,3,0]", "[\"k\",7,7,10,20,30,1,2,3,0]",
    "[\"k\",7,8,10,20,30,1,2,3,-1]", "[\"k\",7,8,10,20,30,1,2,3,0,\"whale\",2]",
    "[\"k\",7,8,10,20,30,1e300,2,3,0]", "[\"k\",7,8,10,20,30,1,2,3,2]",
    "[\"dm\",7,8,10]", "[\"hit\",7,8,10]",
}) Check(!Admit(bad,out _),"malformed/or unknown " + bad);
Check(!Admit(burst,out _,gen:-1) && !Admit(burst,out _,epoch:0)
    && !Admit(burst,out _,mid:-1),"uninstalled burst scope rejected");
// Position-only burst has no ship identity: Game controls match scope. Death needs typed actor life.
admission.Clear();
Check(!Admit(death,out _,gen:3) && !Admit(death,out _,epoch:5)
    && !Admit(death,out _,mid:4),"death scope rejected");
Check(Admit(death,out _),"death restored after wrong-scope negatives");
admission.Spawned(8,6); Check(!Admit(death,out _),"duplicate spawn not release");
victim.ScopeSpawn=7; admission.Spawned(8,7);
victim.SnapshotFlags=null; Check(!Admit(death,out _),"unknown flags withheld");
victim.SnapshotFlags=0; Check(!Admit(death,out _),"dead flags withheld");
victim.SnapshotFlags=1; victim.Hidden=true; Check(!Admit(death,out _),"Hidden withheld");
victim.Hidden=false; victim.ScopeGeneration=3; Check(!Admit(death,out _),"stale actor generation withheld");
victim.ScopeGeneration=2; victim.ScopeWorldEpoch=5; Check(!Admit(death,out _),"stale actor epoch withheld");
victim.ScopeWorldEpoch=4; victim.ScopeMid=4; Check(!Admit(death,out _),"stale actor MID withheld");
victim.ScopeMid=3; victim.ScopeSpawn=-1; Check(!Admit(death,out _),"unknown spawn withheld");
victim.ScopeSpawn=7; Check(Admit(death,out k) && k.OwnKill,"new typed spawn admitted");
admission.Clear();
Check(Admit("[\"k\",0,8,10,20,30,1,2,3,0]",out k) && !k.OwnKill,"uncredited death");
admission.Clear();
Check(!Admit("[\"k\",0,8,10,20,30,1,2,3,0,\"whale\"]",out _),"swallowed no boom");
Check(Admit("[\"k\",7,8,10,20,30,1,2,3,0,\"whale\"]",out k)
    && k.Kind == CombatImpactKind.KillOnly && k.OwnKill,"source own kill on swallowed");
admission.Clear();
Check(Admit(death,out k,alive:false) && !k.OwnKill,"dead own cannot claim kill");
admission.Removed(8); ships.Remove(8);
Check(!Admit(death,out _),"removed actor cannot sound");
victim.ScopeSpawn=8; ships[8]=victim; admission.Added(8,8);
Check(Admit(death,out _),"later registered actor may sound");

// Actual installed Game.Pump notification, offline seeded state only: no socket/auth/player proof.
using (var session = new Session("http://127.0.0.1:18081",5))
{
    session.Connected=true; session.Generation=2;
    var game = new Game(session); game.Pump(1);
    game.Playing=true; game.World.Ready=true; game.You=7;
    game.Ships[7]=own; game.Ships[8]=victim;
    typeof(Game).GetField("worldEpoch",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(game,4L);
    typeof(Game).GetField("matchMid",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(game,3);
    var accepted = new List<CombatImpactSoundEvent>();
    game.CombatImpactAccepted += accepted.Add;
    void Pump(string raw,int gen=2)
    {
        session.Incoming.Enqueue(new InboundFrame(gen,new JObject {
            ["t"]="e",["e"]=new JArray { JArray.Parse(raw) }
        }));
        game.Pump(2);
    }
    Pump(burst); Check(accepted.Count==0,"no combat capability stays silent");
    typeof(Game).GetProperty("CombatFireSupported").SetValue(game,true);
    game.World.Ready=false; Pump(burst);
    Check(accepted.Count==0,"world not ready stays silent");
    game.World.Ready=true;
    typeof(Game).GetField("matchMid",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(game,-1);
    Pump(burst); Check(accepted.Count==0,"missing match MID stays silent");
    typeof(Game).GetField("matchMid",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(game,3);
    Pump(burst); Check(accepted.Count==1 && accepted[0].Kind==CombatImpactKind.Pop,"real Pump impact notification");
    Pump("[\"b\",0,1e300,2,3,4]"); Check(accepted.Count==1,"real Pump malformed silent");
    Pump(death); Check(accepted.Count==2 && accepted[1].Kind==CombatImpactKind.Boom,"real Pump death notification");
    Pump(death); Check(accepted.Count==2,"real Pump duplicate silent");
    session.Generation=3; game.Pump(3); Pump(burst,2);
    Check(accepted.Count==2 && !game.Playing && game.Ships.Count==0,"stale generation silent");
}
Console.WriteLine($"PASS actual Core: {parts} source parts/{samples} ideal oscillator samples/{renders} dry renders, scoped b/k admission, malformed, duplicate, typed spawn, lifecycle, Game.Pump");
