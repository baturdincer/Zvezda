using System.Collections.Generic;
using UnityEngine;

namespace Zvezda
{
    /// <summary>
    /// The trade screens (phase 10): the market panel (prices, trend, buy and sell, the log of what trading has earned), the trade colony panel (what it
    /// pays, how much room it has, send caravans) and the caravan panel (what it carries, which good to load). Everything is placed with the Phase 1 helpers
    /// (UiPanel, UiFit): widths come from the panel, long text wraps or is cut with an ellipsis.
    /// </summary>
    public static class TradePanel
    {
        public static bool Open;
        /// <summary>M toggles the market panel. Read in Update (Input.GetKeyDown is unreliable inside OnGUI).</summary>
        public static void HandleHotkey() { if (!UiState.TextFocused && Input.GetKeyDown(KeyCode.M)) Open = !Open; }
        /// <summary>The good new trips are loaded with (index in trade.json), how many lots, and whether the caravan keeps going back and forth.</summary>
        public static int Good, Lots = 1;
        public static bool Repeat;
        static Vector2 scroll;
        const float Gap = 4f;

        static TradeBook Book => GameDatabase.Catalog.Trade;
        public static int GoodResource => Book != null && Good >= 0 && Good < Book.TradableCount ? Book.Tradable(Good).resource : -1;

        static string Money(PlayerAgent p) => GameDatabase.Catalog.ResourceName(TradeRules.CurrencyIndex(GameDatabase.Catalog), p.Faction);
        static string GoodName(int tradable) => Book.Tradable(tradable).id.Replace('_', ' ');

