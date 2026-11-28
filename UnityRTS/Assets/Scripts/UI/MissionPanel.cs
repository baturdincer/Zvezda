using System.Collections.Generic;
using UnityEngine;

namespace Zvezda
{
    /// <summary>
    /// The mission tree of the player's own bloc (phase 11): nodes in a column per branch and a row per depth, thin rectangles for the links (no GL or Handles in IMGUI),
    /// status colours, a progress bar on every node, scrolling and zoom (buttons and the mouse wheel), a detail box with the Activate and Claim buttons, and a
    /// short summary of the active missions. Only the local player's own state is ever read (PlayerAgent.Local): nobody else's tree is on this screen.
    /// </summary>
    public static class MissionPanel
    {
        public static bool Open;
        static Vector2 scroll;
        static float zoom = 1f;
        static int selected = -1;
        static MissionState view;
        static MissionTree viewTree;

        const float NodeW = 150f, NodeH = 56f, GapX = 26f, GapY = 34f, Pad = 14f, HeaderRow = 24f;

        public static void HandleHotkey() { if (!UiState.TextFocused && Input.GetKeyDown(KeyCode.G)) Open = !Open; }

        public static Color StatusColor(int status)
        {
            switch (status)
            {
                case MissionStatus.Available: return new Color(0.94f, 0.89f, 0.76f);
                case MissionStatus.Active: return new Color(0.95f, 0.77f, 0.25f);
                case MissionStatus.Completed: return new Color(0.45f, 0.9f, 0.45f);
                case MissionStatus.Claimed: return new Color(0.25f, 0.5f, 0.28f);
                case MissionStatus.Failed: return new Color(0.9f, 0.3f, 0.25f);
                case MissionStatus.Excluded: return new Color(0.32f, 0.2f, 0.2f);
                default: return new Color(0.4f, 0.4f, 0.42f);
            }
        }

        /// <summary>The local player's tree and a copy of their state from the network arrays; null when the bloc has no tree.</summary>
        static MissionTree Sync(PlayerAgent local)
        {
            var tree = local?.Faction != null ? GameDatabase.Catalog.MissionTreeOf(local.Faction.id) : null;
            if (tree == null) return null;
            if (view == null || viewTree != tree) { view = new MissionState(tree.Count); viewTree = tree; selected = -1; }
            for (int i = 0; i < tree.Count; i++)
            {
                view.Status[i] = local.MissionStatus.Get(i); view.Progress[i] = local.MissionProgress.Get(i); view.StartedAt[i] = local.MissionStarted.Get(i);
            }
            return tree;
        }

        static string Clock(float seconds) => string.Format("{0}:{1:00}", (int)seconds / 60, (int)seconds % 60);

        // ------------------------------------------------------------------ the buttons and the summary -------------------------------------------
        public static void DrawButton(PlayerAgent local, float x, float y)
        {
            var tree = Sync(local);
            if (tree == null || !World.IsPlaying) return;
            int claimable = view.CountIn(MissionStatus.Completed);
            string label = "MISSIONS (G)" + (claimable > 0 ? "  [" + claimable + "]" : "");
            var r = new Rect(x, y, UiFit.ButtonWidth("MISSIONS (G)  [9]", 112f), 24f);
            UiState.Block(r);
            var old = GUI.contentColor; if (claimable > 0) GUI.contentColor = StatusColor(MissionStatus.Completed);
            if (GUI.Button(r, label, UiTheme.Button)) Open = !Open;
            GUI.contentColor = old;
            if (!Open) DrawSummary(local, tree, x, y + 28f);
        }

        static void DrawSummary(PlayerAgent local, MissionTree tree, float x, float y)
        {
            var lines = new List<(string text, Color color)>();
            var engine = new MissionEngine(tree);
            float now = World.Match != null ? World.Match.GameTime : 0f;
            foreach (var m in tree.Missions)
            {
                int st = view.Status[m.index];
                if (st == MissionStatus.Active)
                {
                    float left = engine.TimeLeft(view, m.index, now);
                    lines.Add((m.name + "  " + view.Progress[m.index] + "/" + m.objective.count + (left >= 0f ? "  " + Clock(left) : ""), StatusColor(st)));
                }
                else if (st == MissionStatus.Completed) lines.Add((m.name + "  - take the reward", StatusColor(st)));
            }
            if (lines.Count == 0) return;
            float w = Mathf.Clamp(UiScale.W * 0.2f, 220f, 320f), h = 8f + lines.Count * 18f;
            var rect = new Rect(x, y, w, h);
            UiState.Block(rect);
            UiTheme.Fill(rect, new Color(0.09f, 0.09f, 0.10f, 0.85f));
            for (int i = 0; i < lines.Count; i++)
            {
                var old = GUI.contentColor; GUI.contentColor = lines[i].color;
                GUI.Label(new Rect(x + 6f, y + 4f + i * 18f, w - 8f, 18f), new GUIContent(UiFit.Ellipsize(lines[i].text, UiTheme.ChipSmall, w - 12f, 1, out _)), UiTheme.ChipSmall);
                GUI.contentColor = old;
            }
        }

