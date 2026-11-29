using System.Collections.Generic;
using UnityEngine;

namespace Zvezda
{
    /// <summary>
    /// Local, per-client log of things THIS player legitimately knows happened (own losses, own
    /// production, enemies that became visible, host rejections). It feeds the on-screen ticker and
    /// the `recent_events` part of the AI snapshot. Because it is filled only from the local player's
    /// own point of view, it cannot contain hidden opponent activity.
    /// </summary>
    public static class GameEvents
    {
        public class Entry { public string type, zone, detail; public float time; }

        public static readonly List<Entry> Entries = new List<Entry>();
        public static string ToastText = "";
        public static float ToastUntil;
        static readonly Dictionary<string, float> throttle = new Dictionary<string, float>();
        const int Max = 60;

        public static void Add(string type, string zone, string detail)
        {
            Entries.Add(new Entry { type = type, zone = zone ?? "", detail = detail ?? "", time = Time.time });
            if (Entries.Count > Max) Entries.RemoveAt(0);
        }

        /// <summary>Same as Add, but at most once every few seconds per type and zone.</summary>
        public static void AddThrottled(string type, string zone, string detail, float interval = 6f)
        {
            string key = type + "@" + zone;
            if (throttle.TryGetValue(key, out float last) && Time.time - last < interval) return;
            throttle[key] = Time.time;
            Add(type, zone, detail);
            if (type == "UNDER_ATTACK") Toast("Under attack at " + zone.Replace('_', ' ') + "!");
        }

        public static void Toast(string text) { ToastText = text; ToastUntil = Time.time + 4f; }

        // Enemy units and buildings THIS player destroyed (the host tells the owner of the killer): only their times are kept, so a big fight cannot crowd the event list.
        static readonly List<float> kills = new List<float>();
        public static void RecordKill() { kills.Add(Time.time); if (kills.Count > 400) kills.RemoveAt(0); }
        /// <summary>Kills in the last `seconds` seconds.</summary>
        public static int KillsWithin(float seconds) { int n = 0; foreach (float t in kills) if (Time.time - t <= seconds) n++; return n; }

        public static void Clear() { Entries.Clear(); throttle.Clear(); kills.Clear(); ToastText = ""; }
    }
}
