using Fusion;
using UnityEngine;

namespace Zvezda
{
    /// <summary>
    /// A neutral village (map.json "village"; place from the map seed). While nobody owns it the militia fires at any unit that comes within range.
    /// A player who brings a unit next to it and pays the tribute (command Tribute) owns it: it then yields grain and currency every few seconds and
    /// sees around itself. Another player can buy it away by paying the tribute again while the owner has no unit next to it. It cannot be destroyed.
    /// </summary>
    public class Village : Entity
    {
        [Networked] public int ShotCount { get; set; }
        [Networked] public int ShotTargetId { get; set; }

        public static VillageDef Def => GameDatabase.Map.village;
        public override string ArmorClass => "building";
        public override float Radius => Def.size * 0.5f + 0.4f;
        public override float Sight => Def.sight;
        public override string DisplayName => "Village";
        public override string TypeId => "village";
        /// <summary>The zone it stands in, for the AI and the events.</summary>
        public string Zone => GameDatabase.ZoneAt(transform.position).id;

        float yieldTimer, shootTimer;
        int shownOwner = -2, seenShots;
        ResourceSet yield;

        public void Init(int entityId, int spotIndex, Vector3 pos)
        {
            EntityId = entityId; TypeIndex = spotIndex; OwnerIndex = -1; NetPos = pos;
            MaxHp = Def.hp; Hp = Def.hp;
        }

        protected override void BuildVisual()
        {
            if (ModelLibrary.Spawn(visualRoot.transform, "village", TeamColor) != null) return;
            float s = Def.size;                                                   // placeholder when the model file is missing
            Visuals.Part(visualRoot.transform, PrimitiveType.Cube, new Vector3(-0.7f, 0.5f, 0f), new Vector3(1.2f, 1f, 1.2f), Color.gray);
            Visuals.Part(visualRoot.transform, PrimitiveType.Cube, new Vector3(0.8f, 0.4f, 0.3f), new Vector3(1f, 0.8f, 1f), TeamColor);
        }

        protected override void OnSpawned() { shownOwner = OwnerIndex; seenShots = ShotCount; }

        /// <summary>Host only: ownership changes by paying the tribute.</summary>
        public void SetOwner(int owner)
        {
            if (!HasStateAuthority) return;
            OwnerIndex = owner; yieldTimer = 0f;
        }

        public override void ApplyDamage(float amount, Entity attacker) { }          // a village is taken with money, not destroyed

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority || !Alive || !World.IsPlaying) return;
            float dt = Runner.DeltaTime;
            if (OwnerIndex >= 0)
            {
                var owner = World.Player(OwnerIndex);
                if (owner == null) return;
                yieldTimer += dt;
                if (yieldTimer < Def.interval) return;
                yieldTimer -= Def.interval;
                if (yield == null) yield = VillageRules.Yield(Def, GameDatabase.Catalog);
                for (int r = 0; r < yield.Count; r++) if (yield[r] > 0) owner.AddResource(r, yield[r]);
                return;
            }
            // neutral: the militia shoots the nearest unit in range
            shootTimer -= dt;
            if (shootTimer > 0f) return;
            UnitEntity best = null; float bestD = Def.range + Radius;
            foreach (var u in World.Units)
            {
                if (!u.Alive || u.OwnerIndex < 0) continue;
                float d = World.FlatDistance(transform.position, u.transform.position);
                if (d <= bestD) { bestD = d; best = u; }
            }
            if (best == null) return;
            shootTimer = Def.cooldown;
            best.ApplyDamage(Def.damage, this);
            ShotTargetId = best.EntityId; ShotCount++;
        }

        public override void Render()
        {
            if (!IsSpawned) return;
            if (shownOwner != OwnerIndex && visualRoot != null)
            {
                shownOwner = OwnerIndex;                                          // taken: redraw in the new owner's colour on every peer
                foreach (Transform child in visualRoot.transform) Destroy(child.gameObject);
                BuildVisual();
                renderers = visualRoot.GetComponentsInChildren<Renderer>();
            }
            if (ShotCount != seenShots)
            {
                seenShots = ShotCount;
                var target = World.Get(ShotTargetId);
                if (target != null && (VisibleToLocal || target.VisibleToLocal))
                    Tracer.Spawn(transform.position + Vector3.up * 1.2f, target.transform.position + Vector3.up * 0.8f, 0.05f);
            }
        }
    }
}
