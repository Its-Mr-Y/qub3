using System;
using Qub3.Native;

static class Program
{
    static int checks;
    static void Check(bool ok, string why)
    {
        checks++;
        if (!ok) throw new Exception(why);
    }

    static void Main()
    {
        var pad = new MenuPadRepeat();
        MenuPadPulse Stick(double x, double y, double now) => pad.Step(false, false, false, false, x, y, now);
        Check(!Stick(0, .6, 0).Up, "0.6 is not past the threshold");
        Check(Stick(0, 1, 1).Up, "first pulse is immediate");
        Check(!Stick(0, 1, 1.19).Up, "no repeat before 0.2 s");
        Check(Stick(0, 1, 1.2).Up, "repeats while held");
        Check(!Stick(0, 0, 1.21).Up, "neutral is silent");
        Check(Stick(0, -1, 1.22).Down, "neutral re-arms at once");
        Stick(0, 0, 2);
        var diagonal = Stick(1, 1, 2.01);
        Check(diagonal.Up && !diagonal.Right, "vertical wins a diagonal");
        Stick(0, 0, 3);
        Check(pad.Step(false, false, true, false, 0, 0, 3.1).Left, "d-pad pulses");
        pad.AwaitNeutral();
        Check(!pad.Step(false, false, true, false, 0, 0, 4).Left, "held input ignored after capture");
        Stick(0, 0, 4.1);
        Check(Stick(1, 0, 4.2).Right, "released input works again");
        Console.WriteLine("MenuPadRepeat checks passed: " + checks);
    }
}
