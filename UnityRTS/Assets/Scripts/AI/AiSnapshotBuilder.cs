using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Zvezda.AI
{
    /// <summary>
    /// Security rule 1 - "filter before the model":
    ///
    ///     full world state -> FogOfWar.CanSee(localPlayer) -> AiSafeSnapshot -> gateway -> MCP tool -> LLM
    ///
    /// Hidden state is removed HERE, in code, before anything is serialised. Nothing downstream is
    /// asked to "please ignore" hidden values, because it never receives them.
    /// </summary>
    public static class AiSnapshotBuilder
    {
        static readonly HashSet<string> AllowedEvents = new HashSet<string>
        {
            "UNDER_ATTACK", "UNIT_LOST", "BUILDING_LOST", "ENEMY_SPOTTED", "UNIT_TRAINED",
            "BUILDING_COMPLETED", "RESEARCH_COMPLETED", "RESOURCE_DEPLETED", "COMMAND_REJECTED", "TRADE_MARKET", "TRADE_ROUTE", "CARAVAN_LOST", "MISSION_COMPLETED", "MISSION_FAILED", "MISSION_CLAIMED"
        };

        /// <summary>The gateway's match id: the room's unique id (the session name), cleaned. See RoomRules.MatchId.</summary>
        public static string MatchId(string sessionName) => Zvezda.Lobby.RoomRules.MatchId(sessionName);

        public static AiSafeSnapshot Build(PlayerAgent me, FogOfWar fog, string sessionName)
        {
            var s = new AiSafeSnapshot
            {
                match_id = MatchId(sessionName),
                player_index = me.PlayerIndex,
                faction = (me.Faction ?? GameDatabase.FactionAt(0)).id,
                game_time = World.Match != null ? World.Match.GameTime : 0f,
                population = me.Pop,
                population_cap = me.PopCap
            };
            var gathering = new int[GameDatabase.ResourceCount];
            foreach (var r in GameDatabase.ResourceDefs)
                s.resources.Add(new AiResourceAmount { id = r.id, amount = me.Stock(r.index) });

            // ---- own units (always known to their owner) ----
            var ownGroups = new Dictionary<string, Acc>();
            foreach (var u in World.Units)
            {
                if (!u.Alive || u.OwnerIndex != me.PlayerIndex) continue;
                Add(ownGroups, u.Def.id + "|" + GameDatabase.ZoneAt(u.transform.position).id, u.Hp / u.MaxHp);
                if (!u.Def.IsWorker) continue;
                s.workers.total++;
                var state = u.UnitState;
                if (state == UnitState.Building) s.workers.building++;
                else if (u.AssignedResource >= 0 && u.AssignedResource < gathering.Length) gathering[u.AssignedResource]++;
                else if (state == UnitState.Idle) s.workers.idle++;
            }
            foreach (var r in GameDatabase.ResourceDefs)
                s.workers.on_resource.Add(new AiResourceAmount { id = r.id, amount = gathering[r.index] });
            foreach (var kv in ownGroups)
            {
                var k = kv.Key.Split('|');
                s.own_units.Add(new AiUnitGroup { type = k[0], zone = k[1], count = kv.Value.count, avg_hp_pct = kv.Value.Pct });
            }

            // ---- own buildings ----
            foreach (var b in World.Buildings)
            {
                if (!b.Alive || b.OwnerIndex != me.PlayerIndex) continue;
                var ob = new AiOwnBuilding
                {
                    type = b.Def.id, zone = GameDatabase.ZoneAt(b.transform.position).id,
                    hp_pct = Pct(b.Hp / b.MaxHp), under_construction = !b.Completed
                };
                for (int i = 0; i < b.QueueCount; i++)
                {
                    string unit = GameDatabase.UnitAt(b.QueueAt(i)).id;
                    var last = ob.queue.Count > 0 ? ob.queue[ob.queue.Count - 1] : null;
                    if (last != null && last.unit_type == unit) last.count++;
                    else ob.queue.Add(new AiQueueItem { unit_type = unit, count = 1 });
                }
                if (b.ResearchTech >= 0)
                {
                    var tech = GameDatabase.TechAt(b.ResearchTech);
                    ob.researching = tech.id;
                    s.researching.Add(new AiResearch { tech = tech.id, progress_pct = Pct(b.ResearchProgress) });
                }
                s.own_buildings.Add(ob);
            }

            // ---- enemies: ONLY those the fog of war says this player can see right now ----
            var enemyGroups = new Dictionary<string, Acc>();
            foreach (var u in World.Units)
            {
                if (!u.Alive || u.OwnerIndex == me.PlayerIndex || !fog.CanSee(u)) continue;
                Add(enemyGroups, "unit|" + u.Def.id + "|" + GameDatabase.ZoneAt(u.transform.position).id, u.Hp / u.MaxHp);
            }
            foreach (var b in World.Buildings)
            {
                if (!b.Alive || b.OwnerIndex == me.PlayerIndex || !fog.CanSee(b)) continue;
                Add(enemyGroups, "building|" + b.Def.id + "|" + GameDatabase.ZoneAt(b.transform.position).id, b.Hp / b.MaxHp);
            }
            foreach (var kv in enemyGroups)
            {
                var k = kv.Key.Split('|');
                s.visible_enemies.Add(new AiVisibleEnemy { kind = k[0], type = k[1], zone = k[2], count = kv.Value.count, avg_hp_pct = kv.Value.Pct });
            }

            // ---- resource deposits the player has discovered ----
            var deposits = new Dictionary<string, int>();
            foreach (var n in World.Nodes)
            {
                if (!n.Alive || !fog.CanSee(n)) continue;
                string key = n.TypeId + "|" + GameDatabase.ZoneAt(n.transform.position).id;
                deposits.TryGetValue(key, out int sum);
                deposits[key] = sum + n.Amount;
            }
            foreach (var kv in deposits)
            {
                var k = kv.Key.Split('|');
                s.visible_resources.Add(new AiVisibleResource { type = k[0], zone = k[1], remaining = kv.Value });
            }

            // ---- neutral villages and trade colonies the player has found (the filter is the pure NeutralReport, tested in tools/simtests) ----
            var sightings = new List<NeutralSighting>();
            foreach (var v in World.Villages)
                if (v != null && v.Alive) sightings.Add(new NeutralSighting { Kind = "village", Zone = v.Zone, Owner = v.OwnerIndex, Explored = fog.IsExplored(v.transform.position), Visible = fog.CanSee(v) && fog.IsVisible(v.transform.position), Mine = v.IsMine });
            foreach (var c in World.Colonies)
                if (c != null && c.Alive) sightings.Add(new NeutralSighting { Kind = "trade_colony", Zone = c.Zone, Owner = -1, Explored = fog.IsExplored(c.transform.position), Visible = fog.IsVisible(c.transform.position), Mine = false });
            foreach (var line in NeutralReport.Build(sightings))
                s.visible_neutrals.Add(new AiVisibleNeutral { kind = line.Kind, zone = line.Zone, owner = line.Owner, count = line.Count });

            // ---- trade: the player's own market (public prices), the colonies this player has found, the player's own caravans ----
            BuildTrade(s, me, fog);

            // ---- the player's own missions (only `me`: the arrays of any other player are never read) ----
            var tree = MissionView.TreeOf(me);
            if (tree != null)
            {
                var state = MissionView.StateOf(me, tree);
                var engine = new MissionEngine(tree);
                float now = World.Match != null ? World.Match.GameTime : 0f;
                foreach (var m in tree.Missions)
                    s.missions.Add(new AiMission { id = m.id, status = MissionStatus.Names[state.Status[m.index]].ToLowerInvariant(), progress = state.Progress[m.index], time_left = Mathf.CeilToInt(engine.TimeLeft(state, m.index, now)) });
            }

            // ---- the situation facts (phase 13): what this player destroyed lately, and how long ago an enemy soldier was last in sight ----
            s.enemy_kills_recent = Mathf.Min(500, GameEvents.KillsWithin(120f));
            s.seconds_since_enemy_seen = fog.LastEnemySoldierSeenAt < 0f ? -1 : Mathf.Clamp(Mathf.RoundToInt(Time.time - fog.LastEnemySoldierSeenAt), 0, 36000);

            // ---- technology (own) ----
            foreach (var t in GameDatabase.Techs)
                if (me.HasTech(t.index)) s.researched_tech.Add(t.id);

            // ---- events this client witnessed ----
            for (int i = GameEvents.Entries.Count - 1; i >= 0 && s.recent_events.Count < 40; i--)
            {
                var e = GameEvents.Entries[i];
                if (!AllowedEvents.Contains(e.type)) continue;
                float age = Time.time - e.time;
                if (age > 300f) break;
                string detail = e.detail ?? "";
                s.recent_events.Add(new AiRecentEvent
                {
                    type = e.type, zone = GameDatabase.Zone(e.zone) != null ? e.zone : "",
                    seconds_ago = Mathf.Round(age * 10f) / 10f, detail = detail.Length > 120 ? detail.Substring(0, 120) : detail
                });
            }

            var income = IncomeEstimator.For(me);
            foreach (var r in GameDatabase.ResourceDefs)
                s.income_per_min.Add(new AiResourceAmount { id = r.id, amount = Mathf.RoundToInt(income[r.index]) });

            foreach (var z in GameDatabase.Map.zones) if (fog.ExploredZones.Contains(z.id)) s.explored_zones.Add(z.id);
            return s;
        }

        static void BuildTrade(AiSafeSnapshot s, PlayerAgent me, FogOfWar fog)
        {
            var book = GameDatabase.Catalog.Trade;
            var market = World.Market;
            var mdef = market != null ? market.MarketOf(me) : null;
            if (book == null || market == null || market.Sim == null || mdef == null) return;
            // prices are public: the same numbers the market panel shows
            s.market.mode = mdef.mode; s.market.lot_size = book.LotSize; s.market.max_lots = book.MaxLots;
            s.market.commission_pct = Mathf.RoundToInt(mdef.commission * 100f);
            s.market.building_ready = MarketState.HasMarketBuilding(me);
            for (int t = 0; t < book.TradableCount; t++)
            {
                int trend = market.TrendOf(me, t);
                s.market.rows.Add(new AiMarketRow
                {
                    resource = book.Tradable(t).id, trend = trend > 0 ? "up" : trend < 0 ? "down" : "flat",
                    buy_price = Mathf.Round(market.UnitPrice(me, t, true) * 100f) / 100f, sell_price = Mathf.Round(market.UnitPrice(me, t, false) * 100f) / 100f,
                    quota_left = mdef.dailyQuotaLots > 0 ? market.Sim.QuotaLeft(mdef, me.PlayerIndex, t) : -1
                });
            }
            // trade colonies: the filter is the pure TradeReport (tested in tools/simtests): only colonies this player has found, by zone and kind, never a position
            var sightings = new List<ColonySighting>();
            foreach (var c in World.Colonies)
            {
                if (c == null || !c.Alive || c.Kind == null) continue;
                var home = NearestOwnDepot(me, c.transform.position);
                var room = new float[c.Kind.demand.Length];
                for (int i = 0; i < room.Length; i++) room[i] = c.DemandLeft(c.Kind.demand[i].tradable);
                sightings.Add(new ColonySighting
                {
                    KindIndex = c.KindIndex, Zone = c.Zone, Explored = fog.IsExplored(c.transform.position), ZoneExplored = fog.ExploredZones.Contains(c.Zone),
                    Distance = home != null ? Mathf.RoundToInt(World.FlatDistance(home.transform.position, c.transform.position)) : 0, Room = room
                });
            }
            foreach (var line in TradeReport.Colonies(book, sightings))
            {
                var info = new AiKnownColony { kind = line.Kind, zone = line.Zone, distance = line.Distance };
                foreach (var b in line.Buys) info.buys.Add(new AiColonyDemand { resource = b.resource, price_per_unit = b.price, room_pct = b.roomPct });
                s.trade_colonies.Add(info);
            }
            foreach (var u in World.Units)
            {
                if (!u.Alive || u.OwnerIndex != me.PlayerIndex || !u.IsCaravan) continue;
                var colony = World.Get(u.RouteColonyId) as TradeColony;
                s.caravans.Add(new AiCaravan
                {
                    unit_type = u.Def.id, hp_pct = Pct(u.Hp / u.MaxHp), amount = u.CargoAmount, proceeds = u.Proceeds,
                    state = u.RouteState == RouteStates.ToColony ? "outbound" : u.RouteState == RouteStates.Selling ? "selling" : u.RouteState == RouteStates.Returning ? "returning" : "idle",
                    resource = u.CargoAmount > 0 ? GameDatabase.Catalog.Resources[Mathf.Clamp(u.CargoResource, 0, GameDatabase.ResourceCount - 1)].id : "",
                    colony_zone = colony != null && u.RouteState != RouteStates.None && fog.ExploredZones.Contains(colony.Zone) ? colony.Zone : ""
                });
            }
        }

        static BuildingEntity NearestOwnDepot(PlayerAgent me, Vector3 from)
        {
            BuildingEntity best = null; float bestD = float.MaxValue;
            foreach (var b in World.Buildings)
            {
                if (!b.Alive || b.OwnerIndex != me.PlayerIndex || !b.Completed) continue;
                bool depot = b.Def.isDropOff;
                foreach (var t in b.Def.trains) { var u = GameDatabase.Unit(t); if (u != null && u.IsCaravan) depot = true; }
                if (!depot) continue;
                float d = World.FlatDistance(b.transform.position, from);
                if (d < bestD) { bestD = d; best = b; }
            }
            return best;
        }

        class Acc { public int count; public float hp; public int Pct => AiSnapshotBuilder.Pct(hp / Mathf.Max(1, count)); }

        static void Add(Dictionary<string, Acc> groups, string key, float hpFraction)
        {
            if (!groups.TryGetValue(key, out var acc)) groups[key] = acc = new Acc();
            acc.count++; acc.hp += hpFraction;
        }

        static int Pct(float fraction) => Mathf.Clamp(Mathf.RoundToInt(fraction * 100f), 0, 100);
    }
}
