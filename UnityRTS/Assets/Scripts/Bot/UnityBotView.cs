using System.Collections.Generic;
using UnityEngine;
using Zvezda.Bot;

namespace Zvezda
{
    /// <summary>
    /// The computer opponent's window on the match. It is filled once per decision from the world, and enemy units, enemy
    /// buildings and deposits are put in ONLY when one of the bot's own units or buildings can see them (the same sight rule
    /// as World.IsVisibleTo, and as the host's CommandProcessor uses). There is no hidden-information shortcut: the decision
    /// core (Sim/Bot) cannot ask for anything that is not in these lists.
    /// </summary>
    public sealed class UnityBotView : IWorldView
    {
        PlayerAgent me;
        readonly List<Sight.Eye> eyes = new List<Sight.Eye>();
        readonly List<BotUnit> ownUnits = new List<BotUnit>(), enemyUnits = new List<BotUnit>();
        readonly List<BotBuilding> ownBuildings = new List<BotBuilding>(), enemyBuildings = new List<BotBuilding>();
        readonly List<BotNode> nodes = new List<BotNode>();
        readonly List<BotNeutral> neutrals = new List<BotNeutral>();

        public GameCatalog Catalog => GameDatabase.Catalog;
        public int Me => me.PlayerIndex;
        public float Time { get; private set; }
        public ResourceSet Stock { get; private set; }
        public int Pop => me.Pop;
        public int PopCap => me.PopCap;
        public IReadOnlyList<BotUnit> OwnUnits => ownUnits;
        public IReadOnlyList<BotBuilding> OwnBuildings => ownBuildings;
        public IReadOnlyList<BotUnit> VisibleEnemyUnits => enemyUnits;
        public IReadOnlyList<BotBuilding> VisibleEnemyBuildings => enemyBuildings;
        public IReadOnlyList<BotNode> VisibleNodes => nodes;
        public IReadOnlyList<BotNeutral> VisibleNeutrals => neutrals;
        public MarketSim Market => World.Market != null ? World.Market.Sim : null;
        MissionEngine missionEngine; MissionState missionState;
        public MissionEngine MissionEngine => missionEngine;
        public MissionState MissionState => missionState;

        public bool HasCompletedBuilding(int owner, string buildingId) => GameRules.HasCompletedBuilding(owner, buildingId);
        public bool HasTech(int owner, int techIndex) => me.HasTech(techIndex);
        public bool IsResearching(int owner, int techIndex) => GameRules.IsResearching(owner, techIndex);
        public string FactionOf(int owner) => me.Faction?.id;

        public bool IsVisible(float x, float z) => Sight.Sees(eyes, x, z);

        public bool FindBuildSpot(BuildingDef def, float nearX, float nearZ, out float x, out float z)
        {
            x = z = 0f;
            if (!GridMap.FindBuildSpot(new Vector3(nearX, 0f, nearZ), def.size, out Vector3 spot)) return false;
            if (!Sight.Sees(eyes, spot.x, spot.z)) return false;         // the host only accepts a place its player can see
            x = spot.x; z = spot.z;
            return true;
        }

