using System;
using System.Globalization;
using System.IO;
using Qub3.Native;

internal static class WheelBurstChecks
{
    static double D(string s) => double.Parse(s, CultureInfo.InvariantCulture);

    static void Equal(double got, double want, string context)
    {
        if (
            double.IsNaN(want)
                ? !double.IsNaN(got)
                : double.IsNaN(got) || Math.Abs(got - want) > 1e-12
        )
            throw new Exception(
                context + " got " + got.ToString("R") + " browser " + want.ToString("R")
            );
    }

    public static int Run(string path)
    {
        int rows = 0,
            events = 0;
        foreach (string row in File.ReadLines(path))
        {
            var parts = row.Split('\t');
            var throttle = new ThrottleInput(D(parts[1]));
            if (parts[3] == "1")
            {
                bool seedUp = true,
                    seedDown = false;
                if (
                    !throttle.Update(
                        .016,
                        1000,
                        -2,
                        true,
                        false,
                        ref seedUp,
                        ref seedDown,
                        0,
                        false,
                        false
                    )
                )
                    throw new Exception("seed hold");
            }
            var burst = new WheelBurst();
            bool padActive = true;
            foreach (string delta in parts[4].Split(','))
            {
                double d = D(delta);
                burst.Record(d);
                if (d != 0 && !double.IsNaN(d))
                    padActive = false;
                events++;
            }
            Equal(padActive ? 1 : 0, D(parts[10]), parts[0] + " PAD ownership");
            // Original throttle's wheel operation must not change held state.
            double until = throttle.StopUntilMs;
            int dir = throttle.StopDirection;
            burst.Apply(throttle);
            Equal(throttle.Throttle, D(parts[5]), parts[0] + " wheel");
            Equal(throttle.StopUntilMs, until, parts[0] + " hold timer");
            Equal(throttle.StopDirection, dir, parts[0] + " hold direction");
            bool up = false,
                down = false;
            bool stopped = false;
            if (parts[2] == "1")
                stopped = throttle.Update(
                    .016,
                    1100,
                    parts[3] == "1" ? -2 : 30,
                    false,
                    false,
                    ref up,
                    ref down,
                    0,
                    false,
                    false
                );
            Equal(stopped ? 1 : 0, D(parts[9]), parts[0] + " stop return");
            Equal(throttle.Throttle, D(parts[6]), parts[0] + " post setter");
            Equal(throttle.StopDirection, D(parts[7]), parts[0] + " direction");
            Equal(throttle.StopUntilMs, D(parts[8]), parts[0] + " stop until");
            burst.Reset();
            if (burst.HasEvents)
                throw new Exception("Reset retained events");
            rows++;
        }
        var discarded = new WheelBurst();
        var x = new ThrottleInput(.42);
        for (int i = 0; i < 100123; i++)
            discarded.Record(-1);
        discarded.Reset();
        discarded.Apply(x);
        Equal(x.Throttle, .42, "reset did not discard pending events");
        discarded.Record(1);
        discarded.Apply(x);
        Equal(x.Throttle, .31999999999999995, "reset next frame");
        var alloc = new WheelBurst();
        for (int i = 0; i < 100; i++)
            alloc.Record(i % 2 == 0 ? -1 : 1);
        alloc.Reset();
        long initialBytes = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200000; i++)
            alloc.Record(i % 2 == 0 ? -1 : 1);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - initialBytes;
        if (allocated != 0)
            throw new Exception("per-event allocation: " + allocated + " bytes");
        Console.WriteLine(
            "PASS "
                + rows
                + " original browser ordered bursts; "
                + events
                + " events; reset/hold/NaN; 200000 records 0 allocated bytes"
        );
        return 0;
    }
}
