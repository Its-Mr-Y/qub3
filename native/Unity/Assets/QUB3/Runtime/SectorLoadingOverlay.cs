using System;
using System.Globalization;
using System.Text;
#if UNITY_5_3_OR_NEWER
using UnityEngine;
#endif

namespace Qub3.UnityClient
{
    public enum SectorLoadingPhase
    {
        Inactive,
        Downloading,
        ValidatingWorld,
        BuildingGeometry,
        WaitingForAssets,
        WaitingForRenderer,
        WaitingForControls,
        Ready,
        Failed,
    }

    // A whole measured snapshot, supplied by the host on its main thread. Download units are
    // packed wire integers; geometry units are required initial jobs actually installed by the view.
    // A count is not a readiness signal. In particular, receipt of the last chunk is not nw.end.
    public struct SectorLoadingReport
    {
        public int Generation;
        public string WorldId;
        public bool DownloadTotalKnown;
        public long DownloadReceived;
        public long DownloadTotal;
        public bool WorldValidated;
        public bool GeometryTotalKnown;
        public int GeometryCompleted;
        public int GeometryTotal;
        public bool RequiredAssetsReady;
        public bool RendererReady;
        public bool ControlsReady;
        public string Error;
    }

    public readonly struct SectorLoadingSnapshot
    {
        public int Generation { get; }
        public string WorldId { get; }
        public SectorLoadingPhase Phase { get; }
        public bool DownloadTotalKnown { get; }
        public long DownloadReceived { get; }
        public long DownloadTotal { get; }
        public bool WorldValidated { get; }
        public bool GeometryTotalKnown { get; }
        public int GeometryCompleted { get; }
        public int GeometryTotal { get; }
        public bool RequiredAssetsReady { get; }
        public bool RendererReady { get; }
        public bool ControlsReady { get; }
        public string Error { get; }
        public bool IsReady => Phase == SectorLoadingPhase.Ready;
        public bool CanShowInputPrompt => IsReady;
        public bool IsVisible => Phase != SectorLoadingPhase.Inactive && !IsReady;

        internal SectorLoadingSnapshot(SectorLoadingReport report, SectorLoadingPhase phase, string error)
        {
            Generation = report.Generation;
            WorldId = report.WorldId;
            Phase = phase;
            DownloadTotalKnown = report.DownloadTotalKnown;
            DownloadReceived = report.DownloadReceived;
            DownloadTotal = report.DownloadTotal;
            WorldValidated = report.WorldValidated;
            GeometryTotalKnown = report.GeometryTotalKnown;
            GeometryCompleted = report.GeometryCompleted;
            GeometryTotal = report.GeometryTotal;
            RequiredAssetsReady = report.RequiredAssetsReady;
            RendererReady = report.RendererReady;
            ControlsReady = report.ControlsReady;
            Error = error;
        }

        public string Heading
        {
            get
            {
                switch (Phase)
                {
                    case SectorLoadingPhase.Downloading: return "RECEIVING SECTOR";
                    case SectorLoadingPhase.ValidatingWorld: return "VALIDATING WORLD";
                    case SectorLoadingPhase.BuildingGeometry: return "PREPARING GEOMETRY";
                    case SectorLoadingPhase.WaitingForAssets: return "WAITING FOR REQUIRED ASSETS";
                    case SectorLoadingPhase.WaitingForRenderer: return "WAITING FOR RENDERER";
                    case SectorLoadingPhase.WaitingForControls: return "WAITING FOR FLIGHT STATE";
                    case SectorLoadingPhase.Ready: return "SECTOR READY";
                    case SectorLoadingPhase.Failed: return "SECTOR UNAVAILABLE";
                    default: return "";
                }
            }
        }

        // No aggregate percentage: download and meshing have different units and unknown costs.
        // Even a fully received world may fail validation or lack required art/shaders.
        public string DownloadText => "World download: "
            + DownloadReceived.ToString(CultureInfo.InvariantCulture)
            + (DownloadTotalKnown ? " / " + DownloadTotal.ToString(CultureInfo.InvariantCulture) : "")
            + " wire integers" + (WorldValidated ? " · validated" : " · not yet validated");

        public string GeometryText => !WorldValidated
            ? "Geometry: waiting for validated world"
            : !GeometryTotalKnown ? "Geometry: waiting for measured work list"
            : "Geometry: " + GeometryCompleted.ToString(CultureInfo.InvariantCulture) + " / "
                + GeometryTotal.ToString(CultureInfo.InvariantCulture) + " initial jobs installed";
    }