        // ------------------------------------------------------------------ the tree -------------------------------------------------------------------
        public static void Draw(PlayerAgent local)
        {
            if (!Open || local == null || !World.IsPlaying) return;
            var tree = Sync(local);
            if (tree == null) { Open = false; return; }
            float m = UiLayout.Margin, mini = Mathf.Clamp(UiScale.H * 0.24f, 140f, 210f);
            float x = UiScale.W * 0.17f, y = UiLayout.TopBarH + m;
            var r = new Rect(x, y, UiScale.W * 0.56f, UiScale.H - y - mini - 2f * m);
            var panel = UiPanel.Begin("missions", r);
            float pw = panel.InnerWidth;
            var engine = new MissionEngine(tree);
            float now = World.Match != null ? World.Match.GameTime : 0f;

            GUILayout.BeginHorizontal();
            UiFit.Label(tree.Def.name.ToUpper() + "   (" + view.CountIn(MissionStatus.Active) + "/" + tree.Def.maxActive + " active)", UiTheme.Header, pw - 130f, 1);
            if (GUILayout.Button("-", UiTheme.Button, GUILayout.Width(26f))) zoom = Mathf.Max(0.5f, zoom - 0.15f);
            GUILayout.Label(Mathf.RoundToInt(zoom * 100f) + "%", UiTheme.Center, GUILayout.Width(48f));
            if (GUILayout.Button("+", UiTheme.Button, GUILayout.Width(26f))) zoom = Mathf.Min(1.6f, zoom + 0.15f);
            if (GUILayout.Button("X", UiTheme.Button, GUILayout.Width(26f))) Open = false;
            GUILayout.EndHorizontal();
            UiFit.Text(tree.Def.description, UiTheme.Small, pw);

            float detailH = 120f;
            float treeH = Mathf.Max(80f, panel.InnerHeight - detailH - 62f);
            var area = GUILayoutUtility.GetRect(pw, treeH);
            DrawTree(area, tree, engine, now);
            DrawDetail(local, tree, engine, pw, now);
            panel.End();
        }

        /// <summary>Where each mission's node sits: a column group per branch, a row per depth, forks side by side.</summary>
        static Rect[] Layout(MissionTree tree)
        {
            int branches = tree.Def.branches.Length, rows = tree.MaxDepth + 1;
            var perRow = new int[branches, rows];
            var slot = new int[tree.Count];
            foreach (var m in tree.Missions) slot[m.index] = perRow[m.branchIndex, m.depth]++;
            var width = new int[branches];
            for (int b = 0; b < branches; b++) { width[b] = 1; for (int d = 0; d < rows; d++) width[b] = Mathf.Max(width[b], perRow[b, d]); }
            var offset = new float[branches]; float xAcc = Pad;
            for (int b = 0; b < branches; b++) { offset[b] = xAcc; xAcc += width[b] * (NodeW + GapX) + GapX; }
            var rects = new Rect[tree.Count];
            foreach (var m in tree.Missions)
            {
                // centre the forks of a row inside the branch's columns
                float span = width[m.branchIndex] * (NodeW + GapX) - GapX, used = perRow[m.branchIndex, m.depth] * (NodeW + GapX) - GapX;
                float nx = offset[m.branchIndex] + (span - used) * 0.5f + slot[m.index] * (NodeW + GapX);
                rects[m.index] = new Rect(nx * zoom, (HeaderRow + Pad + m.depth * (NodeH + GapY)) * zoom, NodeW * zoom, NodeH * zoom);
            }
            return rects;
        }

