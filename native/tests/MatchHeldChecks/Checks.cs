using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class Checks
{
    static int count;
    static void Check(bool pass, string name) { count++; if (!pass) throw new Exception(name); }
    static void Main(string[] args)
    {
        if (args.Length != 3) throw new Exception("Pass prior disposable match9 recording, browser oracle, original catalog");
        var record = JObject.Parse(File.ReadAllText(args[0]));
        var oracle = JObject.Parse(File.ReadAllText(args[1]));
        var catalog = JObject.Parse(File.ReadAllText(args[2]));
        Check((bool?)record["syntheticDisposable"] == true && (bool?)oracle["sourceExecuted"] == true
            && (bool?)oracle["syntheticDisposable"] == true, "source and disposable recording provenance");
        int board = new NativeInputOptions().Index("board");
        Check(board >= 0 && NativeInputOptions.DefaultKeys[board] == (string)oracle["defaultKeyboard"]
            && NativeInputOptions.DefaultPads[board] == ((int)oracle["defaultPad"]).ToString(),
            "actual Core default Tab and unchorded View match executed original ACTIONS");
        Check((bool)oracle["keyHeld"] && (bool)oracle["padHeld"]
            && !(bool)oracle["consumed"] && !(bool)oracle["released"], "original act and pad chord/release semantics");
        var input = new NativeInputOptions();
        input.SetKey(board, "KeyB");
        input.SetPad(board, "4");
        Check(input.Key(board) == "KeyB" && input.Pad(board) == "4", "rebinding uses mapped action, never hard-coded Tab/View");
        var sourcePad = new NativeInputOptions();
        var buttons = new bool[17]; buttons[8] = true;
        sourcePad.UpdatePadButtons(buttons);
        Check(sourcePad.PadHeld(board, buttons), "unchorded View is held board");
        buttons[12] = true; sourcePad.UpdatePadButtons(buttons);
        Check(!sourcePad.PadHeld(board, buttons), "View plus D-pad up engine chord consumes board");
        buttons[12] = false; sourcePad.UpdatePadButtons(buttons);
        Check(!sourcePad.PadHeld(board, buttons), "chord does not leak board after component release");
        buttons[8] = false; sourcePad.UpdatePadButtons(buttons);
        buttons[8] = true; sourcePad.UpdatePadButtons(buttons);
        Check(sourcePad.PadHeld(board, buttons), "physical release rearms mapped held View");
        using var session = new Session("http://127.0.0.1:19192", 9);
        session.Generation = 1; session.Connected = true;
        var game = new Game(session); game.Pump(0);
        game.Accept((JObject)record["welcome"], 1);
        game.Accept((JObject)record["fullMatch"], 1.1);
        foreach (JObject frame in (JArray)record["world"]) game.Accept(frame, 1.2);
        game.Accept((JObject)record["self"], 1.3);
        var state = game.Matches;
        Check(game.CompetitiveSupported && game.World.Ready && game.Playing && state.InMatch
            && state.LiveRows.Count == 2, "actual original Node match admitted into installed Core");
        bool Show(bool held = true, bool focused = true, bool overlay = false, bool connected = true,
            bool playing = true, bool worldReady = true, bool presentationReady = true, bool competitive = true,
            int gen = 1, int sessGen = 1, int mid = -999, long epoch = -999, string sector = "duel") =>
            MatchScoreLayout.CanShowHeld(state, gen, sessGen, epoch == -999 ? game.WorldEpoch : epoch,
                mid == -999 ? game.MatchMid : mid, sector, competitive, connected, playing,
                worldReady, presentationReady, focused, overlay, held);
        Check(Show(), "current held accepted match board");
        Check(!Show(held:false) && !Show(focused:false) && !Show(overlay:true)
            && !Show(connected:false) && !Show(playing:false) && !Show(worldReady:false)
            && !Show(presentationReady:false) && !Show(competitive:false)
            && !Show(gen:0) && !Show(sessGen:0)
            && !Show(mid:game.MatchMid - 1) && !Show(epoch:game.WorldEpoch - 1)
            && !Show(sector:"hub"), "release/focus/menu/network/world/capability/generation/MID/epoch/sector refuse");
        // hudDOM/renderSB also runs while P.alive is false; neither board
        // scope nor this test grants health, respawn or a new local actor.
        Check(!typeof(MatchScoreLayout).GetMethod("CanShowHeld").GetParameters()
            .Any(parameter => parameter.Name == "localAlive"),
            "dead spectator is not disqualified by a guessed local-alive gate");
        foreach (JObject variant in (JArray)oracle["layout"])
        {
            string label = MatchScoreLayout.Loadout((JObject)variant["lo"], catalog);
            Check(label == (string)variant["label"] && ((string)oracle["html"]).Contains("Loadout"),
                "real original browser HULLS/WEAPONS/SHIELDS label " + label);
        }
        foreach (JObject ship in (JArray)record["fullMatch"]["ships"])
        {
            int id = (int)ship["id"];
            Check(game.Ships.TryGetValue(id, out var actor)
                && actor.ScopeGeneration == game.Generation
                && actor.ScopeWorldEpoch == game.WorldEpoch && actor.ScopeMid == game.MatchMid
                && actor.Name == (string)ship["name"]
                && MatchScoreLayout.Loadout(actor.Loadout, catalog) != null
                && ((string)oracle["html"]).Contains(MatchScoreLayout.Loadout(actor.Loadout, catalog)),
                "accepted Game remote/own loadout agrees with executed browser row " + id);
        }
        var bad = (JObject)catalog.DeepClone(); bad["SHIELDS"] = new JArray();
        var fitted = (JObject)((JArray)oracle["layout"])[0]["lo"];
        Check(MatchScoreLayout.Loadout(fitted, bad) == null && MatchScoreLayout.Loadout(null, catalog) == null
            && MatchScoreLayout.Loadout(fitted, null) == null,
            "catalog/fit unknown cannot invent equipment");
        bad = (JObject)catalog.DeepClone(); bad["WEAPONS"] = new JObject { ["rocket"] = new JObject { ["type"] = 999 } };
        Check(MatchScoreLayout.Loadout(fitted, bad) == null, "nontext weapon type withheld");
        var corrupted = (JObject)fitted.DeepClone(); corrupted["hull"] = "made-up";
        Check(MatchScoreLayout.Loadout(corrupted, catalog) == null, "unknown hull withheld");
        state.RequestLeave(); Check(!Show(), "leave suppresses board before server result");
        Check(state.End((JObject)record["fullEnd"], game.Generation, game.WorldEpoch)
            && !Show(), "original Node over hides held board and keeps result server-owned");
        state.Reset(2); Check(!Show(gen:2,sessGen:2), "reconnect clears scope");
        using var unnegotiated = new Session("http://127.0.0.1:19192", 2);
        Check(unnegotiated.RequestedMinor == 2, "default 1.2 remains unchanged");
        Console.WriteLine("PASS " + count + " installed Core original held board/fit scope checks");
    }
}
