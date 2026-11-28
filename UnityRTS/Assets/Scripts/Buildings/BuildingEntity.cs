using Fusion;
using UnityEngine;

namespace Zvezda
{
    /// <summary>
    /// A building: construction site, production queue and research, all simulated by the host.
    /// The queue is a replicated array of slots (unit type index + 1, 0 = empty) so clients and the AI snapshot can
    /// read it without extra network messages; any number of unit types fits (the pure logic is QueueOps in Sim).
    /// </summary>
    public class BuildingEntity : Entity
    {
        [Networked] public float BuildProgress { get; set; }    // 0..1, >= 1 means finished
        [Networked, Capacity(GameLimits.MaxQueue)] public NetworkArray<int> Queue => default;
        [Networked] public float QueueProgress { get; set; }    // 0..1 of the unit in slot 0
        [Networked] public int ResearchTech { get; set; }       // -1 = idle
        [Networked] public float ResearchProgress { get; set; }
        /// <summary>Workers working here (set by the host about twice a second); only meaningful for a producing building.</summary>
        [Networked] public int Workers { get; set; }
        /// <summary>0..1 while an enemy is capturing this building (host writes it; every peer shows it).</summary>
        [Networked] public float CaptureProgress { get; set; }
        /// <summary>A shooting building (defence) counts its shots so clients can draw a tracer.</summary>
        [Networked] public int ShotCount { get; set; }
        [Networked] public int ShotTargetId { get; set; }

        public BuildingDef Def => GameDatabase.BuildingAt(TypeIndex);
        public override string ArmorClass => "building";
        public override float Radius => Def.size * 0.5f;
        public override float Sight => Completed ? Def.sight : 3f;
        public override string DisplayName => Def.name;
        public override string TypeId => Def.id;
        public bool Completed => BuildProgress >= 1f;

        bool wasCompleted;
        int seenShots;
        float attackTimer;
        int shownOwner = -2;
        // host only: capture state
        float captureProgress, capturePendingRate;
        int captureBy = -1;
        float lastHp;
        int registeredOwner = -1;
        string registeredType = "";

        public void Init(int entityId, BuildingDef def, int owner, Vector3 pos, bool completed)
        {
            EntityId = entityId; TypeIndex = def.index; OwnerIndex = owner; NetPos = pos;
            MaxHp = def.hp;
            BuildProgress = completed ? 1f : 0f;
            Hp = completed ? def.hp : def.hp * 0.1f;
            ResearchTech = -1;
        }

        protected override void BuildVisual() => Visuals.BuildBuilding(visualRoot.transform, Def, TeamColor, OwnerIndex);

        protected override void OnSpawned()
        {
            wasCompleted = Completed;
            seenShots = ShotCount;
            lastHp = Hp;
            registeredOwner = OwnerIndex; registeredType = Def.id; shownOwner = OwnerIndex;
        }

        protected override void OnDespawned()
        {
            if (PlayerAgent.Local != null && registeredOwner == PlayerAgent.Local.PlayerIndex)
                GameEvents.Add("BUILDING_LOST", GameDatabase.ZoneAt(transform.position).id, registeredType);
        }

        // ---- production queue ----------------------------------------------------------------
        public int QueueCount => QueueOps.Count(new NetSlots(Queue));

        /// <summary>Unit type index at queue position i (0 = in production), or -1.</summary>
        public int QueueAt(int i) => QueueOps.At(new NetSlots(Queue), i);

        public void Enqueue(int unitIndex) => QueueOps.Enqueue(new NetSlots(Queue), unitIndex);

        void Dequeue() { QueueOps.Dequeue(new NetSlots(Queue)); QueueProgress = 0f; }

        public void StartResearch(int techIndex) { ResearchTech = techIndex; ResearchProgress = 0f; }

