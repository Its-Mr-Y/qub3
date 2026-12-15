#nullable enable
using System;
using Qub3.Native.NoticeAssist;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Caller-owned, read-only IMGUI overlay; NativeApp owns frame/visibility admission.
    // No Update/global clock, input, wire, Game/World mutation, timers in Draw,
    // texture/font ownership or controls.
    // Call AFTER existing HUD draw for big-note overlay ordering, with known source
    // hud.on visibility plus current native readiness/overlay policy. Never infer from text.
    public sealed class ProposedSourceNoticeView
    {
        readonly ScopedSourceNotices notices;
        GUIStyle? big, small, warning;
        int themeRevision = -1;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        public bool DiagnosticCenterLabelSubmitted { get; private set; }
#endif
        public ProposedSourceNoticeView(ScopedSourceNotices currentNotices)
        { notices = currentNotices ?? throw new ArgumentNullException(nameof(currentNotices)); }

        public void DrawKnown(bool sourceHudOn, float viewportWidth, float viewportHeight)
        {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            DiagnosticCenterLabelSubmitted = false;
#endif
            if (!notices.TrySnapshot(out var snapshot)) return;
            if (!sourceHudOn || Event.current == null || Event.current.type != EventType.Repaint) return;
            if (float.IsNaN(viewportWidth) || float.IsInfinity(viewportWidth) || viewportWidth < 40 ||
                float.IsNaN(viewportHeight) || float.IsInfinity(viewportHeight) || viewportHeight < 0)
                throw new ArgumentOutOfRangeException(nameof(viewportWidth));
            EnsureStyles();
            // Notice sizes are CSS px (browser #bignote), so lay out in canvas units = raw px / HudScale.
            // The caller passes raw Screen dimensions; this view applies the scale once, here.
            float s = NativeHUD.HudScale;
            float cwPx = viewportWidth / s, chPx = viewportHeight / s;
            string cb = SourceNoticeLayout.CollapseCssSpaces(snapshot!.CenterBig);
            string cs = SourceNoticeLayout.CollapseCssSpaces(snapshot.CenterSmall);
            string bn = SourceNoticeLayout.CollapseCssSpaces(snapshot.BigText);
            GUIStyle cbStyle = NativeFonts.ForText(big!, cb);
            GUIStyle csStyle = NativeFonts.ForText(small!, cs);
            GUIStyle bnStyle = NativeFonts.ForText(warning!, bn);
            float cbh = cb.Length == 0 ? 0 : cbStyle.CalcHeight(new GUIContent(cb), cwPx);
            float csh = snapshot.CenterHasSmall ? csStyle.CalcHeight(new GUIContent(cs), cwPx) : 0;
            float bnh = bnStyle.CalcHeight(new GUIContent(bn), (float)SourceNoticeLayout.BigContentWidth(cwPx));
            var layout = new SourceNoticeLayout(cwPx, chPx, cbh, csh, bnh);
            Matrix4x4 oldMatrix = GUI.matrix; Color oldColor = GUI.color;
            Color oldContent = GUI.contentColor, oldBackground = GUI.backgroundColor; bool oldEnabled = GUI.enabled;
            try
            {
                // Logical viewport is explicit; do not inherit caller transforms/tint.
                GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f)); GUI.color = Color.white;
                GUI.contentColor = Color.white; GUI.backgroundColor = Color.white; GUI.enabled = true;
                if (cb.Length != 0)
                {
                    GUI.Label(Rect(layout.CenterBig), cb, cbStyle);
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                    // Submitted on Repaint; this does not prove that pixels reached the screen.
                    DiagnosticCenterLabelSubmitted = true;
#endif
                }
                if (snapshot.CenterHasSmall) GUI.Label(Rect(layout.CenterSmall), cs, csStyle);
                // :empty is raw DOM emptiness, not whitespace-trimmed emptiness.
                if (snapshot.BigText.Length != 0)
                {
                    var r = layout.BigOuter;
                    Fill(new NoticeBox(r.X, r.Y, r.Width, r.Height), NativeUiTheme.WithAlpha(NativeUiTheme.Surface, .92f));
                    Color border = NativeUiTheme.Gold;
                    Fill(new NoticeBox(r.X,r.Y,r.Width,2),border);
                    Fill(new NoticeBox(r.X,r.Y+r.Height-2,r.Width,2),border);
                    Fill(new NoticeBox(r.X,r.Y,2,r.Height),border);
                    Fill(new NoticeBox(r.X+r.Width-2,r.Y,2,r.Height),border);
                    GUI.Label(Rect(layout.BigInner), bn, bnStyle);
                }
            }
            finally { GUI.matrix = oldMatrix; GUI.color = oldColor;
                GUI.contentColor = oldContent; GUI.backgroundColor = oldBackground; GUI.enabled = oldEnabled; }
        }
        static Rect Rect(NoticeBox r) => new Rect((float)r.X,(float)r.Y,(float)r.Width,(float)r.Height);
        static void Fill(NoticeBox r, Color color)
        { GUI.color = color; GUI.DrawTexture(Rect(r), Texture2D.whiteTexture); GUI.color = Color.white; }
        void EnsureStyles()
        {
            if (big != null && themeRevision == NativeUiTheme.Revision) return;
            themeRevision = NativeUiTheme.Revision;
            big = Style(40, NativeFonts.Face.OxaniumExtraBold, NativeUiTheme.Ink);
            small = Style(16, NativeFonts.Face.ChakraSemiBold, NativeUiTheme.InkDim);
            warning = Style(34, NativeFonts.Face.OxaniumExtraBold, NativeUiTheme.Ink);
        }
        static GUIStyle Style(int size, NativeFonts.Face face, Color color)
        {
            var s = new GUIStyle(GUI.skin.label) { fontSize=size, alignment=TextAnchor.UpperCenter,
                richText=false, wordWrap=true, padding=new RectOffset(), margin=new RectOffset(),
                border=new RectOffset(), fixedWidth=0, fixedHeight=0, clipping=TextClipping.Overflow };
            s.normal.textColor = color;
            return NativeFonts.Apply(s,face);
        }
    }
}
