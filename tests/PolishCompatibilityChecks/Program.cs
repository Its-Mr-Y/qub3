using System;
using System.Globalization;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.UnityClient;

static class Checks
{
    static int count;
    static void Check(bool value, string label)
    { count++; if (!value) throw new Exception(label); }

    static void Main()
    {
        var ui = new NativeAccountUI();
        foreach (var step in new[] { NativeAccountUI.DiscordStep.Waiting, NativeAccountUI.DiscordStep.Link })
        {
            ui.Switch(NativeAccountUI.Form.Discord);
            ui.Discord = step;
            ui.User = "previous-pilot";
            ui.Password = "synthetic-only";
            ui.DiscordHandle = "previous-discord";
            ui.Pending = NativeAccountUI.PendingAction.Restore;
            int discarded = 0;
            ui.DiscardDiscord = () => discarded++;
            ui.CancelDiscord();
            Check(discarded == 1, "cancel retires pending OAuth once");
            Check(ui.Discord == NativeAccountUI.DiscordStep.Start && ui.Current == NativeAccountUI.Form.Discord, "ready to retry");
            Check(ui.User == "" && ui.Password == "" && ui.DiscordHandle == "", "old identity and secrets cleared");
            Check(ui.TakePending() == NativeAccountUI.PendingAction.None, "no remembered pilot restore on retry");
            Check(ui.Message.Contains("cancelled") && ui.Message.Contains("browser") && ui.Message.Contains("QUB3 password"), "recovery choices explained");
            UnityEngine.GUILayout.Labels.Clear();
            ui.Draw(false, _ => throw new Exception("cancel must not submit"));
            Check(UnityEngine.GUILayout.Labels.Contains(ui.Message), "cancellation guidance actually drawn");
        }
        ui.Switch(NativeAccountUI.Form.SignIn);
        Check(ui.Password == "" && ui.DiscordHandle == "", "password fallback clears Discord identity");
        ui.Switch(NativeAccountUI.Form.Discord);
        ui.Discord = NativeAccountUI.DiscordStep.Link;
        ui.DiscordHandle = "fresh-discord";
        ui.User = "intended-pilot";
        UnityEngine.GUILayout.Labels.Clear();
        ui.Draw(false, _ => throw new Exception("link requires deliberate submit"));
        Check(UnityEngine.GUILayout.Labels.Contains("@fresh-discord"), "fresh verified handle drawn");
        Check(UnityEngine.GUILayout.Labels.Exists(t => t.Contains("pilot you want to link")), "pilot selection guidance drawn");
        Check(!UnityEngine.GUILayout.Labels.Exists(t => t.Contains("previous-discord")), "no stale handle drawn");

        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
        var world = new World();
        world.AddFixtureBody(new Body { SourceKind = "hulk", Position = new V3(0, 0, 0), Radius = 100 });
        Check(HudReadout.CarrierApproachLabel(world, "gravlab", new V3()) == null, "no unready marker");
        world.Ready = true;
        Check(HudReadout.CarrierApproachLabel(world, "gravlab", new V3(0, 0, 196)) == null, "far uses projected marker only");
        Check(HudReadout.CarrierApproachLabel(world, "gravlab", new V3(0, 0, 195)) == "MERIDIAN · 195 m", "handover at exact clearance threshold");
        Check(HudReadout.CarrierApproachLabel(world, "gravlab", new V3()) == "MERIDIAN · 0 m", "hangar center keeps instrument label");
        Check(HudReadout.CarrierApproachLabel(world, "gravlab", new V3(0, 0, -100)) == "MERIDIAN · 100 m", "label on other side of hangar");
        Check(HudReadout.CarrierApproachLabel(world, "rim", new V3()) == null, "no Meridian label in other sectors");
        Check(HudReadout.CarrierApproachLabel(world, "gravlab", new V3(double.NaN, 0, 0)) == null, "invalid distance not displayed");
        var state = new FlightState { Rotation = Q4.Identity, Gravity = new V3(0, -9.81, 0) };
        Check(HudReadout.GravityLabel(state) == "GRAV 1.00 g · DOWN", "ship-relative gravity remains unchanged");
        var extras = new CockpitExtras {
            SectorId = "gravlab", GravityReadout = HudReadout.GravityLabel(state),
            CarrierApproach = "MERIDIAN · 50 m", EngineOffAlive = true, KeyEngine = "Y"
        };
        var sample = new CockpitFlightSample { Playing = true, Extras = extras };
        var readout = CockpitReadoutModel.Build(null, sample, new JObject());
        Check(readout.NavRouteActive && readout.NavRouteLine == extras.CarrierApproach, "near marker on navigation instrument");
        Check(readout.FlightBottom == "GRAV 1.00 g · DOWN  ·  Y RESTART", "gravity instrument not crowded by marker");
        extras.CarrierApproach = null;
        readout = CockpitReadoutModel.Build(null, sample, new JObject());
        Check(!readout.NavRouteActive, "navigation returns to gates on departure");
        Console.WriteLine("PASS " + count + " cancellation, identity and close-approach readout checks (non-rendering)");
    }
}
