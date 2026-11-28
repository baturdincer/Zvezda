using System.Collections.Generic;
using UnityEngine;

namespace Zvezda
{
    /// <summary>
    /// Lobby, resource bar, selection/command panel, minimap, health bars, match result.
    ///
    /// Layout rules (see UiScale / UiFit): everything is placed in GUI units on the logical screen
    /// (UiScale.W x H), widths come from the panel that contains the text, long or unknown text is
    /// wrapped inside a scroll view or cut with an ellipsis, and no pixel width is hard-coded for text.
    /// </summary>
    public class GameUI : MonoBehaviour
    {
        string sessionName = "zvezda-demo";
        Vector2 lobbyScroll, selectionScroll, setupScroll;
        float surrenderArmedUntil;
        readonly List<CommandItem> commands = new List<CommandItem>();
        readonly List<(string text, Color color)> chips = new List<(string, Color)>();
        readonly List<string> chipTips = new List<string>();      // same order as chips: the tooltip of each (income per minute)

        const float Gap = 4f, HeaderH = 30f;
        const int KindTrain = 0, KindResearch = 1, KindBuild = 2;

        static float MiniSize => Mathf.Clamp(UiScale.H * 0.24f, 140f, 210f);

        void Update()
        {
            fps = Mathf.Lerp(fps, 1f / Mathf.Max(0.0001f, Time.unscaledDeltaTime), 0.05f);
            if (!UiState.TextFocused && Input.GetKeyDown(KeyCode.F3)) showFps = !showFps;
            TradePanel.HandleHotkey();
            MissionPanel.HandleHotkey();
            AutoExplore.Tick();
        }

        void OnGUI()
        {
            GUI.depth = 0;
            UiFit.BeginTooltipFrame();
            UiTheme.Ensure();
            var net = ZvezdaNetwork.Instance;
            if (net == null) return;
            ApplyBlocTheme(net);
            using (UiScale.Begin())
            {
                if (!net.InSession) DrawLobby(net); else DrawInGame(net);
                UiFit.DrawTooltip();
            }
            TrackFocus();
        }

        /// <summary>Header bands, rules and frames take the colour of the player's bloc (the one picked in the menu until a match begins).</summary>
        static void ApplyBlocTheme(ZvezdaNetwork net)
        {
            var local = net.InSession ? PlayerAgent.Local : null;
            FactionDef f = local != null ? local.Faction : GameDatabase.FactionAt(net.PreferredFaction);
            if (f == null) return;
            int variant = local != null ? Visuals.PaletteVariantOf(local.PlayerIndex) : 0;
            UiTheme.SetBand(Visuals.Hex(FactionRules.PaletteOf(f, variant).primary));
        }

        void DrawInGame(ZvezdaNetwork net)
        {
            wasInSession = true;
            DrawWorldOverlays();
            DrawTopBar(net);
            var local = PlayerAgent.Local;
            if (local == null) { CenterBox("Synchronising with the host..."); return; }

            var match = World.Match;
            if (match != null && match.IsSpawned && match.Phase == MatchState.PhaseWaiting)
            {
                if (net.IsSingle) CenterBox("Preparing the match...");       // nobody to wait for: both sides are ready at once
                else DrawMatchSetup(net, local, match);
            }
            DrawMinimap();
            DrawSelectionPanel(local);
            TradePanel.DrawMarket(local);
            MissionPanel.Draw(local);
            BotArena.DrawOverlay();
            DrawToast();
            if (match != null && match.IsSpawned && match.Phase == MatchState.PhaseEnded) DrawResult(net, local, match);
        }

        static void TrackFocus()
        {
            if (Event.current.type == EventType.Repaint)
                UiState.TextFocused = GUIUtility.keyboardControl != 0 && GUI.GetNameOfFocusedControl().StartsWith("txt");
        }

        // ------------------------------------------------------------------ menus -------------
        enum MenuScreen { Main, Single, Multi, Arena }
        MenuScreen screen = MenuScreen.Main;
        bool wasInSession;
        int singleBot = 1, singleDifficulty = 1;
        string seedText = "";
        bool showFps; float fps = 60f;

        void DrawLobby(ZvezdaNetwork net)
        {
            if (wasInSession) { screen = MenuScreen.Main; multiView = MultiView.Browser; }      // back from a match: start at the main menu
            wasInSession = false;
            float W = UiScale.W, H = UiScale.H;
            UiTheme.Fill(new Rect(0, 0, W, H), new Color(0.07f, 0.07f, 0.08f));
            float bandY = Mathf.Max(8f, H * 0.08f);
            UiTheme.Fill(new Rect(0, bandY, W, 96f), UiTheme.Band);
            string title = "\u2605  Z V E Z D A  \u2605", subtitle = "RED DIRECTIVE  -  AGENTIC MULTIPLAYER RTS";
            GUI.Label(new Rect(0, bandY, W, 70f), title, UiFit.ShrinkToFit(title, UiTheme.Title, W - 40f));
            GUI.Label(new Rect(0, bandY + 62f, W, 26f), subtitle, UiFit.ShrinkToFit(subtitle, UiTheme.Center, W - 40f));

            const string hint = "Left click / drag: select   Right click: move, attack, gather   Ctrl+Right click: attack-move   WASD: camera   Q: select army   X: stop   F1: AI commander";
            float hintW = W - 40f;
            float hintH = UiFit.TextHeight(hint, UiTheme.Hint, hintW);

            float boxW = Mathf.Min(W - 40f, 480f);
            float boxY = bandY + 96f + 12f;
            float boxH = Mathf.Min(screen == MenuScreen.Main ? 330f : 560f, Mathf.Max(180f, H - boxY - hintH - 16f));
            var panel = UiPanel.Begin("lobby", new Rect((W - boxW) / 2f, boxY, boxW, boxH));
            float w = panel.InnerWidth - UiFit.ScrollBarWidth - 4f;
            lobbyScroll = UiFit.BeginScroll(lobbyScroll, panel.InnerHeight);

            switch (screen)
            {
                case MenuScreen.Main: DrawMainMenu(net, w); break;
                case MenuScreen.Single: DrawSingleMenu(net, w); break;
                case MenuScreen.Arena: DrawArenaMenu(net, w); break;
                default: DrawMultiMenu(net, w); break;
            }

            UiFit.EndScroll();
            panel.End();

            GUI.Label(new Rect(20f, H - hintH - 8f, hintW, hintH), hint, UiTheme.Hint);
        }

        void DrawMainMenu(ZvezdaNetwork net, float w)
        {
            UiFit.Label("MAIN MENU", UiTheme.Header, w, 1);
            if (!string.IsNullOrEmpty(net.Notice)) UiFit.TextColored(net.Notice, UiTheme.Gold, UiTheme.Wrap, w);
            GUILayout.Space(10f);
            if (UiFit.Button("SINGLE PLAYER", "play against the computer", w, 56f)) { screen = MenuScreen.Single; }
            GUILayout.Space(6f);
            if (UiFit.Button("MULTIPLAYER", "rooms: create one or join one", w, 56f)) EnterMulti(net);
            GUILayout.Space(6f);
            if (UiFit.Button("QUIT", "close the game (in the editor use the Stop button)", w, 40f)) Application.Quit();
            GUILayout.Space(10f);
            UiFit.Text(UiStress.Text(net.Status, UiStress.LongStatus), UiTheme.Wrap, w);
        }

