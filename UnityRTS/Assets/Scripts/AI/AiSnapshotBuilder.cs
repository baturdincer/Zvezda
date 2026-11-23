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
            "BUILDING_COMPLETED", "RESEARCH_COMPLETED", "RESOURCE_DEPLETED", "COMMAND_REJECTED"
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

        class Acc { public int count; public float hp; public int Pct => AiSnapshotBuilder.Pct(hp / Mathf.Max(1, count)); }

        static void Add(Dictionary<string, Acc> groups, string key, float hpFraction)
        {
            if (!groups.TryGetValue(key, out var acc)) groups[key] = acc = new Acc();
            acc.count++; acc.hp += hpFraction;
        }

        static int Pct(float fraction) => Mathf.Clamp(Mathf.RoundToInt(fraction * 100f), 0, 100);
    }
}
