using System;
using Qub3.Native;

static class PhysicalReleaseChecks
{
    static void Check(bool value, string name) { if (!value) throw new Exception(name); }
    static void Main()
    {
        var gate = new PhysicalReleaseGate();
        // Old failure: reset in disabled/readiness frame with no T held; a later
        // physical T edge is immediately eligible even if W or X is still held.
        gate.CaptureKey("KeyT", false);
        Check(gate.KeyAllowed("KeyT", true), "new T after last reset");
        gate.CaptureKey("KeyW", true);
        Check(!gate.KeyAllowed("KeyW", true), "held W cannot leak across reset");
        Check(gate.KeyAllowed("KeyT", true), "held W cannot steal new T");
        Check(gate.KeyAllowed("KeyW", false) && gate.KeyAllowed("KeyW", true), "release then new W");
        gate.CaptureKey("KeyX", true);
        Check(gate.KeyAllowed("KeyT", true), "unrelated held X cannot steal mode");
        gate.CaptureKey("KeyR", true); // rebind in capture overlay while R is held
        Check(!gate.KeyAllowed("KeyR", true), "held rebind R");
        gate.KeyAllowed("KeyR", false);
        Check(gate.KeyAllowed("KeyR", true), "rebind release then fresh R");
        gate.CaptureKey("Mouse0", true);
        Check(!gate.KeyAllowed("Mouse0", true), "held mouse fire after menu");
        Check(gate.KeyAllowed("Mouse2", true), "new independent mouse button");
        gate.ClearKeyboard();
        Check(!gate.KeyAllowed("Mouse0", true), "keyboard swap cannot waive held mouse");
        gate.ClearMouse();
        Check(gate.KeyAllowed("Mouse0", true), "new mouse device not old hold");
        var buttons = new bool[17]; buttons[8] = true;
        gate.CapturePad(buttons);
        Check(!gate.PadAllowed(8, true) && gate.PadAllowed(9, true), "pad held view vs new menu");
        Check(gate.PadAllowed(8, false) && gate.PadAllowed(8, true), "pad release and repress");
        buttons[8] = buttons[12] = true;
        gate.CapturePad(buttons);
        Check(!gate.PadAllowed(8, true) && !gate.PadAllowed(12, true), "held chord components blocked");
        Check(gate.PadAllowed(13, true), "new pad binding independent of chord");
        gate.CaptureStick(0, .7f);
        Check(!gate.StickAllowed(0, .7f) && gate.StickAllowed(2, .7f), "held left stick vs new right stick");
        gate.StickAllowed(0, 0);
        Check(gate.StickAllowed(0, .7f), "actual center then new left axis");
        gate.ClearPad();
        Check(gate.PadAllowed(8, true), "replacement pad cannot inherit old capture");
        Console.WriteLine("PASS physical release gate 15 independent held/new/rebind/mouse/pad checks");
    }
}
