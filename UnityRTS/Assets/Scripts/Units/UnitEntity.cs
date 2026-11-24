using System.Collections.Generic;
using Fusion;
using UnityEngine;

namespace Zvezda
{

    /// <summary>
    /// A unit. All behaviour (movement, combat, gathering, construction) is simulated by the host in
    /// FixedUpdateNetwork; clients only render the replicated position and state.
    /// </summary>
    public class UnitEntity : Entity
    {
        [Networked] public float NetYaw { get; set; }
        [Networked] public int State { get; set; }
        [Networked] public int AssignedResource { get; set; }   // -1 none; which resource a worker is gathering
        [Networked] public int CarryAmount { get; set; }
        /// <summary>Entity id of the producing building (a farm) this worker works at; 0 = none.</summary>
        [Networked] public int WorkSiteId { get; set; }
        [Networked] public int ShotCount { get; set; }          // incremented per shot; clients draw a tracer
        [Networked] public int ShotTargetId { get; set; }
        // ---- trade caravans (phase 10); all zero for every other unit ----
        /// <summary>The goods on board: the resource (resources.json index) and how many units; 0 when empty.</summary>
        [Networked] public int CargoResource { get; set; }
        [Networked] public int CargoAmount { get; set; }
        /// <summary>RouteStates: none, on the way to the colony, selling, on the way home. The money it brings back is Proceeds.</summary>
        [Networked] public int RouteState { get; set; }
        [Networked] public int RouteColonyId { get; set; }
        [Networked] public int Proceeds { get; set; }

        public UnitDef Def => GameDatabase.UnitAt(TypeIndex);
        public override string ArmorClass => Def.armorClass;
        public override float Radius => Def.HasTag("vehicle") ? 1.1f : 0.5f;
        public override float Sight => Def.sight;
        public override string DisplayName => Def.name;
        public override string TypeId => Def.id;
        public UnitState UnitState => (UnitState)State;
        public bool IsMilitary => !Def.IsWorker && !Def.IsCaravan;
        public bool IsCaravan => Def.IsCaravan;

        enum Order { None, Move, AttackMove, Attack, Gather, Build, Work, Repair, Heal, Capture, Route }
        enum GatherPhase { ToNode, Harvest, Return }

        // ---- host-only simulation state ----
        Order order;
        List<Vector3> path;
        int pathIndex;
        Vector3 moveGoal;
        int targetId, engagedId, nodeId, siteId;
        int gatherType = -1;
        Vector3 lastNodePos;
        GatherPhase gatherPhase;
        float attackTimer, gatherTimer, repathTimer, acquireTimer, buildGrace;
        // support abilities (host only)
        readonly RepairBill repairBill = new RepairBill();
        float auraTimer, auraDamage, auraSpeed, auraArmor;
        readonly List<UnitDef> auraSources = new List<UnitDef>();
        readonly List<float> auraDistances = new List<float>();

        // ---- client-side presentation state ----
        int seenShots;
        float lastHp;

        /// <summary>Host only, called from the spawn callback before Spawned().</summary>
        public void Init(int entityId, UnitDef def, int owner, Vector3 pos)
        {
            EntityId = entityId; TypeIndex = def.index; OwnerIndex = owner;
            MaxHp = def.hp * GameRules.HpMultiplier(World.Player(owner), def);
            Hp = MaxHp;
            NetPos = pos; AssignedResource = -1; ShotTargetId = 0;
        }

        protected override void BuildVisual() => Visuals.BuildUnit(visualRoot.transform, Def, TeamColor, OwnerIndex);

        protected override void OnSpawned()
        {
            seenShots = ShotCount;
            lastHp = Hp;
            if (IsMine) GameEvents.Add("UNIT_TRAINED", GameDatabase.ZoneAt(NetPos).id, Def.id);
        }

        protected override void OnDespawned()
        {
            if (PlayerAgent.Local != null && registeredOwner == PlayerAgent.Local.PlayerIndex)
                GameEvents.Add("UNIT_LOST", GameDatabase.ZoneAt(transform.position).id, registeredType);
        }

        int registeredOwner = -1;
        string registeredType = "";

