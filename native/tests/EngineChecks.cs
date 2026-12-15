using System;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Reflection;
using Qub3.UnityClient;

static class EngineTests
{
    static void Check(bool pass, string message)
    {
        if (!pass)
            throw new Exception(message);
    }

    static void Near(double a, double b, string label, double tolerance = 1e-9)
    {
        Check(Math.Abs(a - b) < tolerance, label + ": " + a + " != " + b);
    }

    // Fixed literals independently evaluated from Web Audio 1.1 lowpass equations:
    // alpha_QdB = sin(w0)/(2*10^(1/20)), H(e^jw) = sum(bk e^-jwk)/sum(ak e^-jwk).
    // NOT generated from EngineDsp. These deliberately distinguish Q=1 dB from linear Q=1.
    static double Response(EngineDsp dsp, int rate, double hz)
    {
        double Field(string name) =>
            (double)
                typeof(EngineDsp)
                    .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(dsp);
        Complex z = Complex.Exp(new Complex(0, -2 * Math.PI * hz / rate));
        return Complex.Abs(
            (Field("b0") + Field("b1") * z + Field("b2") * z * z)
                / (1 + Field("a1") * z + Field("a2") * z * z)
        );
    }

    static void FilterFixture(int rate, double cutoff, double[] fixture)
    {
        var dsp = new EngineDsp(rate);
        if (cutoff != 300)
        {
            // 220 + 100*5 = 720; after 2s (= 20 tau) filter reaches fixed target.
            var p = new EngineParameters(100, true, false, true, false, 1, 1, 0);
            var pcm = new float[2048];
            int frames = 0;
            while (frames < rate * 2)
            {
                dsp.Render(pcm, 1, p);
                frames += pcm.Length;
            }
        }
        double[] freqs = { cutoff / 2, cutoff, cutoff * 2 };
        for (int i = 0; i < 3; i++)
            Near(
                Response(dsp, rate, freqs[i]),
                fixture[i],
                $"spec lowpass fs={rate} cutoff={cutoff} probe={freqs[i]}",
                2e-6
            );
        Near(Response(dsp, rate, 0), 1, "DC", 1e-7);
        Check(Response(dsp, rate, rate / 2) < 1e-9, "Nyquist rejection");
    }

