using System;
using System.Globalization;
using System.IO;
using Qub3.Native;

internal static class InputChecks
{
    private static double Number(string s) => double.Parse(s, CultureInfo.InvariantCulture);
    private static bool Flag(string s) => s == "1";
    public static int Run(string fixture)
    {
        string previous = null;
        ThrottleInput model = null;
        int rows = 0;
        foreach (string line in File.ReadLines(fixture))
        {
            if (line.StartsWith("case\t", StringComparison.Ordinal)) continue;
            string[] f = line.Split('\t');
            if (f.Length != 18) throw new Exception("Invalid fixture row " + (rows + 1));
            if (previous != f[0]) { previous = f[0]; model = new ThrottleInput(Number(f[5])); }
            if (model == null) throw new Exception("Missing model");
            bool upPress = Flag(f[8]), downPress = Flag(f[9]);
            bool stop = model.Update(Number(f[2]), Number(f[3]), Number(f[4]),
                Flag(f[6]), Flag(f[7]), ref upPress, ref downPress, Number(f[10]), Flag(f[11]), Flag(f[12]));
            double thr = Number(f[13]), until = Number(f[15]);
            if (Math.Abs(model.Throttle - thr) > 1e-12 || model.StopDirection != int.Parse(f[14], CultureInfo.InvariantCulture)
                || Math.Abs(model.StopUntilMs - until) > 1e-12 || stop != Flag(f[16]) || ((!upPress && !downPress) != Flag(f[17])))
                throw new Exception("Parity mismatch " + f[0] + "/" + f[1] + ": got thr="
                    + model.Throttle.ToString("R", CultureInfo.InvariantCulture) + " dir=" + model.StopDirection
                    + " until=" + model.StopUntilMs.ToString("R", CultureInfo.InvariantCulture) + " stop=" + stop
                    + "; expected thr=" + f[13] + " dir=" + f[14] + " until=" + f[15] + " stop=" + f[16]);
            rows++;
        }
        if (rows != 1000) throw new Exception("Expected exactly 1000 browser samples");
        CheckMappingsAndResets();
        Console.WriteLine("PASS " + rows + " original JS samples, mappings and lifecycle resets");
        return 0;
    }
    private static void Require(bool value, string message)
    {
        if (!value) throw new Exception(message);
    }

    private static void CheckMappingsAndResets()
    {
        Require(FlightInputMap.EngineToggle(true, false, false) &&
            FlightInputMap.GearToggle(true, false, false), "keyboard Y engine / N gear");
        Require(FlightInputMap.EngineToggle(false, true, true) &&
            FlightInputMap.GearToggle(false, true, true), "View+D-pad up/down toggles");
        Require(!FlightInputMap.EngineToggle(false, false, true) &&
            !FlightInputMap.GearToggle(false, false, true), "D-pad without View cannot toggle");
        var keyboard = FlightInputMap.Keyboard(new KeyboardFlightInput
        {
            W = true, WPressed = true, Left = true, Up = true,
            Q = true, D = true, Space = true, Shift = true
        });
        Require(keyboard.ThrottleUp && keyboard.UpPress && !keyboard.ThrottleDown &&
            keyboard.Yaw == 1 && keyboard.Pitch == 1 && keyboard.Roll == 1 &&
            keyboard.Strafe == 1 && keyboard.Lift == 1 && keyboard.Boost && !keyboard.Brake,
            "keyboard W/arrow/Q/D/space/shift map");
        var down = FlightInputMap.Keyboard(new KeyboardFlightInput
        { S = true, SPressed = true, Right = true, Down = true,
          E = true, A = true, Ctrl = true, X = true });
        Require(down.ThrottleDown && down.DownPress && down.Yaw == -1 &&
            down.Pitch == -1 && down.Roll == -1 && down.Strafe == -1 &&
            down.Lift == -1 && down.Brake, "keyboard down/brake map");
        var pad = FlightInputMap.Gamepad(new GamepadFlightInput
        { LeftX = 1, LeftY = -1, RightX = 1, RightY = -1,
          South = true, LeftShoulder = true, LeftStickClick = true });
        Require(pad.PadThrottleY < 0 && pad.Strafe > 0 && pad.Lift == 1 &&
            pad.Roll == 1 && pad.Boost && pad.Yaw < 0 && pad.Pitch > 0 &&
            !pad.ThrottleUp && !pad.ThrottleDown, "pad left stick throttles and strafes; A rises; L3 boosts");
        var padDown = FlightInputMap.Gamepad(new GamepadFlightInput
        { LeftY = 1, East = true, RightShoulder = true, West = true });
        Require(padDown.PadThrottleY == 1 && padDown.Lift == -1 &&
            padDown.Roll == -1 && padDown.Brake, "pad down B/RB/X mapping");
        Require(FlightInputMap.Gamepad(new GamepadFlightInput { LeftY = .14 }).PadThrottleY == 0,
            "radial pad dead zone");
        var unityUp = FlightInputMap.Gamepad(new GamepadFlightInput { LeftY = -1, RightY = -1 });
        Require(unityUp.PadThrottleY == -1 && unityUp.Pitch == 1, "Unity positive-up must be negated at browser raw-axis boundary");
        var mixed = FlightInputMap.Combine(keyboard, pad);
        Require(mixed.Yaw == 1 + pad.Yaw && mixed.PadThrottleY == pad.PadThrottleY &&
            mixed.ThrottleUp && mixed.Boost, "mixed keyboard and pad throttle combined once");

        var model = new ThrottleInput(-.2);
        bool press = true, no = false;
        Require(model.Update(.016, 0, 0, true, false, ref press, ref no, 0, false, false),
            "initial opposed throttle holds neutral");
        Require(model.Throttle == 0 && model.StopDirection == 1 && !press,
            "hold sets neutral and consumes press");
        // Every lifecycle edge must discard both the current throttle and stop
        // deadline; reconnect, focus loss, menu entry and pad removal share ResetInput.
        foreach (string edge in new[] { "reconnect", "focus loss", "menu entry", "pad disconnect" })
        {
            model.Reset(-.2);
            press = true;
            Require(model.Update(.016, 1, 0, true, false, ref press, ref no, 0, false, false),
                edge + " setup neutral hold");
            model.Reset();
            Require(model.Throttle == 0 && model.StopDirection == 0 && model.StopUntilMs == 0,
                edge + " clears throttle and hold");
            Require(!model.Update(.016, 2, 0, false, false, ref press, ref no, 0, false, true)
                && model.Throttle == 0, edge + " sends neutral brake with Stop=false");
        }
        model.Reset(.1);
        Require(!model.Update(.016, 2, 10, false, false, ref press, ref no, 0, true, false)
            && model.Throttle == 0, "engine-off zeroes throttle and stop flag");
        model.Reset(-.2);
        press = true;
        Require(model.Update(.016, 10, 0, true, false, ref press, ref no, 0, false, false),
            "menu open with a pending press");
        model.Reset();
        Require(!model.Update(.016, 11, 0, false, false, ref press, ref no, 0, false, false),
            "menu close does not retain stale pressed throttle");
    }

}
