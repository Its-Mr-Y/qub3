// Exercise delayed menu dispatch with the shipped presenter and adapter. No Unity rendering or network.
using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.UnityClient;
using UnityEngine;

static class Program
{
    static int checks;
    static void Check(bool ok, string what)
    {
        if (!ok) throw new InvalidOperationException(what);
        checks++;
    }

    static void Main()
    {
        var game = new Game();
        var manifest = new NativeFlightManifest();
        var rows = new Dictionary<string, Action>();
        int opened = 0;
        bool Draw()
        {
            rows.Clear();
            return manifest.Draw(game, new JObject(), intent => opened++,
                (id, label, enabled, activate) => { if (enabled) rows.Add(id, activate); });
        }

        Check(!Draw() && rows.Count == 0, "no admitted own ship");
        game.Ships.Add(game.You, new RemoteShip());
        Check(!Draw() && rows.Count == 0, "waiting for profile");
        game.Station.Profile = new JObject();
        Check(Draw() && rows.Count == 0, "empty manifest");
        game.Station.Receipt = JObject.Parse("{items:{ore:1},xp:0}");
        Check(Draw() && rows.Count == 1 && opened == 0, "draw does not consume receipt");
        var dispatch = rows["manifest-receipt"];
        game.Station.Receipt = JObject.Parse("{items:{ore:2},xp:2}");
        dispatch();
        Check(opened == 0, "old row cannot act on new receipt");
        Draw();
        dispatch = rows["manifest-receipt"];
        dispatch();
        dispatch();
        Check(opened == 1 && Draw() && rows.Count == 0, "deferred click opens Vault exactly once");
        game.Docked = false;
        Check(Draw() && rows.Count == 0, "undocked");
        game.Docked = true;
        Draw();
        game.Generation++;
        rows["manifest-receipt"]();
        Check(opened == 1 && !Draw(), "reconnect invalidates old pilot view");
        Console.WriteLine($"PASS {checks} deferred manifest checks (stub game and IMGUI)");
    }
}

namespace Qub3.Native
{
    public class Game
    {
        public int You = 1, Generation = 1;
        public string PilotId = "test", Sector = "hub";
        public bool Welcomed = true, Playing = true, LocalAlive = true, Docked = true, Fatal;
        public Dictionary<int, RemoteShip> Ships = new();
        public bool IsAdmittedOwnActor(RemoteShip ship) => ship == Ships[You];
        public (int Generation, bool Connected) Session = (1, true);
        public StationData Station = new();
        public void Service(JObject request, double time) => throw new Exception("unexpected service request");
    }
    public class StationData
    {
        public JObject Profile, Receipt;
        public bool Supported = true, PendingRequest, PendingTrade, RecoveryRequired;
    }
    public class RemoteShip { public JObject Loadout = new(); }
    static class CompetitiveMatchState { public static bool Arena(string sector) => false; }
}
namespace UnityEngine
{
    public class GUIStyle { }
    static class Time { public static double realtimeSinceStartupAsDouble => 0; }
    static class GUILayout
    {
        public static void BeginVertical(GUIStyle style) { }
        public static void EndVertical() { }
        public static void Space(float height) { }
        public static void Label(string label, GUIStyle style) { }
    }
}
namespace Qub3.UnityClient
{
    static class NativeFonts { public static GUIStyle ForText(GUIStyle style, string text) => style; }
    static class NativeMenuSkin
    {
        public static GUIStyle Note = new(), Heading = new(), Card = new();
        public static class Skin { public static GUIStyle label = new(); }
    }
}
