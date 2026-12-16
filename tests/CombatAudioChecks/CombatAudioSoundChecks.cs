using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json;
using Qub3.Native.AudioPreview;

var root = JsonDocument
    .Parse(
        File.ReadAllText(
            Path.Combine(AppContext.BaseDirectory, "fixtures", "combat-audio-source.json")
        )
    )
    .RootElement;
// Browser keys are names, not stable enum ordinals: new weapon sounds precede Overheat.
var sounds = new Dictionary<string, CombatSound>(StringComparer.Ordinal)
{
    ["laser"] = CombatSound.Laser,
    ["kinetic"] = CombatSound.Kinetic,
    ["rocket"] = CombatSound.Rocket,
    ["mag"] = CombatSound.Mag,
    ["oh"] = CombatSound.Overheat,
};
int checkedParts = 0,
    samples = 0;
foreach (var (name, kind) in sounds)
{
    var original = root.GetProperty("sounds").GetProperty(name);
    var native = CombatSfxDsp.Parts[(int)kind];
    if (original.GetArrayLength() != native.Length)
        throw new Exception(name + " part count");
    for (int j = 0; j < native.Length; j++)
    {
        var p = original[j];
        var n = native[j];
        var opts = p.GetProperty("opts");
        var wave = p.GetProperty("wave").GetString();
        string nativeWave = n.Wave.ToString().ToLowerInvariant();
        string filter =
            p.TryGetProperty("filter", out var ft) ? ft.GetString()
            : opts.TryGetProperty("ff", out _) ? "lowpass"
            : "none";
        if (wave != nativeWave || filter != n.Filter.ToString().ToLowerInvariant())
            throw new Exception(name + " wave/filter");
        void Equal(double a, double b, string label)
        {
            if (Math.Abs(a - b) > 1e-12)
                throw new Exception(name + " " + label + ": " + a + " != " + b);
        }
        Equal(n.From, p.GetProperty("f0").GetDouble(), "f0");
        Equal(n.To, p.GetProperty("f1").GetDouble(), "f1");
        Equal(n.Seconds, p.GetProperty("dur").GetDouble(), "dur");
        Equal(n.Volume, p.GetProperty("vol").GetDouble(), "vol");
        Equal(n.Delay, opts.TryGetProperty("at", out var at) ? at.GetDouble() : 0, "delay");
        Equal(
            n.Send,
            opts.TryGetProperty("rev", out var rev) ? rev.GetDouble()
                : wave == "noise" ? .3
                : .25,
            "reverb send"
        );
        if (wave == "noise")
            Equal(n.Q, opts.TryGetProperty("q", out var q) ? q.GetDouble() : .8, "Q");
        else
            Equal(n.Cutoff, opts.TryGetProperty("ff", out var ff) ? ff.GetDouble() : 0, "lowpass");
        checkedParts++;
    }
}
// The old positional index (4) now selects Flak. Keep a negative control so
// accidentally reinstating the stale key/index pairing cannot look like parity.
if (root.GetProperty("sounds").GetProperty("oh").GetArrayLength()
    == CombatSfxDsp.Parts[(int)CombatSound.Flak].Length)
    throw new Exception("stale overheat/Flak index negative control is not discriminating");
foreach (var row in root.GetProperty("pcm").EnumerateArray())
{
    var name = row.GetProperty("key").GetString();
    var index = (int)sounds[name];
    var sine = CombatSfxDsp.Parts[index].First(p => p.Wave == SoundWave.Sine);
    int rate = row.GetProperty("rate").GetInt32();
    var pcm = CombatSfxDsp.RenderParts(new[] { sine }, rate);
    var indices = row.GetProperty("indices").EnumerateArray().Select(v => v.GetInt32()).ToArray();
    var expected = row.GetProperty("values").EnumerateArray().Select(v => v.GetDouble()).ToArray();
    for (int i = 0; i < indices.Length; i++)
    {
        if (Math.Abs(pcm[indices[i]] - expected[i]) > 2e-7)
            throw new Exception(
                $"{name} {rate} at {indices[i]}: {pcm[indices[i]]} vs {expected[i]}"
            );
        samples++;
    }
}
foreach (int rate in new[] { 22050, 44100, 48000, 96000 })
foreach (var (name, kind) in sounds)
{
    var pcm = CombatSfxDsp.RenderDry(kind, rate);
    if (pcm.Length == 0 || pcm.Any(x => float.IsNaN(x) || float.IsInfinity(x)))
        throw new Exception(name + " invalid PCM");
}
Console.WriteLine(
    $"PASS: {checkedParts} source-derived parts, {samples} independent dry sine samples, 20 bounded finite dry renders"
);
