using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.UnityClient;

// Focused checks for the live-matching cockpit info screens (_cockpit.js cockpitReadouts/cockpitInstruments).
public static class Cockpit2Checks
{
    static int failed;

    static void Eq(string name, string got, string want)
    {
        if (got != want)
        {
            Console.Error.WriteLine("FAIL " + name + ": got [" + got + "] want [" + want + "]");
            failed++;
        }
    }

    static void True(string name, bool ok)
    {
        if (!ok)
        {
            Console.Error.WriteLine("FAIL " + name);
            failed++;
        }
    }

    public static int Main()
    {
        var catalog = new JObject
        {
            ["VAULT_KEYS"] = new JArray("ferrite"),
            ["NAMES2"] = new JObject { ["ferrite"] = "Ferrite" },
            ["CRAFT"] = new JObject(),
            ["FISH_KEYS"] = new JArray(),
        };
        // Docking guidance: ring is r 460..620; approach from far away, then climb/brake/gear/descend/align.
        var far = CockpitDockGuidance.Compute(0, 20, 300, 0, 0, 0, 0, 0, false, false, false, true, false, "N", "X");
        Eq("approach phase", far.Phase, "approach");
        Eq("approach hint", far.Hint, "Approach any part of the ring");
        True("approach distance", far.Distance > 100);
        True("null when far and no cargo", CockpitDockGuidance.Compute(0, 20, 0, 0, 0, 0, 0, 0, false, false, false, false, false, "N", "X") == null);
        var fast = CockpitDockGuidance.Compute(0, 20, 540, 0, 0, 30, 0, 0, false, false, false, true, false, "N", "X");
        Eq("brake hint", fast.Hint, "X · Brake below 12 m/s");
        var gear = CockpitDockGuidance.Compute(0, 20, 540, 0, 0, 3, 0, 0, false, false, false, true, false, "N", "X");
        Eq("gear hint", gear.Hint, "N lower gear");
        var high = CockpitDockGuidance.Compute(0, 60, 540, 0, 0, 3, 0, 0, true, false, false, true, true, "N", "X");
        Eq("descend", high.Action, "Descend toward the ring");
        var tilt = CockpitDockGuidance.Compute(0, 20, 540, 0, 0, 3, .5, 0, true, false, false, true, true, "N", "X");
        Eq("align", tilt.Action, "Level the ship with the deck");
        var ok = CockpitDockGuidance.Compute(0, 20, 540, 0, 0, 3, 0, 0, true, false, false, true, true, "N", "X");
        Eq("settling", ok.Action, "Settling on the ring");
        Eq("engine-off brake", CockpitDockGuidance.Compute(0, 20, 540, 0, 0, 30, 0, 0, false, true, false, true, false, "N", "X").Hint, "Start engines to brake");

        // Sector screen, no data: no UNAVAILABLE placeholders in flight.
        var x = new CockpitExtras
        {
            SectorId = "haven", PingMs = 42, KeyEngine = "Y", KeyGear = "N", KeyMode = "T", KeyView = "V", KeyBrake = "X",
            AbilityKeys = new[] { "F", "R", "C" }, Weapon = "Pulse Laser", Secondary = "Rocket Pods",
            GateTo = new[] { "hub", "rim", "drift", "haven" }, GateDistance = new[] { 1749.6, 800.4, 12, 5 },
        };
        var flight = new CockpitFlightSample { Playing = true, Hub = false, Extras = x, Altitude = 61.2 };
        var r = CockpitReadoutModel.Build(null, flight, catalog);
        Eq("sector", r.Sector, "HAVEN");
        Eq("tool", r.Tool, "WEAPONS");
        Eq("link", r.LinkLine, "LINK 42 ms  /  ESC MENU");
        True("three gates max", r.GateLines.Length == 3);
        Eq("gate 0", r.GateLines[0], "The Hub  1750 m");
        Eq("gate 1", r.GateLines[1], "Black Rim  800 m");
        True("rim amber", r.GateAmber[1] && !r.GateAmber[0]);
        Eq("weapons", r.WeaponsLine, "Pulse Laser / Rocket Pods");
        Eq("flight bottom", r.FlightBottom, "X BRAKE  ·  V CHANGE VIEW");
        Eq("engine label", r.EngineLabel, "Y  ENGINE ON");
        Eq("tools footer", r.ToolsFooter, "T TOOLS / SKILL DATA UNAVAILABLE");

        // Footer must carry the skill value when the profile supplies skill XP (ordering regression).
        var skillProfile = new JObject { ["skills"] = new JObject { ["mining"] = 150 }, ["fit"] = new JObject() };
        var skillCatalog = new JObject { ["XP_AT"] = new JArray(0, 100, 300) };
        r = CockpitReadoutModel.Build(skillProfile, flight, skillCatalog);
        Eq("skill value", r.Skill, "Mining 1 / 25%");
        Eq("tools footer filled", r.ToolsFooter, "T TOOLS / Mining 1 / 25%");

        // Tool mode, fishing line, order goal.
        x.ToolOn = true; x.Rig = true; x.HasFish = true; x.FishPhase = "Wait"; x.FishGas = true; x.OrderGoal = "Scrap aboard · 2/5";
        r = CockpitReadoutModel.Build(null, flight, catalog);
        Eq("rig tool", r.Tool, "FISHING RIG");
        Eq("fish line", r.FishLine, "LINE / WAIT");
        Eq("fish detail slack", r.FishDetail, "LINE SLACK / REVERSE OR STRAFE");
        x.FishDrag = true;
        Eq("fish detail tow", CockpitReadoutModel.Build(null, flight, catalog).FishDetail, "TOWING THROUGH GAS");
        x.FishGas = false;
        Eq("fish detail find", CockpitReadoutModel.Build(null, flight, catalog).FishDetail, "FIND GAS CLOUD");
        Eq("order goal", r.OrderGoal, "Scrap aboard · 2/5");
        x.Rig = false; x.HasFish = false;
        Eq("mining tool", CockpitReadoutModel.Build(null, flight, catalog).WeaponsLine, "MINING LASER");

        // Hub dock and Haven route replace the gate list.
        x.SectorId = "hub";
        x.Dock = ok;
        r = CockpitReadoutModel.Build(null, flight, catalog);
        Eq("dock line", r.NavDockLine, "HUB RING / " + ok.Distance + " m");
        Eq("dock landing", r.FlightBottom, "HUB RING · 3 m/s · Settling on the ring");
        Eq("hub name", r.Sector, "THE HUB");
        x.Dock = null; x.RouteStep = 2; x.RouteDistance = 900; x.RouteLabel = "Follow the outer approach";
        r = CockpitReadoutModel.Build(null, flight, catalog);
        Eq("route line", r.NavRouteLine, "HAVEN ROUTE 2/3 / 900 m");
        Eq("route hint", r.NavHint, "Follow the outer approach");
        True("route hides gates", r.GateLines.Length == 0 && r.NavRouteActive);
        x.RouteStep = 0; x.EngineOffAlive = true;
        Eq("engine off landing", CockpitReadoutModel.Build(null, flight, catalog).FlightBottom, "Untargetable · Y to restart");
        flight.ServerDocked = true;
        Eq("docked bottom", CockpitReadoutModel.Build(null, flight, catalog).FlightBottom, "HUB RING / DOCKED");

        // Real key in the first-outing hint.
        var profile = new JObject { ["cargo"] = new JObject(), ["vault"] = new JObject(), ["fit"] = new JObject { ["tool"] = "rig1" } };
        catalog["CRAFT"] = new JObject { ["rig1"] = new JObject { ["fam"] = "rig" } };
        flight.ServerDocked = false; flight.ToolBinding = "G";
        r = CockpitReadoutModel.Build(profile, flight, catalog);
        True("tool binding in hint", r.QuestText.StartsWith("Use G for tools."));

        Console.WriteLine("Cockpit2Checks failures=" + failed);
        return failed == 0 ? 0 : 1;
    }
}