        static void DrawTree(Rect area, MissionTree tree, MissionEngine engine, float now)
        {
            var rects = Layout(tree);
            float cw = Pad * zoom, ch = Pad * zoom;
            foreach (var r in rects) { cw = Mathf.Max(cw, r.xMax + Pad * zoom); ch = Mathf.Max(ch, r.yMax + Pad * zoom); }
            UiTheme.Fill(area, new Color(0.06f, 0.06f, 0.07f, 0.9f));
            if (Event.current.type == EventType.ScrollWheel && area.Contains(Event.current.mousePosition))
            {
                zoom = Mathf.Clamp(zoom - Event.current.delta.y * 0.05f, 0.5f, 1.6f);
                Event.current.Use();
            }
            scroll = GUI.BeginScrollView(area, scroll, new Rect(0, 0, Mathf.Max(cw, area.width - 16f), Mathf.Max(ch, area.height - 16f)));

            // branch titles
            int rowsDone = 0;
            float bx = Pad;
            foreach (var m in tree.Missions) rowsDone = Mathf.Max(rowsDone, m.depth);
            for (int b = 0; b < tree.Def.branches.Length; b++)
            {
                float minX = float.MaxValue, maxX = 0f;
                foreach (var mm in tree.Missions) if (mm.branchIndex == b) { minX = Mathf.Min(minX, rects[mm.index].x); maxX = Mathf.Max(maxX, rects[mm.index].xMax); }
                if (minX < float.MaxValue) GUI.Label(new Rect(minX, 2f, maxX - minX, HeaderRow * zoom), tree.Def.branches[b].name.ToUpper(), UiTheme.Chip);
            }

            // links first (they run behind the nodes): down from the requirement, along, down into the mission; dashed-looking dim for a closed path
            foreach (var m in tree.Missions)
                foreach (int req in m.requiresIdx)
                {
                    var a = rects[req]; var c = rects[m.index];
                    var col = view.Status[req] == MissionStatus.Claimed ? new Color(0.45f, 0.8f, 0.45f, 0.9f) : new Color(0.5f, 0.5f, 0.52f, 0.8f);
                    float ax = a.center.x, ay = a.yMax, cx = c.center.x, cy = c.y, midY = (ay + cy) * 0.5f;
                    UiTheme.Fill(new Rect(ax - 1f, ay, 2f, midY - ay), col);
                    UiTheme.Fill(new Rect(Mathf.Min(ax, cx) - 1f, midY - 1f, Mathf.Abs(ax - cx) + 2f, 2f), col);
                    UiTheme.Fill(new Rect(cx - 1f, midY, 2f, cy - midY), col);
                }
            // exclusions: a red bar between the two nodes
            foreach (var m in tree.Missions)
                foreach (int x in m.exclusiveIdx)
                {
                    if (x < m.index) continue;
                    var a = rects[m.index]; var c = rects[x];
                    var col = new Color(0.8f, 0.2f, 0.2f, 0.8f);
                    UiTheme.Fill(new Rect(Mathf.Min(a.center.x, c.center.x), (a.center.y + c.center.y) * 0.5f - 1f, Mathf.Abs(a.center.x - c.center.x) + 1f, 2f), col);
                }

            foreach (var m in tree.Missions)
            {
                var r = rects[m.index];
                int st = view.Status[m.index];
                var col = StatusColor(st);
                UiTheme.Fill(r, new Color(0.12f, 0.12f, 0.13f, 1f));
                UiTheme.Frame(r, selected == m.index ? Color.white : col, selected == m.index ? 3f : 2f);
                float pct = m.objective.count > 0 ? Mathf.Clamp01(view.Progress[m.index] / (float)m.objective.count) : 0f;
                if (st == MissionStatus.Completed || st == MissionStatus.Claimed) pct = 1f;
                UiTheme.Fill(new Rect(r.x + 3f, r.yMax - 8f * zoom, (r.width - 6f) * pct, 5f * zoom), col);
                var small = UiFit.Sized(UiTheme.ChipSmall, Mathf.Max(8, Mathf.RoundToInt(11f * zoom)));
                var old = GUI.contentColor; GUI.contentColor = st == MissionStatus.Locked || st == MissionStatus.Excluded ? new Color(0.62f, 0.62f, 0.64f) : Color.white;
                GUI.Label(new Rect(r.x + 4f, r.y + 2f, r.width - 8f, 28f * zoom), new GUIContent(UiFit.Ellipsize(m.name, small, r.width - 10f, 2, out _), m.name), small);
                GUI.contentColor = col;
                float left = engine.TimeLeft(view, m.index, now);
                string line = st == MissionStatus.Active ? view.Progress[m.index] + "/" + m.objective.count + (left >= 0f ? "  " + Clock(left) : "")
                            : st == MissionStatus.Completed ? "TAKE THE REWARD" : MissionStatus.Names[st].ToUpper();
                GUI.Label(new Rect(r.x + 4f, r.y + 28f * zoom, r.width - 8f, 18f * zoom), UiFit.Ellipsize(line, small, r.width - 10f, 1, out _), small);
                GUI.contentColor = old;
                if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && r.Contains(Event.current.mousePosition)) { selected = m.index; Event.current.Use(); }
            }
            GUI.EndScrollView();
        }

