using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace Zvezda
{
    /// <summary>
    /// Bot arena (phase 12): the computer plays both sides, match after match, and every result goes to a CSV line (winner, duration, goods gathered, units, kills ...).
    /// tools/arena_summary.py turns the file into win rates per bloc and difficulty. Slot 0 is the local player object driven by a bot, slot 1 the usual computer
    /// player; the blocs swap slots in every other match so that the side a bloc starts on does not decide the result. The bots use the very same commands and
    /// rules as in a normal match (BotController -> CommandProcessor): no bonuses. Meant for balancing, not for play.
    /// </summary>
    public class BotArena : MonoBehaviour
    {
        enum Phase { Idle, Starting, Running, Leaving, Done }
        Phase phase = Phase.Idle;
        List<ArenaCsv.Match> plan;
        int next, runsPerCell;
        float speed = 1f, maxMatchSeconds = 1800f, startedWall, phaseSince;
        string path = "";
        ArenaCsv.Match current;

        public bool Active => phase != Phase.Idle && phase != Phase.Done;
        public string CsvPath => path;
        public string Status { get; private set; } = "";
        public int Finished { get; private set; }
        public int Total => plan != null ? plan.Count : 0;
        public static BotArena Instance { get; private set; }

        void Awake() { Instance = this; }

        /// <summary>East against West at the chosen difficulties, `runsPerCell` seeds each, both orders. `speed` is Time.timeScale (Fusion's behaviour under a scale is not verified).</summary>
        public void Begin(string[] difficulties, int runsPerCell, float speed, int firstSeed)
        {
            if (Active) return;
            GameDatabase.EnsureLoaded();
            int east = IndexOf("east"), west = IndexOf("west");
            plan = ArenaCsv.Plan(east, west, difficulties, runsPerCell, firstSeed);
            this.runsPerCell = runsPerCell; this.speed = speed; next = 0; Finished = 0;
            string dir = Application.persistentDataPath;
            path = Path.Combine(dir, "botarena-" + System.DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".csv");
            File.WriteAllText(path, string.Join(",", ArenaCsv.Header(GameDatabase.ResourceIds)) + "\n", Encoding.UTF8);
            Debug.Log("Zvezda bot arena: " + plan.Count + " matches -> " + path);
            phase = Phase.Starting; phaseSince = Time.realtimeSinceStartup;
            Status = "Starting...";
        }

        static int IndexOf(string faction) { foreach (var f in GameDatabase.Factions) if (f.id == faction) return f.index; return 0; }

        public void Stop()
        {
            if (!Active) return;
            Time.timeScale = 1f;
            phase = Phase.Done; Status = "Stopped after " + Finished + " of " + Total + " matches. " + path;
            ZvezdaNetwork.Instance?.LeaveSession();
        }

        void Update()
        {
            var net = ZvezdaNetwork.Instance;
            if (net == null || !Active) return;
            switch (phase)
            {
                case Phase.Starting:
                    if (net.Busy || net.InSession) { if (net.InSession && World.IsPlaying) { phase = Phase.Running; startedWall = Time.realtimeSinceStartup; Time.timeScale = speed; } break; }
                    if (next >= plan.Count) { Finish(); break; }
                    current = plan[next++];
                    Status = "Match " + current.Run + " of " + plan.Count + ": " + GameDatabase.FactionAt(current.Bloc0).name + " vs " + GameDatabase.FactionAt(current.Bloc1).name + " (" + current.Difficulty0 + "), seed " + current.Seed;
                    net.PreferredFaction = current.Bloc0;
                    net.StartSingle(current.Bloc0, current.Bloc1, current.Difficulty1, current.Seed, current.Difficulty0);
                    phaseSince = Time.realtimeSinceStartup;
                    break;
                case Phase.Running:
                    if (!net.InSession || World.Match == null) { if (Time.realtimeSinceStartup - phaseSince > 5f) { Record("aborted"); } break; }
                    if (World.Match.Phase == MatchState.PhaseEnded) Record("hq_destroyed");
                    else if (World.Match.GameTime >= maxMatchSeconds) Record("timeout");
                    break;
                case Phase.Leaving:
                    if (!net.InSession && !net.Busy) { phase = Phase.Starting; Time.timeScale = speed; }
                    break;
            }
        }

        void Record(string reason)
        {
            var net = ZvezdaNetwork.Instance;
            var catalog = GameDatabase.Catalog;
            var stats = World.Stats ?? new MatchStats(GameLimits.MaxPlayers, catalog.ResourceCount);
            var stock0 = new long[catalog.ResourceCount]; var stock1 = new long[catalog.ResourceCount];
            for (int r = 0; r < catalog.ResourceCount; r++)
            {
                stock0[r] = World.Player(0) != null ? World.Player(0).Stock(r) : 0; stock1[r] = World.Player(1) != null ? World.Player(1).Stock(r) : 0;
            }
            var row = new ArenaRow(stats, stock0, stock1)
            {
                Run = current.Run, Seed = current.Seed, Difficulty0 = current.Difficulty0, Difficulty1 = current.Difficulty1,
                Bloc0 = GameDatabase.FactionAt(current.Bloc0).id, Bloc1 = GameDatabase.FactionAt(current.Bloc1).id,
                WinnerSlot = reason == "hq_destroyed" && World.Match != null ? World.Match.WinnerIndex : -1, EndReason = reason,
                DurationS = World.Match != null ? World.Match.GameTime : 0.0, WallS = Time.realtimeSinceStartup - startedWall
            };
            File.AppendAllText(path, ArenaCsv.Line(row, catalog.ResourceCount) + "\n", Encoding.UTF8);
            Finished++;
            Time.timeScale = 1f;
            phase = Phase.Leaving;
            net.LeaveSession();
        }

        void Finish()
        {
            Time.timeScale = 1f;
            phase = Phase.Done;
            Status = "Done: " + Finished + " matches. " + path;
            Debug.Log("Zvezda bot arena finished: " + path);
        }

        /// <summary>Small overlay while the arena runs (the normal HUD shows the match of slot 0).</summary>
        public static void DrawOverlay()
        {
            var a = Instance;
            if (a == null || !a.Active) return;
            float w = Mathf.Min(UiScale.W - 20f, 520f);
            var r = new Rect(UiScale.W - w - 10f, UiLayout.TopBarH + 6f, w, 46f);
            UiState.Block(r);
            UiTheme.Fill(r, new Color(0.09f, 0.09f, 0.10f, 0.92f));
            GUI.Label(new Rect(r.x + 8f, r.y + 2f, r.width - 90f, 40f), UiFit.Safe("BOT ARENA  " + a.Finished + "/" + a.Total + "  x" + a.speed + "\n" + a.Status, UiTheme.ChipSmall, r.width - 100f), UiTheme.ChipSmall);
            if (GUI.Button(new Rect(r.xMax - 76f, r.y + 8f, 68f, 28f), "STOP", UiTheme.Button)) a.Stop();
        }
    }
}