        public void AddConstruction(float dt)
        {
            if (Completed) return;
            float delta = dt / Def.buildTime;
            bool wasDone = Completed;
            BuildProgress = Mathf.Min(1f, BuildProgress + delta);
            if (!wasDone && Completed) MissionSystem.Built(OwnerIndex, Def);
            Hp = Mathf.Min(MaxHp, Hp + MaxHp * 0.9f * delta);
        }

        // ---- production (farms, tax office) ---------------------------------------------------------
        ProductionAccumulator[] accumulators;
        float workerScan;

        /// <summary>The resource workers produce here (the first produced resource with room for workers), or -1.</summary>
        public int WorkerResource
        {
            get
            {
                if (Def.produces == null) return -1;
                foreach (var p in Def.produces)
                    if (p.maxWorkers > 0 && p.perWorker > 0f) { int r = GameDatabase.ResourceIndex(p.resource); if (GameDatabase.Catalog.IsWorkable(r)) return r; }
                return -1;
            }
        }

        public int WorkerSlots
        {
            get { int n = 0; if (Def.produces != null) foreach (var p in Def.produces) n = Mathf.Max(n, p.maxWorkers); return n; }
        }

        /// <summary>Workers ordered to work here, whether or not they have arrived yet.</summary>
        public int AssignedWorkers()
        {
            int n = 0;
            foreach (var u in World.Units) if (u.Alive && u.OwnerIndex == OwnerIndex && u.WorkSiteId == EntityId) n++;
            return n;
        }

        void ProduceTick(float dt, PlayerAgent owner)
        {
            workerScan -= dt;
            if (workerScan <= 0f)
            {
                workerScan = 0.5f;
                int n = 0;
                foreach (var u in World.Units)
                    if (u.Alive && u.OwnerIndex == OwnerIndex && u.WorkSiteId == EntityId && u.UnitState == UnitState.Gathering) n++;
                Workers = n;
            }
            if (owner == null) return;
            var list = Def.produces;
            if (accumulators == null || accumulators.Length != list.Length)
            {
                accumulators = new ProductionAccumulator[list.Length];
                for (int i = 0; i < accumulators.Length; i++) accumulators[i] = new ProductionAccumulator();
            }
            for (int i = 0; i < list.Length; i++)
            {
                int resource = GameDatabase.ResourceIndex(list[i].resource);
                int whole = accumulators[i].Add(EconomyMath.ProductionPerSecond(list[i], Workers), dt);
                if (whole > 0 && resource >= 0) { owner.AddResource(resource, whole); MissionSystem.Gathered(OwnerIndex, resource, whole); }
            }
        }

        // ---- capture (host) -------------------------------------------------------------------------
        /// <summary>A unit of `byPlayer` is capturing this tick with the given rate; resolved in FixedUpdateNetwork.</summary>
        public void AddCapture(int byPlayer, float rate)
        {
            if (captureBy != byPlayer) { captureBy = byPlayer; captureProgress = 0f; }   // a different capturer starts from nothing
            capturePendingRate += rate;
        }

        void TickCapture(float dt)
        {
            if (captureBy < 0 && capturePendingRate <= 0f) return;
            captureProgress = SupportRules.CaptureStep(captureProgress, MaxHp, capturePendingRate, dt);
            capturePendingRate = 0f;
            if (captureProgress >= 1f)
            {
                // taken: the building and its health stay, the queue and research of the old owner are lost
                OwnerIndex = captureBy;
                for (int i = 0; i < GameLimits.MaxQueue; i++) Queue.Set(i, 0);
                QueueProgress = 0f; ResearchTech = -1; ResearchProgress = 0f; Workers = 0;
                captureProgress = 0f; captureBy = -1;
            }
            else if (captureProgress <= 0f) captureBy = -1;
            CaptureProgress = captureProgress;
        }

