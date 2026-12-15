using System;
using Qub3.Native.AudioPreview;
using Qub3.UnityClient;

static class AudioMixChecks
{
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    static Context Context(bool hidden, bool focused, bool policy, double master, double music) =>
        new Context(true, true, true, true, false, false, false, master, music, policy, hidden, focused);

    static Context Berth(bool docked, double master = .8) =>
        new Context(true, true, true, true, docked, docked, false, master, .5, true, false, true);

    // v26.1 browser syncMusic: fade out on the old track, switch at silence, fade in on the new one.
    static void Fade(Track[] catalog)
    {
        bool Near(double? a, double b) => a.HasValue && Math.Abs(a.Value - b) < 1e-9;
        var s = new MusicSelector(catalog, () => .25);
        s.PlaySettled(s.Gesture(Berth(false), new Media(true, 0), 5).PlayRequest.Value);
        Check(Near(s.Sync(Berth(false), new Media(false, 10), .02).Volume, .4), "first play starts at full level");
        var a = s.Sync(Berth(true), new Media(false, 10.6), .6);
        Check(a.Source == null && !s.DockLoop && Near(a.Volume, .2), "flight keeps playing at half level mid-fade");
        Check(s.Next(Berth(true), new Media(false, 10.6), 0).IsEmpty && s.FlightIndex == 0,
            "Next is refused once docked, before the switch");
        a = s.Sync(Berth(false), new Media(false, 10.9), .3);
        Check(a.Source == null && Near(a.Volume, .3), "leaving mid-fade returns to flight without a switch");
        a = s.Sync(Berth(true), new Media(false, 11.8), .9);
        Check(a.Source == "/music/docked.mp3" && a.Seek == 0 && a.Loop == true && a.Volume == 0 && !a.Pause
            && Near(s.FlightPosition, 11.8), "switch happens at silence, saves the playhead and does not pause");
        a = s.Sync(Berth(true), new Media(true, 0), .5);
        Check(a.PlayRequest.HasValue && a.Volume == 0, "fade-in waits for actual playback");
        s.PlaySettled(a.PlayRequest.Value);
        Check(Near(s.Sync(Berth(true), new Media(false, .6), .6).Volume, .2), "dock music fades in");
        Check(Near(s.Sync(Berth(true), new Media(false, 1.5), .9).Volume, .4), "fade-in stops at the set level");
        s.Sync(Berth(false), new Media(false, 2), .6);
        a = s.Sync(Berth(false, 0), new Media(false, 2), .01);
        Check(a.Source == "/music/enigma.wav" && Near(a.Seek, 11.8) && a.Loop == false && a.Pause,
            "muting mid-fade switches at once, restores the playhead and pauses");
        s.SetShuffle(false);
        s.PlaySettled(s.Sync(Berth(false), new Media(true, 11.8), .1).PlayRequest.Value);
        a = s.Sync(Berth(true), new Media(true, 11.8), .01);
        Check(a.Source == "/music/docked.mp3", "a paused player switches without waiting for a fade");
    }

    static void Main()
    {
        var defaults = new NativeSettings();
        Check(defaults.Master == .8f && defaults.Music == .65f && defaults.Engine == 1f
            && defaults.Sfx == 1f && defaults.BackgroundMute, "native browser mix defaults");
        var catalog = new[] { new Track("Enigma", "/music/enigma.wav"),
            new Track("Stalled", "/music/stalled.wav"), new Track("Docked", "/music/docked.mp3", true) };
        var selector = new MusicSelector(catalog, () => .25);
        var playing = new Media(false, 12);
        var paused = new Media(true, 12);
        var foreground = Context(false, true, true, .8, .65);
        var first = selector.Gesture(foreground, paused);
        Check(first.PlayRequest.HasValue && first.Source == "/music/enigma.wav"
            && Math.Abs(first.Volume.Value - .52) < 1e-12, "gesture routes music at master*music");
        selector.PlaySettled(first.PlayRequest.Value);
        foreach (var lost in new[] { Context(true, true, true, .8, .65), Context(false, false, true, .8, .65) })
        {
            Check(lost.Muted && selector.Sync(lost, playing).Pause, "hidden OR unfocused pauses music");
            Check(!selector.Sync(lost, paused).PlayRequest.HasValue, "muted must not restart playback");
            Check(!Context(lost.Hidden, lost.Focused, false, .8, .65).Muted,
                "disabled background policy must ignore hidden and unfocused");
        }
        Check(selector.Sync(Context(true, false, false, .8, .65), paused).PlayRequest.HasValue,
            "bgMute off restarts music even while unfocused");
        Check(selector.Sync(Context(false, true, false, 0, .65), playing).Pause,
            "zero master must still pause music");
        Check(selector.Sync(Context(false, true, false, .8, 0), playing).Pause,
            "zero music must pause without muting independent engine bus");
        Fade(catalog);
        // Core's local engine bus stays separate from music and the source's FXB bus.
        var engine = new EngineParameters(80, true, false, true, true, .8, .25, 1);
        Check(engine.BusGain == .2 && engine.Gain == .045, "engine bus is master*eng");
        Check(new EngineParameters(80, true, false, true, true, .8, .25, 1, true).BusGain == 0,
            "focus bus immediately mutes live engine");
        Check(engine.BusGain == .2, "focus does not mutate engine state or music gain");
        var dsp = new EngineDsp(48000);
        var pcm = new float[4800];
        for (int i = 0; i < 8; i++) dsp.Render(pcm, 1, engine);
        var mutedPcm = new float[4800];
        dsp.Render(mutedPcm, 1, new EngineParameters(80, true, false, true, true, .8, .25, 1, true));
        foreach (var sample in mutedPcm) Check(sample == 0, "existing engine must mute immediately");
        var resumed = new float[4800];
        dsp.Render(resumed, 1, engine);
        bool any = false;
        foreach (var sample in resumed) any |= sample != 0;
        Check(any, "engine resumes without generation reset");
        Console.WriteLine("PASS actual Core MusicSelector/EngineDsp/NativeSettings mix and focus policy");
    }
}