        // =================================================================== orders (host) =====
        public void OrderStop() { order = Order.None; path = null; engagedId = 0; AssignedResource = -1; WorkSiteId = 0; }

        public void OrderMove(Vector3 goal) { OrderStop(); order = Order.Move; moveGoal = goal; SetPath(goal); }

        public void OrderAttackMove(Vector3 goal)
        {
            if (Def.IsCaravan) { OrderMove(goal); return; }              // a caravan has no weapon: it just drives
            OrderStop(); order = Order.AttackMove; moveGoal = goal; SetPath(goal);
        }

        public void OrderAttack(int entityId) { if (Def.IsCaravan) return; OrderStop(); order = Order.Attack; targetId = entityId; repathTimer = 0f; }

        public void OrderGather(int resourceNodeId)
        {
            var node = World.Get(resourceNodeId) as ResourceNode;
            if (node == null) return;
            OrderStop();
            order = Order.Gather; nodeId = resourceNodeId; gatherType = node.Resource; lastNodePos = node.transform.position;
            AssignedResource = gatherType;
            if (CarryAmount > 0) BeginReturn(); else BeginApproachNode(node);
        }

        /// <summary>
        /// Work at a building that produces a resource (a farm): walk there and stay. The building counts the workers around it
        /// (BuildingEntity) and makes more of the resource for each one, up to its limit.
        /// </summary>
        public void OrderWork(int buildingId)
        {
            var site = World.Get(buildingId) as BuildingEntity;
            int resource = site != null ? site.WorkerResource : -1;
            if (resource < 0 || !Def.IsWorker) return;
            OrderStop();
            order = Order.Work; WorkSiteId = buildingId; AssignedResource = resource; repathTimer = 0f;
        }

        /// <summary>Repair, heal or capture the target (the host already checked the rules); the unit walks up and keeps at it.</summary>
        public void OrderSupport(string kind, int entityId)
        {
            OrderStop();
            order = kind == AbilityKinds.Repair ? Order.Repair : kind == AbilityKinds.Heal ? Order.Heal : Order.Capture;
            targetId = entityId; repathTimer = 0f;
        }

        public void OrderBuild(int buildingId) { OrderStop(); order = Order.Build; siteId = buildingId; repathTimer = 0f; buildGrace = 1f; }

        // =================================================================== simulation =========
        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority || !Alive || !World.IsPlaying) return;
            float dt = Runner.DeltaTime;
            attackTimer -= dt; repathTimer -= dt; acquireTimer -= dt;

            switch (order)
            {
                case Order.None:
                    State = (int)UnitState.Idle;
                    if (IsMilitary) AutoEngage(dt);
                    break;
                case Order.Move:
                    State = (int)UnitState.Moving;
                    if (FollowPath(dt)) order = Order.None;
                    break;
                case Order.AttackMove:
                    if (!AutoEngage(dt))
                    {
                        State = (int)UnitState.Moving;
                        if (path == null) SetPath(moveGoal);
                        if (FollowPath(dt)) order = Order.None;
                    }
                    break;
                case Order.Attack:
                {
                    var target = World.Get(targetId);
                    if (target == null) { order = Order.None; break; }
                    Fight(target, dt, true);
                    break;
                }
                case Order.Gather: TickGather(dt); break;
                case Order.Build: TickBuild(dt); break;
                case Order.Work: TickWork(dt); break;
                case Order.Repair: case Order.Heal: case Order.Capture: TickSupport(dt); break;
                case Order.Route: TickRoute(dt); break;
            }
            TickAura(dt);

