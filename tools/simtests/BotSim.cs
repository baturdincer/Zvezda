using System;
using System.Collections.Generic;
using System.Linq;
using Zvezda.Bot;

namespace Zvezda.SimTests
{
    /// <summary>
    /// A small make-believe world for the bot: gathering, building, training, research and walking, with the SAME rules the
    /// host uses (Rules.Check*) applied to every command. Not the real simulation - just enough to see the bot play.
    /// </summary>
    public sealed class BotSim : IWorldView
    {
        public GameCatalog Catalog { get; }
        public int Me { get; } = 0;
        public float Time { get; private set; }
        public ResourceSet Stock { get; }
        public readonly List<BotUnit> Units = new List<BotUnit>();
        public readonly List<BotBuilding> Buildings = new List<BotBuilding>();
        public readonly List<BotUnit> Enemies = new List<BotUnit>();            // everything the enemy has (visible or not)
        public readonly List<BotBuilding> EnemyBuildings = new List<BotBuilding>();
        public readonly List<BotNode> AllNodes = new List<BotNode>();
        public readonly HashSet<int> Techs = new HashSet<int>();
        public readonly List<string> Rejections = new List<string>();
        public readonly List<GameCommand> Log = new List<GameCommand>();
        public float IncomePerWorker = 1.0f;
        public int NextId = 100;

        readonly Dictionary<int, (float x, float z)> goals = new Dictionary<int, (float, float)>();
        readonly Dictionary<int, float> buildLeft = new Dictionary<int, float>();      // building id -> seconds left
        readonly Dictionary<int, int> builderOf = new Dictionary<int, int>();          // building id -> worker id
        readonly Dictionary<int, float> trainLeft = new Dictionary<int, float>();
        readonly Dictionary<int, float> researchLeft = new Dictionary<int, float>();

        public BotSim(GameCatalog catalog, int me = 0)
        {
            Catalog = catalog; Me = me;
            Stock = catalog.StartingResources();
        }

        // ---- IRulesWorld (for the bot's own player) ---------------------------------------------------------
        public bool HasCompletedBuilding(int owner, string id) => Buildings.Any(b => b.Completed && Catalog.BuildingAt(b.Type).id == id);
        public bool HasTech(int owner, int tech) => Techs.Contains(tech);
        public bool IsResearching(int owner, int tech) => Buildings.Any(b => b.ResearchTech == tech);

        // ---- IWorldView ----------------------------------------------------------------------------------------
        public int Pop => Units.Sum(u => Catalog.UnitAt(u.Type).population) + Buildings.Sum(b => b.Queue.Sum(t => Catalog.UnitAt(t).population));
        public int PopCap => Math.Min(Buildings.Where(b => b.Completed).Sum(b => Catalog.BuildingAt(b.Type).populationProvided), Catalog.Map.maxPopulation);
        public IReadOnlyList<BotUnit> OwnUnits => Units;
        public IReadOnlyList<BotBuilding> OwnBuildings => Buildings;
        public IReadOnlyList<BotUnit> VisibleEnemyUnits => Enemies.Where(e => IsVisible(e.X, e.Z)).ToList();
        public IReadOnlyList<BotBuilding> VisibleEnemyBuildings => EnemyBuildings.Where(e => IsVisible(e.X, e.Z)).ToList();
        public IReadOnlyList<BotNode> VisibleNodes => AllNodes.Where(n => IsVisible(n.X, n.Z)).ToList();

        public IReadOnlyList<Sight.Eye> Eyes() =>
            Units.Select(u => new Sight.Eye { X = u.X, Z = u.Z, Radius = Catalog.UnitAt(u.Type).sight })
                 .Concat(Buildings.Select(b => new Sight.Eye { X = b.X, Z = b.Z, Radius = b.Completed ? Catalog.BuildingAt(b.Type).sight : 3f })).ToList();

        public bool IsVisible(float x, float z) => Sight.Sees(Eyes(), x, z);

        public bool FindBuildSpot(BuildingDef def, float nearX, float nearZ, out float x, out float z)
        {
            // a free spot: slide along a line so that two buildings never share one
            int n = Buildings.Count;
            x = nearX + 4f * (n % 4); z = nearZ + 4f * (n / 4);
            return true;
        }