        void DrawSingleMenu(ZvezdaNetwork net, float w)
        {
            UiFit.Label("SINGLE PLAYER", UiTheme.Header, w, 1);
            GUILayout.Space(4f);
            UiFit.Label("YOUR BLOC", UiTheme.Small, w, 1);
            DrawBlocPicker(w, net.PreferredFaction, i => net.PreferredFaction = i);
            GUILayout.Space(6f);
            UiFit.Label("OPPONENT'S BLOC", UiTheme.Small, w, 1);
            DrawBlocPicker(w, singleBot, i => singleBot = i, showPitch: false);
            GUILayout.Space(6f);
            UiFit.Label("DIFFICULTY", UiTheme.Small, w, 1);
            float bw = (w - Gap * 2f) / 3f;
            GUILayout.BeginHorizontal();
            for (int i = 0; i < Bot.Difficulty.Ids.Length; i++)
            {
                bool clicked = UiFit.Button(Bot.Difficulty.Names[i], "", bw - 1f, 34f);
                var rect = GUILayoutUtility.GetLastRect();
                if (i == singleDifficulty) UiTheme.Frame(rect, UiTheme.Gold, 3f);
                if (clicked) singleDifficulty = i;
            }
            GUILayout.EndHorizontal();
            UiFit.Text(singleDifficulty == 0 ? "Easy: slow to react, small economy, attacks late and in few numbers."
                     : singleDifficulty == 1 ? "Normal: a steady economy, answers what it sees, attacks in waves."
                     : "Hard: fast opening, picks counters, attacks early and keeps the pressure on.", UiTheme.Small, w);
            GUILayout.Space(6f);
            UiFit.Label("SEED (the map and the computer's random choices; a number, or RANDOM)", UiTheme.Small, w, 2);
            GUILayout.BeginHorizontal();
            GUI.SetNextControlName("txtSeed");
            seedText = GUILayout.TextField(seedText, 9, UiTheme.Field, GUILayout.Width(w - 90f - Gap), GUILayout.Height(26f));
            if (UiFit.Button("RANDOM", "", 90f, 26f)) seedText = Random.Range(1, 999999).ToString();
            GUILayout.EndHorizontal();
            GUILayout.Space(8f);
            GUI.enabled = !net.Busy;
            if (UiFit.Button("START MATCH", "you against the " + GameDatabase.FactionAt(singleBot).name, w, 50f))
            {
                int seed = int.TryParse(seedText.Trim(), out int parsed) ? parsed : Random.Range(1, 999999);
                net.StartSingle(net.PreferredFaction, singleBot, Bot.Difficulty.Ids[singleDifficulty], seed);
            }
            GUI.enabled = true;
            GUILayout.Space(4f);
            if (UiFit.Button("BOT ARENA", "the computer plays both sides: balance statistics (CSV)", w, 36f)) screen = MenuScreen.Arena;
            GUILayout.Space(4f);
            if (UiFit.Button("BACK", "", w, 28f)) screen = MenuScreen.Main;
            DrawAiBlock(w);
            GUILayout.Space(6f);
            UiFit.Text(UiStress.Text(net.Status, UiStress.LongStatus), UiTheme.Wrap, w);
        }

        // ---- bot arena (phase 12) -------------------------------------------------------------------------------------------
        bool arenaEasy, arenaNormal = true, arenaHard;
        int arenaRuns = 3, arenaSpeedIndex = 2;
        static readonly float[] ArenaSpeeds = { 1f, 2f, 4f, 8f };

        void DrawArenaMenu(ZvezdaNetwork net, float w)
        {
            UiFit.Label("BOT ARENA", UiTheme.Header, w, 1);
            UiFit.Text("The computer plays East against West, match after match, both sides in turn, and writes one CSV line per match (winner, duration, goods gathered, units, kills, trade, missions). "
                       + "Use tools/arena_summary.py on the file for win rates per bloc and difficulty. Both players use the normal rules: no bonuses.", UiTheme.Small, w);
            GUILayout.Space(6f);
            UiFit.Label("DIFFICULTIES (both sides play the same one)", UiTheme.Small, w, 1);
            arenaEasy = GUILayout.Toggle(arenaEasy, "Easy", UiTheme.Toggle, GUILayout.Width(w));
            arenaNormal = GUILayout.Toggle(arenaNormal, "Normal", UiTheme.Toggle, GUILayout.Width(w));
            arenaHard = GUILayout.Toggle(arenaHard, "Hard", UiTheme.Toggle, GUILayout.Width(w));
            GUILayout.BeginHorizontal();
            UiFit.Label("Maps per difficulty (each is played twice, the blocs swap sides)", UiTheme.Small, w - 120f, 2);
            if (GUILayout.Button("-", UiTheme.Button, GUILayout.Width(26f))) arenaRuns = Mathf.Max(1, arenaRuns - 1);
            GUILayout.Label(arenaRuns.ToString(), UiTheme.Center, GUILayout.Width(36f));
            if (GUILayout.Button("+", UiTheme.Button, GUILayout.Width(26f))) arenaRuns = Mathf.Min(20, arenaRuns + 1);
            GUILayout.EndHorizontal();
            UiFit.Label("SPEED (game seconds per second; the effect of this on Fusion is not verified)", UiTheme.Small, w, 2);
            GUILayout.BeginHorizontal();
            for (int i = 0; i < ArenaSpeeds.Length; i++)
            {
                bool clicked = UiFit.Button("x" + ArenaSpeeds[i], "", (w - Gap * 3f) / 4f - 1f, 30f);
                if (i == arenaSpeedIndex) UiTheme.Frame(GUILayoutUtility.GetLastRect(), UiTheme.Gold, 3f);
                if (clicked) arenaSpeedIndex = i;
            }
            GUILayout.EndHorizontal();
            var chosen = new List<string>();
            if (arenaEasy) chosen.Add("easy"); if (arenaNormal) chosen.Add("normal"); if (arenaHard) chosen.Add("hard");
            int total = chosen.Count * arenaRuns * 2;
            GUILayout.Space(8f);
            GUI.enabled = !net.Busy && chosen.Count > 0 && BotArena.Instance != null;
            if (UiFit.Button("START ARENA", total + " matches, about " + (total * 12 / (int)ArenaSpeeds[arenaSpeedIndex]) + " minutes at this speed (a match lasts up to 30 game minutes)", w, 50f))
                BotArena.Instance.Begin(chosen.ToArray(), arenaRuns, ArenaSpeeds[arenaSpeedIndex], 1000);
            GUI.enabled = true;
            if (BotArena.Instance != null && !string.IsNullOrEmpty(BotArena.Instance.CsvPath)) UiFit.Text("CSV: " + BotArena.Instance.CsvPath, UiTheme.Small, w);
            if (BotArena.Instance != null && !string.IsNullOrEmpty(BotArena.Instance.Status)) UiFit.Text(BotArena.Instance.Status, UiTheme.Wrap, w);
            GUILayout.Space(4f);
            if (UiFit.Button("BACK", "", w, 28f)) screen = MenuScreen.Single;
        }

        // ---- multiplayer: room browser and room creation ---------------------------------------------------------------
        enum MultiView { Browser, Create }
        MultiView multiView = MultiView.Browser;
        Zvezda.Lobby.RoomListing selectedRoom;
        string joinPassword = "", newRoomName = "", newRoomPassword = "", newRoomSeed = "";
        int newRoomMap = 1;
        static readonly string[] MapNames = { "Small", "Standard", "Large" };

        void EnterMulti(ZvezdaNetwork net)
        {
            screen = MenuScreen.Multi; multiView = MultiView.Browser; selectedRoom = null;
            net.Lobby.Connect();
        }

        void LeaveMulti(ZvezdaNetwork net)
        {
            net.Lobby.Disconnect();
            screen = MenuScreen.Main;
        }