    /// <summary>
    /// Presentation-only loading state. Never modifies Game.Playing, World.Ready, input or audio.
    /// Report replaces the previous measurements; the host must merge producer snapshots itself.
    /// No clocks, asynchronous work, reflection, or inferred completion. Main-thread use only.
    /// </summary>
    public sealed class SectorLoadingOverlay
    {
        public const int MaxErrorLength = 240;
        public const int MaxWorldIdLength = 128;
        SectorLoadingSnapshot snapshot;
        public SectorLoadingSnapshot Snapshot => snapshot;

        // Same epoch is deliberately idempotent: repeated world hooks must not clear a failure.
        // Clear is for sign-out; otherwise a new accepted match/socket generation resets failure.
        public bool Reset(int generation, string worldId)
        {
            if (generation < 0)
                throw new ArgumentOutOfRangeException(nameof(generation));
            if (string.IsNullOrEmpty(worldId) || worldId.Length > MaxWorldIdLength)
                throw new ArgumentException("A bounded world identity is required", nameof(worldId));
            if (snapshot.Phase != SectorLoadingPhase.Inactive)
            {
                if (generation < snapshot.Generation)
                    return false;
                if (generation == snapshot.Generation
                    && string.Equals(worldId, snapshot.WorldId, StringComparison.Ordinal))
                    return false;
            }
            var report = new SectorLoadingReport { Generation = generation, WorldId = worldId };
            snapshot = new SectorLoadingSnapshot(report, SectorLoadingPhase.Downloading, "");
            return true;
        }

        public void Clear() => snapshot = default;

        // False means stale/inactive/already-failed. A current-epoch malformed report is consumed
        // as a latched failure, not thrown into a rendering loop or clamped into apparent completion.
        public bool Report(SectorLoadingReport report)
        {
            if (snapshot.Phase == SectorLoadingPhase.Inactive
                || snapshot.Phase == SectorLoadingPhase.Failed
                || report.Generation != snapshot.Generation
                || !string.Equals(report.WorldId, snapshot.WorldId, StringComparison.Ordinal))
                return false;
            string error = SanitizeError(report.Error);
            if (error.Length != 0)
            {
                Fail(error);
                return true;
            }
            if (report.DownloadReceived < 0 || report.DownloadTotal < 0
                || report.GeometryCompleted < 0 || report.GeometryTotal < 0
                || (report.DownloadTotalKnown && report.DownloadReceived > report.DownloadTotal)
                || (report.GeometryTotalKnown && report.GeometryCompleted > report.GeometryTotal)
                || (report.WorldValidated && report.DownloadTotalKnown
                    && report.DownloadReceived != report.DownloadTotal))
            {
                Fail("Invalid sector loading measurements.");
                return true;
            }
            SectorLoadingPhase phase;
            if (!report.WorldValidated)
                phase = report.DownloadTotalKnown && report.DownloadReceived == report.DownloadTotal
                    ? SectorLoadingPhase.ValidatingWorld : SectorLoadingPhase.Downloading;
            else if (!report.GeometryTotalKnown || report.GeometryCompleted != report.GeometryTotal)
                phase = SectorLoadingPhase.BuildingGeometry;
            else if (!report.RequiredAssetsReady)
                phase = SectorLoadingPhase.WaitingForAssets;
            else if (!report.RendererReady)
                phase = SectorLoadingPhase.WaitingForRenderer;
            else if (!report.ControlsReady)
                phase = SectorLoadingPhase.WaitingForControls;
            else
                phase = SectorLoadingPhase.Ready;
            snapshot = new SectorLoadingSnapshot(report, phase, "");
            return true;
        }

