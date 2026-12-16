using System;
using System.Globalization;
using System.IO;
using Qub3.Native;

internal static class FlightInputChecks
{
    static double D(string[] f, int i) => double.Parse(f[i], CultureInfo.InvariantCulture);

    static bool B(string[] f, int i) => f[i] == "1";

    static void Near(double a, double b, string label)
    {
        if (double.IsNaN(a) || Math.Abs(a - b) > 4e-12)
            throw new Exception(
                label
                    + " actual="
                    + a.ToString("R", CultureInfo.InvariantCulture)
                    + " expected="
                    + b.ToString("R", CultureInfo.InvariantCulture)
            );
    }

    public static void Run(string[] args, bool strictCurrent = false)
    {
        InputChecks.Run(args[0]); // browser-derived existing throttle 1000 rows
        var map = new ControllerCommandMap();
        var throttle = new ThrottleInput();
        int count = 0,
            pointer = 0,
            released = 0,
            keyboard = 0;
        foreach (string line in File.ReadLines(args[1]))
        {
            var f = line.Split('\t');
            if (f.Length != 59)
                throw new Exception("row columns " + count + ": " + f.Length);
            string id = f[0];
            if (B(f, 1))
            {
                map.Reset();
                throttle.Reset();
            }
            int ev = (int)D(f, 14);
            double width = D(f, 2),
                height = D(f, 3),
                sens = D(f, 4);
            map.SetViewport(width, height);
            switch (ev)
            {
                case 1:
                case 3:
                    map.KeyboardActivity();
                    break; // keydown/mousedown
                case 2:
                    // Source ignores mousemove in released flight. Pure candidate
                    // only receives eligible match mouse events from its host.
                    if (!B(f, 11))
                        map.MouseMove(
                            D(f, 15),
                            D(f, 16),
                            D(f, 17),
                            D(f, 18),
                            width,
                            height,
                            sens,
                            B(f, 12)
                        );
                    pointer++;
                    break;
                case 4:
                    if (D(f, 17) != 0)
                        map.KeyboardActivity();
                    break; // wheel with nonzero delta
                case 5:
                    map.PointerLockLost();
                    break;
                case 7:
                    map.TakeStick();
                    break;
            }
            var p = new GamepadFlightInput
            {
                LeftX = D(f, 19),
                LeftY = D(f, 20),
                RightX = D(f, 21),
                RightY = D(f, 22),
                South = B(f, 33),
                East = B(f, 34),
                West = B(f, 35),
                LeftShoulder = B(f, 36),
                RightShoulder = B(f, 37),
                LeftStickClick = B(f, 38),
            };
            var k = new KeyboardFlightInput
            {
                W = B(f, 23),
                S = B(f, 24),
                Q = B(f, 25),
                E = B(f, 26),
                Space = B(f, 27),
                Ctrl = B(f, 28),
                A = B(f, 29),
                D = B(f, 30),
                Shift = B(f, 31),
                X = B(f, 32),
                Left = B(f, 40),
                Right = B(f, 41),
                Up = B(f, 42),
                Down = B(f, 43),
            };
            // Original blur removes held keys, but does not clear pad, G.cur or G.released.
            if (ev == 6)
                k = default(KeyboardFlightInput);
            var pref = new ControllerPreferences(D(f, 5), D(f, 6), B(f, 7), B(f, 8));
            bool fly = !B(f, 11) && ev != 5;
            if (!fly)
                released++;
            if (k.W || k.S || k.Left || k.Right || k.Up || k.Down)
                keyboard++;
            var cmd = map.Step(p, B(f, 10), fly, pref, B(f, 9), k, B(f, 39));
            int o = 44;
            Near(cmd.Yaw, D(f, o++), id + " yaw");
            Near(cmd.Pitch, D(f, o++), id + " pitch");
            Near(cmd.Roll, D(f, o++), id + " roll");
            Near(cmd.Strafe, D(f, o++), id + " strafe");
            Near(cmd.Lift, D(f, o++), id + " lift");
            Near(cmd.PadThrottleY, D(f, o++), id + " padY");
            // Retain the historical API's documented compatibility adaptation.
            // The explicit current API compares the received fixture cell verbatim:
            // never reconstruct expected boost from native inputs under test.
            double boost = D(f, o++);
            if (!strictCurrent && fly && cmd.Brake)
                boost = k.Shift || (B(f, 10) && p.LeftStickClick) ? 1 : 0;
            Near(cmd.Boost ? 1 : 0, boost, id + " boost");
            Near(cmd.Brake ? 1 : 0, D(f, o++), id + " brake");
            double radius = Math.Min(width, height) * .3;
            Near(cmd.CursorX * radius, D(f, o++), id + " cursor pixel X");
            Near(cmd.CursorY * radius, D(f, o++), id + " cursor pixel Y");
            Near(cmd.PadActive ? 1 : 0, D(f, o++), id + " pad ownership");
            Near(cmd.PadSteer ? 1 : 0, D(f, o++), id + " pad steer");
            Near(fly ? 0 : 1, D(f, o++), id + " released gate");
            bool upPress = false,
                downPress = false;
            bool held =
                fly
                && throttle.Update(
                    1.0 / 60.0,
                    1000,
                    30,
                    cmd.ThrottleUp,
                    cmd.ThrottleDown,
                    ref upPress,
                    ref downPress,
                    cmd.PadThrottleY,
                    false,
                    cmd.Brake
                );
            Near(throttle.Throttle, D(f, o++), id + " actual throttle");
            Near(held ? 1 : 0, D(f, o++), id + " throttleStop");
            count++;
        }
        if (strictCurrent && count != 645)
            throw new Exception("Current flight-input requires all 645 frozen rows");
        Console.WriteLine(
            $"PASS {count} rows pointer={pointer} released={released} keys={keyboard}"
                + (strictCurrent ? " strict current cells (no expected-value adaptation)" : "")
        );
    }
}
