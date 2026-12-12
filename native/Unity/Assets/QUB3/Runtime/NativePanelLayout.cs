using System;

namespace Qub3.UnityClient
{
    // Pure IMGUI panel geometry. Browser's narrow menu scrolls; do not scale HUD,
    // world labels, source notices, risk prompts or the docked StationUI with it.
    public static class NativePanelLayout
    {
        public readonly struct Bounds
        {
            public readonly float X, Y, Width, Height;

            public Bounds(float x, float y, float width, float height)
            {
                X = x;
                Y = y;
                Width = width;
                Height = height;
            }

            public Bounds Inset(float left, float top, float right, float bottom) =>
                new Bounds(X + left, Y + top, Math.Max(0, Width - left - right),
                    Math.Max(0, Height - top - bottom));
        }

        // Keep the old vertically biased panel position if the original outer box
        // fits; at short viewports keep its existing padding and scroll the content.
        static Bounds Fit(float screenWidth, float screenHeight, float width, float height,
            float verticalBias)
        {
            float x = (screenWidth - width) * .5f;
            float y = (screenHeight - height) * .5f + verticalBias;
            if (x >= 0 && y >= 0 && x + width <= screenWidth && y + height <= screenHeight)
                return new Bounds(x, y, width, height);
            float w = Math.Min(width, Math.Max(0, screenWidth - 20));
            float h = Math.Min(height, Math.Max(0, screenHeight - 20));
            return new Bounds((screenWidth - w) * .5f,
                Math.Max(10, Math.Min((screenHeight - h) * .5f + verticalBias,
                    screenHeight - h - 10)), w, h);
        }

        public static Bounds Account(float screenWidth, float screenHeight) =>
            Fit(screenWidth, screenHeight, 530, 610, -10);

        public static Bounds Menu(float screenWidth, float screenHeight) =>
            Fit(screenWidth, screenHeight, 480, 500, -15);

        // The original settings box already scrolls, and fits from 640x360 up.
        public static Bounds Settings(float screenWidth, float screenHeight) =>
            new Bounds(Math.Max(10, screenWidth * .5f - 260), 20,
                Math.Min(520, Math.Max(0, screenWidth - 20)),
                Math.Max(0, screenHeight - 40));

        // A pointer wheel may deliberately move the selected row out of view.
        // Follow only a new keyboard/pad navigation request, not every repaint.
        public static float MenuScroll(float scroll, float top, float bottom, float viewportHeight,
            bool followSelection) => followSelection
                ? KeepVisible(scroll, top, bottom, viewportHeight) : scroll;

        // Unity's measured scroll rows are content coordinates. Only move on a
        // measured row, preserving pointer/wheel scroll when selection is visible.
        public static float KeepVisible(float scroll, float top, float bottom, float viewportHeight)
        {
            if (viewportHeight <= 0 || bottom < top)
                return scroll;
            if (top < scroll)
                return Math.Max(0, top);
            if (bottom > scroll + viewportHeight)
                return Math.Max(0, bottom - viewportHeight);
            return scroll;
        }
    }
}
