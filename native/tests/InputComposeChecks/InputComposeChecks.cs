using System;
using Qub3.Native;

// The caller executes frozen original JS ACTIONS/refreshBinds/padDown and supplies
// their observed default and custom-menu results. No Unity/device/network needed.
internal static class InputComposeChecks
{
    static void Check(bool ok, string context) { if (!ok) throw new Exception(context); }
    static int Main(string[] args)
    {
        Check(args.Length == 4, "source-executed menu arguments required");
        var o = new NativeInputOptions();
        int menu = o.Index("menu"), fire = o.Index("fire1"), repair = o.Index("repair");
        Check(o.Pad(menu) == args[0] && o.Key(menu) == args[1], "original menu defaults");
        Check(!o.KeyOwnedByOtherAction("KeyR", "repair") && !o.KeyOwnedByOtherAction("KeyZ"), "default native fallback keys");
        o.SetKey(o.Index("thrUp"), "KeyR");
        Check(o.Key(repair) == "" && o.KeyOwnedByOtherAction("KeyR", "repair"), "remapped R throttle must not reconnect");
        Check(!o.KeyOwnedByOtherAction("KeyG", "invite"), "legacy smoke G default still available");
        o.SetKey(o.Index("strafeL"), "KeyG");
        Check(o.KeyOwnedByOtherAction("KeyG", "invite"), "remapped G strafe must not toggle smoke gear");
        o.SetKey(fire, "KeyZ");
        Check(o.KeyOwnedByOtherAction("KeyZ"), "remapped Z fire must not reset");
        o.SetKey(menu, "KeyP");
        Check(o.BindingHint("menu", false) == "P", "custom keyboard menu label");
        o.Reset(); o.SetPad(fire, "9");
        // Original browser refreshBinds clears Menu here (args[2]==""). Native
        // reserves Menu until moved first, so a pad-only pilot cannot be stranded.
        Check(args[2] == "" && o.PadMenuReserved(fire,"9") && o.Pad(menu) == args[0]
            && o.Pad(fire) == "7", "controller Menu reservation");
        var held = new bool[17]; held[9] = true; o.UpdatePadButtons(held);
        Check(o.PadHeld(menu, held) && !o.PadHeld(fire, held), "Start stays Menu on rejected capture");
        o.SetPad(menu, "");
        Check(o.Pad(menu) == args[0], "controller Menu cannot be deliberately unbound");
        o.SetPad(menu, "3");
        Check(o.Pad(o.Index("flare")) == "", "menu move clears conflicting default");
        o.SetPad(fire, "9");
        held[9] = false; held[3] = true; o.UpdatePadButtons(held);
        Check(o.PadHeld(menu, held) == (args[3] == "1"), "source remapped menu button");
        Check(o.BindingHint("menu", true) == "Y", "custom menu pad hint");
        held[3] = false; held[9] = true; o.UpdatePadButtons(held);
        Check(o.PadHeld(fire, held) && !o.PadHeld(menu, held), "Start is fire only after moving Menu");
        var saved = new System.Collections.Generic.Dictionary<string,string>(); o.Save((k,v)=> saved[k]=v);
        var restored = new NativeInputOptions(); restored.Load(k=>saved.TryGetValue(k,out string v)?v:null);
        Check(restored.Pad(menu)=="3" && restored.Pad(fire)=="9", "load Menu before reassigned Start");
        o.Reset(); held = new bool[17]; held[8] = held[12] = true;
        o.UpdatePadButtons(held);
        Check(o.PadHeld(o.Index("engine"), held) && !o.PadHeld(repair, held) && !o.PadHeld(o.Index("board"), held), "chord consumes both singles");
        held[8] = false; o.UpdatePadButtons(held);
        Check(!o.PadHeld(repair, held), "chord member suppressed while held after partial release");
        held[12] = false; o.UpdatePadButtons(held);
        held[12] = true; o.UpdatePadButtons(held);
        Check(o.PadHeld(repair, held), "repair rearmed after full release");
        o.Reset();
        Check(o.BindingHint("flare", false) == "F" && o.BindingHint("flare", true) == "Y"
            && o.BindingHint("repair", true) == "UP" && o.BindingHint("fire2", false) == "RMB", "default skill/weapon hints");
        o.SetKey(o.Index("flare"), "KeyJ"); o.SetPad(o.Index("repair"), "8+12");
        Check(o.BindingHint("flare", false) == "J" && o.BindingHint("repair", true) == "VIEW+UP", "custom source binding hints");
        Check(o.Pad(o.Index("engine")) == "", "conflicting chord unbound rather than mislabeled");
        var map = new ControllerCommandMap(); map.SetViewport(1280, 720);
        map.MouseMove(720, 400, 0, 0, 1280, 720, 1, false);
        map.Reset();
        var neutral = map.Step(default(GamepadFlightInput), false, false, o.Controller, o.InvertY);
        Check(neutral.CursorX == 0 && neutral.CursorY == 0 && !neutral.PadActive, "reset/overlay neutral mapper");
        map.Reset();
        var padActivity = map.Step(default(GamepadFlightInput), true, true, o.Controller, false,
            default(KeyboardFlightInput), true);
        Check(padActivity.PadActive, "unbound physical pad button establishes activity");
        map.Reset();
        var presenceOnly = map.Step(default(GamepadFlightInput), true, true, o.Controller, false);
        Check(!presenceOnly.PadActive, "mere controller presence cannot claim active glyph");
        Console.WriteLine("PASS source-guided menu remap/R/Z/chord/hints/neutral C#9 checks");
        return 0;
    }
}
