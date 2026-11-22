using System;

namespace Zvezda
{
    /// <summary>
    /// The arithmetic behind the UI scaling and layout, free of any Unity type so that it can be
    /// unit-tested outside Unity (tools/uitests). UiScale, UiFit and GameUI call into it.
    /// </summary>
    public static class UiMath
    {
        public const float RefW = 1280f, RefH = 720f, MinFactor = 0.8f, MaxFactor = 2.5f;

        public static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;

        /// <summary>Reference scale for a (virtual) resolution: the limiting axis against 1280x720, clamped to 0.8 .. 2.5.</summary>
        public static float Factor(float width, float height) =>
            Clamp(Math.Min(width / RefW, height / RefH), MinFactor, MaxFactor);

        /// <summary>
        /// How much a virtual screen is shrunk to fit the real one (1 when there is no virtual screen).
        /// Only the F9 stress test uses a virtual screen, to preview other resolutions inside one window.
        /// </summary>
        public static float FitToReal(float realW, float realH, float virtualW, float virtualH) =>
            virtualW > 0f && virtualH > 0f ? Math.Min(realW / virtualW, realH / virtualH) : 1f;

        /// <summary>Real pixels per GUI unit.</summary>
        public static float PixelsPerUnit(float factor, float fitToReal) => factor * fitToReal;

        /// <summary>Converts a point with a bottom-left origin (Input.mousePosition, WorldToScreenPoint) to GUI space (top-left origin).</summary>
        public static void PixelToGui(float px, float py, float screenHeight, float pixelsPerUnit, out float gx, out float gy)
        {
            gx = px / pixelsPerUnit;
            gy = (screenHeight - py) / pixelsPerUnit;
        }

        /// <summary>Number of equal columns of at least `minItem` that fit into `avail`.</summary>
        public static int Columns(float avail, float minItem, float gap) =>
            Math.Max(1, (int)Math.Floor((avail + gap) / (minItem + gap)));

        public static float ItemWidth(float avail, int columns, float gap) => (avail - gap * (columns - 1)) / columns;

        /// <summary>
        /// Greedy wrapping: returns the row of every item. The first row has its own capacity (the top
        /// bar shares it with the right-hand cluster); an item wider than a whole row sits alone.
        /// </summary>
        public static int[] AssignRows(float[] widths, float gap, float firstRowCapacity, float otherRowCapacity)
        {
            var rows = new int[widths.Length];
            int row = 0; float used = 0f;
            for (int i = 0; i < widths.Length; i++)
            {
                float capacity = row == 0 ? firstRowCapacity : otherRowCapacity;
                float needed = used > 0f ? used + gap + widths[i] : widths[i];
                if (used > 0f && needed > capacity + 0.5f) { row++; used = widths[i]; }
                else used = needed;
                rows[i] = row;
            }
            return rows;
        }

        public static int RowCount(int[] rows) => rows.Length == 0 ? 1 : rows[rows.Length - 1] + 1;
    }
}
