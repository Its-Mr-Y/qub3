using System;
using System.Collections.Generic;

namespace Qub3.Native.AudioPreview
{
    // Platform-neutral C#9 and ordinary types: no Unity, browser, record, Index, or newer BCL APIs.
    // The caller reports actual media state each tick; async Play completion must be reported separately.
    public sealed class Track
    {
        public readonly string Title;
        public readonly string Source;
        public readonly bool Docked;

        public Track(string title, string source, bool docked = false)
        {
            Title = title;
            Source = source;
            Docked = docked;
        }
    }

    public sealed class Context
    {
        public readonly bool NativeCapable,
            InSector,
            Hub,
            Alive,
            ServerConfirmedDock,
            GearDown,
            Shuffle,
            BackgroundMute,
            Hidden,
            Focused;
        public readonly double Master,
            Music;

        public Context(
            bool nativeCapable,
            bool inSector,
            bool hub,
            bool alive,
            bool serverConfirmedDock,
            bool gearDown,
            bool shuffle,
            double master,
            double music,
            bool backgroundMute,
            bool hidden,
            bool focused
        )
        {
            NativeCapable = nativeCapable;
            InSector = inSector;
            Hub = hub;
            Alive = alive;
            ServerConfirmedDock = serverConfirmedDock;
            GearDown = gearDown;
            Shuffle = shuffle;
            Master = master;
            Music = music;
            BackgroundMute = backgroundMute;
            Hidden = hidden;
            Focused = focused;
        }

        public bool DockedAtHub
        {
            get
            {
                return NativeCapable && InSector && Hub && Alive && ServerConfirmedDock && GearDown;
            }
        }
        public bool Muted
        {
            get { return BackgroundMute && (Hidden || !Focused); }
        }
    }

    public struct Media
    {
        public readonly bool Paused;
        public readonly double CurrentTime;

        public Media(bool paused, double currentTime)
        {
            Paused = paused;
            CurrentTime = currentTime;
        }
    }

    public struct ActionSet
    {
        public readonly string Source;
        public readonly double? Seek;
        public readonly bool? Loop;
        public readonly double? Volume;
        public readonly bool Pause;
        public readonly int? PlayRequest;

        public ActionSet(
            string source = null,
            double? seek = null,
            bool? loop = null,
            double? volume = null,
            bool pause = false,
            int? playRequest = null
        )
        {
            Source = source;
            Seek = seek;
            Loop = loop;
            Volume = volume;
            Pause = pause;
            PlayRequest = playRequest;
        }

        public ActionSet WithSource(string source)
        {
            return new ActionSet(source, Seek, Loop, Volume, Pause, PlayRequest);
        }

        public bool IsEmpty
        {
            get
            {
                return Source == null
                    && !Seek.HasValue
                    && !Loop.HasValue
                    && !Volume.HasValue
                    && !Pause
                    && !PlayRequest.HasValue;
            }
        }
    }

    public sealed class MusicSelector
    {
        readonly Track[] flight;
        readonly Track dock;
        readonly Func<double> random;
        List<int> queue;
        int index,
            requestSerial;
        int? pending;
        bool initialized,
            blocked,
            loop,
            shuffle;
        double flightPosition;

        // v26.1 MUSIC_FADE_MS: a berth change fades through silence on the same player,
        // preserving the flight queue and playhead.
        public const double FadeSeconds = 1.2;
        double gain = 1;

        public MusicSelector(IReadOnlyList<Track> catalog, Func<double> random)
        {
            var tracks = new List<Track>();
            Track docking = null;
            foreach (var track in catalog)
            {
                if (track.Docked)
                {
                    if (docking != null)
                        throw new ArgumentException("More than one dock track");
                    docking = track;
                }
                else
                    tracks.Add(track);
            }
            if (tracks.Count == 0 || docking == null)
                throw new ArgumentException("Flight and dock tracks required");
            flight = tracks.ToArray();
            dock = docking;
            this.random = random;
        }

        public bool Initialized
        {
            get { return initialized; }
        }
        public string SelectedTitle
        {
            get { return loop ? dock.Title : flight[index].Title; }
        }
        public int FlightIndex
        {
            get { return index; }
        }
        public bool DockLoop
        {
            get { return loop; }
        }
        public bool Blocked
        {
            get { return blocked; }
        }
        public int? Pending
        {
            get { return pending; }
        }
        public double FlightPosition
        {
            get { return flightPosition; }
        }
        public double Gain
        {
            get { return gain; }
        }
        public bool NextDisabled
        {
            get { return initialized && loop; }
        }