        // ------------------------------------------------------------------ the detail box ----------------------------------------------------------
        static void DrawDetail(PlayerAgent local, MissionTree tree, MissionEngine engine, float pw, float now)
        {
            var catalog = GameDatabase.Catalog;
            var faction = local.Faction;
            if (selected < 0 || selected >= tree.Count) { UiFit.Text("Click a mission. Activate it to start counting (at most " + tree.Def.maxActive + " at once), then take the reward when it is completed. Missions cost nothing.", UiTheme.Small, pw); return; }
            var m = tree.Missions[selected];
            int st = view.Status[selected];
            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUILayout.Width(pw - 150f));
            UiFit.TextColored(m.name + "  -  " + MissionStatus.Names[st].ToUpper(), StatusColor(st), UiTheme.Label, pw - 154f);
            UiFit.Text(m.description, UiTheme.Small, pw - 154f);
            UiFit.Text("Goal: " + MissionText.Objective(catalog, m, faction) + (m.objective.timeLimit > 0 ? "  (within " + Clock(m.objective.timeLimit) + " of starting)" : "  (no time limit)"), UiTheme.Small, pw - 154f);
            UiFit.Text("Reward: " + MissionText.Reward(catalog, m, faction) + (m.PenaltySet.IsFree ? "" : "   |   Penalty if the time runs out: " + MissionText.Penalty(catalog, m, faction)), UiTheme.Small, pw - 154f);
            var names = new List<string>();
            foreach (int r in m.requiresIdx) names.Add(tree.Missions[r].name);
            var excl = new List<string>();
            foreach (int x in m.exclusiveIdx) excl.Add(tree.Missions[x].name);
            if (names.Count > 0 || excl.Count > 0)
                UiFit.Text((names.Count > 0 ? "Needs: " + string.Join(", ", names) + ".  " : "") + (excl.Count > 0 ? "Excludes: " + string.Join(", ", excl) + "." : ""), UiTheme.Small, pw - 154f);
            GUILayout.EndVertical();
            GUILayout.BeginVertical(GUILayout.Width(140f));
            bool ready = GameRules.HasCompletedBuilding(local.PlayerIndex, tree.Def.centerBuilding);
            string activate = engine.CheckActivate(view, selected, ready), claim = engine.CheckClaim(view, selected, ready);
            if (st == MissionStatus.Completed)
            {
                if (MissionButton("TAKE REWARD", claim, 140f)) local.Send(new GameCommand { Kind = CommandKind.ClaimMission, A = selected });
            }
            else if (MissionButton(st == MissionStatus.Failed ? "TRY AGAIN" : "ACTIVATE", activate, 140f)) local.Send(new GameCommand { Kind = CommandKind.ActivateMission, A = selected });
            if ((st == MissionStatus.Available || st == MissionStatus.Failed || st == MissionStatus.Locked || st == MissionStatus.Excluded) && activate != null)
                UiFit.Text(activate, UiTheme.Small, 140f);
            if (!ready) UiFit.TextColored("Build the " + catalog.Building(tree.Def.centerBuilding).name + ".", UiTheme.Gold, UiTheme.Small, 140f);
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
        }

        static bool MissionButton(string title, string blockedBy, float width)
        {
            var old = GUI.color; if (blockedBy != null) GUI.color = new Color(1f, 1f, 1f, 0.5f);
            bool pressed = UiFit.Button(title, null, width, 36f, null, blockedBy);
            GUI.color = old;
            return pressed && blockedBy == null && GUI.enabled;
        }
    }
}
