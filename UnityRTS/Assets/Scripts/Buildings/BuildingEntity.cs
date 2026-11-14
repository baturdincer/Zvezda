using Fusion;
using UnityEngine;

namespace Zvezda
{
    /// <summary>
    /// A building: construction site, production queue and research, all simulated by the host.
    /// The queue is packed into one replicated integer (4 bits per slot, up to 8 slots) so clients
    /// and the AI snapshot can read it without extra network messages.
    /// </summary>
    public class BuildingEntity : Entity
    {
        [Networked] public float BuildProgress { get; set; }    // 0..1, >= 1 means finished
        [Networked] public int QueuePacked { get; set; }
        [Networked] public float QueueProgress { get; set; }    // 0..1 of the unit in slot 0
        [Networked] public int ResearchTech { get; set; }       // -1 = idle
        [Networked] public float ResearchProgress { get; set; }

        public BuildingDef Def => GameDatabase.BuildingAt(TypeIndex);
        public override string ArmorClass => "building";
        public override float Radius => Def.size * 0.5f;
        public override float Sight => Completed ? Def.sight : 3f;
        public override string DisplayName => Def.name;
        public override string TypeId => Def.id;
        public bool Completed => BuildProgress >= 1f;

        bool wasCompleted;
        float lastHp;
        int registeredOwner = -1;
        string registeredType = "";

        public void Init(int entityId, BuildingDef def, int owner, Vector3 pos, bool completed)
        {
            EntityId = entityId; TypeIndex = def.index; OwnerIndex = owner; NetPos = pos;
            MaxHp = def.hp;
            BuildProgress = completed ? 1f : 0f;
            Hp = completed ? def.hp : def.hp * 0.1f;
            ResearchTech = -1; QueuePacked = 0;
        }

        protected override void BuildVisual() => Visuals.BuildBuilding(visualRoot.transform, Def, TeamColor);

        protected override void OnSpawned()
        {
            wasCompleted = Completed;
            lastHp = Hp;
            registeredOwner = OwnerIndex; registeredType = Def.id;
        }

        protected override void OnDespawned()
        {
            if (PlayerAgent.Local != null && registeredOwner == PlayerAgent.Local.PlayerIndex)
                GameEvents.Add("BUILDING_LOST", GameDatabase.ZoneAt(transform.position).id, registeredType);
        }

        // ---- production queue ----------------------------------------------------------------
        public int QueueCount
        {
            get { int n = 0; for (int q = QueuePacked; (q & 0xF) != 0 && n < GameRules.MaxQueue; q >>= 4) n++; return n; }
        }

        /// <summary>Unit type index at queue position i (0 = in production), or -1.</summary>
        public int QueueAt(int i) => i < 0 || i >= GameRules.MaxQueue ? -1 : ((QueuePacked >> (4 * i)) & 0xF) - 1;

        public void Enqueue(int unitIndex)
        {
            int n = QueueCount;
            if (n >= GameRules.MaxQueue) return;
            QueuePacked |= (unitIndex + 1) << (4 * n);
        }

        void Dequeue() { QueuePacked = (int)((uint)QueuePacked >> 4); QueueProgress = 0f; }

        public void StartResearch(int techIndex) { ResearchTech = techIndex; ResearchProgress = 0f; }

        public void AddConstruction(float dt)
        {
            if (Completed) return;
            float delta = dt / Def.buildTime;
            BuildProgress = Mathf.Min(1f, BuildProgress + delta);
            Hp = Mathf.Min(MaxHp, Hp + MaxHp * 0.9f * delta);
        }

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority || !Alive || !World.IsPlaying || !Completed) return;
            float dt = Runner.DeltaTime;
            var owner = World.Player(OwnerIndex);

            int current = QueueAt(0);
            if (current >= 0)
            {
                var unit = GameDatabase.UnitAt(current);
                QueueProgress += dt / unit.trainTime;
                if (QueueProgress >= 1f)
                {
                    WorldSpawner.SpawnUnit(Runner, unit, OwnerIndex, ExitPoint());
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
                    if (owner != null) owner.CompleteTech(tech);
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
            if (Def.id == "assembly" && World.Match != null) World.Match.OnAssemblyDestroyed(OwnerIndex);
        }

        public override void Render()
        {
            if (!IsSpawned) return;
            // A construction site rises out of the ground as it is built.
            float k = Completed ? 1f : Mathf.Lerp(0.25f, 1f, BuildProgress);
            visualRoot.transform.localScale = new Vector3(1f, k, 1f);
            if (Completed && !wasCompleted && IsMine) GameEvents.Add("BUILDING_COMPLETED", GameDatabase.ZoneAt(transform.position).id, Def.id);
            wasCompleted = Completed;
            if (Hp < lastHp - 0.01f && IsMine) GameEvents.AddThrottled("UNDER_ATTACK", GameDatabase.ZoneAt(transform.position).id, Def.id);
            lastHp = Hp;
        }
    }
}