    static void Main(string[] args)
    {
        Check(args.Length == 1, "pass oracle CSV file");
        int rows = 0;
        foreach (string line in File.ReadAllLines(args[0]))
        {
            var n = line.Split(',');
            Check(n.Length == 11, "oracle columns");
            double speed = double.Parse(n[0], CultureInfo.InvariantCulture);
            var p = new EngineParameters(
                speed,
                n[1] == "1",
                n[2] == "1",
                n[3] == "1",
                n[4] == "1",
                .8,
                1,
                0
            );
            Near(p.OscillatorAHz, double.Parse(n[5], CultureInfo.InvariantCulture), "frequency A");
            Near(p.OscillatorBHz, double.Parse(n[6], CultureInfo.InvariantCulture), "frequency B");
            Near(p.FilterHz, double.Parse(n[7], CultureInfo.InvariantCulture), "cutoff");
            Near(p.Gain, double.Parse(n[8], CultureInfo.InvariantCulture), "gain");
            Near(double.Parse(n[9], CultureInfo.InvariantCulture), .1, "pitch time constant");
            Near(double.Parse(n[10], CultureInfo.InvariantCulture), .15, "gain time constant");
            rows++;
        }
        Check(rows == 7, "missing source oracle cases");
        FilterFixture(48000, 300, new[] { 1.146237346645, 1.122018454302, 0.286319170281 });
        FilterFixture(8000, 300, new[] { 1.145339345808, 1.122018454302, 0.277690473102 });
        FilterFixture(44100, 720, new[] { 1.146088144139, 1.122018454302, 0.284883214738 });
        var neg = new EngineParameters(
            double.NaN,
            true,
            false,
            true,
            true,
            double.PositiveInfinity,
            -10,
            1
        );
        Near(neg.OscillatorAHz, 65, "NaN speed");
        Near(neg.BusGain, 0, "invalid mix");
        Check(
            !new EngineParameters(0, false, false, true, false, 1, 1, 0).Gain.Equals(.045),
            "dead audio must mute"
        );
        var bg = new EngineParameters(80, true, false, true, true, .8, 1, 0, true);
        Near(bg.BusGain, 0, "focus BUS must mute immediately");
        Near(bg.Gain, .045, "focus must not overwrite oscillator envelope");
        Near(
            new EngineParameters(80, true, false, true, true, .8, 1, 0).BusGain,
            .8,
            "unfocused bgMute off"
        );
        // Different controls smooth at the specified distinct time constants (not callback boundaries).
        var smooth = new EngineDsp(48000);
        var step = new EngineParameters(0, true, false, true, false, 1, 1, 0);
        smooth.Render(new float[4800], 1, step);
        double Internal(string name) =>
            (double)
                typeof(EngineDsp)
                    .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(smooth);
        Near(Internal("freqA"), 40 + 8 * Math.Exp(-1), "100ms pitch", 1e-8);
        Near(Internal("cutoff"), 220 + 80 * Math.Exp(-1), "100ms cutoff", 1e-8);
        Near(Internal("gain"), .045 * (1 - Math.Exp(-.1 / .15)), "150ms envelope", 1e-9);
        // Warm JIT before checking managed callback allocations. Never call Unity on audio thread.
        var buffer = new float[512];
        smooth.Render(buffer, 1, step);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 20; i++)
            smooth.Render(buffer, 1, step);
        Check(GC.GetAllocatedBytesForCurrentThread() == before, "DSP must not allocate per render");
        foreach (int rate in new[] { 8000, 44100, 48000, 96000, 192000 })
        {
            var dsp = new EngineDsp(rate);
            var pcm = new float[2048];
            var off = new EngineParameters(0, false, true, false, false, 1, 1, 0);
            var on = new EngineParameters(0, true, false, true, false, 1, 1, 0);
            var boost = new EngineParameters(345, true, false, true, true, 1, 1, 0);
            // On, speed and boost; engine-off fade; on again; generation reset/reconnect.
            foreach (
                var p in new[]
                {
                    off,
                    on,
                    on,
                    boost,
                    boost,
                    off,
                    off,
                    on,
                    new EngineParameters(0, false, true, false, false, 1, 1, 1),
                    new EngineParameters(125, true, false, true, false, 1, 1, 1),
                    new EngineParameters(1e99, true, false, true, true, 1, 1, 1),
                }
            )
            {
                dsp.Render(pcm, 2, p);
                foreach (var s in pcm)
                    Check(
                        !float.IsNaN(s) && !float.IsInfinity(s) && Math.Abs(s) <= 1,
                        "bounded PCM"
                    );
                for (int i = 0; i < pcm.Length; i += 2)
                    Check(pcm[i] == pcm[i + 1], "mono duplicate");
            }
            // Signal really exists and the 150 ms setTarget fade is gradual, not a hard mute.
            var hot = new EngineDsp(rate);
            var hotP = new EngineParameters(75, true, false, true, false, 1, 1, 0);
            var quietP = new EngineParameters(75, true, true, true, false, 1, 1, 0);
            var energy = new float[rate / 10];
            for (int i = 0; i < 8; i++)
                hot.Render(energy, 1, hotP);
            double onEnergy = 0;
            foreach (var x in energy)
                onEnergy += x * x;
            Check(onEnergy > 1e-5, "engine must be audible");
            hot.Render(energy, 1, quietP);
            double fadeEnergy = 0;
            foreach (var x in energy)
                fadeEnergy += x * x;
            Check(fadeEnergy > 0 && fadeEnergy < onEnergy, "engine-off fades");
            for (int i = 0; i < 25; i++)
                hot.Render(energy, 1, quietP);
            double settled = 0;
            foreach (var x in energy)
                settled += x * x;
            Check(settled < fadeEnergy * .00001, "engine-off settles");
            // Fresh reset with off input starts silent. Stereo and mono both covered.
            dsp.Render(
                new float[1024],
                1,
                new EngineParameters(0, false, true, false, false, 1, 1, 2)
            );
            var silence = new float[1024];
            dsp.Render(silence, 1, off); // new generation also silent
            foreach (var s in silence)
                Check(s == 0, "reset while off must be silent");
            // Invalid channel count rejected, rather than writing outside the buffer.
            bool rejected = false;
            try
            {
                dsp.Render(new float[3], 2, on);
            }
            catch (ArgumentOutOfRangeException)
            {
                rejected = true;
            }
            Check(rejected, "invalid channels");
        }
        Console.WriteLine(
            "PASS: 7 browser oracle rows; 3 independent spec response fixtures; smoothing, mute, allocation and PCM at 5 rates"
        );
    }
}