        // ---- building the scene -------------------------------------------------------------------------------
        public BotUnit AddUnit(string id, float x, float z, int state = (int)UnitState.Idle)
        {
            var u = new BotUnit { Id = NextId++, Type = Catalog.Unit(id).index, X = x, Z = z, State = state };
            Units.Add(u); return u;
        }

        public BotBuilding AddBuilding(string id, float x, float z, bool completed = true)
        {
            var b = new BotBuilding { Id = NextId++, Type = Catalog.Building(id).index, X = x, Z = z, Completed = completed };
            Buildings.Add(b); return b;
        }

        public BotNode AddNode(string resource, float x, float z, int amount = 100000)
        {
            var n = new BotNode { Id = NextId++, Resource = Catalog.ResourceIndex(resource), X = x, Z = z, Amount = amount };
            AllNodes.Add(n); return n;
        }

        public BotUnit AddEnemy(string id, float x, float z)
        {
            var u = new BotUnit { Id = NextId++, Type = Catalog.Unit(id).index, X = x, Z = z };
            Enemies.Add(u); return u;
        }

        public BotBuilding AddEnemyBuilding(string id, float x, float z)
        {
            var b = new BotBuilding { Id = NextId++, Type = Catalog.Building(id).index, X = x, Z = z };
            EnemyBuildings.Add(b); return b;
        }

        /// <summary>The usual start: a headquarters with four workers and deposits of every resource beside it.</summary>
        public static BotSim Start(GameCatalog catalog)
        {
            var sim = new BotSim(catalog);
            var faction = catalog.Factions[0];
            sim.AddBuilding(faction.capitalBuilding, -34f, -34f);
            for (int i = 0; i < 4; i++) sim.AddUnit(faction.workerUnit, -30f + i, -30f);
            sim.AddNode("steel", -40f, -30f); sim.AddNode("coal", -28f, -41f); sim.AddNode("oil", -41f, -40f);
            return sim;
        }

        // ---- executing a command like the host ------------------------------------------------------------------
        string Budgeted(Func<Budget, string> check, ResourceSet cost, int pop)
        {
            var budget = new Budget(Stock.Clone(), PopCap - Pop);
            string error = check(budget);
            if (error == null) { Stock.Spend(cost); }
            return error;
        }

        public void Apply(GameCommand cmd)
        {
            Log.Add(cmd);
            string error = null;
            switch (cmd.Kind)
            {
                case CommandKind.Train:
                {
                    var b = Buildings.FirstOrDefault(x => x.Id == cmd.A);
                    var unit = Catalog.UnitAt(cmd.B);
                    if (b == null || !b.Completed) { error = "not a finished building of ours"; break; }
                    if (unit == null || Array.IndexOf(Catalog.BuildingAt(b.Type).trains, unit.id) < 0) { error = "building cannot train that"; break; }
                    error = Rules.CheckTrain(Catalog, this, Me, new Budget(Stock.Clone(), PopCap - Pop), unit, cmd.C);
                    if (error == null && b.QueueCount + cmd.C > GameLimits.MaxQueue) error = "Production queue is full";
                    if (error != null) break;
                    Stock.Spend(unit.CostSet.Times(cmd.C));
                    for (int i = 0; i < cmd.C; i++) b.Queue.Add(unit.index);
                    break;
                }
                case CommandKind.Build:
                {
                    var def = Catalog.BuildingAt(cmd.A);
                    var worker = cmd.Ids != null && cmd.Ids.Length > 0 ? Units.FirstOrDefault(u => u.Id == cmd.Ids[0] && Catalog.UnitAt(u.Type).IsWorker) : null;
                    if (worker == null) { error = "No Trudovik available to build"; break; }
                    error = Rules.CheckBuild(Catalog, this, Me, new Budget(Stock.Clone(), PopCap - Pop), def);
                    if (error != null) break;
                    if (!IsVisible(cmd.X, cmd.Z)) { error = "Location is not visible"; break; }
                    Stock.Spend(def.CostSet);
                    var site = AddBuilding(def.id, cmd.X, cmd.Z, false);
                    buildLeft[site.Id] = def.buildTime; builderOf[site.Id] = worker.Id;
                    worker.State = (int)UnitState.Building; worker.Resource = -1;
                    break;
                }
                case CommandKind.Research:
                {
                    var b = Buildings.FirstOrDefault(x => x.Id == cmd.A);
                    var tech = Catalog.TechAt(cmd.B);
                    if (b == null || !b.Completed || b.ResearchTech >= 0) { error = "building cannot research now"; break; }
                    if (tech == null || Array.IndexOf(Catalog.BuildingAt(b.Type).researches, tech.id) < 0) { error = "building cannot research that"; break; }
                    error = Rules.CheckResearch(Catalog, this, Me, new Budget(Stock.Clone(), PopCap - Pop), tech);
                    if (error != null) break;
                    Stock.Spend(tech.CostSet);
                    b.ResearchTech = tech.index; researchLeft[b.Id] = tech.researchTime;
                    break;
                }
                case CommandKind.Gather:
                {
                    var node = AllNodes.FirstOrDefault(n => n.Id == cmd.A);
                    if (node == null) { error = "Resource deposit not found"; break; }
                    foreach (int id in cmd.Ids ?? new int[0])
                    {
                        var u = Units.FirstOrDefault(x => x.Id == id);
                        if (u == null || !Catalog.UnitAt(u.Type).IsWorker) continue;
                        u.Resource = node.Resource; u.State = (int)UnitState.Gathering;
                    }
                    break;
                }
                case CommandKind.Move:
                case CommandKind.AttackMove:
                    foreach (int id in cmd.Ids ?? new int[0])
                    {
                        var u = Units.FirstOrDefault(x => x.Id == id);
                        if (u == null) { error = "No valid units"; continue; }
                        u.State = (int)UnitState.Moving; u.Resource = -1; goals[u.Id] = (cmd.X, cmd.Z);
                    }
                    break;
                default: error = "command kind not used by the bot: " + cmd.Kind; break;
            }
            if (error != null) Rejections.Add(cmd.Kind + ": " + error);
        }

