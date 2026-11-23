using UnityEngine;

namespace Zvezda
{
    /// <summary>IMGUI styling: concrete-grey panels, red header bands, cream stencil text.</summary>
    public static class UiTheme
    {
        public static readonly Color Cream = new Color(0.94f, 0.89f, 0.76f);
        public static readonly Color Red = new Color(0.70f, 0.08f, 0.06f);
        /// <summary>The colour of header bands, the top bar rule and selection frames: the player's bloc (SetBand), red until known.</summary>
        public static Color Band = Red;
        static Color appliedBand;
        public static readonly Color Gold = new Color(0.95f, 0.77f, 0.25f);
        public static readonly Color Good = new Color(0.45f, 0.85f, 0.45f);
        public static readonly Color Bad = new Color(1f, 0.42f, 0.36f);
        public static readonly Color Dim = new Color(0.66f, 0.64f, 0.58f);

        // Single-line styles (no word wrap) are for rectangles measured by hand; the wrapping ones
        // (Small, Wrap, Mono, CenterWrap, Indent, Toggle, Button) are for GUILayout with an explicit width.
        public static GUIStyle Panel, Header, Title, Label, Small, Button, Field, Wrap, Mono, Center,
            Chip, ChipSmall, Toggle, MonoLine, CenterWrap, Indent, Tip, Hint, ScrollBar;
        public static Texture2D White;
        static bool built;

        static Texture2D Solid(Color c)
        {
            var t = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            t.SetPixel(0, 0, c); t.Apply();
            return t;
        }

        /// <summary>Must be called from OnGUI (GUI.skin is only available there).</summary>
        public static void Ensure()
        {
            if (built && Panel != null && Panel.normal.background != null) return;
            built = true;
            UiFit.ResetCaches();
            White = Solid(Color.white);
            Panel = new GUIStyle(GUI.skin.box) { padding = new RectOffset(8, 8, 8, 8) };
            Panel.normal.background = Solid(new Color(0.09f, 0.09f, 0.10f, 0.93f));

            Header = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(8, 8, 3, 3), clipping = TextClipping.Clip };
            Header.normal.background = Solid(Band); Header.normal.textColor = Cream;

            Title = new GUIStyle(GUI.skin.label) { fontSize = 46, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            Title.normal.textColor = Cream;

            Label = new GUIStyle(GUI.skin.label) { fontSize = 13 }; Label.normal.textColor = Cream;
            Small = new GUIStyle(Label) { fontSize = 11, wordWrap = true }; Small.normal.textColor = Dim;
            Wrap = new GUIStyle(Label) { wordWrap = true };
            Mono = new GUIStyle(Small) { wordWrap = true }; Mono.normal.textColor = new Color(0.75f, 0.85f, 0.75f);
            MonoLine = new GUIStyle(Mono) { wordWrap = false, clipping = TextClipping.Clip };
            Center = new GUIStyle(Label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = 15 };
            CenterWrap = new GUIStyle(Center) { wordWrap = true };
            Hint = new GUIStyle(Small) { alignment = TextAnchor.MiddleCenter };
            Chip = new GUIStyle(Label) { alignment = TextAnchor.MiddleLeft, wordWrap = false, clipping = TextClipping.Clip };
            Indent = new GUIStyle(Small) { wordWrap = true, padding = new RectOffset(16, 0, 0, 0) };

            Button = new GUIStyle(GUI.skin.button) { fontSize = 12, fontStyle = FontStyle.Bold, wordWrap = true, margin = new RectOffset(2, 2, 2, 2) };
            Button.normal.background = Solid(new Color(0.24f, 0.24f, 0.25f)); Button.normal.textColor = Cream;
            Button.hover.background = Solid(new Color(0.42f, 0.10f, 0.08f)); Button.hover.textColor = Color.white;
            Button.active.background = Solid(Band); Button.active.textColor = Color.white;
            ChipSmall = new GUIStyle(Chip) { fontSize = 11 };

            Field = new GUIStyle(GUI.skin.textField) { fontSize = 13, wordWrap = true, padding = new RectOffset(6, 6, 5, 5) };
            Field.normal.background = Solid(new Color(0.16f, 0.16f, 0.17f)); Field.normal.textColor = Cream;
            Field.focused.background = Solid(new Color(0.2f, 0.2f, 0.22f)); Field.focused.textColor = Color.white;

            // A real check box (the old code gave toggles a label style, so the checked state was invisible).
            Toggle = new GUIStyle(GUI.skin.toggle) { fontSize = 11, wordWrap = true, padding = new RectOffset(20, 0, 2, 2) };
            foreach (var st in new[] { Toggle.normal, Toggle.hover, Toggle.active, Toggle.focused, Toggle.onNormal, Toggle.onHover, Toggle.onActive, Toggle.onFocused })
                st.textColor = Cream;

            Tip = new GUIStyle(Label) { fontSize = 12, wordWrap = true, padding = new RectOffset(6, 6, 4, 4) };

            // Dark scroll bars in the theme colours (the skin is only used by this project's OnGUI code).
            var bar = GUI.skin.verticalScrollbar; var thumb = GUI.skin.verticalScrollbarThumb;
            bar.normal.background = Solid(new Color(0.12f, 0.12f, 0.13f)); bar.border = new RectOffset();
            thumb.normal.background = Solid(new Color(0.50f, 0.13f, 0.10f)); thumb.hover.background = Solid(Band); thumb.active.background = Solid(Band);
            thumb.border = new RectOffset();
            ScrollBar = bar;
            appliedBand = Band;
            UiFit.Calibrate();
        }

        /// <summary>Re-colours the bloc-themed parts of the theme (header band, pressed buttons, scroll thumbs). Cheap when unchanged.</summary>
        public static void SetBand(Color c)
        {
            Band = c;
            if (!built || Header == null || appliedBand == c) return;
            appliedBand = c;
            var tex = Solid(c);
            Header.normal.background = tex;
            Button.active.background = tex;
            var thumb = GUI.skin.verticalScrollbarThumb;
            thumb.hover.background = tex; thumb.active.background = tex;
        }

        public static void Fill(Rect r, Color c)
        {
            var old = GUI.color; GUI.color = c; GUI.DrawTexture(r, White); GUI.color = old;
        }

        /// <summary>Hollow rectangle, `thickness` units wide, drawn inside the rectangle.</summary>
        public static void Frame(Rect r, Color c, float thickness = 1f)
        {
            Fill(new Rect(r.x, r.y, r.width, thickness), c);
            Fill(new Rect(r.x, r.yMax - thickness, r.width, thickness), c);
            Fill(new Rect(r.x, r.y, thickness, r.height), c);
            Fill(new Rect(r.xMax - thickness, r.y, thickness, r.height), c);
        }

        public static void Colored(string text, Color c, GUIStyle style, params GUILayoutOption[] options)
        {
            var old = GUI.contentColor; GUI.contentColor = c; GUILayout.Label(text, style, options); GUI.contentColor = old;
        }
    }
}