        void Fail(string error)
        {
            // Keep only last accepted counters, not untrusted fields from the failing report.
            var report = new SectorLoadingReport
            {
                Generation = snapshot.Generation,
                WorldId = snapshot.WorldId,
                DownloadTotalKnown = snapshot.DownloadTotalKnown,
                DownloadReceived = snapshot.DownloadReceived,
                DownloadTotal = snapshot.DownloadTotal,
                WorldValidated = snapshot.WorldValidated,
                GeometryTotalKnown = snapshot.GeometryTotalKnown,
                GeometryCompleted = snapshot.GeometryCompleted,
                GeometryTotal = snapshot.GeometryTotal,
                RequiredAssetsReady = false,
                RendererReady = false,
                ControlsReady = false,
            };
            snapshot = new SectorLoadingSnapshot(report, SectorLoadingPhase.Failed, error);
        }

        // Bound displayed error text, remove markup/control/bidi characters, never split a pair.
        // Pass user-safe errors only: sanitization is NOT a credential/path redaction facility.
        public static string SanitizeError(string value)
        {
            if (string.IsNullOrEmpty(value))
                return "";
            var text = new StringBuilder(Math.Min(value.Length, MaxErrorLength));
            // Also bound scan work for a hostile all-control string, not just output allocation.
            int limit = Math.Min(value.Length, MaxErrorLength * 8);
            for (int i = 0; i < limit && text.Length < MaxErrorLength; i++)
            {
                char c = value[i];
                if (char.IsWhiteSpace(c))
                {
                    if (text.Length != 0 && text[text.Length - 1] != ' ')
                        text.Append(' ');
                    continue;
                }
                if (char.IsControl(c) || c == '<' || c == '>'
                    || char.GetUnicodeCategory(c) == UnicodeCategory.Format)
                    continue;
                if (char.IsHighSurrogate(c))
                {
                    if (i + 1 < limit && char.IsLowSurrogate(value[i + 1])
                        && text.Length + 2 <= MaxErrorLength)
                    {
                        text.Append(c);
                        text.Append(value[++i]);
                    }
                }
                else if (!char.IsLowSurrogate(c))
                    text.Append(c);
            }
            string result = text.ToString().Trim();
            // Nonempty error must not disappear just because all its characters were removed.
            return result.Length == 0 ? "Sector loading failed." : result;
        }

#if UNITY_5_3_OR_NEWER
        GUIStyle headingStyle, detailStyle;

        // Host draws this before its connection/menu UI, and skips it while station UI owns screen.
        // This has no OnGUI loop, buttons, key handling, or automatic input/focus changes.
        public void Draw(Rect area)
        {
            if (!snapshot.IsVisible)
                return;
            if (headingStyle == null)
            {
                headingStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 20, fontStyle = FontStyle.Bold, wordWrap = true, richText = false,
                };
                headingStyle.normal.textColor = new Color(.24f, .91f, .82f);
                detailStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 14, wordWrap = true, richText = false,
                };
                detailStyle.normal.textColor = new Color(.87f, .94f, .94f);
            }
            Color priorColor = GUI.color;
            try
            {
                GUI.color = new Color(.025f, .06f, .085f, .97f);
                GUI.DrawTexture(area, Texture2D.whiteTexture);
                GUI.color = Color.white;
                Rect content = new Rect(area.x + 16, area.y + 12, Math.Max(0, area.width - 32), 52);
                GUI.Label(content, snapshot.Heading, headingStyle);
                content.y += 54;
                if (snapshot.Phase == SectorLoadingPhase.Failed)
                {
                    content.height = Math.Max(0, area.height - 116);
                    GUI.Label(content, snapshot.Error, detailStyle);
                }
                else
                {
                    content.height = 44;
                    GUI.Label(content, snapshot.DownloadText, detailStyle);
                    content.y += 46;
                    GUI.Label(content, snapshot.GeometryText, detailStyle);
                }
                // Never show a flight binding before controls are ready. Keep connection recovery
                // separate from the loading panel so it remains accessible after a failure.
            }
            finally { GUI.color = priorColor; }
        }
#endif
    }
}