        public void Refresh(PlayerAgent agent)
        {
            me = agent;
            Time = World.Match != null ? World.Match.GameTime : 0f;
            Stock = agent.StockSet();
            var tree = MissionView.TreeOf(agent);
            if (tree != null) { if (missionEngine == null || missionEngine.Tree != tree) missionEngine = new MissionEngine(tree); missionState = MissionView.StateOf(agent, tree); }
            eyes.Clear(); ownUnits.Clear(); enemyUnits.Clear(); ownBuildings.Clear(); enemyBuildings.Clear(); nodes.Clear(); neutrals.Clear();
            int mine = agent.PlayerIndex;

            foreach (var u in World.Units)
            {
                if (!u.Alive || u.OwnerIndex != mine) continue;
                var p = u.transform.position;
                eyes.Add(new Sight.Eye { X = p.x, Z = p.z, Radius = u.Sight });
                ownUnits.Add(new BotUnit
                {
                    Id = u.EntityId, Type = u.TypeIndex, X = p.x, Z = p.z, HpFrac = u.Hp / Mathf.Max(1f, u.MaxHp),
                    State = u.State, Resource = u.AssignedResource, Carry = u.CarryAmount, Route = u.RouteState, Cargo = u.CargoAmount + u.Proceeds
                });
            }
            foreach (var b in World.Buildings)
            {
                if (!b.Alive || b.OwnerIndex != mine) continue;
                var p = b.transform.position;
                eyes.Add(new Sight.Eye { X = p.x, Z = p.z, Radius = b.Sight });
                var ob = new BotBuilding
                {
                    Id = b.EntityId, Type = b.TypeIndex, X = p.x, Z = p.z, HpFrac = b.Hp / Mathf.Max(1f, b.MaxHp),
                    Completed = b.Completed, ResearchTech = b.ResearchTech, Workers = b.Def.Produces ? b.AssignedWorkers() : 0
                };
                for (int i = 0, n = b.QueueCount; i < n; i++) ob.Queue.Add(b.QueueAt(i));
                ownBuildings.Add(ob);
            }

            foreach (var v in World.Villages)                              // a village of mine sees around itself, like a building
            {
                if (!v.Alive || v.OwnerIndex != mine) continue;
                var p = v.transform.position;
                eyes.Add(new Sight.Eye { X = p.x, Z = p.z, Radius = v.Sight });
            }

            // everything below passes through the sight rule
            foreach (var u in World.Units)
            {
                if (!u.Alive || u.OwnerIndex == mine) continue;
                var p = u.transform.position;
                if (!Sight.Sees(eyes, p.x, p.z)) continue;
                enemyUnits.Add(new BotUnit { Id = u.EntityId, Type = u.TypeIndex, X = p.x, Z = p.z, HpFrac = u.Hp / Mathf.Max(1f, u.MaxHp), State = u.State });
            }
            foreach (var b in World.Buildings)
            {
                if (!b.Alive || b.OwnerIndex == mine) continue;
                var p = b.transform.position;
                if (!Sight.Sees(eyes, p.x, p.z)) continue;
                enemyBuildings.Add(new BotBuilding { Id = b.EntityId, Type = b.TypeIndex, X = p.x, Z = p.z, HpFrac = b.Hp / Mathf.Max(1f, b.MaxHp), Completed = b.Completed });
            }
            foreach (var n in World.Nodes)
            {
                if (!n.Alive) continue;
                var p = n.transform.position;
                if (!Sight.Sees(eyes, p.x, p.z)) continue;
                nodes.Add(new BotNode { Id = n.EntityId, Resource = n.Resource, X = p.x, Z = p.z, Amount = n.Amount });
            }
            foreach (var v in World.Villages)
            {
                if (!v.Alive) continue;
                var p = v.transform.position;
                if (v.OwnerIndex != mine && !Sight.Sees(eyes, p.x, p.z)) continue;
                neutrals.Add(new BotNeutral { Id = v.EntityId, Kind = "village", X = p.x, Z = p.z, Owner = v.OwnerIndex });
            }
            foreach (var cn in World.Colonies)
            {
                if (!cn.Alive) continue;
                var p = cn.transform.position;
                if (!Sight.Sees(eyes, p.x, p.z)) continue;
                var kind = cn.Kind;
                var colony = new BotNeutral { Id = cn.EntityId, Kind = "trade_colony", X = p.x, Z = p.z, Owner = -1, ColonyKind = kind != null ? kind.index : -1 };
                if (kind != null)
                {
                    colony.Room = new float[kind.demand.Length];
                    for (int i = 0; i < kind.demand.Length; i++) colony.Room[i] = cn.DemandLeft(kind.demand[i].tradable);
                }
                neutrals.Add(colony);
            }
        }
    }
}