        // ------------------------------------------------------------------ market panel --------------------------------------------
        public static void DrawMarket(PlayerAgent local)
        {
            if (Book == null || local == null || World.Market == null || World.Market.Sim == null || !World.IsPlaying) return;
            float m = UiLayout.Margin, y = UiLayout.TopBarH + m;
            var button = new Rect(m, y, UiFit.ButtonWidth("MARKET (M)", 96f), 24f);
            UiState.Block(button);
            if (GUI.Button(button, "MARKET (M)", UiTheme.Button)) Open = !Open;
            MissionPanel.DrawButton(local, button.xMax + 6f, y);
            if (!Open) return;

            var market = World.Market.MarketOf(local);
            if (market == null) return;
            float w = Mathf.Clamp(UiScale.W * 0.30f, 330f, 430f);
            float h = Mathf.Clamp(UiScale.H * 0.62f, 260f, 520f);
            var r = new Rect(m, y + 28f, w, h);
            var panel = UiPanel.Begin("market", r);
            float pw = panel.InnerWidth, cw = pw - UiFit.ScrollBarWidth - 4f;
            UiFit.Label("MARKET  -  " + market.name, UiTheme.Header, pw, 1);
            scroll = UiFit.BeginScroll(scroll, panel.InnerHeight - 30f);
            bool built = MarketState.HasMarketBuilding(local);
            if (!built)
                UiFit.TextColored("Build a " + GameDatabase.BuildingAt(market.buildingIndex).name + " to trade here.", UiTheme.Gold, UiTheme.Label, cw);
            UiFit.Text(market.Floating
                ? "Free market: prices move with every trade, swing a little by themselves and drift back to the average. " + Mathf.RoundToInt(market.commission * 100f) + "% commission."
                : "Planned rates: the state buys " + Mathf.RoundToInt(market.spread * 100f) + "% under and sells " + Mathf.RoundToInt(market.spread * 100f) + "% over the plan price. No commission; each good has a daily quota of "
                  + market.dailyQuotaLots + " lots.", UiTheme.Small, cw);

            GUILayout.BeginHorizontal();
            UiFit.Label("Lots per trade (" + Book.LotSize + " units each)", UiTheme.Small, cw * 0.58f, 1);
            if (GUILayout.Button("-", UiTheme.Button, GUILayout.Width(26f))) Lots = Mathf.Max(1, Lots - (Event.current.shift ? 5 : 1));
            GUILayout.Label(Lots.ToString(), UiTheme.Center, GUILayout.Width(36f));
            if (GUILayout.Button("+", UiTheme.Button, GUILayout.Width(26f))) Lots = Mathf.Min(Book.MaxLots, Lots + (Event.current.shift ? 5 : 1));
            GUILayout.EndHorizontal();
            Lots = Mathf.Clamp(Lots, 1, Book.MaxLots);

            float labelW = cw * 0.42f, buttonW = (cw - labelW - 3f * Gap) * 0.5f;
            for (int t = 0; t < Book.TradableCount; t++)
            {
                var res = Book.Tradable(t);
                float buy = World.Market.UnitPrice(local, t, true), sell = World.Market.UnitPrice(local, t, false);
                int trend = World.Market.TrendOf(local, t);
                var buyQ = World.Market.Quote(local, t, true, Lots);
                var sellQ = World.Market.Quote(local, t, false, Lots);
                int stock = local.Stock(res.resource);
                string buyWhy = BlockReason(local, buyQ, true, res.resource, built);
                string sellWhy = BlockReason(local, sellQ, false, res.resource, built);

                GUILayout.BeginHorizontal();
                GUILayout.BeginVertical(GUILayout.Width(labelW));
                var oldC = GUI.contentColor; GUI.contentColor = trend > 0 ? UiTheme.Bad : trend < 0 ? UiTheme.Good : UiTheme.Cream;   // dearer is bad news for a buyer
                GUILayout.Label(GoodName(t) + (trend > 0 ? "  UP" : trend < 0 ? "  DOWN" : "  ="), UiTheme.Label, GUILayout.Width(labelW));
                GUI.contentColor = oldC;
                string quota = market.dailyQuotaLots > 0 ? "  quota " + World.Market.Sim.QuotaLeft(market, local.PlayerIndex, t) + "/" + market.dailyQuotaLots : "";
                GUILayout.Label("buy " + buy.ToString("0.00") + "  sell " + sell.ToString("0.00") + "  have " + stock + quota, UiTheme.Small, GUILayout.Width(labelW));
                GUILayout.EndVertical();
                if (TradeButton("BUY", buyQ.Ok ? buyQ.Total + " " + Money(local) : "-", buyWhy, buttonW, TradeTip(local, true, t, buyQ, buyWhy)))
                    local.Send(new GameCommand { Kind = CommandKind.MarketTrade, A = res.resource, B = 1, C = Lots });
                if (TradeButton("SELL", sellQ.Ok ? "+" + sellQ.Total + " " + Money(local) : "-", sellWhy, buttonW, TradeTip(local, false, t, sellQ, sellWhy)))
                    local.Send(new GameCommand { Kind = CommandKind.MarketTrade, A = res.resource, B = 2, C = Lots });
                GUILayout.EndHorizontal();
                GUILayout.Space(2f);
            }

            UiFit.Label("TRADE LOG", UiTheme.Header, cw, 1);
            int shown = 0;
            for (int i = GameEvents.Entries.Count - 1; i >= 0 && shown < Book.Def.journalSize; i--)
            {
                var e = GameEvents.Entries[i];
                if (!IsTradeEvent(e.type)) continue;
                int age = Mathf.RoundToInt(Time.time - e.time);
                UiFit.TextColored(FormatAge(age) + "  " + e.detail, e.type == "CARAVAN_LOST" ? UiTheme.Bad : e.type == "TRADE_ROUTE" ? UiTheme.Good : UiTheme.Cream, UiTheme.Small, cw);
                shown++;
            }
            if (shown == 0) UiFit.Text("Nothing traded yet.", UiTheme.Small, cw);
            UiFit.EndScroll();
            panel.End();
        }

        public static bool IsTradeEvent(string type) => type == "TRADE_MARKET" || type == "TRADE_ROUTE" || type == "CARAVAN_LOST";
        static string FormatAge(int s) => s < 60 ? s + "s ago" : s / 60 + "m ago";