        // ---- static defence (host) ---------------------------------------------------------------------
        /// <summary>A building with damage/range/cooldown in its data shoots the nearest enemy unit in range, like a unit that cannot move.</summary>
        void TickShoot(float dt)
        {
            attackTimer -= dt;
            if (attackTimer > 0f) return;
            UnitEntity best = null; float bestD = Def.range;
            foreach (var u in World.Units)
            {
                if (!u.Alive || u.OwnerIndex == OwnerIndex || u.OwnerIndex < 0) continue;
                float d = World.FlatDistance(transform.position, u.transform.position);
                if (d <= bestD) { bestD = d; best = u; }
            }
            if (best == null) return;
            attackTimer = Def.cooldown;
            best.ApplyDamage(Mathf.Max(1f, Def.damage * Rules.ArmorBonus(Def.bonuses, best.ArmorClass)), this);
            ShotTargetId = best.EntityId; ShotCount++;
        }

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority || !Alive || !World.IsPlaying || !Completed) return;
            float dt = Runner.DeltaTime;
            TickCapture(dt);
            if (Def.CanShoot) TickShoot(dt);
            var owner = World.Player(OwnerIndex);
            if (Def.Produces) ProduceTick(dt, owner);

            int current = QueueAt(0);
            if (current >= 0)
            {
                var unit = GameDatabase.UnitAt(current);
                QueueProgress += dt / unit.trainTime;
                if (QueueProgress >= 1f)
                {
                    WorldSpawner.SpawnUnit(Runner, unit, OwnerIndex, ExitPoint());
                    MissionSystem.Trained(OwnerIndex, unit);
                    Dequeue();
                }
            }

            if (ResearchTech >= 0)
            {
                var tech = GameDatabase.TechAt(ResearchTech);
                ResearchProgress += dt / tech.researchTime;
                if (ResearchProgress >= 1f)
                {
                    ResearchTech = -1; ResearchProgress = 0f;
                    if (owner != null) { owner.CompleteTech(tech); MissionSystem.Researched(OwnerIndex, tech); }
                }
            }
        }

        Vector3 ExitPoint()
        {
            Vector3 toCenter = -transform.position; toCenter.y = 0f;
            Vector3 dir = toCenter.sqrMagnitude < 1f ? Vector3.forward : toCenter.normalized;
            float jitter = (World.NextEntityId % 5 - 2) * 0.9f;
            Vector3 side = Vector3.Cross(Vector3.up, dir) * jitter;
            return GridMap.NearestFree(transform.position + dir * (Radius + 1.6f) + side);
        }

        protected override void OnKilled()
        {
            // Losing the headquarters (the building every player starts with) loses the match.
            if (Def.IsHeadquarters && !Def.buildable && World.Match != null) World.Match.OnHeadquartersDestroyed(OwnerIndex);
        }

        public override void Render()
        {
            if (!IsSpawned) return;
            // A construction site rises out of the ground as it is built.
            if (ShotCount != seenShots)
            {
                seenShots = ShotCount;
                var target = World.Get(ShotTargetId);
                if (target != null && (VisibleToLocal || target.VisibleToLocal))
                    Tracer.Spawn(transform.position + Vector3.up * 1.2f, target.transform.position + Vector3.up * 0.8f, 0.08f);
            }
            if (shownOwner != OwnerIndex && visualRoot != null)
            {
                // captured: redraw in the new owner's colour on every peer
                shownOwner = OwnerIndex;
                foreach (Transform child in visualRoot.transform) Destroy(child.gameObject);
                BuildVisual();
                renderers = visualRoot.GetComponentsInChildren<Renderer>();
            }
            float k = Completed ? 1f : Mathf.Lerp(0.25f, 1f, BuildProgress);
            visualRoot.transform.localScale = new Vector3(1f, k, 1f);
            if (Completed && !wasCompleted && IsMine) GameEvents.Add("BUILDING_COMPLETED", GameDatabase.ZoneAt(transform.position).id, Def.id);
            wasCompleted = Completed;
            if (Hp < lastHp - 0.01f && IsMine) GameEvents.AddThrottled("UNDER_ATTACK", GameDatabase.ZoneAt(transform.position).id, Def.id);
            lastHp = Hp;
        }
    }
}
