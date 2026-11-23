using UnityEngine;

namespace Zvezda
{
    /// <summary>
    /// Draws a bloc's emblem from plain rectangles (factions.json "emblem"): no font glyph and no texture are needed, so
    /// it looks the same on every machine. Placeholder art until the blocs get their own.
    /// </summary>
    public static class UiEmblem
    {
        public static void Draw(Rect r, string emblem, Color color)
        {
            var dark = new Color(color.r * 0.35f, color.g * 0.35f, color.b * 0.35f, 1f);
            UiTheme.Fill(r, dark);                                       // a dark plate behind every emblem
            float m = Mathf.Max(2f, r.width * 0.14f);
            var inner = new Rect(r.x + m, r.y + m, r.width - 2f * m, r.height - 2f * m);
            switch (emblem)
            {
                case "star":                                              // two squares, one turned by 45 degrees: an eight-point star
                {
                    var old = GUI.matrix;
                    float s = inner.width * 0.72f;
                    var sq = new Rect(inner.center.x - s / 2f, inner.center.y - s / 2f, s, s);
                    UiTheme.Fill(sq, color);
                    GUIUtility.RotateAroundPivot(45f, inner.center);
                    UiTheme.Fill(sq, color);
                    GUI.matrix = old;
                    break;
                }
                case "diamond":
                {
                    var old = GUI.matrix;
                    float s = inner.width * 0.7f;
                    GUIUtility.RotateAroundPivot(45f, inner.center);
                    UiTheme.Fill(new Rect(inner.center.x - s / 2f, inner.center.y - s / 2f, s, s), color);
                    GUI.matrix = old;
                    break;
                }
                case "bars":                                              // three upright bars
                {
                    float w = inner.width / 5f;
                    for (int i = 0; i < 3; i++) UiTheme.Fill(new Rect(inner.x + w * (2 * i), inner.y, w, inner.height), color);
                    break;
                }
                default:                                                  // "stripes": three horizontal bars with a corner block, like a flag
                {
                    float h = inner.height / 5f;
                    for (int i = 0; i < 3; i++) UiTheme.Fill(new Rect(inner.x, inner.y + h * (2 * i), inner.width, h), color);
                    UiTheme.Fill(new Rect(inner.x, inner.y, inner.width * 0.4f, inner.height * 0.6f), new Color(0.95f, 0.95f, 0.95f));
                    break;
                }
            }
        }
    }
}
