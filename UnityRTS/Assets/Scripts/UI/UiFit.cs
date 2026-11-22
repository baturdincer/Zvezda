using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Zvezda
{
    /// <summary>One button of a command grid (train, research, build). `kind`/`id` tell the owner what it does.</summary>
    public struct CommandItem
    {
        public string title, cost, blockedBy;
        public int kind;
        public string id;
    }

    /// <summary>
    /// Text fitting for IMGUI. IMGUI neither measures nor shortens text by itself: a long label simply runs
    /// out of its box. Everything here measures first, then decides - wrap (and scroll), shrink the font,
    /// or cut with an ellipsis and keep the full text as a tooltip. Widths are GUI units, passed in by
    /// the caller (a panel knows its inner width), never read from the layout.
    /// </summary>
    public static class UiFit
    {
        public const int MinFont = 9;
        public const float ScrollBarWidth = 16f;

        static readonly GUIContent probe = new GUIContent();
        static readonly Dictionary<(GUIStyle, int), GUIStyle> sized = new Dictionary<(GUIStyle, int), GUIStyle>();
        static readonly Dictionary<(string, int, int, int), (string text, bool cut)> cuts = new Dictionary<(string, int, int, int), (string, bool)>();
        static readonly Dictionary<(string, int, int), int> shrink = new Dictionary<(string, int, int), int>();
        static readonly Dictionary<(string, int, int), string> safe = new Dictionary<(string, int, int), string>();
        static readonly Dictionary<(string, string, int, int, int), ButtonFit> buttons = new Dictionary<(string, string, int, int, int), ButtonFit>();

        class ButtonFit { public GUIStyle style; public string text, tip; public bool cut; }

        public static void ResetCaches()
        {
            sized.Clear(); cuts.Clear(); shrink.Clear(); safe.Clear(); buttons.Clear();
        }

        static void Cap<K, V>(Dictionary<K, V> d) { if (d.Count > 600) d.Clear(); }

        // ------------------------------------------------------------------ measuring ---------
        public static float TextWidth(string text, GUIStyle style) { probe.text = text; return style.CalcSize(probe).x; }

        /// <summary>Width a single-line button needs for `text`, never below `minWidth`.</summary>
        public static float ButtonWidth(string text, float minWidth, GUIStyle style = null)
        {
            style = style ?? UiTheme.Button;
            return Mathf.Max(minWidth, TextWidth(text, style) + style.padding.horizontal + 12f);
        }

        /// <summary>
        /// Height `text` needs at `width` (the outer width of the control). The padding is taken off before asking
        /// Unity: if CalcHeight already subtracts it the text is measured slightly narrower, so the result can
        /// only be too tall, never too short - a measurement that errs this way cannot make text overflow.
        /// </summary>
        public static float TextHeight(string text, GUIStyle style, float width)
        {
            probe.text = text;
            return style.CalcHeight(probe, Mathf.Max(8f, width - style.padding.horizontal));
        }

        /// <summary>The style with another font size (cached; the base style is not modified).</summary>
        public static GUIStyle Sized(GUIStyle style, int fontSize)
        {
            if (fontSize == style.fontSize) return style;
            var key = (style, fontSize);
            if (!sized.TryGetValue(key, out var s) || s == null) { Cap(sized); sized[key] = s = new GUIStyle(style) { fontSize = fontSize }; }
            return s;
        }

        /// <summary>Does `text` fit in `width` within `maxLines` lines? Non-wrapping styles must fit on one line.</summary>
        public static bool Fits(string text, GUIStyle style, float width, int maxLines)
        {
            if (!style.wordWrap) return TextWidth(text, style) + style.padding.horizontal <= width;
            return TextHeight(text, style, width) <= style.lineHeight * maxLines + style.padding.vertical + 0.5f;
        }

        /// <summary>Largest font (down to MinFont) at which the single-line text fits `width`; the style itself if none does.</summary>
        public static GUIStyle ShrinkToFit(string text, GUIStyle style, float width)
        {
            var key = (text, Mathf.RoundToInt(width), style.GetHashCode());
            if (!shrink.TryGetValue(key, out int size))
            {
                size = MinFont;
                for (int s = style.fontSize; s >= MinFont; s--)
                    if (TextWidth(text, Sized(style, s)) + style.padding.horizontal <= width) { size = s; break; }
                Cap(shrink); shrink[key] = size;
            }
            return Sized(style, size);
        }

        /// <summary>`text` cut with an ellipsis so that it fits `maxLines` lines of `width`; `cut` tells whether it was shortened.</summary>
        public static string Ellipsize(string text, GUIStyle style, float width, int maxLines, out bool cut)
        {
            cut = false;
            if (string.IsNullOrEmpty(text)) return "";
            var key = (text, Mathf.RoundToInt(width), maxLines, style.GetHashCode());
            if (cuts.TryGetValue(key, out var cached)) { cut = cached.cut; return cached.text; }
            string result = text;
            if (!Fits(text, style, width, maxLines))
            {
                int lo = 0, hi = text.Length;
                while (lo < hi)
                {
                    int mid = (lo + hi + 1) / 2;
                    if (Fits(text.Substring(0, mid).TrimEnd() + "…", style, width, maxLines)) lo = mid; else hi = mid - 1;
                }
                result = (lo > 0 ? text.Substring(0, lo).TrimEnd() : "") + "…";
                cut = true;
            }
            Cap(cuts); cuts[key] = (result, cut);
            return result;
        }

        /// <summary>IMGUI only wraps at spaces: a word wider than the box is split with line breaks so it cannot run out.</summary>
        public static string Safe(string text, GUIStyle style, float width)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var key = (text, Mathf.RoundToInt(width), style.GetHashCode());
            if (safe.TryGetValue(key, out var cached)) return cached;
            float inner = width - style.padding.horizontal - 2f;
            string result = text;
            if (inner >= 24f)
            {
                var sb = new StringBuilder(text.Length + 8);
                int i = 0;
                while (i < text.Length)
                {
                    int j = i; while (j < text.Length && !char.IsWhiteSpace(text[j])) j++;
                    if (j > i) AppendWord(sb, text.Substring(i, j - i), style, inner);
                    int k = j; while (k < text.Length && char.IsWhiteSpace(text[k])) k++;
                    if (k > j) sb.Append(text, j, k - j);
                    i = k;
                }
                result = sb.ToString();
            }
            Cap(safe); safe[key] = result;
            return result;
        }

        static void AppendWord(StringBuilder sb, string word, GUIStyle style, float inner)
        {
            float w = TextWidth(word, style);
            if (w <= inner) { sb.Append(word); return; }
            int perLine = Mathf.Max(3, Mathf.FloorToInt(word.Length * inner / w * 0.92f));
            for (int p = 0; p < word.Length; p += perLine)
            {
                if (p > 0) sb.Append('\n');
                sb.Append(word, p, Mathf.Min(perLine, word.Length - p));
            }
        }

        // ------------------------------------------------------------------ labels ------------
        /// <summary>A label that never exceeds `maxLines`: longer text is cut with an ellipsis and the full text becomes the tooltip.</summary>
        public static void Label(string text, GUIStyle style, float width, int maxLines = 1)
        {
            string shown = Ellipsize(text, style, width, maxLines, out bool cut);
            GUILayout.Label(new GUIContent(shown, cut ? text : null), style, GUILayout.Width(width));
            if (cut) UiOverflow.Truncated(text);
        }

        public static void LabelColored(string text, Color color, GUIStyle style, float width, int maxLines = 1)
        {
            var old = GUI.contentColor; GUI.contentColor = color; Label(text, style, width, maxLines); GUI.contentColor = old;
        }

        /// <summary>A wrapping label of unlimited height (for use inside a scroll view): overlong words are broken.</summary>
        public static void Text(string text, GUIStyle style, float width)
        {
            GUILayout.Label(Safe(text, style, width), style, GUILayout.Width(width));
        }

        public static void TextColored(string text, Color color, GUIStyle style, float width)
        {
            var old = GUI.contentColor; GUI.contentColor = color; Text(text, style, width); GUI.contentColor = old;
        }

        // ------------------------------------------------------------------ buttons -----------
        /// <summary>
        /// A button whose text always fits: the font shrinks (down to 9), then the subtitle and finally the
        /// title are cut with an ellipsis; a cut button shows its full text as a tooltip. `subtitle` goes on
        /// a second line (cost, or the reason the button is disabled).
        /// </summary>
        public static bool Button(string title, string subtitle, float width, float height, GUIStyle baseStyle = null)
        {
            baseStyle = baseStyle ?? UiTheme.Button;
            title = title ?? ""; subtitle = subtitle ?? "";
            var key = (title, subtitle, Mathf.RoundToInt(width), Mathf.RoundToInt(height), baseStyle.GetHashCode());
            if (!buttons.TryGetValue(key, out var fit))
            {
                fit = Fit(title, subtitle, width, height, baseStyle);
                Cap(buttons); buttons[key] = fit;
            }
            bool clicked = GUILayout.Button(new GUIContent(fit.text, fit.cut ? fit.tip : null), fit.style,
                GUILayout.Width(width), GUILayout.Height(height));
            if (fit.cut) UiOverflow.Truncated(fit.tip);
            return clicked;
        }

        static ButtonFit Fit(string title, string subtitle, float width, float height, GUIStyle baseStyle)
        {
            bool hasSub = subtitle.Length > 0;
            string full = hasSub ? title + "\n" + subtitle : title;
            string tip = hasSub ? title + "\n" + subtitle : title;
            float inner = width - baseStyle.padding.horizontal - 2f;
            for (int size = baseStyle.fontSize; size >= MinFont; size--)
            {
                var s = Sized(baseStyle, size);
                bool titleOk = !hasSub || TextWidth(title, s) <= inner;
                if (titleOk && TextHeight(full, s, width) <= height)
                    return new ButtonFit { style = s, text = full, tip = tip, cut = false };
            }
            var m = Sized(baseStyle, MinFont);
            int lines = Mathf.Max(1, Mathf.FloorToInt((height - m.padding.vertical) / Mathf.Max(1f, m.lineHeight)));
            bool cut1 = false, cut2 = false;
            string text;
            if (hasSub)
            {
                string t = Ellipsize(title, m, width, 1, out cut1);
                string sub = Ellipsize(subtitle, m, width, Mathf.Max(1, lines - 1), out cut2);
                text = t + "\n" + sub;
            }
            else text = Ellipsize(title, m, width, lines, out cut1);
            return new ButtonFit { style = m, text = text, tip = tip, cut = cut1 || cut2 };
        }

        // ------------------------------------------------------------------ layout helpers ----
        public static int Columns(float avail, float minItem, float gap) => UiMath.Columns(avail, minItem, gap);
        public static float ItemWidth(float avail, int columns, float gap) => UiMath.ItemWidth(avail, columns, gap);

        /// <summary>Rows of equally spaced items that wrap when the next one no longer fits `avail`.</summary>
        public struct Flow
        {
            float avail, used, gap;

            public static Flow Begin(float avail, float gap = 4f)
            {
                GUILayout.BeginHorizontal();
                return new Flow { avail = avail, gap = gap, used = 0f };
            }

            /// <summary>Call before drawing an item of width `itemWidth`.</summary>
            public void Next(float itemWidth)
            {
                float needed = used > 0f ? used + gap + itemWidth : itemWidth;
                if (used > 0f && needed > avail + 0.5f)
                {
                    GUILayout.EndHorizontal();
                    GUILayout.Space(gap);
                    GUILayout.BeginHorizontal();
                    used = itemWidth;
                }
                else used = needed;
            }

            public void End() { GUILayout.EndHorizontal(); }
        }

        /// <summary>A scroll view with a themed vertical bar and no horizontal bar. height &lt;= 0 fills the remaining space.</summary>
        public static Vector2 BeginScroll(Vector2 position, float height)
        {
            return GUILayout.BeginScrollView(position, false, false, GUIStyle.none, UiTheme.ScrollBar,
                height > 0f ? GUILayout.Height(height) : GUILayout.ExpandHeight(true));
        }

        public static void EndScroll() { GUILayout.EndScrollView(); }

        // ------------------------------------------------------------------ tooltip -----------
        /// <summary>Draws GUI.tooltip (the full text of cut labels and buttons) near the mouse. Call last in OnGUI, inside UiScale.Begin().</summary>
        public static void DrawTooltip()
        {
            string tip = GUI.tooltip;
            if (string.IsNullOrEmpty(tip) || Event.current.type != EventType.Repaint) return;
            float w = Mathf.Min(380f, UiScale.W - 16f);
            string text = Safe(tip, UiTheme.Tip, w);
            float h = TextHeight(text, UiTheme.Tip, w);
            Vector2 m = UiScale.PixelToGui(new Vector2(Input.mousePosition.x, Input.mousePosition.y));
            var r = new Rect(Mathf.Clamp(m.x + 14f, 4f, UiScale.W - w - 4f), Mathf.Clamp(m.y + 18f, 4f, UiScale.H - h - 4f), w, h);
            UiTheme.Fill(new Rect(r.x - 1, r.y - 1, r.width + 2, r.height + 2), UiTheme.Gold);
            UiTheme.Fill(r, new Color(0.05f, 0.05f, 0.06f, 0.98f));
            GUI.Label(r, text, UiTheme.Tip);
        }
    }
}
