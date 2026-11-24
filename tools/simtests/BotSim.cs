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
        public int NextId = 100;

        readonly Dictionary<int, (float x, float z)> goals = new Dictionary<int, (float, float)>();
        readonly Dictionary<int, float> buildLeft = new Dictionary<int, float>();      // building id -> seconds left
        readonly Dictionary<int, int> builderOf = new Dictionary<int, int>();          // building id -> worker id
        readonly Dictionary<int, float> trainLeft = new Dictionary<int, float>();
        readonly Dictionary<int, float> researchLeft = new Dictionary<int, float>();
        readonly Dictionary<int, BotNode> workerNode = new Dictionary<int, BotNode>();         // gathering worker -> its deposit
        readonly Dictionary<int, int> workSite = new Dictionary<int, int>();                  // farm worker -> the building
        readonly Dictionary<(int building, int index), ProductionAccumulator> producers = new Dictionary<(int, int), ProductionAccumulator>();
        readonly float[] gatherCarry;

        public BotSim(GameCatalog catalog, int me = 0)
        {
            Catalog = catalog; Me = me;
            Stock = catalog.StartingResources();
            gatherCarry = new float[catalog.ResourceCount];
        }

        // ---- IRulesWorld (for the bot's own player) ---------------------------------------------------------
        public bool HasCompletedBuilding(int owner, string id) => Buildings.Any(b => b.Completed && Catalog.BuildingAt(b.Type).id == id);
        public bool HasTech(int owner, int tech) => Techs.Contains(tech);
        public bool IsResearching(int owner, int tech) => Buildings.Any(b => b.ResearchTech == tech);
        public string FactionId;            // null = the bloc filter is off
        public string FactionOf(int owner) => FactionId;

        // ---- IWorldView ----------------------------------------------------------------------------------------
        public int Pop => Units.Sum(u => Catalog.UnitAt(u.Type).population) + Buildings.Sum(b => b.Queue.Sum(t => Catalog.UnitAt(t).population));
        public int PopCap => Math.Min(Buildings.Where(b => b.Completed).Sum(b => Catalog.BuildingAt(b.Type).populationProvided), Catalog.Map.maxPopulation);
        public IReadOnlyList<BotUnit> OwnUnits => Units;
        public IReadOnlyList<BotBuilding> OwnBuildings => Buildings;
        public int WorkersAt(BotBuilding b) => workSite.Count(kv => kv.Value == b.Id && Units.Any(u => u.Id == kv.Key));
        public IReadOnlyList<BotUnit> VisibleEnemyUnits => Enemies.Where(e => IsVisible(e.X, e.Z)).ToList();
        public IReadOnlyList<BotBuilding> VisibleEnemyBuildings => EnemyBuildings.Where(e => IsVisible(e.X, e.Z)).ToList();
        public IReadOnlyList<BotNode> VisibleNodes => AllNodes.Where(n => IsVisible(n.X, n.Z)).ToList();
        public readonly List<BotNeutral> Neutrals = new List<BotNeutral>();               // every village and colony of the world (hidden until seen)
        readonly Dictionary<int, float> villageTimer = new Dictionary<int, float>();
        public IReadOnlyList<BotNeutral> VisibleNeutrals => Neutrals.Where(n => n.Owner == Me || IsVisible(n.X, n.Z)).ToList();
        /// <summary>The market of the make-believe world (the bot trades with the real rules); null = no market, the bot does not trade.</summary>
        public MarketSim Market { get; set; }
        /// <summary>The bot's mission tree and state in the make-believe world (null = none; call EnableMissions).</summary>
        public MissionEngine MissionEngine { get; private set; }
        public MissionState MissionState { get; private set; }
        public void EnableMissions() { var tree = Catalog.MissionTreeOf(FactionId); MissionEngine = new MissionEngine(tree); MissionState = MissionEngine.NewState(); }
        readonly HashSet<int> colonyFound = new HashSet<int>();      // a colony once seen stays found (the host remembers it for the player)
        readonly Dictionary<int, (float left, int revenue)> trips = new Dictionary<int, (float, int)>();     // caravan id -> seconds until it is home, money it brings

        public BotNeutral AddColony(float x, float z, int kind)
        {
            var k = Catalog.Trade.Kind(kind);
            var n = new BotNeutral { Id = NextId++, Kind = "trade_colony", X = x, Z = z, Owner = -1, ColonyKind = k.index, Room = k.demand.Select(_ => k.stockCap).ToArray() };
            Neutrals.Add(n); return n;
        }

        public IReadOnlyList<Sight.Eye> Eyes() =>
            Units.Select(u => new Sight.Eye { X = u.X, Z = u.Z, Radius = Catalog.UnitAt(u.Type).sight })
                 .Concat(Buildings.Select(b => new Sight.Eye { X = b.X, Z = b.Z, Radius = b.Completed ? Catalog.BuildingAt(b.Type).sight : 3f }))
                 .Concat(Neutrals.Where(n => n.Kind == "village" && n.Owner == Me).Select(n => new Sight.Eye { X = n.X, Z = n.Z, Radius = Catalog.Map.village.sight })).ToList();

        public bool IsVisible(float x, float z) => Sight.Sees(Eyes(), x, z);

        public bool FindBuildSpot(BuildingDef def, float nearX, float nearZ, out float x, out float z)
        {
            // like the game: a free place (clear of every building) near the point that the bot can see, searched in rings
            foreach (float radius in new[] { 0f, 4f, 8f, 12f, 16f })
                for (int k = 0; k < (radius == 0f ? 1 : 12); k++)
                {
                    double a = k * Math.PI / 6.0;
                    float cx = nearX + (float)Math.Cos(a) * radius, cz = nearZ + (float)Math.Sin(a) * radius;
                    if (!IsVisible(cx, cz)) continue;
                    if (Buildings.Concat(EnemyBuildings).Any(b => BotMath.Dist(b.X, b.Z, cx, cz) < 4.5f)) continue;
                    if (AllNodes.Any(n => BotMath.Dist(n.X, n.Z, cx, cz) < 3f)) continue;
                    x = cx; z = cz; return true;
                }
            x = z = 0f;
            return false;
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

        public BotNeutral AddVillage(float x, float z, int owner = -1)
        {
            var n = new BotNeutral { Id = NextId++, Kind = "village", X = x, Z = z, Owner = owner };
            Neutrals.Add(n); return n;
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
        public static BotSim Start(GameCatalog catalog, string factionId = null)
        {
            var sim = new BotSim(catalog);
            var faction = factionId != null ? catalog.Faction(factionId) : catalog.Factions[0];
            sim.FactionId = factionId;                           // null: the bloc filter is off (the East's capital, every roster visible)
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
                    worker.State = (int)UnitState.Building; worker.Resource = -1; workerNode.Remove(worker.Id); workSite.Remove(worker.Id);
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
                    var site = Buildings.FirstOrDefault(b => b.Id == cmd.A);
                    if (node == null && site == null) { error = "Resource deposit not found"; break; }
                    if (site != null)
                    {
                        // a farm: fill its free workplaces
                        var def = Catalog.BuildingAt(site.Type);
                        int resource = def.produces == null ? -1 : def.produces.Where(p => p.maxWorkers > 0 && p.perWorker > 0f).Select(p => Catalog.ResourceIndex(p.resource)).DefaultIfEmpty(-1).First();
                        if (!site.Completed || resource < 0) { error = "Nobody can work at this building"; break; }
                        int slots = def.produces.Max(p => p.maxWorkers);
                        int free = slots - WorkersAt(site);
                        if (free <= 0) { error = "This building has no free workplace"; break; }
                        foreach (int id in (cmd.Ids ?? new int[0]).Take(free))
                        {
                            var u = Units.FirstOrDefault(x => x.Id == id);
                            if (u == null || !Catalog.UnitAt(u.Type).IsWorker) continue;
                            u.Resource = resource; u.State = (int)UnitState.Gathering; workSite[u.Id] = site.Id; workerNode.Remove(u.Id);
                        }
                        break;
                    }
                    foreach (int id in cmd.Ids ?? new int[0])
                    {
                        var u = Units.FirstOrDefault(x => x.Id == id);
                        if (u == null || !Catalog.UnitAt(u.Type).IsWorker) continue;
                        u.Resource = node.Resource; u.State = (int)UnitState.Gathering; workerNode[u.Id] = node; workSite.Remove(u.Id);
                    }
                    break;
                }
                case CommandKind.Move:
                case CommandKind.AttackMove:
                    foreach (int id in cmd.Ids ?? new int[0])
                    {
                        var u = Units.FirstOrDefault(x => x.Id == id);
                        if (u == null) { error = "No valid units"; continue; }
                        u.State = (int)UnitState.Moving; u.Resource = -1; goals[u.Id] = (cmd.X, cmd.Z); workerNode.Remove(u.Id); workSite.Remove(u.Id);
                    }
                    break;
                case CommandKind.Tribute:
                {
                    var village = Neutrals.FirstOrDefault(n => n.Id == cmd.A && n.Kind == "village");
                    if (village == null) { error = "Invalid village"; break; }
                    if (!IsVisible(village.X, village.Z)) { error = "Village is not visible"; break; }
                    var def = Catalog.Map.village;
                    float reach = def.tributeRange + def.size * 0.5f + 0.4f;
                    bool near = (cmd.Ids ?? new int[0]).Any(id => Units.Any(u => u.Id == id && BotMath.Dist(u.X, u.Z, village.X, village.Z) <= reach));
                    bool ownersNear = village.Owner >= 0 && Enemies.Any(e => BotMath.Dist(e.X, e.Z, village.X, village.Z) <= def.holdRange + def.size * 0.5f + 0.4f);
                    var cost = VillageRules.TributeCost(def, Catalog);
                    error = VillageRules.CheckTribute(Me, village.Owner, near, ownersNear, cost, new Budget(Stock.Clone(), PopCap - Pop));
                    if (error == null) { Stock.Spend(cost); village.Owner = Me; villageTimer[village.Id] = 0f; }
                    break;
                }
                case CommandKind.MarketTrade:
                {
                    int faction = Catalog.FactionIndex(FactionId);
                    var market = Catalog.Trade.MarketOfFaction(faction);
                    if (Market == null || market == null) { error = "no market"; break; }
                    error = TradeRules.CheckMarketTrade(Catalog, Market, faction, Me, HasCompletedBuilding(Me, Catalog.BuildingAt(market.buildingIndex).id),
                                                        new Budget(Stock.Clone(), PopCap - Pop), cmd.A, cmd.B == 1, cmd.C, out var quote);
                    if (error != null) break;
                    Market.Apply(market, Me, Catalog.Trade.TradableOf(cmd.A), quote);
                    int currency = TradeRules.CurrencyIndex(Catalog);
                    if (cmd.B == 1) { Stock[currency] -= quote.Total; Stock[cmd.A] += quote.Units; } else { Stock[cmd.A] -= quote.Units; Stock[currency] += quote.Total; }
                    break;
                }
                case CommandKind.StartRoute:
                {
                    var colony = Neutrals.FirstOrDefault(n => n.Id == cmd.A && n.Kind == "trade_colony");
                    var caravan = Units.FirstOrDefault(u => cmd.Ids != null && cmd.Ids.Contains(u.Id) && Catalog.UnitAt(u.Type).IsCaravan);
                    if (colony == null || caravan == null || Market == null) { error = "Invalid trade colony or no caravan"; break; }
                    if (!colonyFound.Contains(colony.Id) && !IsVisible(colony.X, colony.Z)) { error = "That trade colony has not been discovered"; break; }
                    var unit = Catalog.UnitAt(caravan.Type);
                    var depot = Buildings.Where(b => b.Completed && Catalog.BuildingAt(b.Type).id == unit.trainedAt).OrderBy(b => BotMath.Dist(b.X, b.Z, caravan.X, caravan.Z)).FirstOrDefault();
                    if (depot == null) { error = "No depot to start from"; break; }
                    float distance = BotMath.Dist(depot.X, depot.Z, colony.X, colony.Z);
                    int faction = Catalog.FactionIndex(FactionId);
                    error = TradeRules.CheckStartRoute(Catalog, Market, faction, unit.index, true, new Budget(Stock.Clone(), PopCap - Pop), colony.ColonyKind, cmd.B, cmd.C, distance);
                    if (error != null || caravan.Route != RouteStates.None) { error = error ?? "already on a trip"; break; }
                    var kind = Catalog.Trade.Kind(colony.ColonyKind); var market = Catalog.Trade.MarketOfFaction(faction);
                    int t = Catalog.Trade.TradableOf(cmd.B), units = cmd.C * Catalog.Trade.LotSize, slot = TradeBook.DemandSlot(kind, t);
                    var q = Market.QuoteRoute(kind, market, Market.MulOf(market, t), t, units, colony.Room[slot], distance);
                    Stock[cmd.B] -= units; colony.Room[slot] = System.Math.Max(0f, colony.Room[slot] - units);
                    caravan.Route = RouteStates.ToColony; caravan.Cargo = units;
                    trips[caravan.Id] = (2f * distance / unit.speed + Catalog.Trade.Route.loadingSeconds, q.Revenue);
                    break;
                }
                case CommandKind.ActivateMission:
                    if (MissionEngine == null) { error = "no mission tree"; break; }
                    error = MissionEngine.CheckActivate(MissionState, cmd.A, HasCompletedBuilding(Me, MissionEngine.Tree.Def.centerBuilding));
                    if (error == null) MissionEngine.Activate(MissionState, cmd.A, Time);
                    break;
                case CommandKind.ClaimMission:
                    if (MissionEngine == null) { error = "no mission tree"; break; }
                    error = MissionEngine.CheckClaim(MissionState, cmd.A, HasCompletedBuilding(Me, MissionEngine.Tree.Def.centerBuilding));
                    if (error == null) { var m = MissionEngine.Claim(MissionState, cmd.A); for (int r = 0; r < m.RewardSet.Count; r++) Stock[r] += m.RewardSet[r]; }
                    break;
                default: error = "command kind not used by the bot: " + cmd.Kind; break;
            }
            if (error != null) Rejections.Add(cmd.Kind + ": " + error);
        }

        // ---- time ------------------------------------------------------------------------------------------------
        public void Step(float dt)
        {
            Time += dt;
            Market?.Tick(dt);
            foreach (var n in Neutrals.Where(n => n.Kind == "trade_colony" && IsVisible(n.X, n.Z))) colonyFound.Add(n.Id);
            foreach (var n in Neutrals.Where(n => n.Kind == "trade_colony" && n.Room != null))
            {
                var k = Catalog.Trade.Kind(n.ColonyKind);
                for (int i = 0; i < n.Room.Length; i++) n.Room[i] = MarketSim.Regen(k, n.Room[i], dt);
            }
            foreach (var id in trips.Keys.ToList())                                  // caravans on a trip come home and pay
            {
                var (left, revenue) = trips[id]; left -= dt;
                if (left > 0f) { trips[id] = (left, revenue); continue; }
                trips.Remove(id);
                var c = Units.FirstOrDefault(u => u.Id == id);
                if (c != null) { c.Route = RouteStates.None; c.Cargo = 0; }
                Stock[TradeRules.CurrencyIndex(Catalog)] += revenue;
            }
            foreach (var b in Buildings) b.Workers = WorkersAt(b);
            // gathering: every worker brings in what the real trip arithmetic says (the distance from its deposit to the nearest drop-off)
            var dropOffs = Buildings.Where(b => b.Completed && Catalog.BuildingAt(b.Type).isDropOff).Select(b => (b.X, b.Z)).ToList();
            foreach (var u in Units.Where(u => u.Resource >= 0 && workerNode.ContainsKey(u.Id)))
            {
                var node = workerNode[u.Id];
                float perMinute = EconomyMath.GatherPerMinute(Catalog.Map.gatherAmount, Catalog.Map.gatherTime, EconomyMath.NearestDistance(node.X, node.Z, dropOffs), Catalog.UnitAt(u.Type).speed);
                gatherCarry[u.Resource] += perMinute / 60f * dt;
            }
            for (int r = 0; r < gatherCarry.Length; r++)
            {
                int whole = (int)gatherCarry[r];
                if (whole > 0) { Stock[r] += whole; gatherCarry[r] -= whole; }
            }
            // production: farms and the tax office
            foreach (var b in Buildings.Where(b => b.Completed))
            {
                var def = Catalog.BuildingAt(b.Type);
                if (def.produces == null) continue;
                int workers = WorkersAt(b);
                for (int i = 0; i < def.produces.Length; i++)
                {
                    if (!producers.TryGetValue((b.Id, i), out var acc)) producers[(b.Id, i)] = acc = new ProductionAccumulator();
                    Stock[Catalog.ResourceIndex(def.produces[i].resource)] += acc.Add(EconomyMath.ProductionPerSecond(def.produces[i], workers), dt);
                }
            }

            // villages of ours yield their grain and currency every interval
            var vdef = Catalog.Map.village;
            foreach (var v in Neutrals.Where(n => n.Kind == "village" && n.Owner == Me))
            {
                villageTimer.TryGetValue(v.Id, out float t); t += dt;
                if (t >= vdef.interval) { t -= vdef.interval; var give = VillageRules.Yield(vdef, Catalog); for (int r = 0; r < give.Count; r++) Stock[r] += give[r]; }
                villageTimer[v.Id] = t;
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

    }
}
