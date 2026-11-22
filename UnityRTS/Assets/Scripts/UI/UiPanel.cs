using System.Collections.Generic;
using UnityEngine;

namespace Zvezda
{
    /// <summary>
    /// A themed panel at a fixed rectangle (GUI units) that blocks mouse input to the game below it and
    /// reports itself when its content is taller than the panel (only visible in the F9 stress test).
    /// <code>var panel = UiPanel.Begin("selection", rect); ... panel.End();</code>
    /// </summary>
    public static class UiPanel
    {
        public static Scope Begin(string name, Rect rect, GUIStyle style = null)
        {
            style = style ?? UiTheme.Panel;
            UiState.Block(rect);
            GUILayout.BeginArea(rect, style);
            GUILayout.BeginVertical();
            return new Scope(name, rect, style);
        }

        public readonly struct Scope
        {
            readonly string name;
            readonly Rect rect;
            readonly GUIStyle style;

            public Scope(string name, Rect rect, GUIStyle style) { this.name = name; this.rect = rect; this.style = style; }

            public float InnerWidth => rect.width - style.padding.horizontal;
            public float InnerHeight => rect.height - style.padding.vertical;

            public void End()
            {
                GUILayout.EndVertical();
                Rect content = GUILayoutUtility.GetLastRect();      // the whole content group; valid on Repaint
                GUILayout.EndArea();
                if (Event.current.type == EventType.Repaint && content.height > InnerHeight + 1f)
                    UiOverflow.Report("panel " + name, UiOverflow.Kind.Overflow, rect);
            }
        }
    }

    /// <summary>
    /// Collects what did not fit, for the F9 stress test: text that had to be cut (yellow) and panels whose
    /// content is taller than the panel (red). Reporting costs nothing when the stress test is off.
    /// </summary>
    public static class UiOverflow
    {
        public enum Kind { Truncated, Overflow }

        class Entry { public Kind kind; public int frame; }

        static readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>();

        /// <summary>Records an item and outlines it where it was drawn. `guiRect` is in the current GUI coordinate space.</summary>
        public static void Report(string id, Kind kind, Rect guiRect)
        {
            if (!UiStress.Active || Event.current == null || Event.current.type != EventType.Repaint) return;
            if (!entries.TryGetValue(id, out var e)) entries[id] = e = new Entry();
            e.kind = kind; e.frame = Time.frameCount;
            UiTheme.Frame(guiRect, kind == Kind.Overflow ? UiTheme.Bad : UiTheme.Gold, kind == Kind.Overflow ? 3f : 1f);
        }

        /// <summary>Call right after drawing a control that was cut.</summary>
        public static void Truncated(string text)
        {
            if (!UiStress.Active) return;
            string id = "cut: " + (text.Length > 40 ? text.Substring(0, 40) : text).Replace('\n', ' ');
            Report(id, Kind.Truncated, GUILayoutUtility.GetLastRect());
        }

        public static void Clear() { entries.Clear(); }

        /// <summary>Items reported during the last second.</summary>
        public static List<string> Current(Kind kind)
        {
            var list = new List<string>();
            foreach (var kv in entries)
                if (kv.Value.kind == kind && Time.frameCount - kv.Value.frame < 60) list.Add(kv.Key);
            list.Sort();
            return list;
        }
    }
}
