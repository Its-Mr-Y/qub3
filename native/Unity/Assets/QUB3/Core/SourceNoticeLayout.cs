#nullable enable
using System;
using System.Text;

namespace Qub3.Native.NoticeAssist
{
    public readonly struct NoticeBox
    {
        public double X { get; }
        public double Y { get; }
        public double Width { get; }
        public double Height { get; }
        public NoticeBox(double x, double y, double width, double height)
        { X = x; Y = y; Width = width; Height = height; }
    }
    // Geometry intent from original CSS, NOT a browser font/line-box layout engine.
    // External heights must come from the real target text measurer. Bounded viewport
    // width >=40 CSS-equivalent units avoids sub-padding border-box minimum ambiguity.
    public readonly struct SourceNoticeLayout
    {
        public NoticeBox CenterBig { get; }
        public NoticeBox CenterSmall { get; }
        public NoticeBox BigOuter { get; }
        public NoticeBox BigInner { get; }
        public static double BigWidth(double width)
        { Width(width); return Math.Min(800, .92 * width); }
        public static double BigContentWidth(double width) => BigWidth(width) - 36;
        public SourceNoticeLayout(double width, double height, double centerBigHeight,
            double centerSmallHeight, double bigTextHeight)
        {
            Width(width); Nonnegative(height, nameof(height));
            Nonnegative(centerBigHeight, nameof(centerBigHeight));
            Nonnegative(centerSmallHeight, nameof(centerSmallHeight));
            Nonnegative(bigTextHeight, nameof(bigTextHeight));
            double bw = BigWidth(width), bh = bigTextHeight + 36;
            Nonnegative(bh, "computed big height");
            CenterBig = new NoticeBox(0, .30 * height, width, centerBigHeight);
            double sy = CenterBig.Y + centerBigHeight; Nonnegative(sy, "computed small top");
            CenterSmall = new NoticeBox(0, sy, width, centerSmallHeight);
            BigOuter = new NoticeBox((width - bw) / 2, (height - bh) / 2, bw, bh);
            BigInner = new NoticeBox(BigOuter.X + 18, BigOuter.Y + 18, bw - 36, bigTextHeight);
        }
        // CSS white-space:normal ASCII segment-space collapse for plain text. Not a
        // Unicode line-break/shaping/bidi engine. DOM/source-state keeps original text.
        public static string CollapseCssSpaces(string text)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            var b = new StringBuilder(); bool pending = false;
            foreach (char c in text)
            {
                if (c == ' ' || c == '\t' || c == '\r' || c == '\n' || c == '\f')
                { pending = b.Length > 0; continue; }
                if (pending) b.Append(' ');
                b.Append(c); pending = false;
            }
            return b.ToString();
        }
        static void Width(double x)
        {
            Nonnegative(x, "viewport width");
            if (x < 40) throw new ArgumentOutOfRangeException(nameof(x), "Viewport width must be >=40.");
        }
        static void Nonnegative(double x, string name)
        {
            if (double.IsNaN(x) || double.IsInfinity(x) || x < 0)
                throw new ArgumentOutOfRangeException(name);
        }
    }
}