        // ---- time ------------------------------------------------------------------------------------------------
        public void Step(float dt)
        {
            Time += dt;
            gatherCarry += Units.Count(u => u.Resource >= 0 && u.State == (int)UnitState.Gathering) * IncomePerWorker * dt;
            // spread whole units of income over the gathered resources in proportion
            while (gatherCarry >= 1f)
            {
                var gatherers = Units.Where(u => u.Resource >= 0 && u.State == (int)UnitState.Gathering).ToList();
                if (gatherers.Count == 0) break;
                Stock[gatherers[(int)(Time * 7 + gatherCarry) % gatherers.Count].Resource] += 1; gatherCarry -= 1f;
            }

            foreach (var site in Buildings.Where(b => !b.Completed).ToList())
            {
                buildLeft[site.Id] -= dt;
                if (buildLeft[site.Id] > 0f) continue;
                site.Completed = true;
                var worker = Units.FirstOrDefault(u => u.Id == builderOf[site.Id]);
                if (worker != null) worker.State = (int)UnitState.Idle;
            }
            foreach (var b in Buildings.Where(b => b.Completed))
            {
                if (b.QueueCount > 0)
                {
                    trainLeft.TryGetValue(b.Id, out float left);
                    if (left <= 0f) left = Catalog.UnitAt(b.Queue[0]).trainTime;
                    left -= dt;
                    if (left <= 0f)
                    {
                        var def = Catalog.UnitAt(b.Queue[0]); b.Queue.RemoveAt(0);
                        AddUnit(def.id, b.X + 3f + Units.Count % 5, b.Z - 3f);
                        left = 0f;
                    }
                    trainLeft[b.Id] = left;
                }
                if (b.ResearchTech >= 0)
                {
                    researchLeft[b.Id] -= dt;
                    if (researchLeft[b.Id] <= 0f) { Techs.Add(b.ResearchTech); b.ResearchTech = -1; }
                }
            }
            foreach (var u in Units.Where(u => u.State == (int)UnitState.Moving).ToList())
            {
                var g = goals[u.Id]; float d = BotMath.Dist(u.X, u.Z, g.x, g.z), step = Catalog.UnitAt(u.Type).speed * dt;
                if (d <= step) { u.X = g.x; u.Z = g.z; u.State = (int)UnitState.Idle; }
                else { u.X += (g.x - u.X) / d * step; u.Z += (g.z - u.Z) / d * step; }
            }
        }

        float gatherCarry;
    }
}