        static string BlockReason(PlayerAgent local, TradeQuote q, bool buy, int resource, bool built)
        {
            if (!built) return "no market building";
            if (!q.Ok) return q.Error;
            if (buy ? local.Stock(TradeRules.CurrencyIndex(GameDatabase.Catalog)) < q.Total : local.Stock(resource) < q.Units) return "not enough";
            return null;
        }

        static string TradeTip(PlayerAgent local, bool buy, int t, TradeQuote q, string why)
        {
            string s = (buy ? "Buy " : "Sell ") + q.Units + " " + GoodName(t);
            if (q.Ok) s += "\n" + (buy ? "Cost " : "Proceeds ") + q.Total + " " + Money(local) + "\nPrice after the trade: " + (q.NewMul * Book.Tradable(t).basePrice).ToString("0.00") + " per unit (mid)";
            if (why != null) s += "\nBlocked: " + why;
            return s;
        }

        static bool TradeButton(string title, string sub, string blockedBy, float width, string tip)
        {
            var old = GUI.color;
            if (blockedBy != null) GUI.color = new Color(1f, 1f, 1f, 0.5f);
            bool pressed = UiFit.Button(title, sub, width, 40f, null, tip);
            GUI.color = old;
            return pressed && blockedBy == null && GUI.enabled;
        }

        // ------------------------------------------------------------------ colony panel --------------------------------------------
        public static void DrawColony(TradeColony c, PlayerAgent local, SelectionController sel, float cw)
        {
            var kind = c.Kind;
            if (Book == null || kind == null || World.Market == null || World.Market.Sim == null) { UiFit.Text("A neutral trade colony.", UiTheme.Wrap, cw); return; }
            var market = World.Market.MarketOf(local);
            var zone = GameDatabase.Zone(c.Zone);
            UiFit.Text("A neutral trade colony in the " + (zone != null ? zone.name : c.Zone) + ". It cannot be attacked or owned; it buys goods from caravans and pays in " + Money(local) + ".", UiTheme.Wrap, cw);

            var idle = IdleCaravans(local);
            var first = idle.Count > 0 ? idle[0] : null;
            var home = first != null ? UnitEntity.FindHomeFor(first, c.transform.position) : null;
            float distance = home != null ? World.FlatDistance(home.transform.position, c.transform.position) : 0f;
            if (home != null) UiFit.Text("Road from your " + home.Def.name + ": " + Mathf.RoundToInt(distance) + " (the longer, the better the price).", UiTheme.Small, cw);
            else UiFit.Text("You have no trade caravan. Train one at " + CaravanDepotName(local) + ".", UiTheme.Small, cw);

            int cols = UiFit.Columns(cw, 150f, Gap);
            float bw = UiFit.ItemWidth(cw, cols, Gap);
            var flow = UiFit.Flow.Begin(cw, Gap);
            foreach (var d in kind.demand)
            {
                var res = Book.Tradable(d.tradable);
                flow.Next(bw);
                float room = c.DemandLeft(d.tradable);
                int units = Mathf.Max(1, Lots) * Book.LotSize;
                string title = "Send " + GoodName(d.tradable);
                string sub = "room " + Mathf.RoundToInt(room / kind.stockCap * 100f) + "%";
                string why = null, tip = GoodName(d.tradable) + ": the colony pays " + d.mul.ToString("0.00") + " x the base price when it is empty, down to " + Mathf.RoundToInt(kind.floorMul * 100f) + "% of that when it is full of your goods.";
                if (home != null && market != null)
                {
                    var q = World.Market.Sim.QuoteRoute(kind, market, World.Market.Sim.MulOf(market, d.tradable), d.tradable, units, room, distance);
                    if (q.Ok) { sub = "+" + q.Profit + " " + Money(local) + " a trip, room " + Mathf.RoundToInt(room / kind.stockCap * 100f) + "%"; tip += "\n" + units + " units pay " + q.Revenue + " here against " + q.HomeValue + " at your market (price per unit " + q.UnitPrice.ToString("0.00") + ")."; }
                    why = TradeRules.CheckStartRoute(GameDatabase.Catalog, World.Market.Sim, local.FactionIndex, first.Def.index, true, GameRules.BudgetOf(local), c.KindIndex, res.resource, Mathf.Max(1, Lots), distance);
                    if (why != null) { sub = why; tip += "\nBlocked: " + why; }
                }
                else why = "no caravan";
                var old = GUI.color; if (why != null) GUI.color = new Color(1f, 1f, 1f, 0.5f);
                bool pressed = UiFit.Button(title, sub, bw, 54f, null, tip);
                GUI.color = old;
                if (pressed && why == null && GUI.enabled)
                {
                    Good = d.tradable;
                    SendRoute(local, c, res.resource, Mathf.Max(1, Lots), Repeat, idle);
                }
            }
            flow.End();
            DrawLotsAndRepeat(cw);
            UiFit.Text("Caravans are unarmed: an enemy that catches one takes its load. Right click a colony with a caravan selected to send it with the chosen good.", UiTheme.Small, cw);
        }

