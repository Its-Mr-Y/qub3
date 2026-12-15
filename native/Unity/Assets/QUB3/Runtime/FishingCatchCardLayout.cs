using System;

namespace Qub3.UnityClient
{
    // Viewport-only coordinates for native IMGUI. Reserve the bottom action row;
    // the card scrolls its source text rather than clipping it into Tag/Keep.
    public static class FishingCatchCardLayout
    {
        public struct Box
        {
            public readonly double X, Y, Width, Height;
            public Box(double x, double y, double width, double height)
            { X = x; Y = y; Width = width; Height = height; }
            public double Right => X + Width;
            public double Bottom => Y + Height;
        }
        public static double ContentWidth(Box card) => card.Width - 40; // 16px padding + vertical scrollbar
        public static bool TryFor(int width, int height, out Box card, out Box tag, out Box keep, out Box mark)
        {
            card = tag = keep = mark = default;
            if (width < 180 || height < 120) return false; // never draw over an unusable viewport
            double buttonWidth = Math.Min(155, (width - 24) / 2.0);
            double buttonHeight = width < 260 ? 60 : 44;
            double buttonY = height - buttonHeight - 10;
            double x = (width - (buttonWidth * 2 + 8)) / 2;
            tag = new Box(x, buttonY, buttonWidth, buttonHeight);
            keep = new Box(x + buttonWidth + 8, buttonY, buttonWidth, buttonHeight);
            mark = new Box((width - Math.Min(188, width - 20)) / 2.0,
                buttonY, Math.Min(188, width - 20), buttonHeight);
            double top = width <= 600 ? Math.Min(80, height * .2) : Math.Min(120, height * .2);
            double cardWidth = Math.Min(340, width - 20);
            double cardX = width - (width <= 600 ? 10 : 20) - cardWidth;
            // 8px gap above buttons; scroll contents instead of overlapping them.
            card = new Box(cardX, top, cardWidth, Math.Min(266, height - top - buttonHeight - 18));
            return card.Height >= 48 && card.X >= 0;
        }
    }
}
