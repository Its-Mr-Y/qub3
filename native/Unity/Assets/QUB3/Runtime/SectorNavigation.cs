using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;
using Qub3.Native;
#if UNITY_5_3_OR_NEWER
using UnityEngine;
#endif

namespace Qub3.UnityClient
{
    /// <summary>
    /// Read-only public gate guidance. Host supplies authoritative sector and visibility;
    /// this helper has no input, ship enumeration, gameplay timer or network authority.
    /// Coordinates remain right-handed doubles, including across presentation rebases.
    /// </summary>
    public sealed class SectorNavigation
    {
        // Presentation budget only, not a gate activation range. Original sectors have <=3 gates.
        public const int MaxGates = 8;
        const double Degrees = 180 / Math.PI;
        readonly List<GateInfo> gates = new List<GateInfo>(3);
        World currentWorld;
        int currentMid;
        string sector;
        double arrivedAt, lastNow;
        bool hasClock;

        public IReadOnlyList<GateInfo> Gates => gates;
        public string Sector => sector;
        public bool Visible { get; private set; }
        public bool ArrivalVisible { get; private set; }
        public bool Matches(World world, string id) => Visible && ReferenceEquals(currentWorld, world) && sector == id;

        public readonly struct Measurement
        {
            public readonly bool Valid;
            public readonly double Distance, YawDegrees, PitchDegrees;
            public readonly V3 LocalOffset;

            internal Measurement(double distance, V3 local, double yaw, double pitch)
            {
                Valid = true;
                Distance = distance;
                LocalOffset = local;
                YawDegrees = yaw;
                PitchDegrees = pitch;
            }
        }

        public readonly struct GateInfo
        {
            public readonly string Destination, Label, Direction;
            public readonly V3 Position;
            public readonly Measurement Bearing;

            internal GateInfo(string destination, V3 position, Measurement bearing)
            {
                Destination = destination;
                Position = position;
                Bearing = bearing;
                Label = GateLabel(destination, bearing.Distance);
                Direction = DirectionLabel(bearing);
            }
        }

        static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);
        static bool Finite(V3 v) => Finite(v.X) && Finite(v.Y) && Finite(v.Z);

        /// <summary>Positive yaw is right; positive pitch is up; wire forward is -Z.</summary>
        public static Measurement Measure(V3 from, Q4 orientation, V3 destination)
        {
            if (!Finite(from) || !Finite(destination)
                || !Finite(orientation.X) || !Finite(orientation.Y)
                || !Finite(orientation.Z) || !Finite(orientation.W))
                return default;
            double norm = Math.Sqrt(orientation.X * orientation.X + orientation.Y * orientation.Y
                + orientation.Z * orientation.Z + orientation.W * orientation.W);
            if (!Finite(norm) || norm < 1e-15)
                return default;
            // Subtract BEFORE any float conversion. Never use Unity world-space positions here.
            V3 delta = destination - from;
            double distance = delta.Length;
            if (!Finite(distance))
                return default;
            var inverse = new Q4(-orientation.X / norm, -orientation.Y / norm,
                -orientation.Z / norm, orientation.W / norm);
            V3 local = inverse.Rotate(delta);
            if (!Finite(local))
                return default;
            if (distance < 1e-12)
                return new Measurement(distance, local, 0, 0);
            double horizontal = Math.Sqrt(local.X * local.X + local.Z * local.Z);
            return new Measurement(distance, local,
                horizontal < 1e-12 ? 0 : Math.Atan2(local.X, -local.Z) * Degrees,
                Math.Atan2(local.Y, horizontal) * Degrees);
        }

        public static string SectorName(string id)
        {
            switch (id)
            {
                case "hub": return "The Hub";
                case "haven": return "Haven";
                case "drift": return "The Drift";
                case "rim": return "Black Rim";
                default: return null;
            }
        }

        // shared.js SECTOR_TEXT, with the leading sentence removed as in original startMatch.
        public static string ArrivalText(string id)
        {
            switch (id)
            {
                case "hub": return "Unload, refit, pick a gate.";
                case "haven": return "Plenty of rock, nobody shooting.";
                case "drift": return "Keep a little room to turn.";
                case "rim": return "Check what you brought.";
                default: return null;
            }
        }

        public static string GateLabel(string destination, double distance)
        {
            string name = SectorName(destination);
            if (name == null || !Finite(distance) || distance < 0)
                return null;
            // Math.Round uses ties-to-even; the original HUD uses JS Math.round instead.
            string metres = Math.Floor(distance + .5).ToString("0", CultureInfo.InvariantCulture);
            return "Gate to " + name + (destination == "rim" ? " · cargo at risk" : "")
                + " · " + metres + " m";
        }

        public static string DirectionLabel(Measurement bearing)
        {
            if (!bearing.Valid)
                return "";
            return (bearing.YawDegrees < 0 ? "L " : "R ")
                + Math.Floor(Math.Abs(bearing.YawDegrees) + .5).ToString("0", CultureInfo.InvariantCulture)
                + "° / " + (bearing.PitchDegrees < 0 ? "DOWN " : "UP ")
                + Math.Floor(Math.Abs(bearing.PitchDegrees) + .5).ToString("0", CultureInfo.InvariantCulture)
                + "°";
        }