        static string CaravanDepotName(PlayerAgent local)
        {
            if (Book == null) return "a depot";
            foreach (var c in Book.Caravans)
            {
                var u = GameDatabase.Unit(c.unit);
                if (u != null && Rules.IsAvailable(u.faction, local.Faction?.id)) return GameDatabase.Building(u.trainedAt).name;
            }
            return "a depot";
        }

        static void DrawLotsAndRepeat(float cw)
        {
            GUILayout.BeginHorizontal();
            UiFit.Label("Lots per caravan (" + Book.LotSize + " units)", UiTheme.Small, cw * 0.5f, 1);
            if (GUILayout.Button("-", UiTheme.Button, GUILayout.Width(26f))) Lots = Mathf.Max(1, Lots - 1);
            GUILayout.Label(Lots.ToString(), UiTheme.Center, GUILayout.Width(30f));
            if (GUILayout.Button("+", UiTheme.Button, GUILayout.Width(26f))) Lots = Mathf.Min(Book.MaxLots, Lots + 1);
            GUILayout.EndHorizontal();
            Repeat = GUILayout.Toggle(Repeat, "Keep going back and forth (stops when the colony is full or you run out)", UiTheme.Toggle, GUILayout.Width(cw));
        }

        /// <summary>Sends the idle (selected first) caravans with `tradable` to the nearest found colony that buys it; says why when none can go.</summary>
        static void AutoSend(PlayerAgent local, int tradable)
        {
            var idle = IdleCaravans(local);
            var fog = FogOfWar.Instance;
            if (idle.Count == 0 || fog == null || World.Market == null || World.Market.Sim == null) { GameEvents.Toast("No idle caravan"); return; }
            var res = Book.Tradable(tradable);
            if (UnitEntity.FindHomeFor(idle[0]) == null) { GameEvents.Toast("No depot to start from"); return; }
            TradeColony best = null; float bestD = float.MaxValue; int bestLots = 0; string why = "No colony found yet: explore with a scout";
            var cap = Book.CaravanOf(idle[0].Def.index);
            foreach (var c in World.Colonies)
            {
                if (c == null || !c.Alive || !fog.IsExplored(c.transform.position) || c.Kind == null || TradeBook.DemandSlot(c.Kind, tradable) < 0) continue;
                var home = UnitEntity.FindHomeFor(idle[0], c.transform.position);
                float d = World.FlatDistance(home.transform.position, c.transform.position);
                int lots = Mathf.Min(Mathf.Min(Book.MaxLots, cap.capacity / Book.LotSize), local.Stock(res.resource) / Book.LotSize);
                if (lots < 1) { why = "Not enough " + GoodName(tradable) + " (a lot is " + Book.LotSize + ")"; continue; }
                string err = TradeRules.CheckStartRoute(GameDatabase.Catalog, World.Market.Sim, local.FactionIndex, idle[0].Def.index, true, GameRules.BudgetOf(local), c.KindIndex, res.resource, lots, d);
                if (err != null) { why = err; continue; }
                float near = World.FlatDistance(idle[0].transform.position, c.transform.position);       // the colony closest to the caravan itself
                if (near < bestD) { bestD = near; best = c; bestLots = lots; }
            }
            if (best == null) { GameEvents.Toast(why); return; }
            SendRoute(local, best, res.resource, bestLots, Repeat, idle);
        }

