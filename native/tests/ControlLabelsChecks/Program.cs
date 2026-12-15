using System;
using Qub3.Native;

class Program
{
    static void Eq(string expected, string actual, string name)
    {
        if (expected != actual) throw new Exception(name + ": expected [" + expected + "] got [" + actual + "]");
    }
    static void Main(string[] args)
    {
        var input = new NativeInputOptions();
        string scenario = args[0];
        if (scenario == "swap") input.PadSwap = true;
        if (scenario == "remap") {
            input.SetKey(input.Index("fire1"), "Mouse2");
            input.SetKey(input.Index("down"), "Digit8");
            input.SetKey(input.Index("fire2"), "");
            input.SetKey(input.Index("boost"), "ControlRight");
            input.SetPad(input.Index("engine"), "4+12");
            input.SetPad(input.Index("thrUp"), "12");
            input.SetPad(input.Index("fire2"), "");
            input.SetPad(input.Index("gear"), "10+15");
            input.SetPad(input.Index("strafeL"), "14");
        }
        if (scenario == "unbound") {
            input.SetKey(input.Index("fire1"), "");
            input.SetPad(input.Index("engine"), "");
            input.SetPad(input.Index("thrUp"), "");
        }
        if (scenario == "physical" || scenario == "physical2") {
            string[] physical = (scenario == "physical"
                ? "Mouse0 Mouse1 Mouse2 Mouse3 Mouse4 KeyZ Digit0 Digit1 Digit2 Digit3 Digit4 Digit5 Digit6 Digit7 Digit8 Digit9 Space ShiftLeft ShiftRight ControlLeft ControlRight AltLeft AltRight ArrowUp Tab Backquote"
                : "ArrowDown ArrowLeft ArrowRight Enter Escape KeyJ KeyK KeyL KeyM KeyN KeyO KeyP KeyR KeyT KeyU KeyV KeyX KeyY KeyA KeyB KeyC KeyD KeyE KeyF KeyG KeyH").Split(' ');
            for (int i = 0; i < physical.Length; i++) input.SetKey(i, physical[i]);
        }
        var rows = args[1].Split('|');
        Eq("26", rows.Length.ToString(), "matrix rows");
        for (int i = 0; i < 26; i++) {
            string[] expected = rows[i].Split('~');
            string action = NativeInputOptions.Actions[i];
            Eq(expected[0], SourceControlLabels.Action(i), action + " action");
            Eq(expected[1], input.Key(i), action + " physical key");
            Eq(expected[2], input.Pad(i), action + " physical pad");
            Eq(expected[3], SourceControlLabels.Key(input.Key(i)), action + " key");
            Eq(expected[4], SourceControlLabels.Pad(input.Pad(i)), action + " pad");
            Eq(expected[5], SourceControlLabels.PadAction(input, action), action + " pad action");
            Eq(expected[6], SourceControlLabels.PadAction(input, action, true), action + " compact pad");
            Eq(expected[7], SourceControlLabels.Hud(input, action, false), action + " compact key");
            Eq(expected[6], SourceControlLabels.Hud(input, action, true), action + " HUD pad");
        }
        Console.WriteLine("source control labels: " + scenario + " 26/26");
    }
}
