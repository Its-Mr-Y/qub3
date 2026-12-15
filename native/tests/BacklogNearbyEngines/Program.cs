using System;
using System.Collections.Generic;
using Qub3.Native;

internal static class Program
{
    static int checks;
    static void Check(bool ok, string label)
    {
        checks++;
        if (!ok) throw new InvalidOperationException(label);
    }
    static void Close(double actual, double wanted, string label, double tolerance = 1e-9) =>
        Check(!double.IsNaN(actual) && Math.Abs(actual - wanted) <= tolerance, label);
    static NearbyEngineCandidate C(int id, double x, int? flags = 1, bool motion = true,
        double speed = 0, double y = 0) =>
        new NearbyEngineCandidate(id, new V3(x, y, 0), new V3(speed, 0, 0), flags, motion);

    static void Main()
    {
        var targets = new NearbyEngineTarget[8];
        var ships = new List<NearbyEngineCandidate>();
        for (int i = 10; i >= 1; i--) ships.Add(C(i, i * 10));
        // Exact source cutoff and each snapshot gate: unknown never inferred.
        ships.Add(C(11, 220));
        ships.Add(C(12, -220.001));
        ships.Add(C(13, 1, 0));
        ships.Add(C(14, 1, 1 | 4096));
        ships.Add(C(15, 1, 1 | 128));
        ships.Add(C(16, 1, null));
        ships.Add(C(17, 1, 1, false));
        ships.Add(C(18, 1 | 0, 1)); // own id is passed explicitly below.
        var n = NearbyEngineAudioPolicy.Select(ships, 18, new V3(), Q4.Identity, targets);
        Check(n == 8, "exact maximum eight nearest");
        for (int i = 0; i < n; i++) Check(targets[i].Id == i + 1, "nearest " + i);
        ships.Clear();
        ships.Add(C(8, -110, 3, true, 50));
        ships.Add(C(7, 110));
        ships.Add(C(9, 219.99));
        n = NearbyEngineAudioPolicy.Select(ships, 999, new V3(), Q4.Identity, targets);
        Check(n == 3 && targets[0].Id == 7 && targets[1].Id == 8, "stable equal-distance id");
        Close(targets[1].FrequencyHz, 42 + 50 * .28 + 30, "boost frequency");
        Close(targets[1].FilterHz, 700, "boost cutoff");
        Close(targets[0].FilterHz, 300, "idle cutoff");
        Close(targets[0].Gain, .028 * .25, "squared attenuation");
        Close(targets[0].Pan, 1, "right pan");
        Close(targets[1].Pan, -1, "left pan");
        Check(targets[2].Gain > 0 && targets[2].Gain < 1e-9, "strict near-boundary floor");
        ships.Clear();
        ships.Add(C(1, 0, 3, true, 0, 110));
        n = NearbyEngineAudioPolicy.Select(ships, -1, new V3(), Q4.Identity, targets);
        Close(targets[0].Pan, 0, "center pan");
        // 180° rotation about Y reverses side relative to ship, without changing distance.
        n = NearbyEngineAudioPolicy.Select(new[]{C(1, 100)}, -1, new V3(),
            new Q4(0, 1, 0, 0), targets);
        Close(targets[0].Pan, -1, "inverse ship orientation");
        n = NearbyEngineAudioPolicy.Select(new[]{C(1, double.NaN), C(2, 2, 3, true, double.PositiveInfinity)},
            -1, new V3(), Q4.Identity, targets);
        Check(n == 0, "invalid motion never guessed");
        n = NearbyEngineAudioPolicy.Select(new[]{C(1, 10)}, -1, new V3(), new Q4(), targets);
        Check(n == 0, "unknown local quaternion fails closed");
        // Render the actual installed pure DSP, not Unity callback or device PCM.
        var dsp = new NearbyEngineDsp(48000);
        var data = new float[48000 * 2];
        var active = new NearbyEngineVoiceState(86, 700, .02, 1, 1, 1);
        dsp.Render(data, 2, active);
        double right = 0, left = 0;
        for (int i = 0; i < data.Length; i += 2)
        {
            Check(!float.IsNaN(data[i]) && !float.IsInfinity(data[i])
                && !float.IsNaN(data[i + 1]) && !float.IsInfinity(data[i + 1]), "finite stereo PCM");
            left += Math.Abs(data[i]); right += Math.Abs(data[i + 1]);
        }
        Check(right > 1 && left > 0 && right > left * 3, "right-channel dry signal with 100ms pan ramp");
        dsp.Render(data, 2, new NearbyEngineVoiceState(86, 700, .02, -1, 0, 1));
        Check(Array.TrueForAll(data, x => x == 0), "background mute immediate zero");
        dsp.Render(data, 2, new NearbyEngineVoiceState(86, 700, 0, -1, 1, 1, true));
        Check(Array.TrueForAll(data, x => !float.IsNaN(x) && !float.IsInfinity(x)), "retire finite");
        dsp.Render(data, 2, new NearbyEngineVoiceState(42, 300, .02, 0, 1, 2));
        Check(Array.TrueForAll(data, x => !float.IsNaN(x) && !float.IsInfinity(x)), "voice reassignment finite");
        Console.WriteLine("PASS " + checks + " nearby selection/scope gate/dry DSP assertions");
    }
}