        static bool TryPosition(JToken token, out V3 position)
        {
            position = default;
            if (!(token is JArray a) || a.Count != 3)
                return false;
            for (int i = 0; i < 3; i++)
                if (a[i].Type != JTokenType.Integer && a[i].Type != JTokenType.Float)
                    return false;
            position = new V3((double)a[0], (double)a[1], (double)a[2]);
            return Finite(position);
        }

        /// <summary>
        /// Call after authoritative world/presentation updates. flightVisible must include
        /// connected, playing, alive, !fatal, !menu, !station, !risk and !loading.
        /// It affects presentation ONLY: never feed it back into flight command generation.
        /// now is a monotonic seconds clock. Hidden overlays do not pause arrival time.
        /// </summary>
        public void Update(World world, string authoritativeSector, V3 presentationPosition,
            Q4 shipRotation, bool flightVisible, double now)
        {
            if (world == null || !world.Ready || SectorName(authoritativeSector) == null
                || world.Gates == null || world.Gates.Count > MaxGates || !Finite(now)
                || !Measure(presentationPosition, shipRotation, presentationPosition).Valid)
            {
                Reset();
                return;
            }
            if (!ReferenceEquals(currentWorld, world) || currentMid != world.Mid
                || sector != authoritativeSector || (hasClock && now < lastNow))
            {
                currentWorld = world;
                currentMid = world.Mid;
                sector = authoritativeSector;
                arrivedAt = now;
            }
            hasClock = true;
            lastNow = now;
            gates.Clear();
            // Only public gates from the atomically completed authoritative world. No range
            // cutoff: original HUD marks all sector gates; GATE_R is a server trigger, not HUD range.
            foreach (JToken token in world.Gates)
            {
                if (!(token is JObject gate) || gate["to"]?.Type != JTokenType.String
                    || SectorName((string)gate["to"]) == null
                    || !TryPosition(gate["p"], out V3 position))
                {
                    Reset();
                    return;
                }
                Measurement bearing = Measure(presentationPosition, shipRotation, position);
                if (!bearing.Valid)
                {
                    Reset();
                    return;
                }
                gates.Add(new GateInfo((string)gate["to"], position, bearing));
            }
            Visible = flightVisible;
            // Original non-Hub centerMsg begins after 700ms and lasts 3.5s. Hub uses
            // key-bound controls instead; leave that existing host HUD alone.
            double elapsed = now - arrivedAt;
            ArrivalVisible = Visible && sector != "hub" && elapsed >= .7 && elapsed < 4.2;
        }

        public void Reset()
        {
            gates.Clear();
            currentWorld = null;
            currentMid = 0;
            sector = null;
            hasClock = Visible = ArrivalVisible = false;
            arrivedAt = lastNow = 0;
        }

#if UNITY_5_3_OR_NEWER
        GUIStyle textStyle, headingStyle, directionStyle;

        /// <summary>Call from host OnGUI, rechecking current overlay ownership. No input consumed.</summary>
        public void Draw(Rect bounds, bool hostVisible)
        {
            if (!hostVisible || !Visible || bounds.width < 240 || bounds.height < 48)
                return;
            if (textStyle == null)
            {
                textStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 13, clipping = TextClipping.Clip, richText = false,
                };
                textStyle.normal.textColor = new Color(159f / 255, 216f / 255, 1f);
                headingStyle = new GUIStyle(textStyle) { fontStyle = FontStyle.Bold };
                headingStyle.normal.textColor = new Color(.87f, .94f, .94f);
                directionStyle = new GUIStyle(textStyle) { alignment = TextAnchor.MiddleRight };
                directionStyle.normal.textColor = new Color(.72f, .8f, .83f);
            }
            // Native-only panel: reserve only rows that fit the existing raw-screen budget.
            var layout = HudLayoutIntent.Navigation(gates.Count, ArrivalVisible, bounds.height);
            if (!layout.CanDraw)
                return;
            bounds.height = (float)layout.Height;
            Color oldColor = GUI.color;
            Color oldContentColor = GUI.contentColor;
            try
            {
                GUI.color = GUI.contentColor = Color.white;
                GUI.BeginGroup(bounds);
                try
                {
                    GUI.Box(new Rect(0, 0, bounds.width, bounds.height), GUIContent.none);
                    GUI.Label(new Rect(10, 5, bounds.width - 20, 23), SectorName(sector), headingStyle);
                    float y = 30;
                    textStyle.normal.textColor = new Color(159f / 255, 216f / 255, 1f);
                    if (layout.ShowArrival)
                    {
                        GUI.Label(new Rect(10, y, bounds.width - 20, 22), ArrivalText(sector), textStyle);
                        y += 24;
                    }
                    for (int i = 0; i < layout.GateRows; i++)
                    {
                        GateInfo gate = gates[i];
                        textStyle.normal.textColor = gate.Destination == "rim"
                            ? new Color(1f, 90f / 255, 74f / 255) : new Color(159f / 255, 216f / 255, 1f);
                        GUI.Label(new Rect(10, y, bounds.width - 20, 22), gate.Label, textStyle);
                        GUI.Label(new Rect(10, y + 20, bounds.width - 20, 20),
                            "Ship-relative  " + gate.Direction, directionStyle);
                        y += 44;
                    }
                }
                finally { GUI.EndGroup(); }
            }
            finally
            {
                GUI.color = oldColor;
                GUI.contentColor = oldContentColor;
            }
        }
#endif
    }
}