        void DrawMultiMenu(ZvezdaNetwork net, float w)
        {
            if (multiView == MultiView.Create) { DrawCreateRoom(net, w); return; }
            var lobby = net.Lobby;
            if (lobby.State == LobbyState.Idle) lobby.Connect();          // e.g. back from a room

            UiFit.Label("MULTIPLAYER  -  ROOMS", UiTheme.Header, w, 1);
            if (!string.IsNullOrEmpty(net.Notice)) UiFit.TextColored(net.Notice, UiTheme.Gold, UiTheme.Wrap, w);
            Color c = lobby.State == LobbyState.Ready ? UiTheme.Good : lobby.State == LobbyState.Failed ? UiTheme.Bad : UiTheme.Gold;
            UiFit.TextColored(UiStress.Text(lobby.Message, UiStress.LongStatus), c, UiTheme.Small, w);

            float third = (w - Gap * 2f) / 3f;
            GUILayout.BeginHorizontal();
            GUI.enabled = !net.Busy;
            if (UiFit.Button("CREATE ROOM", "", third - 1f, 34f)) { multiView = MultiView.Create; newRoomName = Zvezda.Lobby.RoomRules.SuggestName(new System.Random()); newRoomSeed = Random.Range(1, 999999).ToString(); }
            if (UiFit.Button("REFRESH", "", third - 1f, 34f)) { lobby.Refresh(); selectedRoom = null; }
            GUI.enabled = true;
            if (UiFit.Button("BACK", "", third - 1f, 34f)) { LeaveMulti(net); return; }
            GUILayout.EndHorizontal();
            GUILayout.Space(4f);

            UiFit.Label("YOUR BLOC (used when you join)", UiTheme.Small, w, 1);
            DrawBlocPicker(w, net.PreferredFaction, i => net.PreferredFaction = i, showPitch: false);
            GUILayout.Space(6f);

            UiFit.Label("ROOMS", UiTheme.Small, w, 1);
            if (lobby.Rooms.Count == 0) UiFit.Text(lobby.State == LobbyState.Ready ? "No rooms yet." : "...", UiTheme.Hint, w);
            foreach (var room in lobby.Rooms)
            {
                var status = Zvezda.Lobby.RoomRules.StatusOf(room);
                string title = (room.HasPassword ? "[locked] " : "") + room.Name;
                string subtitle = (string.IsNullOrEmpty(room.Region) ? "?" : room.Region.ToUpper()) + "   " + room.Players + "/" + room.MaxPlayers + "   " + Zvezda.Lobby.RoomRules.Label(status);
                bool clicked = UiFit.Button(title, subtitle, w - 2f, 44f);
                var rect = GUILayoutUtility.GetLastRect();
                Color tag = status == Zvezda.Lobby.RoomStatus.Waiting ? UiTheme.Good : status == Zvezda.Lobby.RoomStatus.InGame ? UiTheme.Gold : UiTheme.Dim;
                UiTheme.Fill(new Rect(rect.x, rect.y, 4f, rect.height), tag);
                if (selectedRoom != null && selectedRoom.Id == room.Id) UiTheme.Frame(rect, UiTheme.Gold, 3f);
                if (clicked) { selectedRoom = room; joinPassword = ""; }
            }

            // the chosen room (look it up again: the list refreshes under us)
            Zvezda.Lobby.RoomListing chosen = null;
            if (selectedRoom != null) foreach (var r in lobby.Rooms) if (r.Id == selectedRoom.Id) chosen = r;
            if (chosen != null)
            {
                GUILayout.Space(6f);
                if (chosen.HasPassword)
                {
                    UiFit.Label("PASSWORD (a polite door, not security)", UiTheme.Small, w, 1);
                    GUI.SetNextControlName("txtPassword");
                    joinPassword = GUILayout.PasswordField(joinPassword, '*', 32, UiTheme.Field, GUILayout.Width(w), GUILayout.Height(26f));
                }
                GUI.enabled = !net.Busy && Zvezda.Lobby.RoomRules.Joinable(chosen);
                if (UiFit.Button("JOIN  '" + chosen.Name + "'", Zvezda.Lobby.RoomRules.Joinable(chosen) ? "" : "this room is " + Zvezda.Lobby.RoomRules.Label(Zvezda.Lobby.RoomRules.StatusOf(chosen)), w, 46f))
                    net.JoinRoom(chosen, joinPassword);
                GUI.enabled = true;
            }
            DrawAiBlock(w);
            GUILayout.Space(6f);
            UiFit.Text(UiStress.Text(net.Status, UiStress.LongStatus), UiTheme.Wrap, w);
        }