        public static List<UnitEntity> IdleCaravans(PlayerAgent local)
        {
            var list = new List<UnitEntity>();
            var sel = SelectionController.Instance;
            if (sel != null) foreach (var e in sel.Selected) if (e is UnitEntity u && u.Alive && u.IsMine && u.IsCaravan && u.RouteState == RouteStates.None && u.CargoAmount == 0) list.Add(u);
            if (list.Count > 0) return list;                                    // the selected ones first: they are what the player means
            foreach (var u in World.Units) if (u.Alive && u.IsMine && u.IsCaravan && u.RouteState == RouteStates.None && u.CargoAmount == 0 && u.Proceeds == 0) list.Add(u);
            return list;
        }

        public static void SendRoute(PlayerAgent local, TradeColony c, int resource, int lots, bool repeat, List<UnitEntity> caravans)
        {
            var ids = new List<int>();
            foreach (var u in caravans) ids.Add(u.EntityId);
            if (ids.Count == 0) return;
            SelectionController.Send(new GameCommand { Kind = CommandKind.StartRoute, A = c.EntityId, B = resource, C = lots, X = repeat ? 1f : 0f }, ids);
        }

        // ------------------------------------------------------------------ caravan panel -------------------------------------------
        public static void DrawCaravan(UnitEntity u, PlayerAgent local, float cw)
        {
            if (Book == null) return;
            string money = Money(local);
            if (u.RouteState == RouteStates.None && u.CargoAmount == 0)
            {
                var cap = Book.CaravanOf(u.Def.index);
                UiFit.Text("Idle. Carries up to " + (cap != null ? cap.capacity : 0) + " units. Pick a good and the number of lots, then select a trade colony and press Send - or right click a colony now.", UiTheme.Small, cw);
                UiFit.Text("Pick a good: the caravan loads as much as it can carry and drives to the colony nearest to it that you have found and that buys it.", UiTheme.Small, cw);
                int cols = UiFit.Columns(cw, 96f, Gap);
                float bw = UiFit.ItemWidth(cw, cols, Gap);
                var flow = UiFit.Flow.Begin(cw, Gap);
                for (int t = 0; t < Book.TradableCount; t++)
                {
                    flow.Next(bw);
                    bool pressed = UiFit.Button(GoodName(t), local.Stock(Book.Tradable(t).resource) + " in stock", bw, 38f, null, "Send " + GoodName(t) + " to the colony nearest to the caravan that buys it");
                    if (Good == t) UiTheme.Frame(GUILayoutUtility.GetLastRect(), new Color(0.85f, 0.1f, 0.08f), 3f);      // the chosen good: red band around it
                    if (pressed) { Good = t; AutoSend(local, t); }
                }
                flow.End();
                Repeat = GUILayout.Toggle(Repeat, "Keep going back and forth (stops when the colony is full or you run out)", UiTheme.Toggle, GUILayout.Width(cw));
                return;
            }
            string state = u.RouteState == RouteStates.ToColony ? "On the way to the colony" : u.RouteState == RouteStates.Selling ? "Selling at the colony" : u.RouteState == RouteStates.Returning ? "Driving home" : "Waiting";
            UiFit.Text(state + (u.CargoAmount > 0 ? "  |  carrying " + u.CargoAmount + " " + GameDatabase.Catalog.Resources[Mathf.Clamp(u.CargoResource, 0, GameDatabase.ResourceCount - 1)].id.Replace('_', ' ') : "")
                       + (u.Proceeds > 0 ? "  |  bringing home " + u.Proceeds + " " + money : ""), UiTheme.Label, cw);
            UiFit.Text("Stop (S) turns it back home. An unescorted caravan under fire loses its load.", UiTheme.Small, cw);
        }
    }
}
