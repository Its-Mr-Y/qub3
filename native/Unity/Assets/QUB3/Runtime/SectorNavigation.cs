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
        // Presentation budget only. Seven field gates, the test range and the private greenhouse.
        public const int MaxGates = 9;
        const double Degrees = 180 / Math.PI;
        readonly List<GateInfo> gates = new List<GateInfo>(MaxGates);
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
                case "gravlab": return "Gravity Test Range";
                case "hub": return "The Hub";
                case "greenhouse": return "Greenhouse";
                case "quarry": return "Haven";
                case "haven": return "Solara Belt";
                case "abyss": return "Velvet Abyss";
                case "drift": return "The Drift";
                case "foundry": return "The Foundry";
                case "reach": return "Shattered Reach";
                case "rim": return "Black Rim";
                default: return null;
            }
        }

        // shared.js SECTOR_TEXT, with the leading sentence removed as in original startMatch.
        public static string ArrivalText(string id)
        {
            switch (id)
            {
                case "gravlab": return "Training drones ahead. Fly through Meridian’s lit bay.";
                case "hub": return "Unload, refit, pick a gate.";
                case "greenhouse": return "Fly within 65 m of the berth to auto-dock.";
                case "quarry": return "Rich T1–T3 veins, zero hostiles.";
                case "haven": return "Easy patrols, warm light.";
                case "abyss": return "Lush clouds, soft signals.";
                case "drift": return "Keep a little room to turn.";
                case "foundry": return "Dense ore, hotter guns.";
                case "reach": return "Mind the hulks.";
                case "rim": return "PvE · Watch for Hunters. You keep your cargo on death.";
                default: return null;
            }
        }

        public static string SectorLevelBand(string id)
        {
            switch (id)
            {
                case "greenhouse": return "Private";
                case "quarry": return "Mining T1–T3 · Peaceful";
                case "haven": return "Lv 1–10";
                case "abyss": return "Lv 10–20";
                case "drift": return "Lv 20–30";
                case "foundry": return "Lv 30–40";
                case "reach": return "Lv 40–50";
                case "rim": return "Lv 50–60 PvE";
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
            string band = SectorLevelBand(destination);
            if (destination == "gravlab") return name + " · " + metres + " m";
            string prefix = destination == "quarry" ? "Grand Gate to " : "Gate to ";
            return prefix + name + (band != null ? " · " + band : "") + " · " + metres + " m";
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
                position = world.GatePosition((string)gate["to"], position);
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
                    font = NativeFonts.Get(NativeFonts.Face.ChakraRegular),
                };
                textStyle.normal.textColor = new Color(0x3c / 255f, 0xf0 / 255f, 1f);
                headingStyle = new GUIStyle(textStyle) { font = NativeFonts.Get(NativeFonts.Face.ChakraSemiBold) };
                headingStyle.normal.textColor = new Color(0xf3 / 255f, 0xec / 255f, 1f);
                directionStyle = new GUIStyle(textStyle) { alignment = TextAnchor.MiddleRight };
                directionStyle.normal.textColor = new Color(0xa7 / 255f, 0x96 / 255f, 0xc9 / 255f);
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
                    // Fallback gate panel: rgba(6,9,15,.6) fill with a 1px #2b3540 border.
                    GUI.color = new Color(0x10 / 255f, 0x08 / 255f, 0x20 / 255f, .78f);
                    GUI.DrawTexture(new Rect(0, 0, bounds.width, bounds.height), Texture2D.whiteTexture);
                    GUI.color = new Color(0x4b / 255f, 0x31 / 255f, 0x73 / 255f);
                    GUI.DrawTexture(new Rect(0, 0, bounds.width, 1), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(0, bounds.height - 1, bounds.width, 1), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(0, 0, 1, bounds.height), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(bounds.width - 1, 0, 1, bounds.height), Texture2D.whiteTexture);
                    GUI.color = Color.white;
                    string sectorTitle = SectorName(sector);
                    GUI.Label(new Rect(10, 5, bounds.width - 20, 23), sectorTitle, NativeFonts.ForText(headingStyle, sectorTitle));
                    float y = 30;
                    textStyle.normal.textColor = new Color(0x3c / 255f, 0xf0 / 255f, 1f);
                    if (layout.ShowArrival)
                    {
                        string arrival = ArrivalText(sector);
                        GUI.Label(new Rect(10, y, bounds.width - 20, 22), arrival, NativeFonts.ForText(textStyle, arrival));
                        y += 24;
                    }
                    for (int i = 0; i < layout.GateRows; i++)
                    {
                        GateInfo gate = gates[i];
                        textStyle.normal.textColor = gate.Destination == "greenhouse" ? SectorGateVisual.GreenhouseBeacon
                            : gate.Destination == "rim"
                            ? new Color(1f, 0x45 / 255f, 0x67 / 255f) : new Color(0x3c / 255f, 0xf0 / 255f, 1f);
                        GUI.Label(new Rect(10, y, bounds.width - 20, 22), gate.Label, NativeFonts.ForText(textStyle, gate.Label));
                        string dirText = "Ship-relative  " + gate.Direction;
                        GUI.Label(new Rect(10, y + 20, bounds.width - 20, 20),
                            dirText, NativeFonts.ForText(directionStyle, dirText));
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