        void DrawCreateRoom(ZvezdaNetwork net, float w)
        {
            UiFit.Label("CREATE A ROOM", UiTheme.Header, w, 1);
            GUILayout.Space(4f);
            UiFit.Label("ROOM NAME", UiTheme.Small, w, 1);
            GUI.SetNextControlName("txtRoomName");
            newRoomName = GUILayout.TextField(newRoomName, Zvezda.Lobby.GameInfo.MaxRoomNameLength, UiTheme.Field, GUILayout.Width(w), GUILayout.Height(26f));
            GUILayout.Space(4f);
            UiFit.Label("MAP SIZE (placeholder: the map is fixed until the map phase)", UiTheme.Small, w, 2);
            float bw = (w - Gap * 2f) / 3f;
            GUILayout.BeginHorizontal();
            for (int i = 0; i < MapNames.Length; i++)
            {
                bool clicked = UiFit.Button(MapNames[i], "", bw - 1f, 30f);
                var rect = GUILayoutUtility.GetLastRect();
                if (i == newRoomMap) UiTheme.Frame(rect, UiTheme.Gold, 3f);
                if (clicked) newRoomMap = i;
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(4f);
            UiFit.Label("SEED (the map of the match; empty or 0 = a random map)", UiTheme.Small, w, 1);
            GUI.SetNextControlName("txtRoomSeed");
            newRoomSeed = GUILayout.TextField(newRoomSeed, 9, UiTheme.Field, GUILayout.Width(w), GUILayout.Height(26f));
            GUILayout.Space(4f);
            UiFit.Label("PASSWORD (optional; a polite door only - it is visible to anyone who reads the room list)", UiTheme.Small, w, 3);
            GUI.SetNextControlName("txtRoomPassword");
            newRoomPassword = GUILayout.PasswordField(newRoomPassword, '*', 32, UiTheme.Field, GUILayout.Width(w), GUILayout.Height(26f));
            GUILayout.Space(4f);
            UiFit.Label("YOUR BLOC", UiTheme.Small, w, 1);
            DrawBlocPicker(w, net.PreferredFaction, i => net.PreferredFaction = i, showPitch: false);
            GUILayout.Space(8f);
            GUI.enabled = !net.Busy;
            if (UiFit.Button("CREATE ROOM", "you are the host", w, 46f))
            {
                int seed = int.TryParse(newRoomSeed.Trim(), out int parsed) ? parsed : 0;
                net.HostRoom(newRoomName, newRoomMap, seed, newRoomPassword);
                newRoomPassword = "";
            }
            GUI.enabled = true;
            GUILayout.Space(4f);
            if (UiFit.Button("BACK TO THE ROOM LIST", "", w, 28f)) multiView = MultiView.Browser;
            GUILayout.Space(6f);
            UiFit.Text(UiStress.Text(net.Status, UiStress.LongStatus), UiTheme.Wrap, w);
        }

        void DrawAiBlock(float w)
        {
            GUILayout.Space(8f);
            UiFit.Label("AI GATEWAY URL", UiTheme.Small, w, 1);
            var gateway = AI.AiCommanderPanel.Instance != null ? AI.AiCommanderPanel.Instance.Gateway : null;
            if (gateway != null)
            {
                GUI.SetNextControlName("txtGateway");
                gateway.SetBaseUrl(GUILayout.TextField(gateway.BaseUrl, 80, UiTheme.Field, GUILayout.Width(w), GUILayout.Height(26f)));
            }
            DrawGatewayStatus(w);
        }

        /// <summary>One button per bloc in factions.json, the chosen one framed in its own colour, with its pitch underneath.</summary>
        void DrawBlocPicker(float w, int selected, System.Action<int> choose, bool showPitch = true)
        {
            var factions = GameDatabase.Factions;
            float bw = (w - Gap * (factions.Length - 1)) / factions.Length;
            const float h = 44f;
            GUILayout.BeginHorizontal();
            for (int i = 0; i < factions.Length; i++)
            {
                var f = factions[i];
                bool clicked = UiFit.Button(f.name, f.shortName, bw - 2f - h * 0.0f, h);
                var rect = GUILayoutUtility.GetLastRect();
                Color c = Visuals.Hex(f.palette.primary);
                UiEmblem.Draw(new Rect(rect.x + 4f, rect.y + 4f, 18f, 18f), f.emblem, c);
                if (i == selected) UiTheme.Frame(rect, c * 1.5f, 3f);
                if (clicked) choose(i);
            }
            GUILayout.EndHorizontal();
            var sel = GameDatabase.FactionAt(selected);
            if (sel != null && showPitch)
            {
                UiFit.TextColored(sel.tagline, UiTheme.Cream, UiTheme.Small, w);
                UiFit.Text(sel.playstyle, UiTheme.Small, w);
            }
        }

        /// <summary>Before the match: every player picks a bloc and presses READY; the host sees both choices and the match starts when both are ready.</summary>
        void DrawMatchSetup(ZvezdaNetwork net, PlayerAgent local, MatchState match)
        {
            float W = UiScale.W, H = UiScale.H;
            float boxW = Mathf.Min(W - 40f, 520f);
            float boxH = Mathf.Min(H - UiLayout.TopBarH - 40f, 460f);
            var rect = new Rect((W - boxW) / 2f, Mathf.Max(UiLayout.TopBarH + 12f, (H - boxH) / 2f), boxW, boxH);
            var panel = UiPanel.Begin("setup", rect);
            float w = panel.InnerWidth - UiFit.ScrollBarWidth - 4f;
            setupScroll = UiFit.BeginScroll(setupScroll, panel.InnerHeight);

            UiFit.Label("ROOM  -  " + UiStress.Text(net.RoomName, UiStress.LongStatus), UiTheme.Header, w, 1);
            GUILayout.Space(4f);
            UiFit.Label("PLAYERS", UiTheme.Small, w, 1);
            var players = new List<PlayerAgent>(World.Players);
            players.Sort((a, b) => a.PlayerIndex.CompareTo(b.PlayerIndex));
            foreach (var p in players)
            {
                if (p == null || !p.IsSpawned) continue;
                var f = p.Faction;
                GUILayout.BeginHorizontal();
                GUILayout.Space(2f);
                var slot = GUILayoutUtility.GetRect(22f, 22f, GUILayout.Width(22f), GUILayout.Height(22f));
                if (f != null) UiEmblem.Draw(slot, f.emblem, Visuals.Hex(FactionRules.PaletteOf(f, Visuals.PaletteVariantOf(p.PlayerIndex)).primary));
                string who = "Player " + (p.PlayerIndex + 1) + (p == local ? " (you)" : p.IsBot != 0 ? " (computer)" : "") + "  -  " + (f != null ? f.name : "?");
                UiFit.LabelColored(who + (p.Ready != 0 ? "   READY" : "   choosing..."), p.Ready != 0 ? UiTheme.Good : UiTheme.Cream, UiTheme.Label, w - 30f, 1);
                GUILayout.EndHorizontal();
            }
            int missing = MatchState.PlayersNeeded - players.Count;
            if (missing > 0) UiFit.TextColored("Waiting for " + missing + " more player(s) to join.", UiTheme.Gold, UiTheme.Small, w);

            GUILayout.Space(8f);
            UiFit.Label("YOUR BLOC", UiTheme.Small, w, 1);
            DrawBlocPicker(w, local.FactionIndex, i => local.ChooseFaction(i));
            GUILayout.Space(8f);
            bool ready = local.Ready != 0;
            if (UiFit.Button(ready ? "READY  (click to change your mind)" : "READY", ready ? "waiting for the others" : "confirm your bloc", w, 40f))
                local.SetReady(!ready);
            GUILayout.Space(6f);
            if (net.IsHost)
            {
                GUILayout.Space(4f);
                GUI.enabled = match.CanStartNow;
                if (UiFit.Button("START MATCH", match.CanStartNow ? "every player is ready" : "both players must be in the room and ready", w, 46f)) match.HostStart();
                GUI.enabled = true;
                GUILayout.Space(4f);
                if (UiFit.Button("START ALONE (TEST)", "start now with the players present", w, 30f)) match.ForceStart();
            }
            else UiFit.Text("Waiting for the host to start once everyone is ready.", UiTheme.Small, w);
            GUILayout.Space(4f);
            UiFit.Text(net.IsHost ? "If you leave, the room closes." : "You can leave with LEAVE (top right); your slot is then free again.", UiTheme.Hint, w);
            UiFit.EndScroll();
            panel.End();
        }

        static void DrawGatewayStatus(float w)
        {
            var launcher = AI.GatewayLauncher.Instance;
            if (launcher == null) return;
            Color c = launcher.Status == AI.GatewayLauncher.State.Ready ? UiTheme.Good
                    : launcher.Status == AI.GatewayLauncher.State.Failed ? UiTheme.Bad : UiTheme.Gold;
            GUILayout.Space(4f);
            UiFit.TextColored("AI: " + UiStress.Text(launcher.Message, UiStress.LongGatewayMessage), c, UiTheme.Wrap, w);
            const float buttonW = 130f;
            GUILayout.BeginHorizontal();
            launcher.SetAutoStart(GUILayout.Toggle(launcher.AutoStart, "Start the AI gateway automatically", UiTheme.Toggle, GUILayout.Width(w - buttonW - Gap)));
            if (UiFit.Button("RESTART / CHECK", "", buttonW, 24f)) launcher.Restart();
            GUILayout.EndHorizontal();
            if (!launcher.AiDirValid || UiStress.Active)
            {
                UiFit.Label("AI FOLDER (the folder that contains gateway/app.py)", UiTheme.Small, w, 2);
                GUI.SetNextControlName("txtAiDir");
                launcher.SetAiDir(GUILayout.TextField(launcher.AiDir, 260, UiTheme.Field, GUILayout.Width(w), GUILayout.Height(24f)));
            }
        }

        // ------------------------------------------------------------------ top bar -----------
        /// <summary>
        /// Resource "chips" are measured, not given a column each: if they do not fit one row at 13 pt they
        /// are set at 11 pt, and if they still do not fit they continue on further rows (the bar grows).
        /// </summary>
        void DrawTopBar(ZvezdaNetwork net)
        {
            const float pad = 10f, gap = 16f, rowH = 22f;
            float W = UiScale.W;
            float leaveW = UiFit.ButtonWidth("LEAVE", 64f);
            var p = PlayerAgent.Local;

            chips.Clear(); chipTips.Clear();
            if (UiStress.Active) UiStress.FillChips(chips);
            else if (p != null)
            {
                chips.Add((Visuals.TeamName(p.PlayerIndex).ToUpper(), Visuals.TeamColor(p.PlayerIndex) * 1.6f));
                chipTips.Add("");                                     // keep chipTips in step with chips: the bloc chip has no tooltip
                var income = IncomeEstimator.For(p);
                var bloc = p.Faction;
                foreach (var r in GameDatabase.ResourceDefs)           // one chip per resource in resources.json
                {
                    chips.Add((GameDatabase.Catalog.ResourceShortName(r.index, bloc) + " " + p.Stock(r.index), UiTheme.Cream));
                    chipTips.Add(GameDatabase.Catalog.ResourceName(r.index, bloc) + " - " + (r.IsTradeOnly
                        ? "cannot be gathered; it comes from taxes, trade and your starting stock"
                        : "income about " + Mathf.RoundToInt(income[r.index]) + " per minute" + (r.IsProduced ? " (farms)" : "")));
                }
                chips.Add(("POPULATION " + p.Pop + " / " + p.PopCap, p.Pop >= p.PopCap ? UiTheme.Bad : UiTheme.Cream));
            }

            float t = World.Match != null && World.Match.IsSpawned ? World.Match.GameTime : 0f;
            string timer = string.Format("{0:00}:{1:00}", (int)t / 60, (int)t % 60);
            string where = net.IsSingle ? "SINGLE PLAYER - " + net.SingleDifficulty.ToUpper()
                                        : (net.IsHost ? "HOST" : "CLIENT") + " - " + UiStress.Text(net.RoomName, UiStress.LongStatus);
            bool canSurrender = net.IsSingle && World.IsPlaying;
            bool armed = surrenderArmedUntil > Time.unscaledTime;
            string surrenderLabel = armed ? "CLICK AGAIN TO SURRENDER" : "SURRENDER";
            float surrenderW = canSurrender ? UiFit.ButtonWidth(surrenderLabel, 100f) + 8f : 0f;
            float whereMax = Mathf.Min(260f, W * 0.22f);
            string whereShown = UiFit.Ellipsize(where, UiTheme.ChipSmall, whereMax, 1, out bool whereCut);
            float whereW = Mathf.Min(whereMax, UiFit.TextWidth(whereShown, UiTheme.ChipSmall) + 8f);
            float timerW = UiFit.TextWidth(timer, UiTheme.Chip) + 8f;
            float rightW = leaveW + 8f + surrenderW + timerW + 8f + whereW;

            var chipStyle = UiTheme.Chip;
            float[] widths = MeasureChips(chipStyle);
            var myBloc = p != null ? p.Faction : null;
            float emblemW = myBloc != null ? 28f : 0f;                  // the bloc's emblem sits before the first chip
            float firstCap = W - 2f * pad - rightW - gap - emblemW, otherCap = W - 2f * pad;
            int[] rows = UiMath.AssignRows(widths, gap, firstCap, otherCap);
            if (UiMath.RowCount(rows) > 1)
            {
                chipStyle = UiTheme.ChipSmall;
                widths = MeasureChips(chipStyle);
                rows = UiMath.AssignRows(widths, gap, firstCap, otherCap);
            }
            float barH = Mathf.Max(34f, 12f + UiMath.RowCount(rows) * rowH);
            UiLayout.TopBarH = barH + 3f;

            var bar = new Rect(0, 0, W, barH);
            UiState.Block(new Rect(0, 0, W, barH + 3f));
            UiTheme.Fill(bar, new Color(0.09f, 0.09f, 0.10f, 0.95f));
            UiTheme.Fill(new Rect(0, barH, W, 3f), UiTheme.Band);

            float x = pad + emblemW; int row = 0;
            if (myBloc != null)
                UiEmblem.Draw(new Rect(pad, 6f, 22f, 22f), myBloc.emblem, Visuals.TeamColor(p.PlayerIndex) * 1.3f);
            for (int i = 0; i < chips.Count; i++)
            {
                if (rows[i] != row) { row = rows[i]; x = pad; }
                DrawChip(new Rect(x, 6f + row * rowH, widths[i], rowH), chips[i].text, chips[i].color, chipStyle, i < chipTips.Count ? chipTips[i] : null);
                x += widths[i] + gap;
            }

            float rx = W - pad - leaveW;
            if (GUI.Button(new Rect(rx, 6f, leaveW, 22f), "LEAVE", UiTheme.Button)) net.LeaveSession();
            if (canSurrender)
            {
                rx -= 8f + surrenderW - 8f;
                if (GUI.Button(new Rect(rx, 6f, surrenderW - 8f, 22f), surrenderLabel, UiTheme.Button))
                {
                    if (armed) { net.SurrenderedLocally = true; p.Surrender(); surrenderArmedUntil = 0f; }
                    else surrenderArmedUntil = Time.unscaledTime + 4f;      // a second click within four seconds confirms
                }
                rx -= 8f;
            }
            rx -= 8f + whereW;
            var old = GUI.contentColor; GUI.contentColor = UiTheme.Dim;
            GUI.Label(new Rect(rx, 6f, whereW, rowH), new GUIContent(whereShown, whereCut ? where : null), UiTheme.ChipSmall);
            GUI.contentColor = old;
            rx -= 8f + timerW;
            GUI.Label(new Rect(rx, 6f, timerW, rowH), timer, UiTheme.Chip);
        }

        float[] MeasureChips(GUIStyle style)
        {
            var widths = new float[chips.Count];
            for (int i = 0; i < widths.Length; i++) widths[i] = UiFit.TextWidth(chips[i].text, style) + 4f;
            return widths;
        }

        static void DrawChip(Rect r, string text, Color color, GUIStyle style, string tip = null)
        {
            var old = GUI.contentColor; GUI.contentColor = color;
            GUI.Label(r, new GUIContent(text, tip), style);
            GUI.contentColor = old;
        }

        // ------------------------------------------------------------------ world overlays ----
        void DrawWorldOverlays()
        {
            if (Event.current.type != EventType.Repaint) return;
            var cam = Camera.main;
            if (cam == null) return;
            foreach (var kv in World.ById)
            {
                var e = kv.Value;
                if (e == null || !e.Alive || !e.VisibleToLocal || e is ResourceNode) continue;
                var b = e as BuildingEntity;
                bool damaged = e.Hp < e.MaxHp - 0.5f;
                bool busy = b != null && (!b.Completed || b.QueueCount > 0 || b.ResearchTech >= 0);
                if (!damaged && !busy) continue;
                Vector3 sp = cam.WorldToScreenPoint(e.transform.position + Vector3.up * (e.VisualHeight + 0.35f));
                if (sp.z <= 0f) continue;
                Vector2 g = UiScale.PixelToGui(sp);               // pixels (bottom-left origin) -> GUI units
                float w = b != null ? 60f : 30f;
                var bar = new Rect(g.x - w / 2f, g.y, w, 4f);
                UiTheme.Fill(bar, new Color(0, 0, 0, 0.8f));
                float f = Mathf.Clamp01(e.Hp / e.MaxHp);
                UiTheme.Fill(new Rect(bar.x, bar.y, w * f, 4f), f > 0.5f ? UiTheme.Good : f > 0.25f ? UiTheme.Gold : UiTheme.Bad);
                if (b != null && b.IsMine && busy)
                {
                    float prog = !b.Completed ? b.BuildProgress : b.QueueCount > 0 ? b.QueueProgress : b.ResearchProgress;
                    UiTheme.Fill(new Rect(bar.x, bar.y + 6f, w, 3f), new Color(0, 0, 0, 0.8f));
                    UiTheme.Fill(new Rect(bar.x, bar.y + 6f, w * Mathf.Clamp01(prog), 3f), new Color(0.5f, 0.75f, 1f));
                }
            }
            var sel = SelectionController.Instance;
            if (sel != null && sel.Dragging)
            {
                var gr = UiScale.PixelRectToGui(sel.DragRect);    // the drag box is kept in screen pixels
                UiTheme.Fill(gr, new Color(0.3f, 1f, 0.4f, 0.12f));
                UiTheme.Frame(gr, UiTheme.Good, 1f);
            }
        }

        // ------------------------------------------------------------------ minimap -----------
        void DrawMinimap()
        {
            float mini = MiniSize, m = UiLayout.Margin;
            var r = new Rect(m, UiScale.H - m - mini, mini, mini);
            UiState.Block(r);
            UiTheme.Fill(new Rect(r.x - 2f, r.y - 2f, r.width + 4f, r.height + 4f), UiTheme.Band);
            UiTheme.Fill(r, new Color(0.22f, 0.24f, 0.2f));
            // which map this is, so that two windows can be compared at a glance (same preset and seed = the same map); F3 adds the frame rate
            if (World.Match != null && World.Match.IsSpawned && MapRuntime.Seed > 0)
            {
                var presets = GameDatabase.Catalog.Presets;
                string caption = presets[Mathf.Clamp(MapRuntime.Preset, 0, presets.Length - 1)].name + " " + GameDatabase.Map.mapSize + " - seed " + MapRuntime.Seed;
                if (showFps) caption += "  -  " + Mathf.RoundToInt(fps) + " FPS";
                GUI.Label(new Rect(r.x, r.y - 18f, Mathf.Max(r.width, 240f), 18f), caption, UiTheme.Small);
            }
            if (TerrainView.Minimap != null) GUI.DrawTexture(r, TerrainView.Minimap);          // lakes, rocks, forests and the railway of this map
            float half = GameDatabase.HalfMap, k = mini / (half * 2f);
            foreach (var kv in World.ById)
            {
                var e = kv.Value;
                if (e == null || !e.Alive || !e.VisibleToLocal) continue;
                Vector3 p = e.transform.position;
                float s = e is BuildingEntity ? 6f : e is Village || e is TradeColony ? 6f : e is ResourceNode ? 4f : 3f;
                Color c = e is ResourceNode ? UiTheme.Gold : e is TradeColony ? new Color(0.95f, 0.95f, 0.95f)
                        : e is Village ? (e.OwnerIndex < 0 ? new Color(0.92f, 0.78f, 0.28f) : Visuals.TeamColor(e.OwnerIndex) * 1.5f) : Visuals.TeamColor(e.OwnerIndex) * 1.5f;
                UiTheme.Fill(new Rect(r.x + (p.x + half) * k - s / 2f, r.yMax - (p.z + half) * k - s / 2f, s, s), c);
            }
            // The fog texture has (0,0) at the south-west corner, as GUI textures are drawn bottom-up.
            if (FogOfWar.Instance != null) GUI.DrawTexture(r, FogOfWar.Instance.Texture);
            if (Event.current.type == EventType.MouseDown && RtsCamera.Instance != null)
            {
                // The mouse is converted from pixels ourselves instead of trusting Event.mousePosition under GUI.matrix.
                Vector2 m2 = UiScale.PixelToGui(new Vector2(Input.mousePosition.x, Input.mousePosition.y));
                if (r.Contains(m2))
                {
                    RtsCamera.Instance.Focus(new Vector3((m2.x - r.x) / k - half, 0f, (r.yMax - m2.y) / k - half));
                    Event.current.Use();
                }
            }
        }

        // ------------------------------------------------------------------ selection panel ---
        void DrawSelectionPanel(PlayerAgent local)
        {
            var sel = SelectionController.Instance;
            float mini = MiniSize, m = UiLayout.Margin;
            float x = m + mini + m;
            float right = UiScale.W - m - AI.AiCommanderPanel.OccupiedWidth;
            var r = new Rect(x, UiScale.H - m - mini, Mathf.Max(260f, right - x), mini);
            var panel = UiPanel.Begin("selection", r);
            float w = panel.InnerWidth;
            float cw = w - UiFit.ScrollBarWidth - 4f;

            Entity single = null;
            string title;
            bool none = sel == null || sel.Selected.Count == 0;
            if (UiStress.Active) title = UiStress.Title;
            else if (none) title = "NO SELECTION";
            else if (sel.Selected.Count == 1)
            {
                single = sel.Selected[0];
                title = single.DisplayName.ToUpper() + (single.OwnerIndex < 0 ? "" : "  -  " + Visuals.TeamName(single.OwnerIndex));
            }
            else title = sel.Selected.Count + " UNITS SELECTED";

            UiFit.Label(title, UiTheme.Header, w, 1);
            GUILayout.Space(2f);
            selectionScroll = UiFit.BeginScroll(selectionScroll, panel.InnerHeight - HeaderH - 4f);
            if (UiStress.Active) DrawStressBody(cw);
            else if (none) UiFit.Text("Select workers to build and gather, a headquarters or production building to train, a technology building to research.", UiTheme.Wrap, cw);
            else if (single != null) DrawSingle(single, local, sel, cw);
            else DrawGroup(sel, local, cw);
            if (!none && !UiStress.Active) DrawExploreButton(sel, cw);
            UiFit.EndScroll();
            panel.End();
        }

        /// <summary>With scouts selected: one button that sends them to uncover the whole map by themselves (AutoExplore).</summary>
        void DrawExploreButton(SelectionController sel, float cw)
        {
            var scouts = new List<int>(); bool allExploring = true;
            foreach (var e in sel.Selected)
                if (e is UnitEntity u && u.Alive && u.IsMine && u.Def.role == "scout") { scouts.Add(u.EntityId); allExploring &= AutoExplore.IsExploring(u.EntityId); }
            if (scouts.Count == 0) return;
            if (allExploring)
            {
                if (UiFit.Button("Exploring the map...", "click to stop", cw, 40f, UiTheme.Button, "The scouts keep going to the nearest unexplored place until the map is uncovered.\nAny other order also stops it.")) { AutoExplore.Cancel(scouts); foreach (int id in scouts) PlayerAgent.Local.Send(new GameCommand { Kind = CommandKind.Stop, Ids = new[] { id } }); }
            }
            else if (UiFit.Button("Explore the whole map", scouts.Count + " scout(s) go by themselves", cw, 40f, UiTheme.Button, "Sends the selected scouts, one after another, to the nearest place you have not explored yet, until the whole map is uncovered."))
                AutoExplore.Start(scouts);
        }

        void DrawStressBody(float cw)
        {
            UiFit.Text("Health 2200 / 2200", UiTheme.Label, cw);
            UiFit.Text(UiStress.StressStats, UiTheme.Small, cw);
            UiFit.Text(UiStress.StressQueue, UiTheme.Small, cw);
            commands.Clear();
            commands.AddRange(UiStress.Commands());
            DrawCommandGrid(commands, cw);
            UiFit.Text("Shift+click trains 5.", UiTheme.Small, cw);
        }

        void DrawSingle(Entity e, PlayerAgent local, SelectionController sel, float cw)
        {
            if (e is ResourceNode node) { UiFit.Text("Remaining: " + node.Amount + " " + node.TypeId, UiTheme.Label, cw); return; }
            if (e is Village village) { DrawVillage(village, local, sel, cw); return; }
            if (e is TradeColony colony) { TradePanel.DrawColony(colony, local, sel, cw); return; }
            UiFit.Text("Health " + Mathf.CeilToInt(e.Hp) + " / " + Mathf.CeilToInt(e.MaxHp), UiTheme.Label, cw);

            if (e is UnitEntity u)
            {
                UiFit.Text(u.Def.role + "  |  damage " + u.Def.damage + "  range " + u.Def.range + "  speed " + u.Def.speed + "  |  " + u.UnitState
                           + (u.CarryAmount > 0 ? "  |  carrying " + u.CarryAmount : ""), UiTheme.Small, cw);
                if (u.IsMine && u.Def.abilities != null)
                    foreach (var a in u.Def.abilities)
                        UiFit.Text(AbilityHelp(a), UiTheme.Small, cw);
                if (u.IsMine && u.Def.IsWorker) DrawBuildMenu(local, sel, cw);
                if (u.IsMine && u.IsCaravan) TradePanel.DrawCaravan(u, local, cw);
                return;
            }
            var b = (BuildingEntity)e;
            if (b.IsMine && b.Completed && local.Faction != null && GameDatabase.Catalog.MissionTreeOf(local.Faction.id)?.Def.centerBuilding == b.Def.id)
                if (UiFit.Button("Open the mission tree", "plans, quotas, rewards (G)", cw, 36f, UiTheme.Button, "The mission tree of your bloc: missions ask for results and cost nothing.")) MissionPanel.Open = true;
            if (b.CaptureProgress > 0.005f)
                UiFit.TextColored((b.IsMine ? "BEING CAPTURED: " : "Capturing: ") + Mathf.RoundToInt(b.CaptureProgress * 100f) + "%", UiTheme.Gold, UiTheme.Label, cw);
            if (b.Def.CanShoot)
                UiFit.Text("Gun: damage " + b.Def.damage + "  range " + b.Def.range + "  every " + b.Def.cooldown + " s", UiTheme.Small, cw);
            if (!b.Completed) { UiFit.Text("Under construction: " + Mathf.RoundToInt(b.BuildProgress * 100f) + "%", UiTheme.Label, cw); return; }
            if (!b.IsMine) return;

            if (b.QueueCount > 0)
            {
                var names = new List<string>();
                for (int i = 0; i < b.QueueCount; i++) names.Add(GameDatabase.UnitAt(b.QueueAt(i)).name);
                UiFit.Text("Queue (" + Mathf.RoundToInt(b.QueueProgress * 100f) + "%): " + string.Join(", ", names), UiTheme.Small, cw);
            }
            if (b.ResearchTech >= 0)
                UiFit.Text("Researching " + GameDatabase.TechAt(b.ResearchTech).name + ": " + Mathf.RoundToInt(b.ResearchProgress * 100f) + "%", UiTheme.Small, cw);

            commands.Clear();
            foreach (string id in b.Def.trains)
            {
                var unit = GameDatabase.Unit(id);
                if (!Rules.IsAvailable(unit.faction, local.Faction?.id)) continue;      // the other bloc's units do not show up at all
                string why = GameRules.CheckTrain(local, GameRules.BudgetOf(local), unit, 1);
                if (why == null && b.QueueCount >= GameRules.MaxQueue) why = "Production queue is full";
                commands.Add(Item(local, unit.name, unit.CostSet, why, KindTrain, id));
            }
            foreach (string id in b.Def.researches)
            {
                var tech = GameDatabase.Tech(id);
                if (GameRules.HasTech(local, tech.id) || !Rules.IsAvailable(tech.faction, local.Faction?.id)) continue;
                string why = GameRules.CheckResearch(local, GameRules.BudgetOf(local), tech);
                if (why == null && b.ResearchTech >= 0) why = "This bureau is already researching";
                commands.Add(Item(local, tech.name, tech.CostSet, why, KindResearch, id));
            }
            int clicked = DrawCommandGrid(commands, cw);
            if (clicked >= 0)
            {
                var item = commands[clicked];
                if (item.kind == KindTrain)
                    local.Send(new GameCommand { Kind = CommandKind.Train, A = b.EntityId, B = GameDatabase.Unit(item.id).index, C = Event.current.shift ? 5 : 1 });
                else
                    local.Send(new GameCommand { Kind = CommandKind.Research, A = b.EntityId, B = GameDatabase.Tech(item.id).index });
            }
            if (b.Def.trains.Length > 0) UiFit.Text("Shift+click trains 5.", UiTheme.Small, cw);
            if (SupportRules.CheckDemolish(local.PlayerIndex, SupportAdapter.Of(b)) == null)
            {
                var back = catalogRefund(b);
                if (UiFit.Button("Demolish", "Refund: " + back, cw, 28f, UiTheme.Button, "Pull this building down for a part of its price back (and what was in production).\nCannot be undone."))
                    local.Send(new GameCommand { Kind = CommandKind.Demolish, A = b.EntityId });
            }
        }

        static string catalogRefund(BuildingEntity b)
            => GameDatabase.Catalog.Describe(SupportRules.DemolishRefundFor(b.Def.CostSet, b.Completed), PlayerAgent.Local?.Faction);

        static string AbilityHelp(AbilityDef a)
        {
            switch (a.kind)
            {
                case AbilityKinds.Repair: return "Repairs buildings and vehicles (right click a damaged one); costs " + Mathf.RoundToInt(SupportRules.RepairCostFraction * 100f) + "% of the price for a full repair.";
                case AbilityKinds.Heal: return "Heals infantry for free (right click a wounded one).";
                case AbilityKinds.Capture: return "Captures enemy buildings below half health (right click one).";
                case AbilityKinds.Aura: return "Aura: +" + Mathf.RoundToInt(a.value * 100f) + "% " + a.stat + " to friends within " + a.range + ".";
            }
            return a.kind;
        }

        /// <summary>The panel of a neutral village: who holds it, what it yields, the tribute and the button that pays it.</summary>
        void DrawVillage(Village v, PlayerAgent local, SelectionController sel, float cw)
        {
            var catalog = GameDatabase.Catalog;
            var def = Village.Def;
            var cost = VillageRules.TributeCost(def, catalog);
            var give = VillageRules.Yield(def, catalog);
            string who = v.OwnerIndex < 0 ? "Neutral: its militia fires at any unit that comes near." : v.IsMine ? "Yours." : "Held by " + Visuals.TeamName(v.OwnerIndex) + ".";
            UiFit.Text(who, UiTheme.Label, cw);
            UiFit.Text("Yields " + catalog.Describe(give, local.Faction) + " every " + Mathf.RoundToInt(def.interval) + " seconds to its owner and sees around itself.", UiTheme.Small, cw);
            UiFit.Text("Tribute: " + catalog.Describe(cost, local.Faction) + " - pay it with one of your units standing next to the village (within 5 units). A village whose owner has units beside it cannot be bought away.", UiTheme.Small, cw);
            // the units of mine that stand close enough (selected ones first)
            bool near = false, ownersNear = false;
            foreach (var u in World.Units)
            {
                if (!u.Alive) continue;
                float d = World.FlatDistance(u.transform.position, v.transform.position);
                if (u.IsMine && d <= def.tributeRange + v.Radius) near = true;
                if (v.OwnerIndex >= 0 && u.OwnerIndex == v.OwnerIndex && d <= def.holdRange + v.Radius) ownersNear = true;
            }
            string why = VillageRules.CheckTribute(local.PlayerIndex, v.OwnerIndex, near, ownersNear, cost, GameRules.BudgetOf(local));
            var item = Item(local, v.OwnerIndex < 0 ? "Pay tribute" : "Buy the village", cost, why, KindBuild, "tribute");
            commands.Clear(); commands.Add(item);
            if (v.IsMine) { UiFit.Text("This village is yours.", UiTheme.Small, cw); return; }
            if (DrawCommandGrid(commands, cw) >= 0)
            {
                var ids = new List<int>();
                foreach (var u in World.Units) if (u.Alive && u.IsMine && World.FlatDistance(u.transform.position, v.transform.position) <= def.tributeRange + v.Radius) ids.Add(u.EntityId);
                if (ids.Count > GameCommand.MaxIds) ids.RemoveRange(GameCommand.MaxIds, ids.Count - GameCommand.MaxIds);
                local.Send(new GameCommand { Kind = CommandKind.Tribute, A = v.EntityId, Ids = ids.ToArray() });
            }
        }

        void DrawGroup(SelectionController sel, PlayerAgent local, float cw)
        {
            var counts = new Dictionary<string, int>();
            bool anyWorker = false;
            foreach (var e in sel.Selected)
            {
                counts.TryGetValue(e.DisplayName, out int n); counts[e.DisplayName] = n + 1;
                if (e is UnitEntity u && u.IsMine && u.Def.IsWorker) anyWorker = true;
            }
            var parts = new List<string>();
            foreach (var kv in counts) parts.Add(kv.Value + " x " + kv.Key);
            UiFit.Text(string.Join("   ", parts), UiTheme.Wrap, cw);
            if (anyWorker) DrawBuildMenu(local, sel, cw);
        }

        void DrawBuildMenu(PlayerAgent local, SelectionController sel, float cw)
        {
            UiFit.Text("BUILD", UiTheme.Small, cw);
            commands.Clear();
            foreach (var def in GameDatabase.Buildings)
            {
                if (!def.buildable || !Rules.IsAvailable(def.faction, local.Faction?.id)) continue;
                commands.Add(Item(local, def.name, def.CostSet, GameRules.CheckBuild(local, GameRules.BudgetOf(local), def), KindBuild, def.id));
            }
            int clicked = DrawCommandGrid(commands, cw);
            if (clicked >= 0) sel.BeginPlacement(GameDatabase.Building(commands[clicked].id));
            if (sel.PendingBuild != null)
                UiFit.TextColored("Click the map to place the " + sel.PendingBuild.name + " (right click cancels).", UiTheme.Gold, UiTheme.Small, cw);
        }

        /// <summary>
        /// A command button's texts: the price, what the player has of the resources it needs, and - when the player cannot afford it -
        /// exactly how much of each is missing ("Short: 40 steel, 20 grain" on the button, the full account in the tooltip).
        /// </summary>
        static CommandItem Item(PlayerAgent local, string title, ResourceSet price, string why, int kind, string id)
        {
            var catalog = GameDatabase.Catalog;
            var faction = local.Faction;
            var stock = local.StockSet();
            var missing = catalog.NewResourceSet();
            var haveParts = new List<string>();
            for (int r = 0; r < price.Count; r++)
            {
                if (price[r] <= 0) continue;
                haveParts.Add(stock[r] + " " + (catalog.Resources[r].IsTradeOnly ? catalog.ResourceName(r, faction) : catalog.Resources[r].id.Replace('_', ' ')));
                if (price[r] > stock[r]) missing[r] = price[r] - stock[r];
            }
            string cost = catalog.Describe(price, faction);
            string tip = title + "\nCost: " + cost + "\nYou have: " + (haveParts.Count == 0 ? "-" : string.Join(", ", haveParts));
            string subtitle = null;
            if (!missing.IsFree)
            {
                string shortBy = catalog.Describe(missing, faction);
                tip += "\nMissing: " + shortBy;
                if (why != null && why.StartsWith("Insufficient resources")) subtitle = "Short: " + shortBy;
            }
            if (why != null && !why.StartsWith("Insufficient resources")) tip += "\nBlocked: " + why;
            return new CommandItem { title = title, cost = cost, blockedBy = why, subtitle = subtitle, tip = tip, kind = kind, id = id };
        }

        /// <summary>
        /// A wrapping grid of equally wide buttons (greyed out, with the rule that blocks them, when the
        /// action is illegal). The column count follows the width, so a narrow panel gets fewer columns
        /// instead of clipped buttons. Returns the index of the clicked item, or -1.
        /// </summary>
        static int DrawCommandGrid(List<CommandItem> items, float width)
        {
            const float minButton = 138f, buttonH = 54f;
            int cols = UiFit.Columns(width, minButton, Gap);
            float bw = UiFit.ItemWidth(width, cols, Gap);
            int clicked = -1;
            var flow = UiFit.Flow.Begin(width, Gap);
            for (int i = 0; i < items.Count; i++)
            {
                flow.Next(bw);
                // A blocked button is dimmed, not disabled: IMGUI shows no tooltip over a disabled control, and the tooltip is where the
                // player reads what is missing. Its click is ignored.
                bool blocked = items[i].blockedBy != null;
                var oldColor = GUI.color;
                if (blocked) GUI.color = new Color(1f, 1f, 1f, 0.5f);
                bool pressed = UiFit.Button(items[i].title, items[i].subtitle ?? items[i].blockedBy ?? items[i].cost, bw, buttonH, null, items[i].tip);
                GUI.color = oldColor;
                if (pressed && !blocked && GUI.enabled) clicked = i;
            }
            flow.End();
            return clicked;
        }

        // ------------------------------------------------------------------ misc --------------
        void DrawToast()
        {
            string text = UiStress.Active ? UiStress.ToastText : GameEvents.ToastText;
            if (!UiStress.Active && (Time.time > GameEvents.ToastUntil || string.IsNullOrEmpty(text))) return;
            float w = Mathf.Min(UiScale.W - 40f, 520f);
            var style = UiTheme.CenterWrap;
            string safe = UiFit.Safe(text, style, w - 16f);
            float h = UiFit.TextHeight(safe, style, w - 16f) + 10f;
            var r = new Rect((UiScale.W - w) / 2f, UiLayout.TopBarH + 8f, w, h);
            UiTheme.Fill(r, new Color(0.45f, 0.06f, 0.05f, 0.92f));
            GUI.Label(new Rect(r.x + 8f, r.y + 4f, r.width - 16f, r.height - 6f), safe, style);
        }

        static Rect CenterBox(string text)
        {
            float w = Mathf.Min(UiScale.W - 40f, 600f);
            var style = UiTheme.CenterWrap;
            string safe = UiFit.Safe(text, style, w - 20f);
            float h = UiFit.TextHeight(safe, style, w - 20f) + 16f;
            var r = new Rect((UiScale.W - w) / 2f, UiScale.H / 2f - h / 2f, w, h);
            UiTheme.Fill(r, new Color(0.09f, 0.09f, 0.10f, 0.92f));
            GUI.Label(new Rect(r.x + 10f, r.y + 8f, r.width - 20f, r.height - 12f), safe, style);
            return r;
        }

        void DrawResult(ZvezdaNetwork net, PlayerAgent local, MatchState match)
        {
            bool won = match.WinnerIndex == local.PlayerIndex;
            string word = won ? "VICTORY" : "DEFEAT";
            string mine = local.Faction != null ? local.Faction.name : "your bloc";
            string theirs = "enemy";
            string myCapital = GameDatabase.Catalog.CapitalOf(local.Faction).name;
            string theirCapital = myCapital;
            foreach (var other in World.Players)
                if (other != null && other.IsSpawned && other != local && other.Faction != null) { theirs = other.Faction.name; theirCapital = GameDatabase.Catalog.CapitalOf(other.Faction).name; break; }
            string msg = net.SurrenderedLocally && !won ? "You surrendered. The " + theirs + " wins the match."
                       : match.WinnerIndex < 0 ? "Nobody is left standing."
                       : won ? "The " + mine + " is victorious: the " + theirs + " " + theirCapital + " has fallen."
                             : "The " + mine + " " + myCapital + " was destroyed. The " + theirs + " prevails.";
            float w = Mathf.Min(UiScale.W - 40f, 520f);
            var style = UiTheme.CenterWrap;
            string safe = UiFit.Safe(msg, style, w - 24f);
            float msgH = UiFit.TextHeight(safe, style, w - 24f);
            float h = 8f + 60f + 6f + msgH + 14f + 30f + 14f;
            var r = new Rect((UiScale.W - w) / 2f, (UiScale.H - h) / 2f, w, h);
            UiState.Block(r);
            UiTheme.Fill(r, won ? new Color(0.5f, 0.07f, 0.05f, 0.95f) : new Color(0.1f, 0.1f, 0.11f, 0.95f));
            GUI.Label(new Rect(r.x, r.y + 8f, r.width, 60f), word, UiFit.ShrinkToFit(word, UiTheme.Title, w - 20f));
            GUI.Label(new Rect(r.x + 12f, r.y + 74f, r.width - 24f, msgH), safe, style);
            string leaveLabel = net.IsSingle ? "BACK TO MENU" : "LEAVE MATCH";
            float leaveW = UiFit.ButtonWidth(leaveLabel, 160f);
            if (GUI.Button(new Rect(r.center.x - leaveW / 2f, r.yMax - 44f, leaveW, 30f), leaveLabel, UiTheme.Button)) net.LeaveSession();
        }
    }
}