            Separate(dt);
            NetPos = transform.position;
        }

        /// <summary>Idle and attack-moving soldiers pick the nearest enemy inside their own sight radius.</summary>
        bool AutoEngage(float dt)
        {
            var target = World.Get(engagedId);
            if (target != null && World.FlatDistance(transform.position, target.transform.position) > Sight * 1.4f) target = null;
            if (target == null && acquireTimer <= 0f)
            {
                acquireTimer = 0.3f;
                target = FindEnemyInSight();
                engagedId = target != null ? target.EntityId : 0;
                repathTimer = 0f;
            }
            if (target == null) { engagedId = 0; return false; }
            Fight(target, dt, true);
            return true;
        }

        Entity FindEnemyInSight()
        {
            Entity best = null; float bestD = Sight;
            foreach (var u in World.Units)
            {
                if (!u.Alive || u.OwnerIndex == OwnerIndex) continue;
                float d = World.FlatDistance(transform.position, u.transform.position);
                if (d < bestD) { bestD = d; best = u; }
            }
            if (best != null) return best;
            foreach (var b in World.Buildings)
            {
                if (!b.Alive || b.OwnerIndex == OwnerIndex) continue;
                float d = World.FlatDistance(transform.position, b.transform.position) - b.Radius;
                if (d < bestD) { bestD = d; best = b; }
            }
            return best;
        }

        void Fight(Entity target, float dt, bool chase)
        {
            float dist = World.FlatDistance(transform.position, target.transform.position) - target.Radius;
            if (dist <= Def.range)
            {
                State = (int)UnitState.Attacking;
                Face(target.transform.position);
                if (attackTimer <= 0f)
                {
                    attackTimer = Def.cooldown;
                    ShotTargetId = target.EntityId;
                    ShotCount++;
                    target.ApplyDamage(GameRules.ComputeDamage(Def, World.Player(OwnerIndex), target) * (1f + auraDamage), this);
                }
                return;
            }
            if (!chase) { State = (int)UnitState.Idle; return; }
            State = (int)UnitState.Moving;
            if (repathTimer <= 0f || path == null) { repathTimer = 0.6f; SetPath(Approach(target.transform.position, target.Radius)); }
            FollowPath(dt);
        }

        // ---- gathering --------------------------------------------------------------------------
        void BeginApproachNode(ResourceNode node)
        {
            gatherPhase = GatherPhase.ToNode;
            SetPath(Approach(node.transform.position, 1.0f));
        }

        void BeginReturn()
        {
            gatherPhase = GatherPhase.Return;
            var drop = NearestDropOff();
            if (drop != null) SetPath(Approach(drop.transform.position, drop.Radius));
        }

        BuildingEntity NearestDropOff()
        {
            BuildingEntity best = null; float bestD = float.MaxValue;
            foreach (var b in World.Buildings)
            {
                if (!b.Alive || b.OwnerIndex != OwnerIndex || !b.Completed || !b.Def.isDropOff) continue;
                float d = World.FlatDistance(transform.position, b.transform.position);
                if (d < bestD) { bestD = d; best = b; }
            }
            return best;
        }

        ResourceNode FindReplacementNode()
        {
            ResourceNode best = null; float bestD = 30f;
            foreach (var n in World.Nodes)
            {
                if (!n.Alive || n.Resource != gatherType) continue;
                float d = World.FlatDistance(lastNodePos, n.transform.position);
                if (d < bestD) { bestD = d; best = n; }
            }
            return best;
        }

        void TickGather(float dt)
        {
            var node = World.Get(nodeId) as ResourceNode;
            switch (gatherPhase)
            {
                case GatherPhase.ToNode:
                    if (node == null)
                    {
                        node = FindReplacementNode();
                        if (node == null) { if (CarryAmount > 0) BeginReturn(); else OrderStop(); return; }
                        nodeId = node.EntityId; lastNodePos = node.transform.position;
                        BeginApproachNode(node);
                    }
                    State = (int)UnitState.Moving;
                    float toNode = World.FlatDistance(transform.position, node.transform.position);
                    // Normally 2.4; a little further is accepted once the path has ended, so a deposit that is
                    // partly boxed in by other obstacles can still be worked instead of re-pathing forever.
                    if (toNode <= 2.4f || (toNode <= 3.8f && FollowPath(0f)))
                    {
                        gatherPhase = GatherPhase.Harvest;
                        gatherTimer = GameDatabase.Map.gatherTime / GameRules.GatherMultiplier(World.Player(OwnerIndex), Def);
                    }
                    else if (FollowPath(dt) && repathTimer <= 0f) { repathTimer = 1f; BeginApproachNode(node); }
                    break;

                case GatherPhase.Harvest:
                    State = (int)UnitState.Gathering;
                    if (node == null) { gatherPhase = GatherPhase.ToNode; return; }
                    Face(node.transform.position);
                    gatherTimer -= dt;
                    if (gatherTimer <= 0f)
                    {
                        CarryAmount += node.Take(GameDatabase.Map.gatherAmount);
                        BeginReturn();
                    }
                    break;

                case GatherPhase.Return:
                    State = (int)UnitState.Returning;
                    var drop = NearestDropOff();
                    if (drop == null) { State = (int)UnitState.Idle; return; }     // keeps the cargo until a drop-off exists
                    if (World.FlatDistance(transform.position, drop.transform.position) <= drop.Radius + 1.7f)
                    {
                        var owner = World.Player(OwnerIndex);
                        if (owner != null) owner.AddResource(gatherType, CarryAmount);
                        CarryAmount = 0;
                        gatherPhase = GatherPhase.ToNode;
                        if (node != null) BeginApproachNode(node);
                    }
                    else if (FollowPath(dt) && repathTimer <= 0f) { repathTimer = 1f; SetPath(Approach(drop.transform.position, drop.Radius)); }
                    break;
            }
        }

        // ---- working at a producing building ----------------------------------------------------
        void TickWork(float dt)
        {
            var site = World.Get(WorkSiteId) as BuildingEntity;
            if (site == null || site.OwnerIndex != OwnerIndex) { OrderStop(); return; }
            if (World.FlatDistance(transform.position, site.transform.position) <= site.Radius + 1.9f)
            {
                State = (int)UnitState.Gathering;            // counted by the building as one of its workers
                Face(site.transform.position);
                return;
            }
            State = (int)UnitState.Moving;
            if (repathTimer <= 0f || path == null) { repathTimer = 1.5f; SetPath(Approach(site.transform.position, site.Radius)); }
            FollowPath(dt);
        }

        // ---- support abilities (repair / heal / capture / aura) ----------------------------------------
        void TickSupport(float dt)
        {
            string kind = order == Order.Repair ? AbilityKinds.Repair : order == Order.Heal ? AbilityKinds.Heal : AbilityKinds.Capture;
            var ability = SupportRules.Find(Def, kind);
            var target = World.Get(targetId);
            var info = SupportAdapter.Of(target);
            string why = ability == null ? "no ability"
                : kind == AbilityKinds.Repair ? SupportRules.CheckRepair(Def, OwnerIndex, info)
                : kind == AbilityKinds.Heal ? SupportRules.CheckHeal(Def, OwnerIndex, info)
                : SupportRules.CheckCapture(Def, OwnerIndex, info);
            if (why != null) { OrderStop(); return; }       // done (full health), or no longer legal (captured, destroyed ...)

            if (World.FlatDistance(transform.position, target.transform.position) <= ability.range + target.Radius)
            {
                State = (int)UnitState.Building;
                Face(target.transform.position);
                if (kind == AbilityKinds.Capture) { (target as BuildingEntity)?.AddCapture(OwnerIndex, ability.rate); return; }
                float amount = Mathf.Min(ability.rate * dt, target.MaxHp - target.Hp);
                if (kind == AbilityKinds.Repair)
                {
                    var owner = World.Player(OwnerIndex);
                    var bill = repairBill.Add(info.cost, amount, target.MaxHp);
                    if (owner == null || !owner.StockSet().CanAfford(bill)) { OrderStop(); return; }   // out of money: stop rather than repair for free
                    owner.Spend(bill);
                }
                target.Hp += amount;
                return;
            }
            State = (int)UnitState.Moving;
            if (repathTimer <= 0f || path == null) { repathTimer = 1.0f; SetPath(Approach(target.transform.position, target.Radius)); }
            FollowPath(dt);
        }

        /// <summary>Refreshes the bonuses this unit gets from friendly aura carriers in range, twice a second.</summary>
        void TickAura(float dt)
        {
            auraTimer -= dt;
            if (auraTimer > 0f) return;
            auraTimer = 0.5f;
            auraSources.Clear(); auraDistances.Clear();
            foreach (var u in World.Units)
            {
                if (u == this || !u.Alive || u.OwnerIndex != OwnerIndex || !SupportRules.HasAbility(u.Def, AbilityKinds.Aura)) continue;
                auraSources.Add(u.Def); auraDistances.Add(World.FlatDistance(transform.position, u.transform.position));
            }
            string cls = Def.armorClass;
            auraDamage = SupportRules.AuraValue(auraSources, auraDistances, "damage", cls);
            auraSpeed = SupportRules.AuraValue(auraSources, auraDistances, "speed", cls);
            auraArmor = Mathf.Min(0.75f, SupportRules.AuraValue(auraSources, auraDistances, "armor", cls));
        }

        public override void ApplyDamage(float amount, Entity attacker)
        {
            if (HasStateAuthority && Def.IsCaravan && (CargoAmount > 0 || Proceeds > 0) && GameDatabase.Catalog.Trade != null)
            {
                // a caravan under fire loses its load in proportion to the damage; destroyed, it loses all of it
                var route = GameDatabase.Catalog.Trade.Route;
                int cargo = CargoAmount, money = Proceeds;
                CargoAmount = MarketSim.SurvivingCargo(route, CargoAmount, amount, MaxHp);
                Proceeds = MarketSim.SurvivingCargo(route, Proceeds, amount, MaxHp);
                if ((CargoAmount < cargo || Proceeds < money) && Time.time - lastLossNotice > 8f)
                {
                    lastLossNotice = Time.time;
                    World.Player(OwnerIndex)?.NotifyTrade("CARAVAN_LOST", "Your " + Def.name + " is under attack in " + GameDatabase.ZoneAt(transform.position).name + " and is losing its load!");
                }
            }
            base.ApplyDamage(amount * (1f - auraArmor), attacker);
        }

        protected override void OnKilled()
        {
            if (Def.IsCaravan && (CargoAmount > 0 || Proceeds > 0))
                World.Player(OwnerIndex)?.NotifyTrade("CARAVAN_LOST", "Your " + Def.name + " was destroyed in " + GameDatabase.ZoneAt(transform.position).name + ": " + CargoAmount + " goods and " + Proceeds + " money lost");
        }

        // =================================================================== trade caravans (host) =====
        float lastLossNotice = -100f, routeTimer, routeDistance;
        int homeId, routeLots, routeTradable = -1, routeHomeValue;
        bool routeRepeat;

        /// <summary>Host: starts a trip (the command was validated and the cargo already paid): load, drive to the colony, sell, drive home with the money.</summary>
        public void OrderRoute(TradeColony colony, int resource, int lots, bool repeat, BuildingEntity home, float distance)
        {
            var trade = GameDatabase.Catalog.Trade;
            OrderStop(); order = Order.Route;
            RouteColonyId = colony.EntityId; CargoResource = resource; CargoAmount = lots * trade.LotSize; Proceeds = 0;
            routeLots = lots; routeTradable = trade.TradableOf(resource); routeRepeat = repeat; routeDistance = distance;
            homeId = home != null ? home.EntityId : 0;
            RouteState = RouteStates.ToColony; repathTimer = 0f;
            SetPath(Approach(colony.transform.position, colony.Radius));
        }

        /// <summary>Host: the player's Stop or Move on a caravan: a loaded one turns back and brings its goods or money home instead of standing out in the open.</summary>
        public void Recall()
        {
            if (RouteState == RouteStates.None) { OrderStop(); return; }
            routeRepeat = false;
            RouteState = RouteStates.Returning; path = null; repathTimer = 0f;
        }

        /// <summary>The building a caravan starts from and returns to: the nearest finished building that trains its type, else the nearest drop-off.</summary>
        public static BuildingEntity FindHomeFor(UnitEntity caravan, Vector3? toward = null)
        {
            // Without a destination: the nearest depot to the caravan. With one (a colony): among the depots whose road to it is a legal length the nearest to the
            // caravan, so a depot built next to a far colony (where the trucks may even have been made) does not make the trip "too close" when another depot is far enough.
            var route = GameDatabase.Catalog.Trade != null ? GameDatabase.Catalog.Trade.Route : null;
            BuildingEntity best = null, drop = null, okBest = null, okDrop = null;
            float bestD = float.MaxValue, dropD = float.MaxValue, okBestD = float.MaxValue, okDropD = float.MaxValue;
            foreach (var b in World.Buildings)
            {
                if (!b.Alive || b.OwnerIndex != caravan.OwnerIndex || !b.Completed) continue;
                float d = World.FlatDistance(caravan.transform.position, b.transform.position);
                bool trains = System.Array.IndexOf(b.Def.trains, caravan.Def.id) >= 0;
                bool legal = true;
                if (toward.HasValue && route != null) { float r = World.FlatDistance(b.transform.position, toward.Value); legal = r >= route.minDistance && r <= route.maxDistance; }
                if (trains) { if (d < bestD) { bestD = d; best = b; } if (legal && d < okBestD) { okBestD = d; okBest = b; } }
                if (b.Def.isDropOff) { if (d < dropD) { dropD = d; drop = b; } if (legal && d < okDropD) { okDropD = d; okDrop = b; } }
            }
            return okBest ?? okDrop ?? best ?? drop;
        }

        BuildingEntity ResolveHome()
        {
            var home = World.Get(homeId) as BuildingEntity;
            if (home != null && home.OwnerIndex == OwnerIndex && home.Completed) return home;
            home = NearestDropOff();
            homeId = home != null ? home.EntityId : 0;
            return home;
        }

        void EndRoute() { RouteState = RouteStates.None; order = Order.None; path = null; State = (int)UnitState.Idle; }

        void TickRoute(float dt)
        {
            var owner = World.Player(OwnerIndex);
            var trade = GameDatabase.Catalog.Trade;
            if (owner == null || trade == null) { EndRoute(); return; }
            switch (RouteState)
            {
                case RouteStates.ToColony:
                {
                    var colony = World.Get(RouteColonyId) as TradeColony;
                    if (colony == null) { RouteState = RouteStates.Returning; break; }
                    State = (int)UnitState.Moving;
                    if (World.FlatDistance(transform.position, colony.transform.position) <= colony.Radius + trade.Route.dropOffRange)
                    { RouteState = RouteStates.Selling; routeTimer = trade.Route.loadingSeconds; path = null; break; }
                    if (FollowPath(dt) && repathTimer <= 0f) { repathTimer = 1f; SetPath(Approach(colony.transform.position, colony.Radius)); }
                    break;
                }
                case RouteStates.Selling:
                {
                    State = (int)UnitState.Idle;
                    routeTimer -= dt;
                    if (routeTimer > 0f) break;
                    SellAtColony(owner, trade);
                    RouteState = RouteStates.Returning; path = null; repathTimer = 0f;
                    break;
                }
                case RouteStates.Returning:
                {
                    var home = ResolveHome();
                    if (home == null) { State = (int)UnitState.Idle; break; }          // nowhere to go: keeps the load until a depot exists
                    State = (int)UnitState.Returning;
                    if (World.FlatDistance(transform.position, home.transform.position) <= home.Radius + trade.Route.dropOffRange) { ArriveHome(owner, trade, home); break; }
                    if (path == null || (FollowPath(dt) && repathTimer <= 0f)) { repathTimer = 1f; SetPath(Approach(home.transform.position, home.Radius)); }
                    break;
                }
                default: EndRoute(); break;
            }
        }

        void SellAtColony(PlayerAgent owner, TradeBook trade)
        {
            var colony = World.Get(RouteColonyId) as TradeColony;
            int units = CargoAmount;
            CargoAmount = 0;
            routeHomeValue = 0;
            if (colony == null || units <= 0 || World.Market == null || World.Market.Sim == null) { Proceeds = 0; return; }
            var market = trade.MarketOfFaction(owner.FactionIndex);
            var quote = World.Market.Sim.QuoteRoute(colony.Kind, market, market != null ? World.Market.Sim.MulOf(market, routeTradable) : 1f, routeTradable, units, colony.DemandLeft(routeTradable), routeDistance);
            if (!quote.Ok) { Proceeds = 0; return; }
            Proceeds = quote.Revenue; routeHomeValue = quote.HomeValue;
            colony.Deliver(routeTradable, units);
        }

        void ArriveHome(PlayerAgent owner, TradeBook trade, BuildingEntity home)
        {
            var catalog = GameDatabase.Catalog;
            int currency = TradeRules.CurrencyIndex(catalog);
            string money = catalog.ResourceName(currency, owner.Faction);
            if (CargoAmount > 0) { owner.AddResource(CargoResource, CargoAmount); CargoAmount = 0; }          // recalled with its goods: they go back to the stockpile
            if (Proceeds > 0)
            {
                int profit = Proceeds - routeHomeValue;
                owner.AddResource(currency, Proceeds);
                owner.NotifyTrade("TRADE_ROUTE", "Caravan home: +" + Proceeds + " " + money + " (" + (profit >= 0 ? "+" : "") + profit + " against selling at home)");
                Proceeds = 0;
            }
            if (routeRepeat && TryReload(owner, trade, home)) return;
            EndRoute();
        }

        bool TryReload(PlayerAgent owner, TradeBook trade, BuildingEntity home)
        {
            var colony = World.Get(RouteColonyId) as TradeColony;
            if (colony == null || World.Market == null || World.Market.Sim == null) return false;
            float distance = World.FlatDistance(home.transform.position, colony.transform.position);
            string error = TradeRules.CheckStartRoute(GameDatabase.Catalog, World.Market.Sim, owner.FactionIndex, Def.index, colony.DiscoveredBy(owner.PlayerIndex), GameRules.BudgetOf(owner),
                                                      colony.KindIndex, CargoResource, routeLots, distance);
            if (error != null) { owner.NotifyTrade("TRADE_ROUTE", "Caravan route stopped: " + error); return false; }
            owner.AddResource(CargoResource, -routeLots * trade.LotSize);
            CargoAmount = routeLots * trade.LotSize; routeDistance = distance;
            RouteState = RouteStates.ToColony; path = null; repathTimer = 0f;
            SetPath(Approach(colony.transform.position, colony.Radius));
            return true;
        }

        // ---- construction -----------------------------------------------------------------------
        void TickBuild(float dt)
        {
            var site = World.Get(siteId) as BuildingEntity;
            // A freshly placed site may need a moment to register on this peer; do not give up at once.
            if (site == null) { buildGrace -= dt; if (buildGrace <= 0f) OrderStop(); return; }
            if (site.Completed) { OrderStop(); return; }
            if (World.FlatDistance(transform.position, site.transform.position) <= site.Radius + 1.9f)
            {
                State = (int)UnitState.Building;
                Face(site.transform.position);
                site.AddConstruction(dt);
                return;
            }
            State = (int)UnitState.Moving;
            if (repathTimer <= 0f || path == null) { repathTimer = 1.5f; SetPath(Approach(site.transform.position, site.Radius)); }
            FollowPath(dt);
        }

        // ---- movement ---------------------------------------------------------------------------
        /// <summary>A point just outside a round obstacle, on the side facing this unit.</summary>
        Vector3 Approach(Vector3 center, float radius)
        {
            Vector3 dir = transform.position - center; dir.y = 0f;
            dir = dir.sqrMagnitude < 0.01f ? Vector3.forward : dir.normalized;
            return GridMap.NearestFree(center + dir * (radius + 0.9f));
        }

        void SetPath(Vector3 goal)
        {
            path = GridMap.FindPath(transform.position, goal);
            pathIndex = 0;
        }

        /// <summary>Returns true when the end of the path has been reached.</summary>
        bool FollowPath(float dt)
        {
            if (path == null || pathIndex >= path.Count) return true;
            Vector3 pos = transform.position;
            float step = Def.speed * (1f + auraSpeed) * dt;
            while (step > 0f && pathIndex < path.Count)
            {
                Vector3 to = path[pathIndex] - pos; to.y = 0f;
                float d = to.magnitude;
                if (d <= step) { pos = path[pathIndex]; pathIndex++; step -= d; }
                else { pos += to / d * step; Face(path[pathIndex]); step = 0f; }
            }
            pos.y = 0f;
            transform.position = pos;
            return pathIndex >= path.Count;
        }

        void Face(Vector3 point)
        {
            Vector3 d = point - transform.position; d.y = 0f;
            if (d.sqrMagnitude > 0.0001f) NetYaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        }

        /// <summary>Soft collision: overlapping units push each other apart (basic group behaviour).</summary>
        void Separate(float dt)
        {
            Vector3 push = Vector3.zero;
            Vector3 pos = transform.position;
            foreach (var other in World.Units)
            {
                if (other == this || !other.Alive) continue;
                if (Def.IsCaravan || other.Def.IsCaravan) continue;      // caravans drive through and past people: they neither push workers off their job nor get pushed
                float min = Radius + other.Radius;
                float dx = pos.x - other.transform.position.x, dz = pos.z - other.transform.position.z;
                float sq = dx * dx + dz * dz;
                if (sq >= min * min) continue;
                if (sq < 0.0001f) { dx = (EntityId % 7) - 3f; dz = (EntityId % 5) - 2f; sq = dx * dx + dz * dz + 0.01f; }
                float d = Mathf.Sqrt(sq);
                push += new Vector3(dx / d, 0f, dz / d) * (min - d);
            }
            if (push.sqrMagnitude < 0.00001f) return;
            Vector3 next = GridMap.Clamp(pos + Vector3.ClampMagnitude(push, 1f) * (4f * dt));
            if (GridMap.IsFree(next)) transform.position = next;
        }

        // =================================================================== presentation =======
        public override void Render()
        {
            if (!IsSpawned) return;
            registeredOwner = OwnerIndex; registeredType = Def.id;
            if (!HasStateAuthority)
                transform.position = Vector3.Lerp(transform.position, NetPos, Mathf.Clamp01(Time.deltaTime * 14f));
            visualRoot.transform.localRotation = Quaternion.Slerp(visualRoot.transform.localRotation,
                Quaternion.Euler(0f, NetYaw, 0f), Mathf.Clamp01(Time.deltaTime * 12f));

            if (ShotCount != seenShots)
            {
                seenShots = ShotCount;
                var target = World.Get(ShotTargetId);
                if (target != null && (VisibleToLocal || target.VisibleToLocal))
                    Tracer.Spawn(transform.position + Vector3.up * 0.9f, target.transform.position + Vector3.up * 0.8f,
                        Def.HasTag("vehicle") ? 0.12f : 0.05f);
            }
            if (Hp < lastHp - 0.01f && IsMine) GameEvents.AddThrottled("UNDER_ATTACK", GameDatabase.ZoneAt(transform.position).id, Def.id);
            lastHp = Hp;
            if (Def.IsCaravan) DrawRouteLine();
        }

        // ---- the route line of my own caravans: a gold line from the caravan to where it is heading (colony on the way out, depot on the way home) ----
        LineRenderer routeLine;

        void DrawRouteLine()
        {
            bool show = IsMine && RouteState != RouteStates.None;
            Vector3 goal = Vector3.zero;
            if (show)
            {
                if (RouteState == RouteStates.Returning) { var home = FindHomeFor(this); show = home != null; if (show) goal = home.transform.position; }
                else { var colony = World.Get(RouteColonyId) as TradeColony; show = colony != null; if (show) goal = colony.transform.position; }
            }
            if (!show) { if (routeLine != null) routeLine.enabled = false; return; }
            if (routeLine == null)
            {
                var go = new GameObject("RouteLine");
                go.transform.SetParent(transform, false);
                routeLine = go.AddComponent<LineRenderer>();
                routeLine.useWorldSpace = true; routeLine.positionCount = 2;
                routeLine.startWidth = routeLine.endWidth = 0.12f;
                routeLine.material = new Material(Shader.Find("Sprites/Default"));
                routeLine.startColor = routeLine.endColor = new Color(0.95f, 0.77f, 0.25f, 0.85f);
                routeLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            routeLine.enabled = true;
            routeLine.SetPosition(0, transform.position + Vector3.up * 0.35f);
            routeLine.SetPosition(1, goal + Vector3.up * 0.35f);
        }
    }
}
