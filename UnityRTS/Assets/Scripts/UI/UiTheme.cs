using UnityEngine;

namespace Zvezda
{
    /// <summary>IMGUI styling: concrete-grey panels, red header bands, cream stencil text.</summary>
    public static class UiTheme
    {
        public static readonly Color Cream = new Color(0.94f, 0.89f, 0.76f);
        public static readonly Color Red = new Color(0.70f, 0.08f, 0.06f);
        public static readonly Color Gold = new Color(0.95f, 0.77f, 0.25f);
        public static readonly Color Good = new Color(0.45f, 0.85f, 0.45f);
        public static readonly Color Bad = new Color(1f, 0.42f, 0.36f);
        public static readonly Color Dim = new Color(0.66f, 0.64f, 0.58f);

        public static GUIStyle Panel, Header, Title, Label, Small, Button, Field, Wrap, Mono, Center;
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
            White = Solid(Color.white);
            Panel = new GUIStyle(GUI.skin.box) { padding = new RectOffset(8, 8, 8, 8) };
            Panel.normal.background = Solid(new Color(0.09f, 0.09f, 0.10f, 0.93f));

            Header = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(8, 8, 3, 3) };
            Header.normal.background = Solid(Red); Header.normal.textColor = Cream;

            Title = new GUIStyle(GUI.skin.label) { fontSize = 46, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            Title.normal.textColor = Cream;

            Label = new GUIStyle(GUI.skin.label) { fontSize = 13 }; Label.normal.textColor = Cream;
            Small = new GUIStyle(Label) { fontSize = 11 }; Small.normal.textColor = Dim;
            Wrap = new GUIStyle(Label) { wordWrap = true };
            Mono = new GUIStyle(Small) { wordWrap = true }; Mono.normal.textColor = new Color(0.75f, 0.85f, 0.75f);
            Center = new GUIStyle(Label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = 15 };

            Button = new GUIStyle(GUI.skin.button) { fontSize = 12, fontStyle = FontStyle.Bold, wordWrap = true };
            Button.normal.background = Solid(new Color(0.24f, 0.24f, 0.25f)); Button.normal.textColor = Cream;
            Button.hover.background = Solid(new Color(0.42f, 0.10f, 0.08f)); Button.hover.textColor = Color.white;
            Button.active.background = Solid(Red); Button.active.textColor = Color.white;

            Field = new GUIStyle(GUI.skin.textField) { fontSize = 13, wordWrap = true, padding = new RectOffset(6, 6, 5, 5) };
            Field.normal.background = Solid(new Color(0.16f, 0.16f, 0.17f)); Field.normal.textColor = Cream;
            Field.focused.background = Solid(new Color(0.2f, 0.2f, 0.22f)); Field.focused.textColor = Color.white;
        }

        public static void Fill(Rect r, Color c)
        {
            var old = GUI.color; GUI.color = c; GUI.DrawTexture(r, White); GUI.color = old;
        }

        public static void Colored(string text, Color c, GUIStyle style, params GUILayoutOption[] options)
        {
            var old = GUI.contentColor; GUI.contentColor = c; GUILayout.Label(text, style, options); GUI.contentColor = old;
        }
    }
}
