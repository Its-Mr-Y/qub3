using System;
using System.Globalization;
using System.IO;
using Qub3.Native;

internal static class WheelChecks
{
    static double D(string s) => double.Parse(s, CultureInfo.InvariantCulture);

    static bool B(string s) => s == "1";

    static void Near(double x, string expected, string label)
    {
        if (expected == "null")
            return;
        double y = D(expected);
        if (double.IsNaN(y) ? !double.IsNaN(x) : double.IsNaN(x) || Math.Abs(x - y) > 1e-12)
            throw new Exception(label + " actual=" + x + " browser=" + expected);
    }

    public static void Run(string fixture)
    {
        int rows = 0;
        foreach (string line in File.ReadLines(fixture))
        {
            var f = line.Split('\t');
            if (f.Length != 29)
                throw new Exception("wheel row length " + f.Length);
            string name = f[0];
            var throttle = new ThrottleInput(D(f[7]));
            // Exercise original hold state via actual production Update, never reflection.
            if (
                name == "wheel-stop-neutral"
                || name == "wheel-hold-preserved"
                || name == "wheel-held-expired"
            )
            {
                double seedMs = D(f[9]) - 250;
                bool pressed = true,
                    seedDown = false;
                bool stopped = throttle.Update(
                    .016,
                    seedMs,
                    -2,
                    true,
                    false,
                    ref pressed,
                    ref seedDown,
                    0,
                    false,
                    false
                );
                if (!stopped || throttle.StopDirection != 1 || throttle.StopUntilMs != D(f[9]))
                    throw new Exception("failed to construct original hold " + name);
            }
            bool active = B(f[6]) && (D(f[10]) == 0 || double.IsNaN(D(f[10])));
            throttle.AdjustWheel(D(f[10]), B(f[1]), B(f[2]), B(f[3]));
            if (!B(f[2]))
            {
                if (f[21] != "null" || f[23] != "null")
                    throw new Exception("no-player source value");
                rows++;
                continue;
            }
            Near(throttle.Throttle, f[21], name + " wheel throttle");
            Near(active ? 1 : 0, f[22], name + " wheel ownership");
            bool up = B(f[18]),
                down = B(f[19]);
            bool stop = false;
            if (B(f[11]))
                stop = throttle.Update(
                    D(f[12]),
                    D(f[13]),
                    D(f[14]),
                    B(f[16]),
                    B(f[17]),
                    ref up,
                    ref down,
                    D(f[15]),
                    B(f[5]),
                    B(f[20])
                );
            Near(throttle.Throttle, f[23], name + " post throttle");
            Near(throttle.StopDirection, f[24], name + " stop direction");
            Near(throttle.StopUntilMs, f[25], name + " hold expiry");
            if (f[26] != "null")
                Near(stop ? 1 : 0, f[26], name + " stop return");
            Near(up ? 1 : 0, f[27], name + " up press");
            Near(down ? 1 : 0, f[28], name + " down press");
            rows++;
        }
        // Two delivered browser events are distinct adjustments. A single
        // coalesced zero delta would incorrectly do nothing (host polling limit).
        var sequential = new ThrottleInput(.25);
        sequential.AdjustWheel(-1, true, true, false);
        Near(sequential.Throttle, "0.35", "wheel-series-up original JS");
        sequential.AdjustWheel(1, true, true, false);
        Near(sequential.Throttle, "0.24999999999999997", "wheel-series-down original JS");
        if (rows != 23)
            throw new Exception("wheel fixture count");
        Console.WriteLine("PASS " + rows + " original browser wheel+throttle rows");
    }
}
