using System;
using System.Collections.Generic;
using Qub3.Native;
class InputOptionsChecks
{
    static void Ok(bool p, string msg) { if (!p) throw new Exception(msg); }
    static void Eq(double a, double b, string msg) { Ok(Math.Abs(a-b) < .000001, msg+": "+a+" != "+b); }
    static void Main(string[] args)
    {
        var o = new NativeInputOptions();
        Ok(args.Length == 6, "source oracle must pass original ACTIONS and source-executed pad axes");
        var keys=args[0].Split('|'); var pads=args[1].Split('|');
        Ok(keys.Length==o.Index("menu")+1 && pads.Length==keys.Length, "original source action count");
        for (int i=0;i<keys.Length;i++) {
            Ok(o.Key(i)==keys[i], "source key default "+NativeInputOptions.Actions[i]);
            Ok(o.Pad(i)==pads[i], "source pad default "+NativeInputOptions.Actions[i]);
        }
        Eq(o.MouseSensitivity,1,"mouse default"); Eq(o.PadDeadzone,.15,"pad dead default"); Eq(o.PadSensitivity,1,"pad sens default");
        Ok(!o.InvertY&&!o.PadInvert&&!o.PadSwap&&o.ShowControls,"source sign defaults");
        var map = new ControllerCommandMap(); map.SetViewport(1280,720);
        map.MouseMove(800,450,0,0,1280,720,o.MouseSensitivity,false);
        Eq(map.CursorX,160d/216,"absolute mouse sensitivity default"); Eq(map.CursorY,90d/216,"absolute mouse Y default");
        var a = map.Step(default(GamepadFlightInput),false,true,o.Controller,o.InvertY);
        Ok(a.Yaw < 0 && a.Pitch < 0,"default mouse signs");
        map.Reset(); map.SetViewport(1280,720);
        o.MouseSensitivity=2.5; map.MouseMove(720,420,0,0,1280,720,o.MouseSensitivity,false);
        Eq(map.CursorX,.8,"nondefault mouse sensitivity radial cap"); Eq(map.CursorY,.6,"nondefault mouse Y radial cap");
        o.InvertY=true; a=map.Step(default(GamepadFlightInput),false,true,o.Controller,o.InvertY);
        Ok(a.Pitch > 0,"global invert changes pitch but not cursor");
        // The source JS dead() is executed by the caller with deadzone .25 and
        // stick-swap inputs; compare the actual C# controller pipeline with it.
        o.PadSensitivity=1.7; o.PadDeadzone=.25; o.PadInvert=true; o.PadSwap=true;
        var pad = new GamepadFlightInput { LeftX=.6, LeftY=.4, RightX=-.8, RightY=.2 };
        var expectedX = double.Parse(args[2],System.Globalization.CultureInfo.InvariantCulture);
        var expectedY = double.Parse(args[3],System.Globalization.CultureInfo.InvariantCulture);
        var expectedStrafe = double.Parse(args[4],System.Globalization.CultureInfo.InvariantCulture);
        var expectedThrottle = double.Parse(args[5],System.Globalization.CultureInfo.InvariantCulture);
        var mapped = FlightInputMap.Gamepad(pad, o.Controller);
        Eq(mapped.Yaw, -expectedX,"source nondefault controller yaw");
        Eq(mapped.Pitch, -expectedY,"source pad-only inverted pitch");
        Eq(mapped.Strafe,expectedStrafe,"source swapped strafe");
        Eq(mapped.PadThrottleY,expectedThrottle,"source swapped throttle");
        var store = new Dictionary<string,string>(); o.PadSensitivity=1.7; o.PadDeadzone=.25; o.PadInvert=true; o.PadSwap=true;
        o.SetKey(o.Index("brake"),"KeyJ"); o.SetKey(o.Index("engine"),"KeyJ");
        Ok(o.Key(o.Index("brake"))=="" && o.Key(o.Index("engine"))=="KeyJ","keyboard conflict cleared");
        o.SetPad(o.Index("repair"),"10+13"); o.SetPad(o.Index("hack"),"10+13");
        Ok(o.Pad(o.Index("repair"))=="" && o.Pad(o.Index("hack"))=="10+13","pad conflict cleared");
        o.Save((k,v) => { Ok(k.StartsWith(NativeInputOptions.Prefix),"allowlisted writes"); store[k]=v; });
        var loaded=new NativeInputOptions(); loaded.Load(k => store.TryGetValue(k,out var v) ? v : null);
        Eq(loaded.MouseSensitivity,2.5,"mouse persistence"); Eq(loaded.PadSensitivity,1.7,"pad persistence"); Eq(loaded.PadDeadzone,.25,"deadzone persistence");
        Ok(loaded.PadSwap && loaded.PadInvert && loaded.InvertY,"invert/swap persistence");
        Ok(loaded.Key(loaded.Index("engine"))=="KeyJ","key persistence");
        Ok(loaded.Pad(loaded.Index("hack"))=="10+13","pad persistence");
        var buttons=new bool[17]; buttons[8]=buttons[12]=true; loaded.UpdatePadButtons(buttons);
        Ok(loaded.PadHeld(loaded.Index("engine"),buttons),"utility chord active");
        Ok(!loaded.PadHeld(loaded.Index("board"),buttons),"component View consumed");
        buttons[8]=false; loaded.UpdatePadButtons(buttons);
        Ok(!loaded.PadHeld(loaded.Index("repair"),buttons),"component remains consumed until release");
        buttons[12]=false; loaded.UpdatePadButtons(buttons); buttons[12]=true; loaded.UpdatePadButtons(buttons);
        // repair was cleared by explicit remap above; default action must still be cleared by conflict.
        Ok(!loaded.PadHeld(loaded.Index("repair"),buttons),"explicit unbound remains unbound");
        Ok(NativeInputOptions.KeyLabel("Mouse0")=="Left mouse" && NativeInputOptions.KeyLabel("ControlLeft")=="Left Ctrl" && NativeInputOptions.KeyLabel("Escape")=="Esc" && NativeInputOptions.KeyLabel("ArrowUp")=="Arrow Up", "browser keyboard labels");
        Ok(NativeInputOptions.PadLabel("8+12")=="View + D-pad up", "browser pad chord labels");
        Ok(NativeInputOptions.ValidKey("Mouse4") && !NativeInputOptions.ValidKey("Mouse5") && !NativeInputOptions.ValidKey("KeyAA"),"physical key bounds");
        Ok(NativeInputOptions.ValidPad("8+13") && !NativeInputOptions.ValidPad("13+8") && !NativeInputOptions.ValidPad("16") && !NativeInputOptions.ValidPad("17") && !NativeInputOptions.ValidPad("8+8"),"pad canonical bounds");
        loaded.MouseSensitivity=double.NaN; loaded.PadSensitivity=double.PositiveInfinity; loaded.PadDeadzone=-99; loaded.Clamp();
        Eq(loaded.MouseSensitivity,1,"nonfinite mouse fallback"); Eq(loaded.PadSensitivity,1,"nonfinite pad fallback"); Eq(loaded.PadDeadzone,.05,"deadzone clamp");
        loaded.Reset(); Ok(loaded.Key(loaded.Index("brake"))=="KeyX" && loaded.Pad(loaded.Index("engine"))=="8+12","reset defaults");
        Console.WriteLine("input options source defaults/nondefaults/curves/bindings/chords/persistence/bounds PASS");
    }
}