        public string ReadoutState(Media media)
        {
            return initialized && !media.Paused ? "Now playing" : "Selected track";
        }

        public string DisplayMode
        {
            get { return !loop && shuffle ? "Shuffle" : "Loop"; }
        }

        public void SetShuffle(bool enabled)
        {
            shuffle = enabled;
            queue = null; // applySetting('shuffleMusic') resets even while docked
        }

        public ActionSet Gesture(Context context, Media media, double elapsed = double.PositiveInfinity)
        {
            string src = null;
            if (!initialized)
            {
                initialized = true;
                src = flight[index].Source;
            }
            blocked = false;
            var sync = Sync(context, media, elapsed);
            return sync.WithSource(sync.Source ?? src);
        }

        // elapsed: seconds since the previous call. Omitting it completes any fade at once.
        public ActionSet Sync(Context context, Media media, double elapsed = double.PositiveInfinity)
        {
            if (!initialized)
                return new ActionSet();
            string src = null;
            double? seek = null;
            bool? setLoop = null;
            double level = context.Muted ? 0 : Math.Max(0, Math.Min(1, context.Master * context.Music));
            double step = Math.Max(0, elapsed) / FadeSeconds;
            if (context.DockedAtHub != loop)
            {
                gain = level > 0 && !media.Paused ? Math.Max(0, gain - step) : 0;
                if (gain == 0)
                {
                    if (context.DockedAtHub)
                        flightPosition = media.CurrentTime;
                    loop = context.DockedAtHub;
                    setLoop = loop;
                    src = (loop ? dock : flight[index]).Source;
                    seek = loop ? 0 : flightPosition;
                    pending = null;
                    blocked = false;
                    // The browser does not explicitly pause when changing source. The caller reports
                    // the real player's post-switch Paused state on the next tick.
                }
            }
            else if (level > 0 && !media.Paused)
                gain = Math.Min(1, gain + step);
            double volume = level * gain;
            if (level == 0)
                return new ActionSet(src, seek, setLoop, volume, !media.Paused);
            int? play = null;
            if (media.Paused && pending == null && !blocked)
                play = pending = ++requestSerial;
            return new ActionSet(src, seek, setLoop, volume, false, play);
        }

        // HTMLMediaElement ended advances flight only; docked media.loop prevents ended advancing.
        public ActionSet Ended(Context context, Media media, double elapsed = double.PositiveInfinity)
        {
            return Next(context, media, elapsed);
        }

        public ActionSet Next(Context context, Media media, double elapsed = double.PositiveInfinity)
        {
            if (initialized && (loop || context.DockedAtHub))
                return new ActionSet();
            index = NextIndex();
            pending = null;
            string src = initialized ? flight[index].Source : null;
            // nextMusicTrack calls musicOn, including when the Audio element has not been created.
            var sync = Gesture(context, media, elapsed);
            return sync.WithSource(sync.Source ?? src);
        }

        public void PlaySettled(int token, string error = null)
        {
            if (pending != token)
                return; // stale rejected promises after source replacement
            if (error != null && error != "AbortError")
                blocked = true;
            pending = null;
        }

        int NextIndex()
        {
            if (!shuffle)
                return (index + 1) % flight.Length;
            if (queue == null || queue.Count == 0)
            {
                bool first = queue == null;
                queue = new List<int>();
                for (int i = 0; i < flight.Length; i++)
                    if (!first || i != index || flight.Length == 1)
                        queue.Add(i);
                for (int i = queue.Count - 1; i > 0; i--)
                {
                    int j = (int)Math.Floor(random() * (i + 1));
                    if (j < 0 || j > i)
                        throw new ArgumentException("Random must be in [0,1)");
                    int temp = queue[i];
                    queue[i] = queue[j];
                    queue[j] = temp;
                }
                if (queue.Count > 1 && queue[queue.Count - 1] == index)
                {
                    int temp = queue[0];
                    queue[0] = index;
                    queue[queue.Count - 1] = temp;
                }
            }
            int next = queue[queue.Count - 1];
            queue.RemoveAt(queue.Count - 1);
            return next;
        }
    }
}
